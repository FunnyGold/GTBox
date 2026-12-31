using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GTBox.Core.Engines;

/// <summary>T5（Godot 原生桥）版本桶中的一个 hook：名称、RVA、搬迁长度、期望入口字节（十六进制）。</summary>
public sealed class GodotNativeHook
{
    public string Name { get; init; } = "";
    public uint Rva { get; init; }
    public int StolenLength { get; init; }
    public string ExpectedHex { get; init; } = "";
}

/// <summary>一个精确匹配的 Godot x64 版本桶（exe 名/文件大小/映像大小/SHA-256/入口字节）。</summary>
public sealed class GodotNativeBucket
{
    public string Id { get; init; } = "";
    public string Sample { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public long FileSize { get; init; }
    public uint ImageSize { get; init; }
    public IReadOnlyList<GodotNativeHook> Hooks { get; init; } = Array.Empty<GodotNativeHook>();
    /// <summary>注入方式：false=suspended（CREATE_SUSPENDED→LoadLibrary→Resume）；true=运行后 early 注入（Justan）。</summary>
    public bool NeedsEarlyInject { get; init; }
}

public sealed class GodotNativeHookCheck
{
    public string Name { get; init; } = "";
    public uint Rva { get; init; }
    public uint? RawOffset { get; init; }
    public int StolenLength { get; init; }
    public string ExpectedHex { get; init; } = "";
    public string ActualHex { get; init; } = "";
    public bool Matches { get; init; }
}

/// <summary>只读版本桶校验结果；不注入、不启动游戏、不写任何文件。</summary>
public sealed class GodotNativeCheckResult
{
    public string ExePath { get; init; } = "";
    public string Sha256 { get; init; } = "";
    public long FileSize { get; init; }
    public ushort Machine { get; init; }
    public ushort Magic { get; init; }
    public uint ImageSize { get; init; }
    public string BucketId { get; init; } = "";
    public bool KnownBucket { get; init; }
    public bool HeaderMatches { get; init; }
    public bool EntryBytesMatch { get; init; }
    public bool Matches { get; init; }
    public string Error { get; init; } = "";
    public IReadOnlyList<GodotNativeHookCheck> Hooks { get; init; } = Array.Empty<GodotNativeHookCheck>();
}

/// <summary>
/// T5-A/T5-B（Round143）：Godot 原生桥四精确版本桶的 C# 只读校验（与 experimental/godot_bridge + tools/compat-godot-native/verify_bucket.py 对齐）。
/// 仅用于显式 opt-in 的检查/后续会话控制面；未知哈希/版本/入口字节必须 fail-closed，不加载 DLL、不注入。
/// 桶常量来自仓库内 verify_bucket.py（2026-12-30 复核一致）；修改任一侧须同步另一侧。
/// </summary>
public static class GodotNativeBuckets
{
    public readonly record struct PeSection(string Name, uint VirtualSize, uint VirtualAddress, uint SizeOfRawData, uint PointerToRawData);

