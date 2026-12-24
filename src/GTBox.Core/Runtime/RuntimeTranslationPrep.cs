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

    /// <summary>Godot 安全运行副本入口（成功时设置；宿主应启动这个副本而不是原游戏 exe，原文件一个字节不动）。</summary>
    public GameEntry? RunCopyGame { get; init; }

        /// <summary>给用户的下一步建议（空=不需要）。</summary>
        public string Hint { get; init; } = "";

        /// <summary>Unity 后端（有的话，关闭宿主时要 Dispose）。</summary>
        public XUnityBackendServer? Server { get; init; }

        /// <summary>P1-A：Unity 当前生效（或复用）的本地后端地址；未启用时为空。</summary>
        public string BackendUrl { get; init; } = "";
        /// <summary>P1-A：是否用一次真实查询验证了“配置地址 → 当前项目译文”这条链路。</summary>
        public bool BackendVerified { get; init; }
        /// <summary>P1-A：AutoTranslatorConfig.ini 的 ServiceUrl/Url 是否已指向可用后端（写回或复用）。</summary>
        public bool ServiceUrlWritten { get; init; }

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

        // P1-A（H-2）：XUnity 只会访问 AutoTranslatorConfig.ini 里写的 ServiceUrl/Url，
        // 以前这里固定 Start(0) 起随机端口且从不写回配置 → 内嵌后端没人访问。
        // 现在：优先用配置里的端口；端口已被可复用的 GTBox 后端占用就直接复用；
        // 否则在配置端口或随机端口起服务后，把实际地址写回 [Google] ServiceUrl 与 [Custom] Url，
        // 并用一次真实查询（原文 → 期望译文）自证配置地址确实能用。
        var sample = project.Segments.FirstOrDefault(s =>
            !string.IsNullOrWhiteSpace(s.Original) && !string.IsNullOrWhiteSpace(s.Translated) && !s.Excluded);
        var preferred = XUnityBackendServer.ReadConfiguredPort(root);
        XUnityBackendServer? server = null;
        var verified = false;
        var reused = false;
        var configWritten = false;
        var triedPreferred = false;
        var summary = $"Unity：已导出 {count} 条到 {Path.GetFileName(path)}（{lang}）";

        if (preferred is > 0 && sample is not null &&
            XUnityBackendServer.Probe($"http://127.0.0.1:{preferred}/", sample.Original!.Trim(), sample.Translated!, 800))
        {
            // 配置端口上已经有一个能返回本项目译文的本地后端（另一实例 / 常驻 xunity-serve）：直接复用，不抢端口。
            verified = true;
            reused = true;
            summary += $"；复用已在运行的后端 http://127.0.0.1:{preferred}/（配置端口一致，实时查询命中）";
        }
        else
        {
            // 未命中回 200 + 原文：XUnity 5.6.1 对非 2xx/空体会累加 ConsecutiveErrors，
            // 硬编码 5 次就 Shutting down translator endpoint（实测主菜单 9 个未命中直接停翻）。
            // 200 原文不会停翻；代价是 XUnity 会把「原文=原文」写进 _AutoGeneratedTranslations.txt，
            // 由 UnityXUnity.Import 回填成待译片段、Export 时清理这些自缓存占位。
            server = new XUnityBackendServer { MissStatus = 200 };
            server.Load(project);
            var started = false;
            if (preferred is > 0)
            {
                triedPreferred = true;
                started = server.Start(preferred.Value);
            }
            // 配置端口被别的程序占用（或没配置）→ 退回随机端口；随后写回配置，避免指向别人的服务。
            if (!started) started = server.Start(0);
            if (started)
            {
                configWritten = XUnityBackendServer.WriteConfiguredPort(root, server.Port);
                // 写回被权限拦下时，若原配置端口恰好等于实际端口（preferred == Port）仍算一致。
                var configPort = XUnityBackendServer.ReadConfiguredPort(root);
                if (sample is not null)
                    verified = XUnityBackendServer.Probe(server.Url, sample.Original!.Trim(), sample.Translated!);
                summary += $"；后端已起 {server.Url}（没翻的串原样返回，不会让 XUnity 停翻；可用 xunity --import 把这些原文回填进项目）";
                if (configPort == server.Port)
                    summary += $"，ServiceUrl 已写回并校验；实时查询{(verified ? "命中" : "未命中")}";
                else
                    summary += triedPreferred
                        ? $"；⚠ 配置端口 {preferred} 被占用，实际端口 {server.Port} 未能写回 AutoTranslatorConfig.ini（XUnity 仍会访问旧端口）"
                        : $"；⚠ 未能写回 AutoTranslatorConfig.ini（XUnity 仍会访问旧端口），实时查询{(verified ? "命中" : "未命中")}";
                summary += "；若游戏进程在本次准备前已启动，需重启游戏才会读取新端口";
                Log.Info($"XUnity 内嵌后端：url={server.Url} port={server.Port} preferred={preferred?.ToString() ?? "none"} " +
                         $"configWritten={configWritten} configPort={configPort?.ToString() ?? "none"} probeHit={verified} hits={server.Hits} misses={server.Misses}");
            }
            else
            {
                summary += "；后端端口没起来（只用文件里的译文）";
            }
        }
        return new Result
        {
            Summary = summary,
            Server = server is not null && server.Running ? server : null,
            BackendUrl = server is not null && server.Running ? server.Url : (reused ? $"http://127.0.0.1:{preferred}/" : ""),
            BackendVerified = verified,
            ServiceUrlWritten = configWritten || reused,
        };
    }

    /// <summary>读取 AutoTranslatorConfig.ini 里已配置的本地服务端口（无则 null）。</summary>
    public static int? ReadConfiguredServicePort(string gameRoot) => XUnityBackendServer.ReadConfiguredPort(gameRoot);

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

        // 多语言游戏：按目标语言猜语言块；猜不到就用默认 None。
        // 统一走项目级覆盖层：对白/选项进运行时 say_menu_text_filter 字典，界面进 translate strings，
        // 并自动扣除游戏已有 tl/<lang> 已注册的 old（避免重复翻译键崩溃）。
        var langBlock = GTBox.Core.Engines.RenpyTranslationOverlay.MatchLanguage(
            GTBox.Core.Engines.RenpyTranslationOverlay.DetectLanguages(game),
            project.TargetLang ?? "zh");
        var (ok, message, entries, _) = GTBox.Core.Engines.RenpyTranslationOverlay.WriteForProject(game, project, langBlock);
        if (!ok)
            return new Result
            {
                NeedsFileWriteback = true,
                Summary = "Ren'Py：覆盖层写入失败 —— " + message,
                Hint = "覆盖层没有写入任何原始脚本；请检查 game 目录写权限后重试（卸载用 renpyoverlay --remove）"
            };

        return new Result
        {
            Summary = $"Ren'Py：{message}",
            Hint = "卸载：删 game\\" + GTBox.Core.Engines.RenpyTranslationOverlay.FileName + " 及同名 .rpyc，或 renpyoverlay --game <游戏> --remove"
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

        // 优先走不修改原游戏的 --main-pack 覆盖包（仅限允许路径覆盖且过安全闸的 4.0–4.4 构建）。
        var failure = GodotFailure.None;
        string? overlayProblem = null;
        if (!GodotOverlay.SupportsPathOverrides(game))
        {
            failure = GodotFailure.PathOverridesDisabled;
            overlayProblem = "这个导出版本禁用了路径覆盖，--main-pack 覆盖包不可用";
        }
        else
        {
            var gate = GodotOverlay.CheckBuildable(game, project);
            if (!gate.ok)
            {
                failure = GodotFailure.GateBlocked;
                overlayProblem = "覆盖包被兼容性保护拦下（避免生成会崩溃的包）：" + gate.reason;
            }
            else
            {
                var (ok, msg) = GodotOverlay.Build(game, project);
                if (!ok)
                {
                    failure = GodotFailure.BuildFailed;
                    overlayProblem = "覆盖包构建失败：" + msg;
                }
                else
                {
                    var overlay = GodotOverlay.OverlayPath(game);
                    if (overlay is not null && File.Exists(overlay))
                    {
                        var manualSwitch = GodotLanguageAdvisory.HasManualLanguageSwitchWarning(msg);
                        return new Result
                        {
                            ExtraArgs = $"--main-pack \"{overlay}\"",
                            Summary = GodotLanguageAdvisory.SummaryFor(manualSwitch),
                            Hint = GodotLanguageAdvisory.HintFor(manualSwitch)
                        };
                    }
                    failure = GodotFailure.BuildFailed;
                    overlayProblem = "覆盖包构建报告成功但文件不存在（检查游戏目录是否可写）";
                }
            }
        }

        // 覆盖包走不通（禁路径覆盖 / 4.5+ 或 3.x 安全闸 / 构建失败）→ 不改原游戏，
        // 在 GTBox 数据目录生成“安全运行副本”：只改 .json/.csv/.txt/.po 等纯文本与 i18n，
        // 绝不碰 .gdc/.scn/.res；启动副本 exe，不需要 --main-pack，也不做有损坏风险的全量写回。
        var (copyOk, copyMsg) = GodotRunCopy.Build(game, project);
        if (copyOk)
        {
            var runGame = GodotRunCopy.GetRunEntry(game);
            if (runGame is not null)
                return new Result
                {
                    Summary = "Godot：" + copyMsg + "；将启动安全运行副本（原游戏不改）",
                    Hint = "仅 .json/.csv/.txt/.po 等纯文本与 i18n 生效；.gdc/.scn/.res 里的文本保持原文（待原生桥）。卸载/重建见 CLI godotoverlay --remove-run-copy/--run-copy。",
                    RunCopyGame = runGame
                };
            return new Result
            {
                NeedsFileWriteback = true,
                Failure = GodotFailure.BuildFailed,
                Summary = "Godot：" + overlayProblem + "；安全运行副本报告生成成功但找不到副本 exe",
                Hint = "未改动原游戏；请检查 GTBox 数据目录权限/磁盘后重试，不要默认全量写回 4.5+（会损坏压缩 .gdc）。"
            };
        }

        return new Result
        {
            NeedsFileWriteback = true,
            Failure = failure == GodotFailure.None ? GodotFailure.BuildFailed : failure,
            Summary = $"Godot：{overlayProblem}；安全运行副本也未生成：{copyMsg}",
            Hint = "未改动原游戏。安全运行副本只能写入 .json/.csv/.txt/.po 等纯文本译文；请先只翻译这些纯文本条目再重试（.gdc/.scn/.res 里的文本需原生桥），不要默认全量写回 4.5+。"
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
