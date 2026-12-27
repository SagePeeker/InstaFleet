using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace InstaFleet.Core.Services;

public sealed class EncryptedSyncEnvelope
{
    public string Format { get; set; } = "instafleet-sync";
    public int Version { get; set; } = 1;
    public string Salt { get; set; } = string.Empty;
    public string Iv { get; set; } = string.Empty;
    public string Ciphertext { get; set; } = string.Empty;
    public long Timestamp { get; set; }
}

/// <summary>
/// Cross-platform AES-256-GCM + PBKDF2-HMAC-SHA256 envelope encryption.
/// Wire-format compatible bit-for-bit with Android Java Cipher("AES/GCM/NoPadding")
/// where the 16-byte GCM authentication tag is appended to the ciphertext bytes.
/// </summary>
public static class SyncCrypto
{
    public const int Pbkdf2Iterations = 100_000;
    public const int SaltBytes = 16;
    public const int IvBytes = 12;
    public const int TagBytes = 16;
    public const int KeyBytes = 32;

    private static readonly char[] CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".ToCharArray();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static string GenerateSyncCode()
    {
        var chars = new char[12];
        Span<byte> buf = stackalloc byte[12];
        RandomNumberGenerator.Fill(buf);
        for (var i = 0; i < 12; i++)
            chars[i] = CodeAlphabet[buf[i] % CodeAlphabet.Length];
        return $"{new string(chars, 0, 4)}-{new string(chars, 4, 4)}-{new string(chars, 8, 4)}";
    }

    public static string NormalizeCode(string? syncCode) =>
        (syncCode ?? string.Empty).Replace("-", "").Replace(" ", "").Trim().ToUpperInvariant();

    public static byte[] DeriveKey(string syncCode, byte[] salt)
    {
        var normalized = Encoding.UTF8.GetBytes(NormalizeCode(syncCode));
        if (normalized.Length < 6)
            throw new ArgumentException("Sync code / passphrase must be at least 6 characters.");
        return Rfc2898DeriveBytes.Pbkdf2(normalized, salt, Pbkdf2Iterations, HashAlgorithmName.SHA256, KeyBytes);
    }

    public static string EncryptJson(string plaintextJson, string syncCode)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var iv = RandomNumberGenerator.GetBytes(IvBytes);
        var key = DeriveKey(syncCode, salt);
        var plain = Encoding.UTF8.GetBytes(plaintextJson);
        var combined = new byte[plain.Length + TagBytes];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            var cipherSpan = combined.AsSpan(0, plain.Length);
            var tagSpan = combined.AsSpan(plain.Length, TagBytes);
            aes.Encrypt(iv, plain, cipherSpan, tagSpan);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }

        var env = new EncryptedSyncEnvelope
        {
            Format = "instafleet-sync",
            Version = 1,
            Salt = Convert.ToBase64String(salt),
            Iv = Convert.ToBase64String(iv),
            Ciphertext = Convert.ToBase64String(combined),
            Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        };
        return JsonSerializer.Serialize(env, JsonOptions);
    }

    public static string DecryptJson(string envelopeJson, string syncCode)
    {
        var env = JsonSerializer.Deserialize<EncryptedSyncEnvelope>(envelopeJson, JsonOptions)
                  ?? throw new InvalidDataException("Invalid sync envelope JSON.");

        if (!string.Equals(env.Format, "instafleet-sync", StringComparison.Ordinal))
            throw new InvalidDataException("Unrecognized sync file/payload format.");

        var salt = Convert.FromBase64String(env.Salt);
        var iv = Convert.FromBase64String(env.Iv);
        var combined = Convert.FromBase64String(env.Ciphertext);
        if (salt.Length != SaltBytes || iv.Length != IvBytes || combined.Length < TagBytes)
            throw new InvalidDataException("Corrupted sync envelope dimensions.");

        var cipherLen = combined.Length - TagBytes;
        var key = DeriveKey(syncCode, salt);
        var plain = new byte[cipherLen];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(iv, combined.AsSpan(0, cipherLen), combined.AsSpan(cipherLen, TagBytes), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (AuthenticationTagMismatchException ex)
        {
            throw new UnauthorizedAccessException("Wrong sync code or tampered sync payload.", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public static string ComputeHmacHex(string syncCode, string timestampStr, byte[] rawBody)
    {
        var secretKey = Encoding.UTF8.GetBytes(NormalizeCode(syncCode));
        var bodyHash = Convert.ToHexString(SHA256.HashData(rawBody)).ToLowerInvariant();
        var msg = Encoding.UTF8.GetBytes($"{timestampStr}:{bodyHash}");
        var mac = HMACSHA256.HashData(secretKey, msg);
        return Convert.ToHexString(mac).ToLowerInvariant();
    }

    public static bool FixedTimeEqualsHex(string a, string b)
    {
        var ba = Encoding.ASCII.GetBytes((a ?? string.Empty).Trim().ToLowerInvariant());
        var bb = Encoding.ASCII.GetBytes((b ?? string.Empty).Trim().ToLowerInvariant());
        return ba.Length == bb.Length && CryptographicOperations.FixedTimeEquals(ba, bb);
    }
}
