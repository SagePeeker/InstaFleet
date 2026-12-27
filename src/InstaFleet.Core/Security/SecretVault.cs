using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace InstaFleet.Core.Security;

public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string protectedValue);
}

public sealed partial class WindowsDpapiSecretProtector : ISecretProtector
{
    private const string Prefix = "dpapi:";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("InstaFleet.Vault.v1.CurrentUser");

    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
            return string.Empty;

        if (plaintext.StartsWith(Prefix, StringComparison.Ordinal))
            return plaintext;

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows DPAPI protection is only supported on Windows.");

        var plainBytes = Encoding.UTF8.GetBytes(plaintext);
        var protectedBytes = DpapiProtect(plainBytes, Entropy);
        CryptographicOperations.ZeroMemory(plainBytes);
        return Prefix + Convert.ToBase64String(protectedBytes);
    }

    public string Unprotect(string protectedValue)
    {
        if (string.IsNullOrEmpty(protectedValue))
            return string.Empty;

        if (!protectedValue.StartsWith(Prefix, StringComparison.Ordinal))
            return string.Empty; // Refuse silently reading unencrypted secrets from disk.

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Windows DPAPI protection is only supported on Windows.");

        var cipherBytes = Convert.FromBase64String(protectedValue[Prefix.Length..]);
        var plainBytes = DpapiUnprotect(cipherBytes, Entropy);
        try
        {
            return Encoding.UTF8.GetString(plainBytes);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    public static bool IsProtected(string? value) =>
        !string.IsNullOrEmpty(value) && value.StartsWith(Prefix, StringComparison.Ordinal);

    private static byte[] DpapiProtect(byte[] data, byte[] entropy)
    {
        var dataBlob = AllocBlob(data);
        var entropyBlob = AllocBlob(entropy);
        DATA_BLOB outBlob = default;
        try
        {
            // CRYPTPROTECT_UI_FORBIDDEN = 0x1 (never block background worker with a modal prompt)
            if (!CryptProtectData(ref dataBlob, "InstaFleetSecret", ref entropyBlob, IntPtr.Zero, IntPtr.Zero, 0x1, out outBlob))
            {
                var err = Marshal.GetLastWin32Error();
                throw new CryptographicException($"DPAPI CryptProtectData failed (Win32 error {err}).");
            }

            var result = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
            return result;
        }
        finally
        {
            FreeBlob(ref dataBlob);
            FreeBlob(ref entropyBlob);
            if (outBlob.pbData != IntPtr.Zero)
                LocalFree(outBlob.pbData);
        }
    }

    private static byte[] DpapiUnprotect(byte[] data, byte[] entropy)
    {
        var dataBlob = AllocBlob(data);
        var entropyBlob = AllocBlob(entropy);
        DATA_BLOB outBlob = default;
        try
        {
            if (!CryptUnprotectData(ref dataBlob, IntPtr.Zero, ref entropyBlob, IntPtr.Zero, IntPtr.Zero, 0x1, out outBlob))
            {
                var err = Marshal.GetLastWin32Error();
                throw new CryptographicException($"DPAPI CryptUnprotectData failed (Win32 error {err}). Re-enter the token if it was moved from another Windows user/PC.");
            }

            var result = new byte[outBlob.cbData];
            Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
            return result;
        }
        finally
        {
            FreeBlob(ref dataBlob);
            FreeBlob(ref entropyBlob);
            if (outBlob.pbData != IntPtr.Zero)
                LocalFree(outBlob.pbData);
        }
    }

    private static DATA_BLOB AllocBlob(byte[] bytes)
    {
        if (bytes.Length == 0) return default;
        var ptr = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, ptr, bytes.Length);
        return new DATA_BLOB { cbData = bytes.Length, pbData = ptr };
    }

    private static void FreeBlob(ref DATA_BLOB blob)
    {
        if (blob.pbData == IntPtr.Zero) return;
        for (var i = 0; i < blob.cbData; i++)
            Marshal.WriteByte(blob.pbData, i, 0);
        Marshal.FreeHGlobal(blob.pbData);
        blob.pbData = IntPtr.Zero;
        blob.cbData = 0;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(
        ref DATA_BLOB pDataIn,
        string? szDataDescr,
        ref DATA_BLOB pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(
        ref DATA_BLOB pDataIn,
        IntPtr ppszDataDescr,
        ref DATA_BLOB pOptionalEntropy,
        IntPtr pvReserved,
        IntPtr pPromptStruct,
        int dwFlags,
        out DATA_BLOB pDataOut);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public static string Redact(string? text, string? knownSecret = null)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var output = text;
        if (!string.IsNullOrEmpty(knownSecret) && knownSecret.Length >= 8)
            output = output.Replace(knownSecret, "[REDACTED]", StringComparison.Ordinal);

        output = AccessTokenQueryRegex().Replace(output, "$1=[REDACTED]");
        output = ClientSecretQueryRegex().Replace(output, "$1=[REDACTED]");
        output = BearerRegex().Replace(output, "$1 [REDACTED]");
        return output;
    }

    public static string MaskPreview(string? plaintext)
    {
        if (string.IsNullOrWhiteSpace(plaintext)) return "(empty)";
        if (plaintext.Length <= 8) return "••••••••";
        return $"{plaintext[..4]}••••{plaintext[^4..]}";
    }

    [GeneratedRegex(@"(access_token|fb_exchange_token)=([^&\s""']+)", RegexOptions.IgnoreCase)]
    private static partial Regex AccessTokenQueryRegex();

    [GeneratedRegex(@"(client_secret|appsecret_proof)=([^&\s""']+)", RegexOptions.IgnoreCase)]
    private static partial Regex ClientSecretQueryRegex();

    [GeneratedRegex(@"\b(Bearer|OAuth)\s+[A-Za-z0-9._\-]+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerRegex();
}
