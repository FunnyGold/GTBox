using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GTBox.Core.Memory;

public sealed class MemoryScanJournalEntry
{
    public long Address { get; set; }
    public string OriginalBase64 { get; set; } = "";
    public int Size { get; set; } = 4;
}

/// <summary>G3.6-A 写值原始字节日志：写前记录；恢复前校验 PID+启动时间+映像路径（防 PID 复用误写）；可逆恢复。</summary>
public sealed class MemoryScanJournal
{
    public int Schema { get; set; } = 1;
    public int Pid { get; set; }
    public long StartTimeUtcTicks { get; set; }
    public string ImagePath { get; set; } = "";
    public List<MemoryScanJournalEntry> Entries { get; set; } = new();

    public static string DirectoryPath => Path.Combine(AppPaths.DataDir, "memscan");
    public static string PathFor(int pid, long ticks) => Path.Combine(DirectoryPath, $"journal-{pid}-{ticks}.json");

    /// <summary>同一地址仅保留首条原始字节（多次写仍恢复到会话最初值）；返回 false 表示已存在（不重复添加）。</summary>
    public bool Add(long address, byte[] original)
    {
        if (Entries.Any(e => e.Address == address)) return false;
        Entries.Add(new MemoryScanJournalEntry { Address = address, OriginalBase64 = Convert.ToBase64String(original), Size = original.Length });
        return true;
    }

    public bool MatchesIdentity(int pid, long startTicks, string? imagePath)
    {
        if (Pid != pid || StartTimeUtcTicks != startTicks) return false;
        if (!string.IsNullOrEmpty(ImagePath) && !string.IsNullOrEmpty(imagePath) && !string.Equals(ImagePath, imagePath, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    public bool Save(string path, out string error)
    {
        error = "";
        try
        {
            var dir = Path.GetDirectoryName(path)!; Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            File.Move(tmp, path, true);
            return true;
        }
        catch (Exception ex) { error = ex.Message; return false; }
    }

    public static MemoryScanJournal? Load(string path, out string error)
    {
        error = "";
        try { return JsonSerializer.Deserialize<MemoryScanJournal>(File.ReadAllText(path, Encoding.UTF8)); }
        catch (Exception ex) { error = ex.Message; return null; }
    }

    public static MemoryScanJournal? FindForPid(int pid)
    {
        try
        {
            if (!Directory.Exists(DirectoryPath)) return null;
            foreach (var f in Directory.GetFiles(DirectoryPath, $"journal-{pid}-*.json"))
                if (Load(f, out _) is { } j && j.Pid == pid) return j;
        }
        catch { }
        return null;
    }
}

/// <summary>G3.6-A 内存审计（memory-audit.jsonl）：只记 pid/op/result/address/old+new 摘要（SHA-256 前 16 hex）/note；不写原始数值或内存内容。</summary>
public static class MemoryAudit
{
    public const string FileName = "memory-audit.jsonl";
    public const string Family = "memory-scan";
    public const long RotateBytes = 4 * 1024 * 1024;
    private static readonly object Gate = new();

    public static string FilePath => Path.Combine(AppPaths.LogsDir, FileName);

    public static string DigestValue(long address, string kind, long oldValue, long newValue)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"addr=0x{address:X};{kind};old={oldValue};new={newValue}")))[..16].ToLowerInvariant();

    public static string BuildLine(string op, int pid, string result, long? address = null, string? oldDigest = null, string? newDigest = null, string? note = null)
    {
        var row = new Dictionary<string, object?>
        {
            ["tsUtc"] = DateTime.UtcNow.ToString("o"),
            ["schema"] = 1,
            ["family"] = Family,
            ["pid"] = pid,
            ["op"] = op,
            ["result"] = result,
        };
        if (address.HasValue) row["address"] = "0x" + address.Value.ToString("X");
        if (!string.IsNullOrEmpty(oldDigest)) row["oldDigest"] = oldDigest;
        if (!string.IsNullOrEmpty(newDigest)) row["newDigest"] = newDigest;
        if (!string.IsNullOrEmpty(note)) row["note"] = note;
        return JsonSerializer.Serialize(row, new JsonSerializerOptions { WriteIndented = false });
    }

    public static void Write(string logsDir, string op, int pid, string result, long? address = null, string? oldDigest = null, string? newDigest = null, string? note = null)
    {
        try
        {
            var line = BuildLine(op, pid, result, address, oldDigest, newDigest, note);
            lock (Gate)
            {
                Directory.CreateDirectory(logsDir);
                var path = Path.Combine(logsDir, FileName);
                try
                {
                    var fi = new FileInfo(path);
                    if (fi.Exists && fi.Length >= RotateBytes)
                    {
                        var old = path + ".1";
                        if (File.Exists(old)) File.Delete(old);
                        File.Move(path, old);
                    }
                }
                catch { }
                File.AppendAllText(path, line + "\n", new UTF8Encoding(false));
            }
        }
        catch { }
    }
}
