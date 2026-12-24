using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// 通用兜底：只扫描“可能是游戏正文/UI”的散装 JSON / TXT / CSV / KS 文本，并支持把这些明文文件回写。
/// 这是有限/非完整支持：日志、说明/许可/教程/模板、第三方库、DataTL/MTool dump、主题颜色、路径、纯数字、代码标识符等一律不提取；
/// 即使提取到若干条目，也可能不是游戏正文，改写后不一定被游戏读取。
/// </summary>
public sealed class GenericAdapter : IEngineAdapter
{
    private const long MaxFileBytes = 24L * 1024 * 1024;

    // Extract/Apply 共用：容忍游戏外置 JSON 的尾逗号/注释；回写时 ToJsonString 会规范化为严格 JSON。
    // shortcut: 仅放宽 System.Text.Json 原生支持的两项；单引号、无引号键、NaN 等仍解析失败并告警跳过，遇真实样本再评估。
    private static readonly JsonDocumentOptions ReadJsonOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };
    private static JsonNode? ParseJson(string text) => JsonNode.Parse(text, documentOptions: ReadJsonOptions);

    /// <summary>被当成“非游戏正文”跳过的文件数（日志/说明/模板/第三方库/主题配置等）。</summary>
    public int SkippedNoise { get; private set; }

    public string Id => "generic";
    public string DisplayName => "通用文本";
    public bool CanExtract => true;
    public bool CanPatch => true;

    public ExtractionResult Extract(GameEntry game, ExtractionOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        SkippedNoise = 0;
        var result = new ExtractionResult();
        foreach (var file in EnumerateFiles(game))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(game.RootDir, file).Replace('\\', '/');
            try
            {
                var info = new FileInfo(file);
                if (info.Length > MaxFileBytes) continue;
                var ext = Path.GetExtension(file).ToLowerInvariant();
                int before = result.Segments.Count;
                if (ext == ".json")
                {
                    var (text, _) = EncodingHelper.ReadText(file);
                    var root = ParseJson(text);
                    WalkJson(root, "", rel, options, result);
                }
                else
                {
                    var (text, _) = EncodingHelper.ReadText(file);
                    if (GenericTextFilter.LooksLikeDocumentFile(rel, text))
                    {
                        SkippedNoise++;
                        continue;
                    }
                    var lines = text.Replace("\r\n", "\n").Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var t = lines[i].Trim();
                        if (!GenericTextFilter.IsLikelyGameText(t, options)) continue;
                        if (ext == ".csv" && t.StartsWith('#')) continue;
                        result.Segments.Add(new Segment
                        {
                            Id = $"{rel}|L{i + 1}", File = rel, Locator = (i + 1).ToString(),
                            Original = lines[i], Kind = "other"
                        });
                    }
                }
                result.FilesScanned++;
                var n = result.Segments.Count - before;
                if (n > 0) progress?.Report($"{rel}：{n} 条");
            }
            catch (Exception ex) { result.Warnings.Add($"{rel}：{ex.Message}"); }
        }
        result.Summary = $"扫描 {result.FilesScanned} 个文本文件，提取 {result.Segments.Count} 条" +
                         (SkippedNoise > 0 ? $"（已跳过 {SkippedNoise} 个日志/说明/模板/第三方库/配置等非正文文件）" : "");
        // 打包文件检查要放在“0 条”提示之前：即使提到了散装文本，也可能 99% 内容还在包里
        WarnAboutPackedData(game, result);
        if (result.Segments.Count == 0)
        {
            result.Warnings.Add("未提取到可确认的游戏正文/UI 文本。" + EngineCatalog.LimitedGenericNote +
                                (SkippedNoise > 0 ? $"（已跳过 {SkippedNoise} 个日志/说明/模板/第三方库/配置等非正文文件）" : "") +
                                "核心文本可能在打包/加密/二进制文件或专用引擎格式里；这不代表游戏可被通用文本翻译。");
        }
        else
        {
            result.Warnings.Add("通用文本仅有限/非完整支持：只兜底扫描疑似正文/UI 的散装 JSON/CSV/TXT/KS（已过滤日志、说明、模板、第三方库、颜色/路径/代码标识符等）；" +
                                $"当前 {result.Segments.Count} 条可能不是完整正文，改写后不一定被游戏读取。");
        }
        Log.Info(result.Summary);
        return result;
    }

    /// <summary>
    /// 提示“主要内容在打包文件里”。
    /// 典型例子：鬼父2 的 GameData\data0..4.pack 合计 462 MB，散装文本只有 145 条——
    /// 不解释的话用户会以为提取成功了。
    /// </summary>
    private static void WarnAboutPackedData(GameEntry game, ExtractionResult result)
    {
        long total = 0;
        var names = new List<string>();
        var dirs = new List<string> { game.RootDir };
        dirs.Add(Path.Combine(game.RootDir, "GameData"));
        if (!string.IsNullOrWhiteSpace(game.ExePath))
        {
            var exeDir = Path.GetDirectoryName(game.ExePath);
            if (!string.IsNullOrEmpty(exeDir)) dirs.Add(exeDir);
        }
        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
                {
                    var ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext is not (".pack" or ".xp3" or ".ipack" or ".arc" or ".pak" or ".rvdata2a")) continue;
                    var len = new FileInfo(f).Length;
                    if (len < 1L << 20) continue;                 // 小于 1 MB 的当配置/资源，忽略
                    total += len;
                    names.Add($"{Path.GetFileName(f)}（{len / 1048576.0:0.#} MB）");
                }
            }
            catch { }
        }
        if (total == 0) return;
        var list = string.Join("、", names.Take(5)) + (names.Count > 5 ? $" 等 {names.Count} 个" : "");
        // 能认出具体归档格式就说得更准（如鬼父2 的 BISHOP/BLUE GALE FilePackVer3.0 + KeyFile）
        var specific = FilePackProbe.DescribeDirectory(Path.Combine(game.RootDir, "GameData"))
                       ?? FilePackProbe.DescribeDirectory(game.RootDir);
        if (specific is not null)
        {
            result.Warnings.Add($"⚠ {specific}\n（文件：{list}，合计 {total / 1048576.0:0} MB；" +
                                $"当前这些条目（{result.Segments.Count} 条）几乎肯定不是全部正文。）");
            return;
        }
        result.Warnings.Add(
            $"⚠ 这个游戏的主要内容在打包文件里：{list}，合计 {total / 1048576.0:0} MB。" +
            $"GTBox 读不了这种格式，所以现在这些条目（{result.Segments.Count} 条）几乎肯定不是全部正文。" +
            "如果这类包能解密/解开（例如 Kirikiri 的 additional.xp3 覆盖机制），才好继续。");
    }

    private static void WalkJson(JsonNode? node, string path, string rel, ExtractionOptions options, ExtractionResult result)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var kv in obj)
                    WalkJson(kv.Value, string.IsNullOrEmpty(path) ? kv.Key : path + "." + kv.Key, rel, options, result);
                break;
            case JsonArray arr:
                for (int i = 0; i < arr.Count; i++)
                    WalkJson(arr[i], $"{path}[{i}]", rel, options, result);
                break;
            case JsonValue v:
                if (v.TryGetValue<string>(out var s) && GenericTextFilter.IsLikelyGameText(s, options))
                {
                    result.Segments.Add(new Segment
                    {
                        Id = $"{rel}|{path}", File = rel, Locator = path, Original = s, Kind = "other"
                    });
                }
                break;
        }
    }

    public PatchResult Apply(GameEntry game, TranslationProject project, PatchOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        var result = new PatchResult();
        var groups = project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated)
            .GroupBy(s => s.File, StringComparer.OrdinalIgnoreCase).ToList();
        if (groups.Count == 0) { result.Warnings.Add("没有需要回写的译文"); return result; }

        if (!options.PreviewOnly && options.CreateBackup)
            result.BackupId = BackupService.NormalizeBackupId(new BackupService().Create(game,
                groups.Select(g => g.Key).Where(GenericTextFilter.IsAllowedFile), "patch", "通用文本回写前备份").Id);

        foreach (var group in groups)
        {
            if (!options.Allows(group.Key)) continue;
            ct.ThrowIfCancellationRequested();
            if (!GenericTextFilter.IsAllowedFile(group.Key))
            {
                result.Warnings.Add($"{group.Key}：日志/说明/模板/第三方库/配置等非正文文件，通用文本不会回写，已跳过");
                continue;
            }
            var path = BackupService.SafeCombine(game.RootDir, group.Key);
            if (path is null) { result.Warnings.Add("路径不在游戏目录内，已跳过：" + group.Key); continue; }
            if (!File.Exists(path)) { result.Warnings.Add("文件不存在：" + group.Key); continue; }
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".csv") { result.Warnings.Add($"{group.Key}：CSV 仅支持导出，不回写"); continue; }
            try
            {
                if (!options.PreviewOnly && options.ClearReadOnly) File.SetAttributes(path, File.GetAttributes(path) & ~FileAttributes.ReadOnly);
                int changed = 0;
                if (ext == ".json")
                {
                    var (text, enc) = EncodingHelper.ReadText(path);
                    var root = ParseJson(text);
                    foreach (var seg in group)
                    {
                        if (!GenericTextFilter.IsLikelyGameText(seg.Original, new ExtractionOptions()))
                        {
                            result.Warnings.Add($"{seg.File}::{seg.Locator} 疑似日志/颜色/路径/代码等非正文内容，已跳过回写");
                            continue;
                        }
                        var cur = JsonPath.AsString(JsonPath.Resolve(root, seg.Locator));
                        if (cur != seg.Original) { result.Warnings.Add($"{seg.File}::{seg.Locator} 原文不匹配，跳过"); continue; }
                        if (!EncodingHelper.CanEncode(enc, seg.Translated))
                        {
                            result.Warnings.Add($"{seg.File}::{seg.Locator} 译文里有 {enc.WebName} 表示不了的字，已跳过");
                            continue;
                        }
                        if (JsonPath.TrySet(root, seg.Locator, seg.Translated)) changed++;
                    }
                    if (changed > 0)
                        if (!options.PreviewOnly) EncodingHelper.WriteText(path, root!.ToJsonString(new JsonSerializerOptions { WriteIndented = text.Contains('\n'), Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
                            enc);
                }
                else
                {
                    var (text, enc) = EncodingHelper.ReadText(path);
                    var newline = text.Contains("\r\n") ? "\r\n" : "\n";
                    var lines = text.Replace("\r\n", "\n").Split('\n');
                    foreach (var seg in group)
                    {
                        if (!int.TryParse(seg.Locator, out var ln) || ln < 1 || ln > lines.Length) { result.Warnings.Add($"{seg.File} · {seg.Locator} 定位无效，已跳过"); continue; }
                        if (!GenericTextFilter.IsLikelyGameText(seg.Original, new ExtractionOptions()))
                        {
                            result.Warnings.Add($"{seg.File}:{ln} 疑似日志/颜色/路径/代码等非正文内容，已跳过回写");
                            continue;
                        }
                        if (lines[ln - 1] != seg.Original) { result.Warnings.Add($"{seg.File}:{ln} 原文不匹配，跳过"); continue; }
                        if (!EncodingHelper.CanEncode(enc, seg.Translated))
                        {
                            result.Warnings.Add($"{seg.File}:{ln} 译文里有 {enc.WebName} 表示不了的字，已跳过");
                            continue;
                        }
                        lines[ln - 1] = seg.Translated;
                        changed++;
                    }
                    if (changed > 0 && !options.PreviewOnly) EncodingHelper.WriteText(path, string.Join(newline, lines), enc);
                }
                if (changed > 0)
                {
                    result.ChangedPaths.Add(group.Key);
                    result.FilesChanged++;
                    result.ValuesChanged += changed;
                    progress?.Report($"{group.Key}：{changed} 条");
                }
            }
            catch (Exception ex) { result.Warnings.Add($"{group.Key} 回写失败：{ex.Message}"); }
        }
        Log.Info(result.Summary);
        return result;
    }

    public string? FindSaveDirectory(GameEntry game)
    {
        foreach (var rel in new[] { "save", "saves", "savedata" })
        {
            var d = Path.Combine(game.RootDir, rel);
            if (Directory.Exists(d)) return d;
        }
        return null;
    }

    private IEnumerable<string> EnumerateFiles(GameEntry game)
    {
        var seen = 0;
        foreach (var ext in GenericTextFilter.Extensions)
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(game.RootDir, "*" + ext, SearchOption.AllDirectories);
            }
            catch { continue; }
            foreach (var f in files)
            {
                var rel = Path.GetRelativePath(game.RootDir, f);
                if (!GenericTextFilter.IsAllowedFile(rel))
                {
                    SkippedNoise++;
                    continue;
                }
                if (rel.StartsWith("GTBox", StringComparison.OrdinalIgnoreCase)) continue;
                if (seen++ > 600) yield break;
                yield return f;
            }
        }
    }
}

