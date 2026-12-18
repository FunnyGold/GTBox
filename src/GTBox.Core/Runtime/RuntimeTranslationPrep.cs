using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core.Runtime;

/// <summary>
/// 「运行时宿主」给 Unity / Godot 用时的翻译准备。
///
/// 这两个引擎在 GTBox 里原本只能"启动前写回"，但 Unity 改长度会破坏序列化（写不得），
/// Godot 用覆盖包更好（不动原文件）。所以内嵌运行前先按引擎准备：
///
/// <list type="bullet">
/// <item><b>Unity</b>：确认装了 BepInEx + XUnity → 把译文导出到游戏内
///       <c>BepInEx\Translation\&lt;Language&gt;\Text\GTBox.txt</c> → 起一个本地后端（未翻的串还能现查）</item>
/// <item><b>Godot</b>：支持 <c>--main-pack</c> 的构建 → 生成覆盖包，启动时带上；不支持就退回写回</item>
/// </list>
/// </summary>
public static class RuntimeTranslationPrep
{
    /// <summary>Godot 覆盖包没走通的具体原因（用来给用户不同的下一步建议）。</summary>
    public enum GodotFailure
    {
        /// <summary>没失败（覆盖包已生成，或不涉及 Godot）。</summary>
        None = 0,
        /// <summary>项目里还没有已翻译的条目。</summary>
        NoTranslations,
        /// <summary>这个构建导出时禁用了路径覆盖，--main-pack 会被 Godot 拒绝。</summary>
        PathOverridesDisabled,
        /// <summary>过了路径覆盖检查，但被安全闸拦下（Godot 3 / 4.5+ 改二进制 / 等等）。</summary>
        GateBlocked,
        /// <summary>安全闸通过、但构建过程真的失败了（磁盘/权限/解析异常）。</summary>
        BuildFailed
    }

    public sealed class Result : IDisposable
    {
        /// <summary>启动游戏时附加的命令行参数（Godot 覆盖包用）。</summary>
        public string ExtraArgs { get; init; } = "";
        /// <summary>给界面看的准备说明。</summary>
        public string Summary { get; init; } = "";
        /// <summary>是否需要先写回游戏文件（传统路径）。</summary>
        public bool NeedsFileWriteback { get; init; }
        /// <summary>Godot 覆盖包失败的具体原因（None=没失败/不涉及）。</summary>
        public GodotFailure Failure { get; init; } = GodotFailure.None;

        /// <summary>给用户的下一步建议（空=不需要）。</summary>
        public string Hint { get; init; } = "";

        /// <summary>Unity 后端（有的话，关闭宿主时要 Dispose）。</summary>
        public XUnityBackendServer? Server { get; init; }

        public void Dispose() => Server?.Dispose();
    }

    public static Result Prepare(GameEntry game, TranslationProject? project)
    {
        var engine = (game.EngineId ?? "").ToLowerInvariant();
        return engine switch
        {
            "unity" => PrepareUnity(game, project),
            "godot" => PrepareGodot(game, project),
            "renpy" => PrepareRenpy(game, project),
            _ => new Result { NeedsFileWriteback = true, Summary = "传统引擎：翻译靠启动前写回" }
        };
    }

    private static Result PrepareUnity(GameEntry game, TranslationProject? project)
    {
        if (project is null || project.Segments.All(s => string.IsNullOrWhiteSpace(s.Translated)))
            return new Result { Summary = "Unity：还没有译文（先提取 + 翻译），本次只启动不翻译" };

        var root = game.RootDir;
        var hasBep = Directory.Exists(Path.Combine(root, "BepInEx"));
        var hasXUnity = hasBep && Directory.Exists(Path.Combine(root, "BepInEx", "plugins")) &&
                        Directory.EnumerateFiles(Path.Combine(root, "BepInEx", "plugins"), "*XUnity*",
                            SearchOption.AllDirectories).Any();
        if (!hasXUnity)
        {
            return new Result
            {
                Summary = "Unity：没装 BepInEx/XUnity，本次只启动不翻译。装好后再来：xunity --install --game \"" +
                          root + "\""
            };
        }

        // 目录名必须跟 AutoTranslatorConfig 的 Language 对齐，否则 XUnity 读不到
        var lang = ReadLanguage(root) ?? (string.IsNullOrWhiteSpace(project.TargetLang) ? "zh" : project.TargetLang!);
        var trRoot = Path.Combine(root, "BepInEx", "Translation", lang);
        var (count, path) = UnityXUnity.Export(project, trRoot);

        var server = new XUnityBackendServer { MissStatus = 503 };
        server.Load(project);
        var started = server.Start(0);

        var summary = $"Unity：已导出 {count} 条到 {Path.GetFileName(path)}（{lang}）";
        summary += started
            ? $"；后端已起 {server.Url}（没翻的串会现查，不缓存）"
            : "；后端端口没起来（只用文件里的译文）";
        return new Result { Summary = summary, Server = started ? server : null };
    }

