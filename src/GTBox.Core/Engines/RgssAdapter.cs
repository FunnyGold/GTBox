using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Rgss;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// RPG Maker XP / VX / VX Ace：数据是 Ruby Marshal（Data/*.rxdata、*.rvdata、*.rvdata2）。
/// 回写采用“字节拼接”：只替换字符串的长度前缀与内容，其余字节原样保留，最大程度避免把文件写坏。
/// </summary>
public sealed class RgssAdapter : IEngineAdapter
{
    private static readonly HashSet<string> NameClasses = new(StringComparer.Ordinal)
    {
        "RPG::Actor", "RPG::Class", "RPG::Item", "RPG::Weapon", "RPG::Armor", "RPG::Skill",
        "RPG::State", "RPG::Enemy", "RPG::Troop", "RPG::CommonEvent", "RPG::Event",
        "RPG::Tileset", "RPG::MapInfo", "RPG::Animation"
    };

    private static readonly HashSet<string> TextClasses = new(StringComparer.Ordinal)
    {
        "RPG::Actor", "RPG::Class", "RPG::Item", "RPG::Weapon", "RPG::Armor", "RPG::Skill",
        "RPG::State", "RPG::Enemy"
    };

    public RgssAdapter(string id) => Id = id;

    public string Id { get; }
    public string DisplayName => Id switch
    {
        "xp" => "RPG Maker XP",
        "vx" => "RPG Maker VX",
        _ => "RPG Maker VX Ace"
    };
    public bool CanExtract => true;
    public bool CanPatch => true;