    public static readonly IReadOnlyList<GodotNativeBucket> All = new[]
    {
        new GodotNativeBucket
        {
            Id = "godot_4_6_0_x64", Sample = "pone.exe (Godot 4.6.0)",
            Sha256 = "5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8",
            FileSize = 104437248, ImageSize = 105877504, NeedsEarlyInject = false,
            Hooks = new[]
            {
                new GodotNativeHook { Name = "RichTextLabel::add_text", Rva = 0x17C1070, StolenLength = 19, ExpectedHex = "4157415641554154555756534881ecc8000000" },
                new GodotNativeHook { Name = "RichTextLabel::append_text", Rva = 0x17D88D0, StolenLength = 19, ExpectedHex = "4157415641554154555756534881ecf8020000" },
                new GodotNativeHook { Name = "RichTextLabel::set_text", Rva = 0x17E1ED0, StolenLength = 14, ExpectedHex = "534883ec304989d0488b124889cb" },
                new GodotNativeHook { Name = "Label::set_text", Rva = 0x170BE30, StolenLength = 19, ExpectedHex = "41565756534883ec484889cb488d89d8070000" },
            }
        },
        new GodotNativeBucket
        {
            Id = "godot_4_7_2_mobhent_x64", Sample = "Mobhent.exe (Godot 4.7.2.stable.official)",
            Sha256 = "6908C8C776D92CED51075ACAE33E6D1DB57FF1FD1C7E850F47EC4BAA46E58CE5",
            FileSize = 477538104, ImageSize = 110854144, NeedsEarlyInject = false,
            Hooks = new[]
            {
                new GodotNativeHook { Name = "RichTextLabel::add_text", Rva = 0x1969900, StolenLength = 19, ExpectedHex = "4157415641554154555756534881ecd8000000" },
                new GodotNativeHook { Name = "RichTextLabel::append_text", Rva = 0x196A550, StolenLength = 19, ExpectedHex = "4157415641554154555756534881ecf8020000" },
                new GodotNativeHook { Name = "RichTextLabel::set_text", Rva = 0x1974550, StolenLength = 16, ExpectedHex = "4883ec384989d1488b124989c84885d2" },
                new GodotNativeHook { Name = "Label::set_text", Rva = 0x18911D0, StolenLength = 14, ExpectedHex = "415741565756534883ec404889cb" },
            }
        },
        new GodotNativeBucket
        {
            Id = "godot_4_4_1_goingflat_x64", Sample = "GoingFlat.exe (Godot 4.4.1.stable.official)",
            Sha256 = "6E1B3B97655176F1E3FF6852F82CE4ED868DE1A7E1715813DBE575DEA190A23A",
            FileSize = 682295936, ImageSize = 98934784, NeedsEarlyInject = false,
            Hooks = new[]
            {
                new GodotNativeHook { Name = "RichTextLabel::add_text", Rva = 0x16B6A60, StolenLength = 19, ExpectedHex = "4157415641554154555756534881ec88000000" },
                new GodotNativeHook { Name = "RichTextLabel::append_text", Rva = 0x16C53D0, StolenLength = 19, ExpectedHex = "4157415641554154555756534881ecf8020000" },
                new GodotNativeHook { Name = "RichTextLabel::set_text", Rva = 0x16CD600, StolenLength = 19, ExpectedHex = "5756534883ec204889d6488b124889cb4885d2" },
                new GodotNativeHook { Name = "Label::set_text", Rva = 0x1621F90, StolenLength = 17, ExpectedHex = "4154555756534883ec40488db968090000" },
            }
        },
        new GodotNativeBucket
        {
            Id = "godot_4_7_0_justan_x64", Sample = "JustanNPC_0.2.exe (Godot 4.7.stable.official)",
            Sha256 = "5AD34BCFC729B27FCC24302E759C040C1823D347925D154379B0C63E8670D723",
            FileSize = 109387776, ImageSize = 110964736, NeedsEarlyInject = true,
            Hooks = new[]
            {
                new GodotNativeHook { Name = "RichTextLabel::add_text", Rva = 0x1965880, StolenLength = 19, ExpectedHex = "4157415641554154555756534881ecd8000000" },
                new GodotNativeHook { Name = "RichTextLabel::append_text", Rva = 0x19664D0, StolenLength = 19, ExpectedHex = "4157415641554154555756534881ecf8020000" },
                new GodotNativeHook { Name = "RichTextLabel::set_text", Rva = 0x1970470, StolenLength = 16, ExpectedHex = "4883ec384989d1488b124989c84885d2" },
                new GodotNativeHook { Name = "Label::set_text", Rva = 0x188D1C0, StolenLength = 14, ExpectedHex = "415741565756534883ec404889cb" },
            }
        },
    };

    /// <summary>RVA → 文件原始偏移（按 verify_bucket.py 的节映射规则：va ≤ rva &lt; va+max(vsize,rsize)，且 delta &lt; rsize）。</summary>
    public static bool TryRvaToRaw(IReadOnlyList<PeSection> sections, uint rva, out uint raw)
    {
        raw = 0;
        foreach (var s in sections)
        {
            var span = Math.Max(s.VirtualSize, s.SizeOfRawData);
            if (rva < s.VirtualAddress || rva >= s.VirtualAddress + span) continue;
            var delta = rva - s.VirtualAddress;
            if (delta >= s.SizeOfRawData) return false;
            raw = s.PointerToRawData + delta;
            return true;
        }
        return false;
    }

