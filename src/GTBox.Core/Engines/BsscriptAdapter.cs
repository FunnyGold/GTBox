using System.Globalization;
using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// BISHOP 的 BSScript（<c>bsx.dat</c>）。
///
/// 文件头是 16 字节的 <c>"BSScript Rev.6"</c>；有些版本会把<b>整份文件逐字节取反</b>，
/// 加载器（实测 oni.exe: FUN_0042bc90）会先把取反后的头拿来比对，匹配上就把整份文件取反。
///
/// 正文是 <b>NUL 结尾的字符串槽</b>：日文原版是 Shift-JIS，汉化版是 GBK，两者都是双字节，
/// 槽位是定长的。因此回写<strong>只允许等长或更短</strong>（短了补 NUL），
/// 更长的译文一律跳过并提示——写长会覆盖后面的数据和偏移表，把游戏写坏。
/// </summary>
public sealed class BsscriptAdapter : IEngineAdapter
{
    /// <summary>头部 16 字节：<c>"BSScript Rev.6"</c> + NUL。</summary>
    private static readonly byte[] Magic = BuildMagic();

    /// <summary>单条文本的字节上限（正常台词都远小于这个）。</summary>
    private const int MaxStringBytes = 2000;

    private static readonly Encoding Gbk = MakeStrict(936);
    private static readonly Encoding Sjis = MakeStrict(932);

    private static byte[] BuildMagic()
    {
        var m = new byte[16];
        Encoding.ASCII.GetBytes("BSScript Rev.6").CopyTo(m, 0);
        return m;
    }