    // ───────────────────────── 提取 ─────────────────────────

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new ExtractionResult();
        var files = EnumerateDataFiles(game).ToList();
        if (files.Count == 0)
        {
            result.Warnings.Add("没有找到 Data/*.rxdata / *.rvdata / *.rvdata2。若游戏使用 Game.rgssad/rgss2a/rgss3a 封包，需要先解包。");
            return result;
        }

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
            try
            {
                var raw = File.ReadAllBytes(file);
                var doc = MarshalDocument.Parse(raw);
                var enc = DetectEncoding(doc);
                int before = result.Segments.Count;
                foreach (var s in doc.Strings)
                {
                    if (!IsTextString(s, options)) continue;
                    var text = s.Decode(enc);
                    if (!TextFilter.ShouldTranslate(text, options)) continue;
                    result.Segments.Add(new Segment
                    {
                        Id = $"{rel}|#{s.Ordinal}",
                        File = rel,
                        Locator = s.Ordinal.ToString(),
                        Original = text,
                        Kind = KindOf(s)
                    });
                }
                result.FilesScanned++;
                var n = result.Segments.Count - before;
                progress?.Report($"{rel}：{n} 条（{enc.WebName}{(doc.Complete ? "" : "，尾部未完全解析")}）");
                if (!doc.Complete)
                    result.Warnings.Add($"{rel} 未完整解析（已读到 {doc.Strings.Count} 条），该文件不会参与回写。");
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{rel} 解析失败：{ex.Message}");
            }
        }
        result.Warnings.RemoveAll(string.IsNullOrWhiteSpace);
        result.Summary = $"扫描 {result.FilesScanned} 个 RGSS 数据文件，提取 {result.Segments.Count} 条文本（可回写）";
        Log.Info(result.Summary);
        return result;
    }

    private static string KindOf(MarshalString s)
    {
        if (s.CommandCode >= 0) return s.CommandCode is 102 or 402 ? "choice" : "message";
        if (s.Ivar == "@name" || s.Ivar == "@nickname" || s.Ivar == "@display_name" || s.Ivar == "@game_title") return "name";
        if (s.Ivar.StartsWith("@message", StringComparison.Ordinal)) return "description";
        if (s.Ivar is "@description" or "@profile") return "description";
        return "other";
    }

    private bool IsTextString(MarshalString s, ExtractionOptions options)
    {
        // 事件指令
        if (s.CommandCode >= 0)
        {
            switch (s.CommandCode)
            {
                case 401:
                case 405:
                case 402:
                    return s.Ivar == "@parameters";
                case 102:
                    return s.Ivar == "@parameters";
                case 320:
                case 324:
                case 325:
                    return s.Path.EndsWith("@parameters[1]", StringComparison.Ordinal);
                default:
                    return false;
            }
        }

        if (s.Ivar == "@name") return NameClasses.Contains(s.ClassName);
        if (s.Ivar == "@nickname") return s.ClassName == "RPG::Actor";
        if (s.Ivar is "@description" or "@profile") return TextClasses.Contains(s.ClassName);
        if (s.Ivar.StartsWith("@message", StringComparison.Ordinal)) return TextClasses.Contains(s.ClassName);
        if (s.Ivar == "@display_name") return true;                    // RPG::Map
        if (s.Ivar == "@note" && options.IncludeNotes) return true;

        if (s.ClassName == "RPG::System")
        {
            if (s.Ivar == "@game_title") return true;
            if (s.Ivar is "@elements" or "@weapon_types" or "@armor_types" or "@skill_types"
                or "@switches" or "@variables") return true;
        }
        if (s.ClassName == "RPG::System::Terms") return true;          // 术语表：全是界面文本
        if (s.ClassName == "RPG::MapInfo" && s.Ivar == "@name") return true;
        return false;
    }

    private static IEnumerable<string> EnumerateDataFiles(GameEntry game)
    {
        var dir = Path.Combine(game.RootDir, "Data");
        if (!Directory.Exists(dir)) yield break;
        foreach (var ext in new[] { "*.rvdata2", "*.rvdata", "*.rxdata" })
            foreach (var f in Directory.EnumerateFiles(dir, ext, SearchOption.TopDirectoryOnly))
                yield return f;
    }

    // ───────────────────────── 回写 ─────────────────────────

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var groups = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated)
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase).ToList();
        if (groups.Count == 0) { result.Warnings.Add("没有需要回写的译文"); return result; }

        if (!options.PreviewOnly && options.CreateBackup)
            result.BackupId = new BackupService().Create(game, groups.Select(g => g.Key), "patch", "RGSS 回写前备份").Id;

        foreach (var group in groups)
        {
            if (!options.Allows(group.Key)) continue;
            ct.ThrowIfCancellationRequested();
            var path = BackupService.SafeCombine(game.RootDir, group.Key);
            if (path is null) { result.Warnings.Add("路径不在游戏目录内，已跳过：" + group.Key); continue; }
            if (!File.Exists(path)) { result.Warnings.Add("文件不存在：" + group.Key); continue; }
            try
            {
                if (!options.PreviewOnly && options.ClearReadOnly) File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                var raw = File.ReadAllBytes(path);
                var doc = MarshalDocument.Parse(raw);
                if (!doc.Complete)
                {
                    result.Warnings.Add($"{group.Key} 未能完整解析，已跳过（避免写坏文件）");
                    continue;
                }
                var enc = DetectEncoding(doc);
                var replacements = new Dictionary<int, byte[]>();
                foreach (var seg in group)
                {
                    if (!int.TryParse(seg.Locator, out var ordinal)) { result.Warnings.Add($"{seg.File} · {seg.Locator} 定位无效，已跳过"); continue; }
                    var target = doc.Strings.FirstOrDefault(s => s.Ordinal == ordinal);
                    if (target is null) { result.Warnings.Add($"{seg.File}#{ordinal} 不存在，跳过"); continue; }
                    if (target.Decode(enc) != seg.Original) { result.Warnings.Add($"{seg.File}#{ordinal} 原文不匹配，跳过"); continue; }
                    var bytes = TryEncode(seg.Translated, enc);
                    if (bytes is null)
                    {
                        result.Warnings.Add($"{seg.File}#{ordinal} 含 {enc.WebName} 无法表示的字符，跳过");
                        continue;
                    }
                    replacements[ordinal] = bytes;
                }
                if (replacements.Count == 0) continue;
                var output = doc.Splice(replacements);
                if (!options.PreviewOnly) EncodingHelper.WriteBytes(path, output);
                result.ChangedPaths.Add(group.Key);
                result.FilesChanged++;
                result.ValuesChanged += replacements.Count;
                progress?.Report($"{group.Key}：写入 {replacements.Count} 条");
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{group.Key} 回写失败：{ex.Message}");
            }
        }
        Log.Info(result.Summary);
        return result;
    }

    public string? FindSaveDirectory(GameEntry game)
    {
        foreach (var rel in new[] { "SaveData", "Save", "save" })
        {
            var d = Path.Combine(game.RootDir, rel);
            if (Directory.Exists(d)) return d;
        }
        // RGSS 的存档通常在 %APPDATA%\游戏名 下，这里不做猜测
        return null;
    }

    // ───────────────────────── 编码 ─────────────────────────

    /// <summary>RGSS3 用 UTF-8；XP/VX 多为 Shift-JIS，部分汉化版是 GBK 或 UTF-8。</summary>
    public static Encoding DetectEncoding(MarshalDocument doc)
    {
        var strings = doc.Strings.Where(s => s.PayloadLength > 0).Take(400).ToList();
        if (strings.Count == 0) return new UTF8Encoding(false);

        if (strings.Any(s => s.DeclaredEncoding == "UTF-8")) return new UTF8Encoding(false);

        int utf8Ok = 0, sjisOk = 0, gbkOk = 0;
        var strict = new UTF8Encoding(false, true);
        foreach (var s in strings)
        {
            bool u = true;
            try { strict.GetString(s.Bytes); }
            catch { u = false; }
            if (u) utf8Ok++;
            if (DecodesCleanly(s.Bytes, 932)) sjisOk++;
            if (DecodesCleanly(s.Bytes, 936)) gbkOk++;
        }
        if (utf8Ok == strings.Count) return new UTF8Encoding(false);
        try
        {
            if (sjisOk >= gbkOk) return Encoding.GetEncoding(932);
            return Encoding.GetEncoding(936);
        }
        catch { return Encoding.GetEncoding(1252); }
    }

    private static bool DecodesCleanly(byte[] bytes, int codePage)
    {
        try
        {
            var enc = Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            var text = enc.GetString(bytes);
            return !text.Contains('\uFFFD');
        }
        catch { return false; }
    }

    private static byte[]? TryEncode(string text, Encoding enc)
    {
        try
        {
            var strict = Encoding.GetEncoding(enc.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            return strict.GetBytes(text);
        }
        catch { return null; }
    }
}