    /// <summary>只读检查一个 exe 是否匹配四精确桶之一；IO/PE 错误写入 Error 并返回 Matches=false。</summary>
    public static GodotNativeCheckResult Check(string exePath)
    {
        var result = new GodotNativeCheckResult { ExePath = exePath ?? "" };
        try
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return WithError(result, "找不到文件");
            var fi = new FileInfo(exePath);
            var fileSize = fi.Length;
            string sha;
            using (var fs = File.OpenRead(exePath)) sha = Convert.ToHexString(SHA256.HashData(fs));
            using var f = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var header = new byte[0x40];
            if (f.Read(header, 0, header.Length) != header.Length || header[0] != (byte)'M' || header[1] != (byte)'Z')
                return WithError(result, "不是 PE：缺少 MZ");
            var peOffset = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(0x3C));
            f.Position = peOffset;
            var coff = new byte[24];
            if (f.Read(coff, 0, 24) != 24 || coff[0] != (byte)'P' || coff[1] != (byte)'E' || coff[2] != 0 || coff[3] != 0)
                return WithError(result, "PE 签名缺失");
            var machine = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(4));
            var nsec = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(6));
            var optSize = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(20));
            var opt = new byte[optSize];
            if (optSize < 64 || f.Read(opt, 0, optSize) != optSize)
                return WithError(result, "可选头不完整");
            var magic = BinaryPrimitives.ReadUInt16LittleEndian(opt.AsSpan(0));
            var imageSize = BinaryPrimitives.ReadUInt32LittleEndian(opt.AsSpan(56));
            var sections = new List<PeSection>(nsec);
            var secBuf = new byte[40];
            for (var i = 0; i < nsec; i++)
            {
                if (f.Read(secBuf, 0, 40) != 40) return WithError(result, "节表不完整");
                var name = System.Text.Encoding.ASCII.GetString(secBuf, 0, 8).TrimEnd('\0');
                sections.Add(new PeSection(name,
                    BinaryPrimitives.ReadUInt32LittleEndian(secBuf.AsSpan(8)),
                    BinaryPrimitives.ReadUInt32LittleEndian(secBuf.AsSpan(12)),
                    BinaryPrimitives.ReadUInt32LittleEndian(secBuf.AsSpan(16)),
                    BinaryPrimitives.ReadUInt32LittleEndian(secBuf.AsSpan(20))));
            }
            result = new GodotNativeCheckResult
            {
                ExePath = exePath, Sha256 = sha, FileSize = fileSize, Machine = machine, Magic = magic, ImageSize = imageSize
            };
            var bucket = All.FirstOrDefault(b => string.Equals(b.Sha256, sha, StringComparison.OrdinalIgnoreCase));
            if (bucket is null) return result; // 未知桶：保持 KnownBucket=false, Matches=false（fail-closed）
            var headerOk = fileSize == bucket.FileSize && imageSize == bucket.ImageSize && machine == 0x8664 && magic == 0x020b;
            var hookChecks = new List<GodotNativeHookCheck>(bucket.Hooks.Count);
            var allEntries = true;
            foreach (var h in bucket.Hooks)
            {
                uint? raw = TryRvaToRaw(sections, h.Rva, out var rawOff) ? rawOff : null;
                var actual = "";
                var ok = false;
                if (raw is not null)
                {
                    var buf = new byte[h.StolenLength];
                    f.Position = raw.Value;
                    if (f.Read(buf, 0, buf.Length) == buf.Length)
                    {
                        actual = Convert.ToHexString(buf).ToLowerInvariant();
                        ok = string.Equals(actual, h.ExpectedHex.ToLowerInvariant(), StringComparison.Ordinal);
                    }
                }
                if (!ok) allEntries = false;
                hookChecks.Add(new GodotNativeHookCheck
                {
                    Name = h.Name, Rva = h.Rva, RawOffset = raw, StolenLength = h.StolenLength,
                    ExpectedHex = h.ExpectedHex.ToLowerInvariant(), ActualHex = actual, Matches = ok
                });
            }
            return new GodotNativeCheckResult
            {
                ExePath = exePath, Sha256 = sha, FileSize = fileSize, Machine = machine, Magic = magic, ImageSize = imageSize,
                BucketId = bucket.Id, KnownBucket = true, HeaderMatches = headerOk, EntryBytesMatch = allEntries,
                Hooks = hookChecks, Matches = headerOk && allEntries
            };
        }
        catch (Exception ex)
        {
            return WithError(result, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static GodotNativeCheckResult WithError(GodotNativeCheckResult r, string error) => new()
    {
        ExePath = r.ExePath, Sha256 = r.Sha256, FileSize = r.FileSize, Machine = r.Machine, Magic = r.Magic,
        ImageSize = r.ImageSize, Error = error, Matches = false
    };
}
