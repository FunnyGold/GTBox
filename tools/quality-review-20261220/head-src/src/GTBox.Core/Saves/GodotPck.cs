using System.Security.Cryptography;
using System.Text;

namespace GTBox.Core.Saves;

public sealed class GodotPckEntry
{
    public string Path { get; set; } = "";
    /// <summary>目录里记录的偏移（v1 为绝对偏移；v2/v3 在有 REL_FILEBASE 标志时相对 file_base）。</summary>
    public ulong Offset { get; set; }
    public ulong Size { get; set; }
    public byte[] Md5 { get; set; } = new byte[16];
    public uint Flags { get; set; }
    /// <summary>解包/重打包时携带的内容。</summary>
    public byte[] Data { get; set; } = Array.Empty<byte>();
}

/// <summary>
/// Godot .pck 读写。支持 pack_format_version 1（Godot 3）、2（Godot 4.0-4.3）、3（Godot 4.4+）。
/// v3 的表在文件末尾（dir_offset），数据从 file_base 开始且偏移相对 file_base。
/// </summary>
public sealed class GodotPck
{
    public const uint Magic = 0x43504447;          // "GDPC"
    public const uint PackDirEncrypted = 1;
    public const uint PackRelFilebase = 2;
    public const uint PackFileEncrypted = 1;

    public uint FormatVersion { get; set; } = 3;
    public uint GodotMajor { get; set; } = 4;
    public uint GodotMinor { get; set; }
    public uint GodotPatch { get; set; }
    public uint PackFlags { get; set; }
    public ulong FileBase { get; set; }
    public ulong DirOffset { get; set; }

    /// <summary>pck 在文件里的起点：独立 .pck 是 0，内嵌在 exe 末尾时不是 0。</summary>
    public ulong BaseOffset { get; private set; }

    /// <summary>这个 pck 是不是从 exe 末尾取出来的。</summary>
    public bool IsEmbedded => BaseOffset > 0;
    public List<GodotPckEntry> Entries { get; } = new();

    private byte[] _headerTail = Array.Empty<byte>();
    private string _sourcePath = "";

    public string GodotVersion => $"{GodotMajor}.{GodotMinor}.{GodotPatch}";

    public bool IsEncrypted =>
        (PackFlags & PackDirEncrypted) != 0 || Entries.Any(e => (e.Flags & PackFileEncrypted) != 0);

    public static GodotPck Read(string path)
    {
        try
        {
            return ReadCore(path, 0);
        }
        catch (InvalidDataException magicError)
        {
            // 不是独立 pck：可能内嵌在 exe 末尾（Godot 导出单文件游戏的做法）
            var embedded = TryFindEmbedded(path);
            if (embedded is null) throw magicError;
            try
            {
                return ReadCore(path, embedded.Value);
            }
            catch (EndOfStreamException)
            {
                throw new InvalidDataException("内嵌 pck 被截断或已损坏（读文件表时提前结束）");
            }
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("pck 文件被截断或已损坏（读文件表时提前结束）");
        }
    }

