using System.Text.Json;
using System.Text.Json.Serialization;
using InstaFleet.Core.Models;

namespace InstaFleet.Core.Services;

public sealed class AtomicJsonStore
{
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private readonly string _filePath;
    private readonly string _backupPath;
    private readonly string _tempPath;
    private readonly string _backupsDir;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public AtomicJsonStore(string filePath)
    {
        _filePath = filePath;
        _backupPath = filePath + ".bak";
        _tempPath = filePath + ".tmp";
        var dir = Path.GetDirectoryName(filePath) ?? ".";
        _backupsDir = Path.Combine(dir, "backups");
    }

    public string FilePath => _filePath;
    public string BackupsDirectory => _backupsDir;

    public static string DefaultStatePath
    {
        get
        {
            var customDir = Environment.GetEnvironmentVariable("INSTAFLEET_DATA_DIR");
            var baseDir = !string.IsNullOrWhiteSpace(customDir)
                ? customDir.Trim()
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InstaFleet");
            return Path.Combine(baseDir, "state.json");
        }
    }

    public async Task<DatabaseState> LoadAsync(CancellationToken ct = default)
    {
        await _ioLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var primary = TryLoadFile(_filePath);
            if (primary is not null) return primary;

            var backup = TryLoadFile(_backupPath);
            if (backup is not null) return backup;

            // Fall back to newest snapshot in backups/ if primary and .bak are missing or damaged.
            if (Directory.Exists(_backupsDir))
            {
                var snapshots = Directory.EnumerateFiles(_backupsDir, "state_*.json")
                    .OrderByDescending(File.GetLastWriteTimeUtc);
                foreach (var snap in snapshots)
                {
                    var recovered = TryLoadFile(snap);
                    if (recovered is not null) return recovered;
                }
            }

            return new DatabaseState();
        }
        finally
        {
            _ioLock.Release();
        }
    }

    /// <summary>
    /// Creates a timestamped backup snapshot inside backups/ and retains the newest 10 snapshots.
    /// </summary>
    public string? CreateSnapshotBackup(string reason = "auto")
    {
        if (!File.Exists(_filePath)) return null;
        Directory.CreateDirectory(_backupsDir);
        var safeReason = new string(reason.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray());
        if (string.IsNullOrEmpty(safeReason)) safeReason = "backup";
        var dest = Path.Combine(_backupsDir, $"state_{safeReason}_{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}.json");
        File.Copy(_filePath, dest, overwrite: true);

        // Keep newest 10 backups so disk stays tidy.
        var old = Directory.EnumerateFiles(_backupsDir, "state_*.json")
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .Skip(10)
            .ToList();
        foreach (var f in old)
        {
            try { File.Delete(f); } catch { }
        }
        return dest;
    }

    public async Task SaveAsync(DatabaseState state, CancellationToken ct = default, object? serializeLock = null)
    {
        await _ioLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            state.LastSavedAt = DateTimeOffset.UtcNow;
            byte[] json;
            if (serializeLock is not null)
            {
                lock (serializeLock)
                {
                    json = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
                }
            }
            else
            {
                json = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
            }

            using (var fs = new FileStream(_tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await fs.WriteAsync(json, ct).ConfigureAwait(false);
                fs.Flush(flushToDisk: true);
            }

            if (File.Exists(_filePath))
            {
                File.Replace(_tempPath, _filePath, _backupPath, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(_tempPath, _filePath);
            }
        }
        finally
        {
            if (File.Exists(_tempPath))
            {
                try { File.Delete(_tempPath); } catch { }
            }
            _ioLock.Release();
        }
    }

    private static DatabaseState? TryLoadFile(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            using var fs = File.OpenRead(path);
            return JsonSerializer.Deserialize<DatabaseState>(fs, JsonOptions);
        }
        catch
        {
            return null;
        }
    }
}