/// <summary>
/// 通用文本安全过滤：区分“可能是游戏正文/UI 的散装文本”和日志/说明/模板/第三方库/主题配置/代码常量。
/// 规则一律保守：宁可少提，也不把颜色、路径、标识符或说明文字当译文送去翻译/回写。
/// </summary>
public static class GenericTextFilter
{
    public static readonly string[] Extensions = { ".json", ".txt", ".csv", ".ks" };

    private static Regex Rx(string pattern, bool ignoreCase = true) => new(pattern,
        RegexOptions.Compiled | RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None));

    // —— 文件/目录级：说明文档、模板、第三方库、日志、主题/配置、现成 MTool 翻译 ——
    private static readonly HashSet<string> SkipDirExact = new(StringComparer.Ordinal)
    {
        "node_modules", ".git", "cache", "__pycache__", "plugins",
        // 引擎自带/文档/存档：这些不是剧情文本，扫进来只会让人以为“提取到了”
        "licenses", "license", "renpy", "saves", "save", "_data", "d3d12", "streamingassets",
        "crashlogs", "logs", "replay",
        // 本次补强：第三方 Python/pygame 库与翻译、语言运行时、DataTL/MTool 翻译工作 dump、模板/说明目录
        "pygame_gui", "pygame_menu", "pygame", "lib", "libs", "lib64", "python", "python3", "include",
        "mtool", "datatl", "datatl_dump", "vendor", "packages", "site-packages", "dist-packages",
        "bower_components", "third_party", "thirdparty", "third-party",
        "templates", "template", "docs", "doc", "documentation", "manuals", "manual", "tutorials", "tutorial"
    };
    private static readonly string[] SkipDirContains = { "starterpack", "third_party", "thirdparty", "site-packages", "dist-packages" };

    // 归一化后的文件名关键词（去掉空白/标点/下划线/连字符后的小写字母数字与 CJK）。
    private static readonly string[] NoiseNamePrefixes =
    {
        "readme", "changelog", "changes", "license", "licence", "copying", "credits", "notice", "version",
        "thirdparty", "thirdpartynotices", "save", "slot", "manual", "tutorial", "guide", "instructions", "controls",
        "disclaimer", "disclamer", "releasenotes", "patchnotes", "howto", "install", "installation", "copyright",
        "eula", "about", "help", "说明", "注意", "教程", "许可", "协议", "必读", "攻略", "安装",
        "マニュアル", "ライセンス", "利用規約", "取扱説明", "説明書", "ヘルプ", "クレジット"
    };
    private static readonly string[] NoiseNameContains =
    {
        "starterpack", "modding", "moding", "howtomod", "how2mod", "mtool", "翻译文件", "tutorial", "manual",
        "マニュアル", "ライセンス", "license", "licence", "disclaimer", "disclamer", "cheatcode", "controls",
        "credits", "changelog", "readme", "releasenotes", "patchnotes", "acknowledg", "thirdparty", "eula",
        "教程", "攻略", "许可", "协议", "说明"
    };
    // 这些文件名是主题/配置/名单/启动器元数据，不是正文或 UI 文案。
    private static readonly HashSet<string> NoiseStemsExact = new(StringComparer.Ordinal)
    {
        "theme", "default_theme", "config", "settings", "options", "preferences", "manifest", "package",
        "package-lock", "tsconfig", "steam_appid", "steamappid", "app", "appsettings", "project",
        "names", "versions", "changelog", "license", "licenses"
    };

    public static bool IsAllowedFile(string relativePath)
    {
        var lower = relativePath.Replace('\\', '/').ToLowerInvariant();
        var segments = lower.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return false;
        var dirSegments = segments[..^1];
        var name = segments[^1];
        if (dirSegments.Any(seg => SkipDirExact.Contains(seg) ||
                                   seg.EndsWith("_data", StringComparison.Ordinal) ||
                                   SkipDirContains.Any(c => seg.Contains(c, StringComparison.Ordinal))))
            return false;

        var ext = Path.GetExtension(lower);
        if (!Extensions.Contains(ext)) return false;
        var stem = Path.GetFileNameWithoutExtension(lower);
        // 日志：bakinplayer_log.txt、xxx.log（不在扩展名表内）、player_log_2026.txt、log.txt 等
        if (stem == "log" || stem == "error" || stem == "output" || stem.EndsWith("_log", StringComparison.Ordinal) ||
            stem.EndsWith("-log", StringComparison.Ordinal) || stem.EndsWith(" log", StringComparison.Ordinal) ||
            stem.Contains("_log_", StringComparison.Ordinal) || stem.Contains("-log-", StringComparison.Ordinal) ||
            stem.StartsWith("log_", StringComparison.Ordinal) || stem.StartsWith("log-", StringComparison.Ordinal))
            return false;

        var norm = NormalizeName(stem);
        if (norm.Length == 0) return false;
        if (NoiseStemsExact.Contains(stem) || NoiseStemsExact.Contains(norm)) return false;
        if (norm.EndsWith("defaulttheme", StringComparison.Ordinal) || stem.EndsWith("_theme", StringComparison.Ordinal)) return false;
        if (norm.Contains("playerlog", StringComparison.Ordinal) || norm.Contains("errorlog", StringComparison.Ordinal) ||
            norm.Contains("crashlog", StringComparison.Ordinal) || norm.Contains("debuglog", StringComparison.Ordinal) ||
            norm.Contains("gamelog", StringComparison.Ordinal) || norm.Contains("outputlog", StringComparison.Ordinal))
            return false;
        if (NoiseNamePrefixes.Any(p => norm.StartsWith(p, StringComparison.Ordinal))) return false;
        if (NoiseNameContains.Any(k => norm.Contains(k, StringComparison.Ordinal))) return false;
        return true;
    }

    private static string NormalizeName(string stem)
    {
        var chars = stem.Where(char.IsLetterOrDigit).ToArray();
        return new string(chars).ToLowerInvariant();
    }

    /// <summary>
    /// 内容级文档判定：整份文件看起来是许可证/Markdown 文档/教程时整文件跳过（txt/md 才查）。
    /// 只认强特征，不按普通句子/标题猜。
    /// </summary>
    public static bool LooksLikeDocumentFile(string relativePath, string text)
    {
        var ext = Path.GetExtension(relativePath).ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(text)) return false;
        var head = text.TrimStart('\uFEFF', '\r', '\n', ' ', '\t');
        if (ext == ".md")
        {
            // Markdown 基本是说明/文档；只有明确像对话脚本的特殊 dt 才保留（保守：一律不作为通用正文）
            return true;
        }
        if (LicenseHead.IsMatch(head)) return true;
        return false;
    }

    private static readonly Regex LicenseHead = Rx(
        @"^(?:#+\s*)?(?:MIT License|Apache License|GNU (?:Lesser |Affero )?General Public License|Mozilla Public License|BSD [23]-Clause License|The MIT License|Copyright\s*(?:\(c\)|©)?\s*\d{4}|Permission is hereby granted|SPDX-License-Identifier:)",
        ignoreCase: true);

    // —— 行/值级：颜色、数值、URL/路径、日志行、许可证/说明行、代码标识符/占位符 ——
    private static readonly Regex HexColor = Rx(@"^#(?:[0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$");
    private static readonly Regex ColorFunction = Rx(@"^(?:rgba?|hsla?|hsv|hwb)\s*\([^)]*\)$");
    private static readonly Regex NumericOnly = Rx(@"^[+\-]?(?:\d+(?:[.,:/\-]\d+)*|[.,]?\d+)(?:\s*(?:px|pt|em|rem|%|ms|s|fps|kb|mb|gb|hz|khz|x))?$");
    private static readonly Regex VersionTag = Rx(@"^v\d+(?:\.\d+)+$");
    private static readonly Regex SizeTag = Rx(@"^\d+\s*[x×]\s*\d+$");
    private static readonly Regex HexLiteral = Rx(@"^0x[0-9a-f]+$");
    private static readonly Regex UrlLike = Rx(@"^(?:(?:https?|ftp|file|steam|discord|mailto):|www\.|(?:discord\.gg|t\.me)/)");
    private static readonly Regex DomainOnly = Rx(@"^[\w.-]+\.(?:com|net|org|io|gg|dev|jp|cn|ru|co|tv|me|xyz|info|app)(?:/\S*)?$");
    private static readonly Regex WindowsPath = Rx(@"^(?:[a-z]:[\\/]|\\\\[^\\])");
    private static readonly Regex AssetExt = Rx(@"\.(?:png|jpe?g|gif|webp|bmp|svg|ico|ogg|mp3|wav|flac|m4a|opus|mp4|webm|mkv|ttf|otf|woff2?|json|txt|csv|ks|md|dat|bak|dll|exe|py|pyc|cs|js|ts|tsx|css|html?|pck|pak|arc|enc|rpyc?|rpym|bat|sh|ini|cfg|xml|yaml|yml|toml|aseprite|psd|unity3d|bundle|assets)(?:[?#].*)?$");
    private static readonly Regex PathPrefix = Rx(@"^(?:\.{1,2}[\\/]|[\\/])");
    private static readonly Regex DottedIdentifier = Rx(@"^[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)+$", ignoreCase: false);
    private static readonly Regex SnakeIdentifier = Rx(@"^(?:[A-Za-z][A-Za-z0-9]*_)+[A-Za-z0-9_]+$", ignoreCase: false);
    private static readonly Regex CamelIdentifier = Rx(@"^[a-z][a-z0-9]*(?:[A-Z][a-z0-9]+)+$", ignoreCase: false);
    private static readonly Regex KebabIdentifier = Rx(@"^[a-z0-9]+(?:-[a-z0-9]+)+$", ignoreCase: false);
    private static readonly Regex LetterDigitIdentifier = Rx(@"^(?:[a-z]+\d+|\d+[a-z]+)$", ignoreCase: false);
    private static readonly Regex PlaceholderOnly = Rx(@"^(?:%[0-9$.+\-]*[sdifrxX]|\{[A-Za-z0-9_]+\}|\$\{[^}]+\}|<[^<>\s]+>|\[[A-Za-z_][A-Za-z0-9_]*\]|\\[nrt])+$", ignoreCase: false);
    private static readonly Regex LogTimestampLine = Rx(@"^(?:\d{1,2}:\d{2}(?::\d{2})?(?:[.,]\d+)?\s+\S|\[?\d{4}[-/]\d{1,2}[-/]\d{1,2}[ T]\d{1,2}:\d{2}(?::\d{2})?(?:[.,]\d+)?\]?\s*[-:|]?\s*\S)");
    private static readonly Regex LogLevelLine = Rx(@"^\[?(?:TRACE|DEBUG|INFO|WARN|WARNING|ERROR|FATAL|CRITICAL)\]?[\s:：\-|\]]", ignoreCase: false);
    private static readonly Regex StackLine = Rx(@"^(?:Traceback \(most recent call last\)|Exception\b|\s*File "".*"", line \d+|\s*at\s+[\w.<>]+\s*\(.*\)\s*$|\s+In \S+ line \d+)", ignoreCase: true);
    private static readonly Regex DocOrLogLine = Rx(
        @"^(?:Copyright\s*(?:\(c\)|©)?\s*\d{4}|Permission is hereby granted|Licensed under the|SPDX-License-Identifier:|GNU (?:Lesser |Affero )?General Public License|This (?:program|software|game|file) is (?:free software|licensed|provided ”?as is)|THE SOFTWARE IS PROVIDED|All rights reserved\.?$|Disclaimer:|Créditos?\s*:?\s*$|Credits?\s*:?\s*$|WARNING:\s*This game contains|This game contains (?:explicit|adult|mature|strong) content|This game's content is also intended|Player discretion is advised\.?$|Created by\s+\S|Translated by\s+\[?insert|Sound Effects from\s|Moaning Voice by\s|How to mod\b|How to upload\b|There is a template folder|The template folder also includes|id recommend editing|please include a content warning|If your submission contains content|The folders inside the mods folder|The following (?:files|folders) (?:are|must)|(?:do not|don't) (?:edit|modify|change) (?:this|these|the) (?:file|files|template)|replace (?:the )?text (?:between|inside))",
        ignoreCase: true);
    private static readonly Regex CodeishLine = Rx(
        @"^(?:using\s+[A-Za-z_][\w.]*;|namespace\s+[A-Za-z_][\w.]*|public\s+(?:sealed\s+|static\s+|partial\s+)*(?:class|struct|interface|enum)\s+\w+|(?:var|const|let)\s+[A-Za-z_$][\w$]*\s*=|function\s+[A-Za-z_$][\w$]*\s*\(|import\s+[\w.{},* ]+\s+from\s+['""]|export\s+(?:default\s+)?(?:function|class|const|let|var)\s+|def\s+\w+\s*\(|class\s+\w+\s*[\(:]|<[^>]+>.*</[^>]+>$)");

    public static bool IsLikelyGameText(string? text, ExtractionOptions options)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (!TextFilter.ShouldTranslate(t, options)) return false;
        if (t.Length > 4000) return false;

        // 颜色/数值/版本/尺寸/十六进制
        if (HexColor.IsMatch(t) || ColorFunction.IsMatch(t) || NumericOnly.IsMatch(t) || VersionTag.IsMatch(t) ||
            SizeTag.IsMatch(t) || HexLiteral.IsMatch(t)) return false;
        // URL/域名/路径/带扩展名的资源名
        if (UrlLike.IsMatch(t) || DomainOnly.IsMatch(t) || WindowsPath.IsMatch(t) || PathPrefix.IsMatch(t)) return false;
        if (!t.Any(char.IsWhiteSpace) && (t.Contains('/') || t.Contains('\\')) && AssetExt.IsMatch(t)) return false;
        if (AssetExt.IsMatch(t) && !t.Any(char.IsWhiteSpace)) return false;
        if (!t.Any(char.IsWhiteSpace) && t.Contains('/') && t.Split('/').Length >= 3 && !t.Contains("。")) return false;
        if (!t.Any(char.IsLetter)) return false;
        // 运行日志/异常栈/许可证/说明句/代码行
        if (LogTimestampLine.IsMatch(t) || LogLevelLine.IsMatch(t) || StackLine.IsMatch(t) ||
            DocOrLogLine.IsMatch(t) || CodeishLine.IsMatch(t)) return false;
        // 整条只是格式占位符/控制码
        if (PlaceholderOnly.IsMatch(t)) return false;
        // 代码标识符：snake_case / camelCase / kebab-case / a.b.c / btn12
        if (DottedIdentifier.IsMatch(t) || SnakeIdentifier.IsMatch(t) || CamelIdentifier.IsMatch(t) ||
            KebabIdentifier.IsMatch(t) || LetterDigitIdentifier.IsMatch(t)) return false;
        return true;
    }

    // 便于工具/自测引用：集中列出被过滤的类别名（不参与逻辑）。
    public static readonly string[] FilteredCategories =
    {
        "日志 .log / *_log.txt / 日志正文行",
        "说明/许可/更新记录/教程/攻略/模板 starterpack",
        "第三方库 pygame_gui/pygame_menu/pygame/lib/python/include/node_modules/plugins/_Data",
        "DataTL dump / MTool 现成翻译（翻译文件.json）",
        "主题/配置/名单 steam_appid.json/names.json/theme.json",
        "颜色值 #hex/rgb()/hsl()、纯数字/版本/尺寸",
        "URL/域名/路径/带扩展名资源名/代码标识符/占位符"
    };
}