    private static Encoding MakeStrict(int codepage)
    {
        try
        {
            EncodingHelper.Register();
            return Encoding.GetEncoding(codepage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
        }
        catch { return Encoding.UTF8; }
    }

    public string Id => "bsscript";
    public string DisplayName => "BISHOP（BSScript）";
    public bool CanExtract => true;
    public bool CanPatch => true;

    // ───────────────────────────── 提取 ─────────────────────────────

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        foreach (var file in EnumerateArchives(game))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
            try
            {
                var loaded = Load(file);
                if (loaded is null) { result.Warnings.Add($"{rel} 不是 BSScript（头部不匹配）"); continue; }
                var (data, _) = loaded.Value;
                int before = result.Segments.Count;
                ScanBuffer(data, rel, options, result, ct);
                result.FilesScanned++;
                var added = result.Segments.Count - before;
                if (added > 0) progress?.Report($"{rel}：{added} 条");
            }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); }
        }

        result.Summary = $"扫描 {result.FilesScanned} 个 BSScript，提取 {result.Segments.Count} 条文本" +
                         (result.Segments.Count > 0 ? "（可回写：译文不能比原文长）" : "");
        Log.Info(result.Summary);
        return result;
    }

    /// <summary>从明文缓冲里扫出所有 NUL 结尾的日文/中文字符串。</summary>
    private static void ScanBuffer(byte[] buf, string rel, ExtractionOptions options,
        ExtractionResult result, CancellationToken ct)
    {
        int i = 0, n = buf.Length;
        while (i < n)
        {
            ct.ThrowIfCancellationRequested();
            if (buf[i] == 0) { i++; continue; }
            int start = i;
            while (i < n && buf[i] != 0) i++;
            int len = i - start;
            if (len < 2 || len > MaxStringBytes) continue;

            var text = DecodeExact(buf, start, len);
            if (text is null) continue;
            // 至少 2 个字：单个汉字几乎都是二进制里两字节碰巧解出来的（实测头部 981 条这种噪音）
            if (text.Length < 2) continue;
            if (!TextFilter.ContainsCjk(text)) continue;          // 只收含中日韩文字的
            if (!TextFilter.ShouldTranslate(text, options)) continue;

            result.Segments.Add(new Segment
            {
                Id = $"{rel}|0x{start:X}",
                File = rel,
                Locator = start.ToString("X", CultureInfo.InvariantCulture),
                Original = text,
                Kind = len <= 12 ? "name" : "message"
            });
        }
    }

    // ───────────────────────────── 回写 ─────────────────────────────

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options,
        IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var groups = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && !string.Equals(s.Original, s.Translated, StringComparison.Ordinal))
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (groups.Count == 0) { result.Warnings.Add("没有需要回写的译文"); return result; }

        if (!options.PreviewOnly && options.CreateBackup)
            result.BackupId = new BackupService().Create(game, groups.Select(g => g.Key), "patch", "BSScript 回写前备份").Id;

        foreach (var group in groups)
        {
            if (!options.Allows(group.Key)) continue;
            ct.ThrowIfCancellationRequested();
            var path = BackupService.SafeCombine(game.RootDir, group.Key);
            if (path is null) { result.Warnings.Add("路径不在游戏目录内，已跳过：" + group.Key); continue; }
            if (!File.Exists(path)) { result.Warnings.Add("文件不存在：" + group.Key); continue; }
            try
            {
                var loaded = Load(path);
                if (loaded is null) { result.Warnings.Add($"{group.Key} 不是 BSScript（头部不匹配）"); continue; }
                var (data, inverted) = loaded.Value;

                int changed = 0;
                int tooLong = 0;
                foreach (var seg in group)
                {
                    if (!int.TryParse(seg.Locator, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var off) ||
                        off < 0 || off >= data.Length)
                    { result.Warnings.Add($"{seg.File} · {seg.Locator} 定位无效，已跳过"); continue; }

                    int end = off;
                    while (end < data.Length && data[end] != 0) end++;
                    int origLen = end - off;
                    if (origLen <= 0) { result.Warnings.Add($"{seg.File} · {seg.Locator} 读不到原文，已跳过"); continue; }

                    var cur = DecodeExact(data, off, origLen);
                    if (cur != seg.Original)
                    { result.Warnings.Add($"{seg.File} · {seg.Locator} 原文不匹配，已跳过"); continue; }

                    // 用能原样还原原文的那种编码来编码译文（GBK 优先）
                    var enc = PickEncoding(seg.Original);
                    if (enc is null) { result.Warnings.Add($"{seg.File} · {seg.Locator} 原文编码无法判定，已跳过"); continue; }
                    byte[]? bytes = TryEncode(enc, seg.Translated);
                    if (bytes is null || bytes.Length == 0)
                    { result.Warnings.Add($"{seg.File} · {seg.Locator} 译文里有 {enc.WebName} 表示不了的字，已跳过"); continue; }

                    // BSScript 是定长槽：只允许等长或更短，短了用 NUL 补，绝不越界覆盖后面的数据
                    if (bytes.Length > origLen)
                    {
                        tooLong++;
                        continue;
                    }
                    Array.Copy(bytes, 0, data, off, bytes.Length);
                    for (int k = off + bytes.Length; k < off + origLen; k++) data[k] = 0;
                    changed++;
                }

                if (tooLong > 0)
                    result.Warnings.Add($"{group.Key}：有 {tooLong} 条译文比原文长，未写入（BSScript 是定长槽，" +
                                        "写长会覆盖后面的数据和偏移表）。可以把这几条改短一些再回写。");

                if (changed > 0)
                {
                    if (inverted) for (int k = 0; k < data.Length; k++) data[k] = (byte)~data[k];
                    if (!options.PreviewOnly) EncodingHelper.WriteBytes(path, data);
                    result.ChangedPaths.Add(group.Key);
                    result.FilesChanged++;
                    result.ValuesChanged += changed;
                    progress?.Report($"{group.Key}：写入 {changed} 处");
                }
            }
            catch (Exception ex) { result.Warnings.Add($"{group.Key} 回写失败：{ex.Message}"); }
        }

        Log.Info(result.Summary);
        return result;
    }

    public string? FindSaveDirectory(GameEntry game)
    {
        foreach (var rel in new[] { "save", "savedata", Path.Combine("SaveData", "save") })
        {
            var d = Path.Combine(game.RootDir, rel);
            if (Directory.Exists(d)) return d;
        }
        return null;
    }

    // ───────────────────────────── 基础工具 ─────────────────────────────

    /// <summary>读入并把"整份取反"的变体还原成明文。返回 null 表示不是 BSScript。</summary>
    private static (byte[] data, bool inverted)? Load(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 32) return null;
        if (bytes.AsSpan(0, 16).SequenceEqual(Magic)) return (bytes, false);

        // 变体：整份文件逐字节取反（加载器里就是这么兜底的）
        var inv = new byte[bytes.Length];
        for (int i = 0; i < bytes.Length; i++) inv[i] = (byte)~bytes[i];
        if (inv.AsSpan(0, 16).SequenceEqual(Magic)) return (inv, true);
        return null;
    }

    /// <summary>
    /// 严格解码 + 文本合理性判断。
    /// 二进制区段常能"碰巧"解成 GBK/SJIS 汉字（例如 <c>亗儎厗噲</c> 这种），所以不能只看能不能解：
    /// <list type="bullet">
    /// <item>日文（SJIS）：必须含**全角**假名——日文正文几乎一定带假名；GBK 文本按 SJIS 解出来是半角片假名，不会误判</item>
    /// <item>中文（GBK）：每个非 ASCII 字的首字节必须 ≥ 0xA1。GBK 扩展区（0x81-0xA0 首字节）是生僻字/私用区，
    ///       随机字节解出来全落在这里，正好被挡掉</item>
    /// </list>
    /// </summary>
    private static string? DecodeExact(byte[] buf, int start, int len)
    {
        // 先按 SJIS 试：命中全角假名就是日文
        var jp = TryDecode(Sjis, buf, start, len);
        if (jp is not null && HasFullWidthKana(jp)) return jp;

        // 再按 GBK 试，并要求落在 GBK 常用/次常用区
        var zh = TryDecode(Gbk, buf, start, len);
        if (zh is not null && IsStandardGbk(zh)) return zh;

        return null;
    }

    private static string? TryDecode(Encoding enc, byte[] buf, int start, int len)
    {
        if (ReferenceEquals(enc, Encoding.UTF8)) return null;
        string s;
        try { s = enc.GetString(buf, start, len); }
        catch { return null; }
        if (s.Length == 0) return null;
        foreach (var ch in s)
            if (ch < 0x20 || ch == '\uFFFD') return null;
        return s;
    }

    /// <summary>全角假名（平假名/片假名）。半角片假名不算——那是 GBK 文本被按 SJIS 解码的产物。</summary>
    private static bool HasFullWidthKana(string s)
    {
        foreach (var ch in s)
            if (ch >= '\u3040' && ch <= '\u30FF') return true;
        return false;
    }

    /// <summary>每个非 ASCII 字符的 GBK 首字节都要 ≥ 0xA1（排除扩展区/随机字节）。</summary>
    private static bool IsStandardGbk(string s)
    {
        foreach (var ch in s)
        {
            if (ch < 0x80) continue;
            byte[] bytes;
            try { bytes = Gbk.GetBytes(ch.ToString()); }
            catch { return false; }
            if (bytes.Length != 2 || bytes[0] < 0xA1) return false;
        }
        return true;
    }

    /// <summary>判断原文是 GBK 还是 Shift-JIS 编出来的。</summary>
    private static Encoding? PickEncoding(string original)
    {
        if (TryEncode(Gbk, original) is not null) return Gbk;
        if (TryEncode(Sjis, original) is not null) return Sjis;
        return null;
    }

    private static byte[]? TryEncode(Encoding enc, string text)
    {
        try { return enc.GetBytes(text); }
        catch { return null; }
    }

    private static IEnumerable<string> EnumerateArchives(GameEntry game)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pattern in new[] { "bsx.dat", "*.bsx" })
        {
            IEnumerable<string> found;
            try { found = Directory.EnumerateFiles(game.RootDir, pattern, SearchOption.TopDirectoryOnly); }
            catch { continue; }
            foreach (var f in found)
                if (seen.Add(f)) yield return f;
        }
    }
}
