using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GTBox.Core.Engines;

/// <summary>
/// Electron 的 <c>app.asar</c> 归档（只读）。
///
/// 布局（全部小端）：
/// <code>
/// 0..3    uint32 = 4
/// 4..7    uint32 headerSize
/// 8..11   uint32
/// 12..15  uint32 jsonLen
/// 16..    JSON 头（jsonLen 字节），形如 {"files":{"game":{"files":{...}}}}
/// dataStart = 8 + headerSize    ← 文件数据从这里开始，条目 offset 相对它
/// </code>
/// 叶子节点：<c>{"size":N,"offset":offset}</c>（新版 offset 是字符串），
/// <c>"unpacked": true</c> 表示内容在 <c>app.asar.unpacked/</c> 目录里，不在包内。
/// </summary>
public sealed class AsarArchive
{
    public sealed class Entry
    {
        public string Name { get; init; } = "";
        public long Offset { get; init; }      // 已换算成文件绝对偏移
        public int Size { get; init; }
        public bool Unpacked { get; init; }
        public string Extension => Path.GetExtension(Name).ToLowerInvariant();
    }

    public string FilePath { get; }
    public long DataStart { get; }
    public List<Entry> Entries { get; } = new();

    private AsarArchive(string filePath, long dataStart)
    {
        FilePath = filePath;
        DataStart = dataStart;
    }

    /// <summary>读归档索引。不是 asar 或头损坏就抛异常。</summary>
    public static AsarArchive Open(string path)
    {
        using var fs = File.OpenRead(path);
        var head = new byte[16];
        if (fs.Read(head, 0, 16) != 16) throw new InvalidDataException("文件太短，不是 asar");
        uint magic = BitConverter.ToUInt32(head, 0);
        uint headerSize = BitConverter.ToUInt32(head, 4);
        uint jsonLen = BitConverter.ToUInt32(head, 12);
        if (magic != 4) throw new InvalidDataException($"asar 头不匹配（首 4 字节应为 4，实际 {magic}）");
        if (headerSize < 16 || jsonLen == 0 || jsonLen > headerSize)
            throw new InvalidDataException("asar 头部长度不合法");

        var json = new byte[jsonLen];
        int read = 0;
        while (read < json.Length)
        {
            var n = fs.Read(json, read, json.Length - read);
            if (n <= 0) throw new InvalidDataException("asar 头被截断");
            read += n;
        }

        JsonNode? root;
        try { root = JsonNode.Parse(json); }
        catch (JsonException ex) { throw new InvalidDataException("asar 头不是合法 JSON：" + ex.Message); }

        var archive = new AsarArchive(path, 8L + headerSize);
        if (root is not JsonObject header || header["files"] is not JsonObject)
            throw new InvalidDataException("asar 头里没有 files 节点");
        // 注意：要从"整个头"开始递归——头本身就有 files 节点，files 下面是各条目
        Walk(header, "", archive);
        return archive;
    }

    private static void Walk(JsonObject node, string prefix, AsarArchive archive)
    {
        if (node["files"] is JsonObject children)
        {
            foreach (var (name, child) in children)
                if (child is JsonObject obj) Walk(obj, prefix.Length == 0 ? name : prefix + "/" + name, archive);
            return;
        }

        // 叶子：必须有 size；offset 可能是数字也可能是字符串
        if (node["size"] is null) return;
        var size = node["size"]!.GetValue<long>();
        var unpacked = node["unpacked"]?.GetValue<bool>() ?? false;
        long offset = 0;
        if (!unpacked)
        {
            var offNode = node["offset"];
            if (offNode is null) return;
            try
            {
                offset = offNode.GetValueKind() == JsonValueKind.String
                    ? long.Parse(offNode.GetValue<string>())
                    : offNode.GetValue<long>();
            }
            catch (FormatException) { return; }
        }

        archive.Entries.Add(new Entry
        {
            Name = prefix,
            Offset = archive.DataStart + offset,
            Size = (int)size,
            Unpacked = unpacked
        });
    }

    public IEnumerable<Entry> ByExtension(params string[] exts)
        => Entries.Where(e => !e.Unpacked && exts.Contains(e.Extension));

    /// <summary>把一个条目读成字节。</summary>
    public byte[] ReadEntry(Entry entry)
    {
        if (entry.Unpacked)
            throw new NotSupportedException($"「{entry.Name}」在 app.asar.unpacked 目录里，不在包里");
        if (entry.Size < 0) throw new InvalidDataException("条目大小不合法");
        using var fs = File.OpenRead(FilePath);
        fs.Seek(entry.Offset, SeekOrigin.Begin);
        var buf = new byte[entry.Size];
        var read = 0;
        while (read < buf.Length)
        {
            var n = fs.Read(buf, read, buf.Length - read);
            if (n <= 0) break;
            read += n;
        }
        return read == buf.Length ? buf : buf[..read];
    }

    /// <summary>解包到目录（只写普通相对路径文件）。</summary>
    public int ExtractTo(string directory, Func<Entry, bool>? filter = null, Action<string>? skipped = null)
    {
        var rootFull = Path.GetFullPath(directory);
        var n = 0;
        foreach (var e in Entries)
        {
            if (filter is not null && !filter(e)) continue;
            if (!CanExtract(e)) { skipped?.Invoke(e.Name); continue; }
            var dest = Path.Combine(directory, e.Name.Replace('\\', '/'));
            if (!Path.GetFullPath(dest).StartsWith(rootFull, StringComparison.OrdinalIgnoreCase))
            {
                skipped?.Invoke(e.Name);
                continue;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.WriteAllBytes(dest, ReadEntry(e));
            n++;
        }
        return n;
    }

    /// <summary>能不能安全解包：非 unpacked、相对路径、不含 <c>..</c>。</summary>
    public static bool CanExtract(Entry e)
        => !e.Unpacked &&
           !e.Name.StartsWith('/') && !e.Name.StartsWith('\\') &&
           (e.Name.Length < 2 || e.Name[1] != ':') &&
           !e.Name.Split('/', '\\').Any(seg => seg == "..");
}
