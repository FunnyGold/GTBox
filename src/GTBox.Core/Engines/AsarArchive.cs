using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GTBox.Core.Engines;

/// <summary>
/// Electron 的 <c>app.asar</c> 归档：读 + 重打包。
///
/// 布局（全部小端）：
/// <code>
/// 0..3    uint32 = 4
/// 4..7    uint32 headerSize        = 8 + jsonLen + pad
/// 8..11   uint32 headerSize - 4
/// 12..15  uint32 jsonLen
/// 16..    JSON 头；数据从 8 + headerSize 开始（4 字节对齐），条目 offset 相对它
/// </code>
/// 叶子节点：<c>{"size":N,"offset":"...","integrity":{...}}</c>，<c>"unpacked":true</c> 表示在
/// <c>app.asar.unpacked/</c> 里（不在包内）。重打包会丢掉 <c>integrity</c>——Electron 默认不校验
/// （本游戏的 <c>EnableEmbeddedAsarIntegrityValidation</c> 就是 disabled），丢了才能改内容。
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

    /// <summary>原始头（重打包时按同样的结构、顺序重建）。</summary>
    internal JsonObject Header { get; private init; } = new();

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

        if (root is not JsonObject header || header["files"] is not JsonObject)
            throw new InvalidDataException("asar 头里没有 files 节点");

        var archive = new AsarArchive(path, 8L + headerSize) { Header = (JsonObject)header.DeepClone() };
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

        // 条目大小超过 int 会被截断成负数，后面读取时只会报「大小不合法」；
        // 这里直接跳过并记日志，别让一个超大资源文件（通常是图片/音频）把整个 asar 拖垮
        if (size < 0 || size > int.MaxValue)
        {
            Log.Warn($"跳过大小异常的 asar 条目（{size} 字节）：{prefix}");
            return;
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

    /// <summary>
    /// 按原条目顺序重打包到 <paramref name="destination"/>，可替换若干条目的内容。
    /// 头里会丢掉 <c>integrity</c> 并重算 <c>size/offset</c>；未替换的条目逐字节照抄。
    /// </summary>
    public void Repack(string destination, IReadOnlyDictionary<string, byte[]>? replacements = null)
    {
        replacements ??= new Dictionary<string, byte[]>();

        // 先确定每个条目的新内容与大小（未替换的沿用原内容长度）
        var sizes = new int[Entries.Count];
        for (int i = 0; i < Entries.Count; i++)
        {
            var e = Entries[i];
            if (replacements.TryGetValue(e.Name, out var replacement)) sizes[i] = replacement.Length;
            else if (e.Unpacked) sizes[i] = 0;
            else sizes[i] = e.Size;
        }

        // 构建头：按“偏移 → 头长 → 偏移”迭代到稳定（数字位数变化会挪动数据区）
        string headerJson = "";
        long dataStart = 0;
        var offsets = new long[Entries.Count];
        for (int iter = 0; iter < 8; iter++)
        {
            long cursor = 0;
            for (int i = 0; i < Entries.Count; i++)
            {
                if (Entries[i].Unpacked) { offsets[i] = 0; continue; }
                offsets[i] = cursor;
                cursor += sizes[i];
            }

            var header = BuildHeader(offsets, sizes);
            headerJson = header.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
            int jsonLen = Encoding.UTF8.GetByteCount(headerJson);
            int pad = (4 - ((16 + jsonLen) % 4)) % 4;
            int headerSize = 8 + jsonLen + pad;
            long newDataStart = 8L + headerSize;
            if (newDataStart == dataStart) break;   // 稳定了
            dataStart = newDataStart;
        }

        var jsonBytes = Encoding.UTF8.GetBytes(headerJson);
        int padBytes = (4 - ((16 + jsonBytes.Length) % 4)) % 4;
        int finalHeaderSize = 8 + jsonBytes.Length + padBytes;
        if (8L + finalHeaderSize != dataStart)
            throw new InvalidOperationException("asar 头长度没有收敛，放弃重打包（不会写出半成品）");

        var dir = Path.GetDirectoryName(Path.GetFullPath(destination));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using (var output = File.Create(destination))
        {
            var prefix = new byte[16];
            BitConverter.GetBytes((uint)4).CopyTo(prefix, 0);
            BitConverter.GetBytes((uint)finalHeaderSize).CopyTo(prefix, 4);
            BitConverter.GetBytes((uint)(finalHeaderSize - 4)).CopyTo(prefix, 8);
            BitConverter.GetBytes((uint)jsonBytes.Length).CopyTo(prefix, 12);
            output.Write(prefix, 0, 16);
            output.Write(jsonBytes, 0, jsonBytes.Length);
            output.Write(new byte[padBytes], 0, padBytes);

            using var source = File.OpenRead(FilePath);
            for (int i = 0; i < Entries.Count; i++)
            {
                var e = Entries[i];
                if (e.Unpacked) continue;
                if (replacements.TryGetValue(e.Name, out var replacement))
                {
                    output.Write(replacement, 0, replacement.Length);
                }
                else
                {
                    source.Seek(e.Offset, SeekOrigin.Begin);
                    var buf = new byte[64 * 1024];
                    var left = e.Size;
                    while (left > 0)
                    {
                        var n = source.Read(buf, 0, Math.Min(buf.Length, left));
                        if (n <= 0) throw new InvalidDataException($"原包读取中断：{e.Name}");
                        output.Write(buf, 0, n);
                        left -= n;
                    }
                }
            }
        }
    }

    /// <summary>按原结构克隆头，改写每个叶子的 size/offset，并去掉 integrity。</summary>
    private JsonObject BuildHeader(long[] offsets, int[] sizes)
    {
        var clone = (JsonObject)Header.DeepClone();
        int index = 0;
        UpdateNode(clone, offsets, sizes, ref index);
        return clone;
    }

    private void UpdateNode(JsonObject node, long[] offsets, int[] sizes, ref int index)
    {
        if (node["files"] is JsonObject children)
        {
            foreach (var (_, child) in children)
                if (child is JsonObject obj) UpdateNode(obj, offsets, sizes, ref index);
            return;
        }
        if (node["size"] is null) return;

        var e = Entries[index];
        if (e.Unpacked)
        {
            node["size"] = e.Size;
        }
        else
        {
            node["size"] = sizes[index];
            node["offset"] = offsets[index].ToString();
        }
        node.Remove("integrity");   // 内容变了，原来的 SHA-256 没意义；Electron 默认不校验
        index++;
    }
}