    /// <summary>
    /// Ren'Py：不动游戏原有脚本，往 game\ 写一个官方 <c>translate None strings</c> 覆盖层，
    /// 启动时自动加载（所以不需要"启动前写回"整套流程）。卸载 = 删这个文件。
    /// </summary>
    private static Result PrepareRenpy(GameEntry game, TranslationProject? project)
    {
        if (project is null || project.Segments.All(s => string.IsNullOrWhiteSpace(s.Translated)))
            return new Result
            {
                NeedsFileWriteback = true,
                Summary = "Ren'Py：还没有译文，本次只是启动（先 extract → translate）",
                Hint = "先跑 extract + translate，再回来运行会自动写覆盖层"
            };

        var pairs = project.Segments
            .Where(s => !s.Excluded && !string.IsNullOrWhiteSpace(s.Translated))
            .Select(s => (Original: s.Original ?? "", Translated: s.Translated!))
            .ToList();
        // 多语言游戏：按目标语言猜语言块；猜不到就用默认 None
        var langBlock = GTBox.Core.Engines.RenpyTranslationOverlay.MatchLanguage(
            GTBox.Core.Engines.RenpyTranslationOverlay.DetectLanguages(game),
            project.TargetLang ?? "zh");
        var (ok, message, entries) = GTBox.Core.Engines.RenpyTranslationOverlay.Write(game, pairs, langBlock);
        if (!ok)
            return new Result
            {
                NeedsFileWriteback = true,
                Summary = "Ren'Py：覆盖层写入失败 —— " + message,
                Hint = "改用完整写回（把译文写进游戏文件）"
            };

        return new Result
        {
            Summary = $"Ren'Py：已写覆盖层 game\\{GTBox.Core.Engines.RenpyTranslationOverlay.FileName}（{entries} 条，重启游戏生效）",
            Hint = "卸载：删 game\\" + GTBox.Core.Engines.RenpyTranslationOverlay.FileName + "，或 renpyoverlay --game <游戏> --remove"
        };
    }

    private static Result PrepareGodot(GameEntry game, TranslationProject? project)
    {
        if (project is null || project.Segments.All(s => string.IsNullOrWhiteSpace(s.Translated)))
            return new Result
            {
                NeedsFileWriteback = true,
                Failure = GodotFailure.NoTranslations,
                Summary = "Godot：还没有译文，本次只是启动（先 extract → translate）",
                Hint = "先跑 extract + translate，再回来运行就会自动生成覆盖包"
            };

        if (!GodotOverlay.SupportsPathOverrides(game))
            return new Result
            {
                NeedsFileWriteback = true,
                Failure = GodotFailure.PathOverridesDisabled,
                Summary = "Godot：这个导出版本**禁用了路径覆盖**，覆盖包这条路走不通，改用写回",
                Hint = "只能走「写回游戏文件」：写前会自动备份，可一键还原"
            };

        var gate = GodotOverlay.CheckBuildable(game, project);
        if (!gate.ok)
            return new Result
            {
                NeedsFileWriteback = true,
                Failure = GodotFailure.GateBlocked,
                Summary = "Godot：覆盖包被兼容性保护拦下（避免生成会崩溃的包）—— " + gate.reason,
                Hint = "这是已知会崩的构建（拦下比生成坏包好）；请走写回路径"
            };

        var (ok, msg) = GodotOverlay.Build(game, project);
        if (!ok)
            return new Result
            {
                NeedsFileWriteback = true,
                Failure = GodotFailure.BuildFailed,
                Summary = "Godot：覆盖包**构建失败** —— " + msg,
                Hint = "多半是磁盘空间/权限/临时目录问题；重试一次，仍失败就走写回"
            };

        var overlay = GodotOverlay.OverlayPath(game);
        if (overlay is null || !File.Exists(overlay))
            return new Result
            {
                NeedsFileWriteback = true,
                Failure = GodotFailure.BuildFailed,
                Summary = "Godot：构建报告成功但覆盖包文件不存在，改用写回",
                Hint = "检查游戏目录是否可写（杀软/只读盘）"
            };

        return new Result
        {
            ExtraArgs = $"--main-pack \"{overlay}\"",
            Summary = "Godot：已生成覆盖包（原文件不动），启动时带 --main-pack"
        };
    }

    private static string? ReadLanguage(string gameRoot)
    {
        try
        {
            var cfg = Path.Combine(gameRoot, "BepInEx", "config", "AutoTranslatorConfig.ini");
            if (!File.Exists(cfg)) return null;
            var section = "";
            foreach (var line in File.ReadAllLines(cfg))
            {
                var t = line.Trim();
                if (t.StartsWith('[') && t.EndsWith(']')) { section = t[1..^1].Trim(); continue; }
                if (section.Equals("General", StringComparison.OrdinalIgnoreCase) && t.StartsWith("Language="))
                {
                    var v = t["Language=".Length..].Trim();
                    return string.IsNullOrWhiteSpace(v) ? null : v;
                }
            }
        }
        catch { }
        return null;
    }
}