    /// <summary>
    /// 内嵌 pck 的尾部：<c>[pck 数据][uint64 pck_size][uint32 "GDPC"]</c>，
    /// 起点 = 文件长度 - 12 - pck_size。找不到返回 null。
    /// </summary>
    public static ulong? TryFindEmbedded(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (fs.Length < 12 + 32) return null;
            fs.Seek(-12, SeekOrigin.End);
            var tail = new byte[12];
            if (fs.Read(tail, 0, 12) != 12) return null;
            var pckSize = BitConverter.ToUInt64(tail, 0);
            var magic = BitConverter.ToUInt32(tail, 8);
            if (magic != Magic || pckSize == 0) return null;
            var start = (ulong)fs.Length - 12 - pckSize;
            if (start >= (ulong)fs.Length) return null;
            fs.Seek((long)start, SeekOrigin.Begin);
            var head = new byte[4];
            if (fs.Read(head, 0, 4) != 4) return null;
            return BitConverter.ToUInt32(head, 0) == Magic ? start : null;
        }
        catch { return null; }
    }

    private static GodotPck ReadCore(string path, ulong baseOffset)
    {
        var pck = new GodotPck { _sourcePath = path, BaseOffset = baseOffset };
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (baseOffset > 0) fs.Seek((long)baseOffset, SeekOrigin.Begin);
        using var br = new BinaryReader(fs);
        var magic = br.ReadUInt32();
        if (magic != Magic) throw new InvalidDataException("不是 Godot 的 .pck 文件（magic 应为 GDPC）");

        pck.FormatVersion = br.ReadUInt32();
        pck.GodotMajor = br.ReadUInt32();
        pck.GodotMinor = br.ReadUInt32();
        pck.GodotPatch = br.ReadUInt32();
        if (pck.FormatVersion is < 1 or > 4)
            throw new NotSupportedException($"不支持的 pck 版本 {pck.FormatVersion}（支持 1/2/3/4）");

        if (pck.FormatVersion >= 2)
        {
            pck.PackFlags = br.ReadUInt32();
            pck.FileBase = br.ReadUInt64();
        }

        // 目录加密的包：文件表本身是密文，读下去只会得到垃圾路径。
        // 这是导出时用 --encryption-key 做的（Godot 4.4+ 支持），没有作者密钥就打不开。
        if ((pck.PackFlags & PackDirEncrypted) != 0)
            throw new NotSupportedException(
                "这个 pck 的文件表是加密的（导出时用了加密密钥）。GTBox 没有密钥，读不了里面的文件列表；" +
                "只有游戏作者能提供。这不是格式版本问题，是作者主动加密。");

        long entriesPos;
        if (pck.FormatVersion >= 3)
        {
            pck.DirOffset = br.ReadUInt64();
            var rest = (int)(pck.FileBase - (ulong)fs.Position);
            if (rest > 0)
            {
                pck._headerTail = br.ReadBytes(rest);
            }
            // v3/v4 的 dir_offset 相对 pck 起点
            fs.Position = (long)baseOffset + (long)pck.DirOffset;
            entriesPos = fs.Position;
        }
        else
        {
            // v1/v2：64 字节保留区之后是 file_count
            br.ReadBytes(64);
            entriesPos = fs.Position;
        }

        var count = br.ReadUInt32();
        if (count > 2_000_000) throw new InvalidDataException("文件表条目数异常：" + count);

        for (uint i = 0; i < count; i++)
        {
            var entry = new GodotPckEntry();
            var pathLength = br.ReadUInt32();
            if (pathLength > 4096) throw new InvalidDataException("路径长度异常：" + pathLength);
            var pathBytes = br.ReadBytes((int)pathLength);
            entry.Path = Encoding.UTF8.GetString(pathBytes).TrimEnd('\0');
            var pad = (int)((4 - (pathLength % 4)) % 4);
            if (pad > 0) br.ReadBytes(pad);
            entry.Offset = br.ReadUInt64();
            entry.Size = br.ReadUInt64();
            entry.Md5 = br.ReadBytes(16);
            if (pck.FormatVersion >= 2) entry.Flags = br.ReadUInt32();
            pck.Entries.Add(entry);
        }

        // 单个文件加密（PACK_FILE_ENCRYPTED）不影响列表，只是读内容会失败，这里放行
        if (pck.IsEncrypted && (pck.PackFlags & PackDirEncrypted) != 0)
            throw new NotSupportedException("这个 pck 的文件表是加密的，GTBox 读不了");

        return pck;
    }

    /// <summary>读出某个条目的内容（偏移按 REL_FILEBASE 规则换算）。</summary>
    public byte[] ReadData(GodotPckEntry entry)
    {
        if (entry.Size == 0) return Array.Empty<byte>();
        var absolute = AbsoluteOffset(entry);
        if (absolute + (long)entry.Size > new FileInfo(_sourcePath).Length && !string.IsNullOrEmpty(_sourcePath))
            throw new InvalidDataException("条目越界：" + entry.Path);
        using var fs = new FileStream(_sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        fs.Position = absolute;
        var buffer = new byte[entry.Size];
        var read = 0;
        while (read < buffer.Length)
        {
            var n = fs.Read(buffer, read, buffer.Length - read);
            if (n <= 0) break;
            read += n;
        }
        return read == buffer.Length ? buffer : buffer[..read];
    }

    private bool _dataLoaded;
    private bool _preserveLayout;

    /// <summary>从磁盘把每个条目的内容读进内存（打包前必须调用一次）。</summary>
    public void EnsureData()
    {
        if (_dataLoaded) return;
        if (!string.IsNullOrEmpty(_sourcePath)) LoadAllData();
        _dataLoaded = true;
    }

    public long AbsoluteOffset(GodotPckEntry entry)
        => (long)BaseOffset + ((PackFlags & PackRelFilebase) != 0
            ? (long)(FileBase + entry.Offset)
            : (long)entry.Offset);

    /// <summary>读取全部条目内容（大包慎用）。</summary>
    public void LoadAllData()
    {
        using var fs = new FileStream(_sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        foreach (var e in Entries)
        {
            if (e.Size == 0) { e.Data = Array.Empty<byte>(); continue; }
            fs.Position = AbsoluteOffset(e);
            e.Data = new byte[e.Size];
            var read = 0;
            while (read < e.Data.Length)
            {
                var n = fs.Read(e.Data, read, e.Data.Length - read);
                if (n <= 0) break;
                read += n;
            }
        }
    }

    public GodotPckEntry? Find(string path)
    {
        var p = Normalize(path);
        return Entries.FirstOrDefault(e => Normalize(e.Path).Equals(p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 条目路径 → 文件系统相对路径。
    /// Godot 3 的 pck 条目带 <c>res://</c> 前缀，直接当目录名在 Windows 上会因冒号失败，
    /// 所以要剥掉 scheme；原始路径由清单保存，重打包时再还原。
    /// </summary>
    private static string Normalize(string p)
    {
        var s = p.Replace('\\', '/').TrimStart('/').TrimEnd('\0');
        if (s.StartsWith("res://", StringComparison.OrdinalIgnoreCase)) s = s[6..];
        else if (s.StartsWith("user://", StringComparison.OrdinalIgnoreCase)) s = s[7..];
        return s.TrimStart('/');
    }

    /// <summary>把条目内容解包到目录。</summary>
    public int ExtractTo(string dir, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        Directory.CreateDirectory(dir);
        var count = 0;
        using var fs = new FileStream(_sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        foreach (var e in Entries)
        {
            ct.ThrowIfCancellationRequested();
            var rel = Normalize(e.Path);
            var target = Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            fs.Position = AbsoluteOffset(e);
            using (var outFs = new FileStream(target, FileMode.Create, FileAccess.Write))
            {
                var remaining = (long)e.Size;
                var buffer = new byte[81920];
                while (remaining > 0)
                {
                    var n = fs.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                    if (n <= 0) break;
                    outFs.Write(buffer, 0, n);
                    remaining -= n;
                }
            }
            count++;
            if (count % 200 == 0) progress?.Report($"已解包 {count}/{Entries.Count}");
        }
        WriteManifest(dir);
        progress?.Report($"解包完成：{count} 个文件 → {dir}");
        return count;
    }

    public const string ManifestName = ".gtbox-pck.json";

    /// <summary>解包时记录原顺序/版本/偏移，重打包才能与源包逐字节一致。</summary>
    private sealed class PckManifest
    {
        public uint FormatVersion { get; set; }
        public string GodotVersion { get; set; } = "";
        public uint PackFlags { get; set; }
        public ulong FileBase { get; set; }
        public ulong DirOffset { get; set; }
        public List<string> Order { get; set; } = new();
        public List<ulong> Offsets { get; set; } = new();
        public List<ulong> Sizes { get; set; } = new();
    }

    private void WriteManifest(string dir)
    {
        try
        {
            var manifest = new PckManifest
            {
                FormatVersion = FormatVersion,
                GodotVersion = GodotVersion,
                PackFlags = PackFlags,
                FileBase = FileBase,
                DirOffset = DirOffset,
                Order = Entries.Select(e => e.Path).ToList(),   // 原始路径（含 res://）
                Offsets = Entries.Select(e => e.Offset).ToList(),
                Sizes = Entries.Select(e => e.Size).ToList()
            };
            File.WriteAllText(Path.Combine(dir, ManifestName),
                System.Text.Json.JsonSerializer.Serialize(manifest,
                    new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private static PckManifest? ReadManifest(string dir)
    {
        var path = Path.Combine(dir, ManifestName);
        if (!File.Exists(path)) return null;
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<PckManifest>(File.ReadAllText(path));
        }
        catch { return null; }
    }

    /// <summary>从目录重建 pck（用于打包 / 回写）。有 manifest 时保持原顺序与版本。</summary>
    public static GodotPck FromDirectory(string dir, uint formatVersion = 3, string godotVersion = "4.6.0")
    {
        var manifest = ReadManifest(dir);
        if (manifest is not null)
        {
            formatVersion = manifest.FormatVersion;
            if (!string.IsNullOrEmpty(manifest.GodotVersion)) godotVersion = manifest.GodotVersion;
        }

        var pck = new GodotPck { FormatVersion = formatVersion };
        var parts = godotVersion.Split('.');
        pck.GodotMajor = parts.Length > 0 && uint.TryParse(parts[0], out var a) ? a : 4;
        pck.GodotMinor = parts.Length > 1 && uint.TryParse(parts[1], out var b) ? b : 0;
        pck.GodotPatch = parts.Length > 2 && uint.TryParse(parts[2], out var c) ? c : 0;
        pck.PackFlags = manifest is not null
            ? manifest.PackFlags
            : formatVersion >= 2 ? PackRelFilebase : 0;

        var files = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Select(f => (Full: f, Rel: Path.GetRelativePath(dir, f).Replace(Path.DirectorySeparatorChar, '/')))
            .Where(x => !x.Rel.EndsWith(ManifestName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // 文件系统相对路径 → 原始条目路径（含 res:// 前缀）；重打包要靠它还原前缀
        var rawByRel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (manifest is not null && manifest.Order.Count > 0)
        {
            var rank = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < manifest.Order.Count; i++)
            {
                rawByRel.TryAdd(Normalize(manifest.Order[i]), manifest.Order[i]);
                rank.TryAdd(Normalize(manifest.Order[i]), i);
            }
            files = files
                .OrderBy(x => rank.TryGetValue(x.Rel, out var r) ? r : int.MaxValue)
                .ThenBy(x => x.Rel, StringComparer.Ordinal)
                .ToList();
        }
        else
        {
            files = files.OrderBy(x => x.Rel, StringComparer.Ordinal).ToList();
        }

        foreach (var file in files)
        {
            var data = File.ReadAllBytes(file.Full);
            pck.Entries.Add(new GodotPckEntry
            {
                Path = rawByRel.TryGetValue(file.Rel, out var rawPath) ? rawPath : file.Rel,
                Data = data,
                Md5 = MD5.HashData(data)
            });
        }

        // 有 manifest 且文件大小都没变 → 复用原偏移与目录位置，做到逐字节一致
        if (manifest is not null && manifest.Offsets.Count == pck.Entries.Count &&
            manifest.Sizes.Count == pck.Entries.Count && manifest.FileBase > 0 &&
            pck.Entries.Select((e, i) => e.Data.Length == (int)manifest.Sizes[i]).All(x => x))
        {
            var sameOrder = manifest.Order.Count == pck.Entries.Count;
            for (int i = 0; sameOrder && i < pck.Entries.Count; i++)
                if (!Normalize(manifest.Order[i]).Equals(Normalize(pck.Entries[i].Path), StringComparison.OrdinalIgnoreCase))
                    sameOrder = false;
            if (sameOrder)
            {
                for (int i = 0; i < pck.Entries.Count; i++)
                    pck.Entries[i].Offset = manifest.Offsets[i];
                pck.FileBase = manifest.FileBase;
                pck.DirOffset = manifest.DirOffset;
                pck._preserveLayout = true;
            }
        }
        return pck;
    }

    /// <summary>替换/新增一个条目。</summary>
    public void Set(string path, byte[] data)
    {
        EnsureData();
        var existing = Find(path);
        if (existing is not null)
        {
            existing.Data = data;
            existing.Size = (ulong)data.Length;
            existing.Md5 = MD5.HashData(data);
            existing.Flags = 0;
            return;
        }
        Entries.Add(new GodotPckEntry
        {
            Path = Normalize(path),
            Data = data,
            Size = (ulong)data.Length,
            Md5 = MD5.HashData(data)
        });
    }

    /// <summary>按原版本重新打包成字节（v1/v2 目录在前，v3 目录在末尾）。</summary>
    public byte[] Build()
    {
        EnsureData();
        foreach (var e in Entries)
        {
            e.Size = (ulong)e.Data.Length;
            e.Md5 = MD5.HashData(e.Data);
        }
        return FormatVersion >= 3 ? BuildV3() : BuildV12();
    }

    private int HeaderSize()
        => 20 + (FormatVersion >= 2 ? 12 : 0) + (FormatVersion >= 3 ? 8 : 0)
           + (FormatVersion >= 3 ? 72 : 64);

    private int EntryTableSize()
    {
        var size = 4;
        foreach (var e in Entries)
        {
            var pathLen = Encoding.UTF8.GetByteCount(e.Path);
            var padded = (pathLen + 3) / 4 * 4;
            size += 4 + padded + 8 + 8 + 16 + (FormatVersion >= 2 ? 4 : 0);
        }
        return size;
    }

    private byte[] BuildV3()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        WriteHeader(w);
        var fileBase = (ulong)ms.Position;

        if (_preserveLayout && DirOffset > fileBase)
        {
            // 按记录的原偏移写，保留空洞，再在 dir_offset 处写目录
            foreach (var e in Entries)
            {
                ms.Position = (long)(fileBase + e.Offset);
                w.Write(e.Data);
            }
            ms.Position = (long)DirOffset;
            WriteDirectory(w);
            var kept = ms.ToArray();
            BitConverter.GetBytes(fileBase).CopyTo(kept, 20 + 4);
            BitConverter.GetBytes(DirOffset).CopyTo(kept, 20 + 4 + 8);
            FileBase = fileBase;
            return kept;
        }

        foreach (var e in Entries)
        {
            e.Offset = (ulong)ms.Position - fileBase;
            w.Write(e.Data);
            while (ms.Position % 16 != 0) w.Write((byte)0);
        }
        var dirOffset = (ulong)ms.Position;
        WriteDirectory(w);

        var result = ms.ToArray();
        BitConverter.GetBytes(fileBase).CopyTo(result, 20 + 4);
        BitConverter.GetBytes(dirOffset).CopyTo(result, 20 + 4 + 8);
        FileBase = fileBase;
        DirOffset = dirOffset;
        return result;
    }

    private byte[] BuildV12()
    {
        var headerSize = HeaderSize();
        var tableSize = EntryTableSize();
        var dataStart = (uint)(headerSize + tableSize);
        var alignedStart = (dataStart + 15u) / 16u * 16u;
        var fileBase = FormatVersion >= 2 ? alignedStart : 0u;

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        WriteHeader(w);
        if (ms.Position != headerSize) throw new InvalidOperationException("头部长度不符");

        // 先算偏移，再写表
        var cursor = alignedStart;
        foreach (var e in Entries)
        {
            e.Offset = cursor - fileBase;
            cursor += (uint)e.Data.Length;
            cursor = (cursor + 15u) / 16u * 16u;
        }

        w.Write((uint)Entries.Count);
        foreach (var e in Entries)
        {
            var pathBytes = Encoding.UTF8.GetBytes(e.Path);
            var paddedLen = (pathBytes.Length + 3) / 4 * 4;
            w.Write((uint)paddedLen);
            w.Write(pathBytes);
            for (int i = pathBytes.Length; i < paddedLen; i++) w.Write((byte)0);
            w.Write(e.Offset);
            w.Write((ulong)e.Data.Length);
            w.Write(e.Md5);
            if (FormatVersion >= 2) w.Write(e.Flags);
        }

        while (ms.Position < alignedStart) w.Write((byte)0);
        foreach (var e in Entries)
        {
            w.Write(e.Data);
            while (ms.Position % 16 != 0) w.Write((byte)0);
        }

        var result = ms.ToArray();
        if (FormatVersion >= 2)
        {
            BitConverter.GetBytes(fileBase).CopyTo(result, 20 + 4);
            FileBase = fileBase;
        }
        return result;
    }

    private void WriteHeader(BinaryWriter w)
    {
        w.Write(Magic);
        w.Write(FormatVersion);
        w.Write(GodotMajor);
        w.Write(GodotMinor);
        w.Write(GodotPatch);
        if (FormatVersion >= 2)
        {
            w.Write(PackFlags);
            w.Write(FormatVersion >= 3 ? 0UL : 0UL);   // file_base 占位
        }
        if (FormatVersion >= 3) w.Write(0UL);          // dir_offset 占位
        if (FormatVersion >= 3)
        {
            for (int i = 0; i < 72; i++) w.Write((byte)0);
        }
        else
        {
            for (int i = 0; i < 64; i++) w.Write((byte)0);
        }
    }

    private void WriteDirectory(BinaryWriter w)
    {
        w.Write((uint)Entries.Count);
        foreach (var e in Entries)
        {
            var pathBytes = Encoding.UTF8.GetBytes(e.Path);
            var paddedLen = (pathBytes.Length + 3) / 4 * 4;
            w.Write((uint)paddedLen);
            w.Write(pathBytes);
            for (int i = pathBytes.Length; i < paddedLen; i++) w.Write((byte)0);
            w.Write(e.Offset);
            w.Write((ulong)e.Data.Length);
            w.Write(e.Md5);
            w.Write(e.Flags);
        }
    }
}
