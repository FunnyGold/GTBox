using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text;
using GTBox.Core;
using GTBox.Core.CommandLine;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core;

/// <summary>命令行模式：把“提取 / 翻译 / 回写 / 导出 / 导入”串成可脚本化的流水线。</summary>
public static class Cli
{
    

    public static int Run(string[] args)
    {
        var list = args.ToList();
        if (list.Count > 0 && list[0].Equals("--cli", StringComparison.OrdinalIgnoreCase)) list.RemoveAt(0);
        var opts = Parse(list.Skip(1).ToArray());
        string cmd = list.Count > 0 ? list[0].ToLowerInvariant() : "help";
        if (cmd.StartsWith("-")) cmd = "help";

        try
        {
            switch (cmd)
            {
                case "extract": return Extract(opts);
                case "audit": return Audit(opts);
                case "translate": return Translate(opts);
                case "apply": return Apply(opts);
                case "restore": return Restore(opts);
                case "export": return Export(opts);
                case "import": return Import(opts);
                case "info": return Info(opts);
        case "update": return Update(o: opts);
        case "diag": return Diag(opts);
        case "rpa": return Rpa(opts);
                case "marshal": return MarshalCommand.Run(list.Skip(1).ToArray());
                case "font": return FontCommand.Run(list.Skip(1).ToArray());
                case "lz": return LzCommand.Run(list.Skip(1).ToArray());
                case "save": return SaveCommand.Run(list.Skip(1).ToArray());
                case "cheat": return CheatCommand.Run(list.Skip(1).ToArray());
                case "scripts": return ScriptsCommand.Run(list.Skip(1).ToArray());
                case "archive": return ArchiveCommand.Run(list.Skip(1).ToArray());
                case "external": return ExternalCommand.Run(list.Skip(1).ToArray());
                case "pck": return PckCommand.Run(list.Skip(1).ToArray());
                case "godotoverlay": return GodotOverlayCommand.Run(list.Skip(1).ToArray());
        case "godotscript": return GodotScriptCommand.Run(list.Skip(1).ToArray());
        case "godotnative": return GodotNativeCommand.Run(list.Skip(1).ToArray());
                case "renpyoverlay": return RenpyOverlayCommand.Run(list.Skip(1).ToArray());
                case "embedcalib": return EmbedCalibCommand.Run(list.Skip(1).ToArray());
                case "embed-metrics": return EmbedMetricsCommand.Run(list.Skip(1).ToArray());
                case "embed-compare": return EmbedCompareCommand.Run(list.Skip(1).ToArray());
                case "clean": return CleanCommand.Run(list.Skip(1).ToArray());
                case "procscan": return ProcScanCommand.Run(list.Skip(1).ToArray());
                case "memscan": return MemoryScanCommand.Run(list.Skip(1).ToArray());
                case "backup": return BackupCommand.Run(list.Skip(1).ToArray());
                case "project": return ProjectCommand.Run(list.Skip(1).ToArray());
                case "assess": return AssessCommand.Run(list.Skip(1).ToArray());
                case "library": return LibraryCommand.Run(list.Skip(1).ToArray());
                case "serve": return ServeCommand.Run(list.Skip(1).ToArray());
                case "overlay": return OverlayCommand.Run(list.Skip(1).ToArray());
                case "xunity": return XUnityCommand.Run(list.Skip(1).ToArray());
                case "xunity-serve": return XunityServeCommand.Run(list.Skip(1).ToArray());
                case "bridge-child": return BridgeSelfTestCommand.RunChild();
                case "bridge-selftest": return BridgeSelfTestCommand.Run(list.Skip(1).ToArray()).GetAwaiter().GetResult();
                case "bridge-rules": return BridgeRulesCommand.Run(list.Skip(1).ToArray());
                case "bridge-audit": return BridgeAuditCommand.Run(list.Skip(1).ToArray());
                case "fontprobe": return FontProbeCommand.Run(list.Skip(1).ToArray());
                case "fontlayout": return FontLayoutCommand.Run(list.Skip(1).ToArray());
                case "rgssfont": return RgssFontCommand.Run(list.Skip(1).ToArray());
                case "inject": return InjectCommand.Run(list.Skip(1).ToArray());
                case "inject-early": return EarlyInjectCommand.Run(list.Skip(1).ToArray());
                case "inject-g1": return InjectG1Command.Run(list.Skip(1).ToArray());
                case "native-memory": return GTBox.Core.NativeMemory.NativeMemoryCommand.Run(list.Skip(1).ToArray());
                default:
                    PrintHelp();
                    return 0;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine("出错：" + ex.Message);
            Log.Error(ex.ToString());
            return 1;
        }
    }

    private static Dictionary<string, string> Parse(string[] args)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            var val = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
            d[key] = val;
        }
        return d;
    }

    private static void PrintHelp()
    {
        Console.WriteLine(@"GTBox 命令行

  GTBox.exe --cli info      --game <游戏目录或exe>
        GTBox.exe --cli update    --check [--feed <清单地址>]   （退出码 2 = 有新版本）
        GTBox.exe --cli diag                        （诊断本机引擎：加载了几个模型、上下文多大）
        GTBox.exe --cli rpa --file game\archive.rpa [--list] [--extract 目录] [--only .rpy,.rpyc]
  GTBox.exe --cli extract   --game <路径> [--engine mz]
  GTBox.exe --cli audit     --game <路径> [--out 报告.json]   （漏翻检查：未提取/未翻译/解析失败）
  GTBox.exe --cli translate --game <路径> [--provider echo|mymemory|openai|deepl] [--from ja] [--to zh-CN] [--context off|event|map|file]
  GTBox.exe --cli apply     --game <路径> [--no-backup]
  GTBox.exe --cli export    --game <路径> --out <文件.json|.csv|.jsonl 或目录> [--lang en] [--only-untranslated] [--protect-codes] [--with-glossary] [--split-by-file]
  GTBox.exe --cli import    --game <路径> --in <文件.json|.csv|.jsonl>
  GTBox.exe --cli external  --in <文件.csv|tsv|json|jsonl|po|txt> [--out 输出] [--dump] [--field text] [--source-col 0] [--target-col 1]
  GTBox.exe --cli overlay   --game <路径> --build            （生成外挂字幕包，不改游戏文件）
        GTBox.exe --cli overlay   --game <路径> --launch [--seconds 20] [--screenshot x.png]
        GTBox.exe --cli overlay   --game <路径> --i18n [--click 文本]        （实验性：外挂 i18n 语言包）
  gtbox-cli bridge-selftest                                  （G1 合成桥跨进程自测；不含真实引擎）
  gtbox-cli bridge-rules --file <规则.json> [--json]          （校验/列出 CommandBridge 规则文件）
  gtbox-cli bridge-audit --file <审计.jsonl> [--last N] [--json] （汇总桥审计；不读 payload 内容）
  gtbox-cli embed-compare --before <指标A.jsonl> --after <指标B.jsonl> [--json] （对比嵌入/回写/退出指标）
  gtbox-cli fontlayout --font <字体> [--text <文本>|--text-file <文件>] [--size N] [--width W] [--height H] [--json] （G7 离线布局/缺字探针）
  gtbox-cli rgssfont --game <游戏目录> [--check|--install|--uninstall] （G7 RGSS Font.default_name 字体修复；仅散装脚本）
  gtbox-cli inject-early --exe <目标.exe> --payload-dll <payload.dll> [--args <参数>] [--working-dir <目录>] [--timeout 1..120] [--json] （G1 自研早期 DLL 注入；仅单机离线自有程序）
  gtbox-cli inject-g1 --exe <目标.exe> [--args <参数>] [--working-dir <目录>] [--bootstrap-dll <路径>] [--timeout 1..120] [--wait-exit] [--bridge] [--bridge-args <参数>] [--json] （G1 会话编排：注入+HMAC握手+真实桥命令+失败回滚）

全部 48 个子命令（与 Cli.cs 的 switch 实际支持一致）：
  主流程：extract audit translate apply restore export import info
  格式工具：rpa marshal font lz save scripts archive pck external
         作弊与运行时：cheat godotoverlay godotscript godotnative renpyoverlay embedcalib embed-metrics embed-compare overlay xunity xunity-serve inject native-memory memscan
  桥与诊断：bridge-selftest bridge-rules bridge-audit fontprobe fontlayout rgssfont inject-early inject-g1
  维护与库：update diag clean procscan backup project assess library serve

每个子命令不带参数运行也会打印自己的“用法：”提示；external 的列参数是 --source-col / --target-col。
说明：翻译结果保存在 data\projects\<游戏ID>.project.json，回写前会自动备份到 data\backups\。
写项目命令（extract / translate / import / clean --apply / project --touch / xunity --import）支持一次性期望版本令牌：
  --overwrite-external <revision>:<64位hex>   仅当磁盘当前版本精确匹配时才加载；后续保存仍走普通冲突保护，不会强制覆盖。
  保存/冲突失败时会打印当前磁盘版本 r<revision>:<hash>；确认要覆盖该版本后，用该值作为新令牌重试原命令。");
    }

    private static (GameEntry game, IEngineAdapter adapter)? Resolve(Dictionary<string, string> o)
    {
        if (!o.TryGetValue("game", out var path)) { Console.WriteLine("缺少 --game 参数"); return null; }
        DetectedEngine? scanned = null;
        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0)
            {
                // 外层游戏目录常常只是包装层（如 The Garden of Glass v1.02\The Garden of Glass\Game.exe）：
                // 顶层没有 exe 时递归定位，仅当恰好发现一个可启动游戏时采用，多个则要求用户指定具体目录。
                var found = EngineDetector.ScanFolder(path, 6);
                if (found.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); return null; }
                if (found.Count > 1)
                {
                    Console.WriteLine($"目录里找到 {found.Count} 个游戏，请指定具体的游戏目录（如：{found[0].RootDir}）：{path}");
                    return null;
                }
                scanned = found[0];
                path = scanned.ExePath;
            }
            else
            {
                path = exes[0];
            }
        }
        if (!File.Exists(path)) { Console.WriteLine("找不到文件：" + path); return null; }

        // 递归定位到的结果保留 ScanFolder 选出的外层标题/主程序；直接指定 exe 或顶层目录仍按 Detect 原规则。
        var det = scanned ?? EngineDetector.Detect(path);
        var engineId = o.TryGetValue("engine", out var e) ? e : det.EngineId;
        var game = new GameEntry
        {
            Id = LibraryStore.ComputeId(det.ExePath),
            ExePath = det.ExePath,
            RootDir = det.RootDir,
            EngineId = engineId,
            EngineName = EngineCatalog.Get(engineId).Name,
            Title = det.Title
        };
        // Round106 Phase2A CLI 接线：真实游戏先注册 .gtbproj 路由/GameStorage，再按 ResolveActive 决定项目；非交互多份不默选。
        var cliTargetLang = o.TryGetValue("to", out var toLang) && !string.IsNullOrWhiteSpace(toLang) ? toLang : null;
        if (!ProjectCliAccess.TryBindProject(game, cliTargetLang)) return null;
        return (game, EngineRegistry.Get(engineId));
    }

    /// <summary>Ren'Py .rpa：列条目 / 解包（只读，绝不改原包）。</summary>
    private static int Rpa(Dictionary<string, string> o)
    {
        if (!o.TryGetValue("file", out var file) || string.IsNullOrWhiteSpace(file))
        {
            Console.WriteLine("用法：rpa --file <archive.rpa> [--list] [--extract <目录>] [--only .rpy,.rpyc]");
            return 1;
        }
        if (!File.Exists(file))
        {
            Console.WriteLine("文件不存在：" + file);
            return 1;
        }

        GTBox.Core.Engines.RpaArchive archive;
        try
        {
            archive = GTBox.Core.Engines.RpaArchive.Open(file);
        }
        catch (Exception ex)
        {
            Console.WriteLine("不是可读的 .rpa：" + ex.Message);
            return 2;
        }

        var only = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (o.TryGetValue("only", out var onlyText) && !string.IsNullOrWhiteSpace(onlyText))
            foreach (var part in onlyText.Split(',', StringSplitOptions.RemoveEmptyEntries))
                only.Add(part.Trim().StartsWith('.') ? part.Trim() : "." + part.Trim());

        var entries = archive.Entries.Where(e => only.Count == 0 || only.Contains(e.Extension)).ToList();
        Console.WriteLine($"RPA-{archive.Version} · 共 {archive.Entries.Count} 个条目" +
                          (only.Count > 0 ? $"，匹配 {entries.Count} 个" : ""));

        if (o.ContainsKey("list"))
        {
            foreach (var group in entries.GroupBy(e => e.Extension).OrderByDescending(g => g.Count()))
                Console.WriteLine($"  {group.Key,-8} {group.Count(),6} 个");
            foreach (var e in entries.Take(20))
                Console.WriteLine($"    {e.Name}  ({e.Length:N0} 字节)");
            return 0;
        }

        if (o.TryGetValue("extract", out var dir) && !string.IsNullOrWhiteSpace(dir))
        {
            var n = archive.ExtractTo(dir, e => only.Count == 0 || only.Contains(e.Extension));
            Console.WriteLine($"已解出 {n} 个文件 → {dir}");
            return 0;
        }

        Console.WriteLine("（加 --list 看条目，或 --extract <目录> 解包）");
        return 0;
    }

    /// <summary>诊断本机引擎（纹理：LM Studio 加载了几个模型、上下文、模型类型）。</summary>
    private static int Diag(Dictionary<string, string> o)
    {
        var settings = SettingsStore.Load();
        var ps = settings.GetProvider(settings.ProviderId);
        var baseUrl = o.TryGetValue("base-url", out var b) && !string.IsNullOrWhiteSpace(b) ? b : ps.BaseUrl;
        var model = o.TryGetValue("model", out var m) && !string.IsNullOrWhiteSpace(m) ? m : ps.Model;
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            // 以前只丢一句"缺少 --base-url"，用户不知道该怎么填；这里给出可直接抄的用法
            Console.WriteLine("还没配置翻译引擎地址，无法体检。");
            Console.WriteLine();
            Console.WriteLine("用法：diag [--base-url <地址>] [--model <模型>] [--provider <引擎>]");
            Console.WriteLine("  例：diag --base-url http://127.0.0.1:1234/v1 --model qwen3-8b");
            Console.WriteLine("  也可以先在「设置 → 翻译引擎」里填好 BaseUrl / 模型，再直接跑 diag。");
            Console.WriteLine();
            Console.WriteLine($"当前引擎：{TranslationProviders.NameOf(settings.ProviderId)}（{settings.ProviderId}）");
            return 1;
        }
        Console.WriteLine("引擎：" + baseUrl);
        Console.WriteLine("模型：" + (string.IsNullOrWhiteSpace(model) ? "(未填)" : model));
        Console.WriteLine();
        try
        {
            var report = GTBox.Core.Diagnostics.EngineDiagnostics
                .DiagnoseAsync(baseUrl, model, 20, default, settings.ProviderId).GetAwaiter().GetResult();
            Console.WriteLine(report.Text);
            Console.WriteLine();
            Console.WriteLine("—— " + report.Summary);
            return report.Lines.Any(l => l.Level == GTBox.Core.Diagnostics.DiagLevel.Problem) ? 2 : 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("诊断失败：" + ex.Message);
            return 1;
        }
    }

    /// <summary>检查更新：退出码 0 = 已最新，2 = 有新版本，1 = 检查失败。</summary>
    private static int Update(Dictionary<string, string> o)
    {
        if (!o.ContainsKey("check"))
        {
            Console.WriteLine("用法：gtbox-cli update --check [--feed <清单地址>]");
            return 1;
        }
        var settings = SettingsStore.Load();
        var feed = o.TryGetValue("feed", out var f) && !string.IsNullOrWhiteSpace(f)
            ? f
            : (string.IsNullOrWhiteSpace(settings.UpdateFeedUrl) ? GTBox.Core.Updates.UpdateChecker.DefaultFeedUrl : settings.UpdateFeedUrl);
        Console.WriteLine("清单：" + feed);
        GTBox.Core.Updates.UpdateInfo? info;
        try
        {
            info = GTBox.Core.Updates.UpdateChecker.CheckAsync(feed).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Console.WriteLine("检查失败：" + ex.Message);
            Console.WriteLine("（还没发布过 Release 时，latest/download 会 404，这是正常的）");
            return 1;
        }
        if (info is null) { Console.WriteLine("检查失败：清单格式不对或网络不通"); return 1; }
        var current = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0, 0);
        Console.WriteLine($"当前版本：{current.ToString(3)}");
        Console.WriteLine($"最新版本：{info.VersionText}" + (info.Size > 0 ? $"（{info.SizeMb:0.0} MB）" : ""));
        if (!GTBox.Core.Updates.UpdateChecker.IsNewer(info.Version, current))
        {
            Console.WriteLine("已经是最新版本。");
            return 0;
        }
        Console.WriteLine("有新版本！安装包：" + info.Url);
        if (!string.IsNullOrWhiteSpace(info.Notes)) Console.WriteLine("更新说明：\n" + info.Notes.Trim());
        return 2;
    }

    private static int Info(Dictionary<string, string> o)
    {
        var r = Resolve(o);
        if (r is null) return 1;
        var (game, adapter) = r.Value;
        Console.WriteLine($"游戏：{game.Title}");
        Console.WriteLine($"目录：{game.RootDir}");
        if (EngineCatalog.IsLimitedSupport(game.EngineId))
        {
            // generic 是兜底适配器，不代表这个游戏被支持：只读探测一次（不写项目/不碰游戏文件），
            // 有疑似正文/UI 才显示可提取/可回写（且只限这些散装文本文件）；提取不到就明确说不支持。
            var probe = adapter.CanExtract
                ? adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None)
                : null;
            if (probe is { Segments.Count: > 0 })
            {
                Console.WriteLine($"引擎：{game.EngineName}（{game.EngineId}）  可提取=True（仅限散装文本兜底）  可回写=True（仅限这些散装文本文件）");
                Console.WriteLine($"能力：{EngineCatalog.CapabilityText(game.EngineId)}；只读探测到 {probe.Segments.Count} 条疑似正文/UI（{probe.FilesScanned} 个文件）。" +
                                  "不是完整支持：可能不是游戏正文，改写后不一定被游戏读取。");
            }
            else
            {
                Console.WriteLine($"引擎：{game.EngineName}（{game.EngineId}）  可提取=False  可回写=False");
                Console.WriteLine("能力：不支持——通用文本兜底未发现可确认的游戏正文/UI 文本（已过滤日志/说明/模板/第三方库/颜色配置等）；" +
                                  "该引擎未被适配，核心文本可能在打包/加密/二进制文件或专用格式里，不能提取/回写。");
                if (probe is not null) Console.WriteLine("探测：" + probe.Summary);
            }
        }
        else
        {
            Console.WriteLine($"引擎：{game.EngineName}（{game.EngineId}）  可提取={adapter.CanExtract}  可回写={adapter.CanPatch}");
            Console.WriteLine($"能力：{EngineCatalog.CapabilityText(game.EngineId)}");
            if (!string.IsNullOrWhiteSpace(EngineCatalog.Get(game.EngineId).Note))
                Console.WriteLine("说明：" + EngineCatalog.Get(game.EngineId).Note);
        }
        var project = ProjectStore.Load(game.Id);
        if (project != null)
            Console.WriteLine($"项目：{project.Total} 条，已翻译 {project.DoneCount}，待翻译 {project.PendingCount}");
        else
            Console.WriteLine("项目：尚未提取");
        var saves = adapter.FindSaveDirectory(game);
        Console.WriteLine("存档目录：" + (saves ?? "未找到"));
        return 0;
    }

    /// <summary>残翻扫描：引擎重新提取 vs 项目，列出未提取/未翻译/解析失败。</summary>
    private static int Audit(Dictionary<string, string> o)
    {
        var r = Resolve(o);
        if (r is null) return 1;
        var (game, adapter) = r.Value;
        var project = ProjectStore.Load(game.Id);
        var report = GTBox.Core.Audit.ResidueScanner.Scan(game, project,
            new Progress<string>(m => Console.WriteLine("  " + m)));
        Console.WriteLine(report.Summary());
        if (o.TryGetValue("out", out var outPath) && !string.IsNullOrWhiteSpace(outPath))
        {
            var json = System.Text.Json.JsonSerializer.Serialize(report, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
            File.WriteAllText(outPath, json, new UTF8Encoding(false));
            Console.WriteLine("报告已写入：" + outPath);
        }
        return 0;
    }

    private static int Extract(Dictionary<string, string> o)
    {
        // 令牌格式错误一律在任何提取/写盘之前 exit 2；带合法令牌时在提取前就按精确版本加载，失败也不写盘。
        var tokenState = OverwriteExternalOption.Parse(o, out _, out var tokenError);
        if (tokenState == OverwriteExternalParse.Invalid) { ProjectCliAccess.PrintTokenError(tokenError); return 2; }
        var r = Resolve(o);
        if (r is null) return 1;
        var (game, adapter) = r.Value;
        if (!adapter.CanExtract) { Console.WriteLine("该引擎不支持提取。"); return 1; }

        TranslationProject? tokenLoaded = null;
        if (tokenState == OverwriteExternalParse.Valid
            && !ProjectCliAccess.TryLoad(o, game.Id, out tokenLoaded, out var tokenLoadExit))
            return tokenLoadExit;

        Console.WriteLine($"正在提取：{game.Title}（{game.EngineName}）");
        var extractOptions = new ExtractionOptions { IncludeUnityLiterals = o.ContainsKey("literals"), SourceLang = o.TryGetValue("from", out var fromLang) ? fromLang : "en" };
        var result = adapter.Extract(game, extractOptions, new Progress<string>(m => Console.WriteLine("  " + m)), CancellationToken.None);
        // 新建项目才写源语言：显式 --from 优先；Unity 未指定时用提取到的正文猜一次（全英文游戏不会再落到模型默认 ja）；
        // 其它引擎保持原来的 en/--from 语义，已有项目（含旧版误标 ja 的项目）不在这里覆盖。
        var newSourceLang = o.ContainsKey("from")
            ? extractOptions.SourceLang
            : game.EngineId == "unity"
                ? GTBox.Core.Engines.TextFilter.GuessLanguage(result.Segments.Select(s => s.Original ?? ""))
                : extractOptions.SourceLang ?? "en";
        var project = tokenLoaded ?? ProjectStore.Load(game.Id) ?? new TranslationProject
        {
            GameId = game.Id, GameTitle = game.DisplayTitle, EngineId = game.EngineId,
            SourceLang = newSourceLang ?? "en",
            CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
        };
        Console.WriteLine(result.Summary);
        foreach (var w in result.Warnings.Take(10)) Console.WriteLine("  ! " + w);

        // 0 段时**绝不能保存**：否则会把已有项目的译文整个覆盖成空
        // （实测 ZombieSurvivalGame 的 pck 是加密的、读不出条目，一次 extract 就可能清空旧项目）。
        if (result.Segments.Count == 0)
        {
            Console.WriteLine(project.Segments.Count > 0
                ? $"没有提取到文本：保留原有项目（{project.Segments.Count} 段）不动。"
                : "没有提取到文本：未写入项目文件。");
            return 2;
        }

        var previous = project.Segments.GroupBy(s => s.Original).ToDictionary(g => g.Key, g => g.First().Translated);
        project.Segments = result.Segments;
        foreach (var s in project.Segments)
            if (previous.TryGetValue(s.Original, out var t) && !string.IsNullOrWhiteSpace(t)) s.Translated = t;
        if (!ProjectStore.Save(project))
        {
            ProjectCliAccess.PrintSaveFailureHint(game.Id, "提取结果保存失败或被外部版本冲突拒绝；磁盘未被覆盖。");
            return 2;
        }
        return 0;
    }

    private static int Translate(Dictionary<string, string> o)
    {
        // 令牌格式错误一律 exit 2（不依赖 --game 是否能解析）；合法令牌在加载项目时精确匹配磁盘版本。
        var tokenState = OverwriteExternalOption.Parse(o, out _, out var tokenError);
        if (tokenState == OverwriteExternalParse.Invalid) { ProjectCliAccess.PrintTokenError(tokenError); return 2; }
        var r = Resolve(o);
        if (r is null) return 1;
        var (game, _) = r.Value;
        if (!ProjectCliAccess.TryLoad(o, game.Id, out var project, out var loadExit)) return loadExit;
        if (project is null) { Console.WriteLine("还没有提取，先运行 extract。"); return 1; }

        var settings = SettingsStore.Load();
        if (o.TryGetValue("provider", out var provider)) settings.ProviderId = provider;
        if (o.TryGetValue("from", out var from)) settings.SourceLang = from;
        if (o.TryGetValue("to", out var to)) settings.TargetLang = to;
        if (o.TryGetValue("context", out var ctxScope)) settings.ContextScope = ctxScope;
        if (o.TryGetValue("base-url", out var baseUrlArg)) settings.GetProvider(settings.ProviderId).BaseUrl = baseUrlArg;
        if (o.TryGetValue("model", out var modelArg)) settings.GetProvider(settings.ProviderId).Model = modelArg;
        if (o.TryGetValue("api-key", out var keyArg)) settings.GetProvider(settings.ProviderId).ApiKey = keyArg;
        if (o.TryGetValue("batch", out var batchArg) && int.TryParse(batchArg, out var batchv))
            settings.BatchOverride = Math.Clamp(batchv, 1, 200);
        if (o.TryGetValue("concurrency", out var ccArg) && int.TryParse(ccArg, out var ccv))
            settings.Concurrency = Math.Clamp(ccv, 1, 32);
        if (o.TryGetValue("max-chars", out var mchArg) && int.TryParse(mchArg, out var mchv))
            settings.GetProvider(settings.ProviderId).MaxCharsPerRequest = Math.Clamp(mchv, 200, 48000);
        if (o.TryGetValue("max-tokens", out var mtArg) && int.TryParse(mtArg, out var mtv))
            settings.GetProvider(settings.ProviderId).MaxTokens = Math.Clamp(mtv, 64, 32768);
        if (o.ContainsKey("no-think")) settings.GetProvider(settings.ProviderId).DisableThinking = true;
        if (o.ContainsKey("no-cache")) settings.CacheEnabled = false;
        int limit = o.TryGetValue("limit", out var l) && int.TryParse(l, out var n) ? n : int.MaxValue;

        var glossary = new GlossaryStore();
        glossary.Load();
        var cache = new TranslationCache();
        cache.Load();

        var mapFiles = new List<string>();
        if (o.TryGetValue("map", out var mapArg) && int.TryParse(mapArg, out var mapId))
        {
            int count = o.TryGetValue("next", out var nextArg) && int.TryParse(nextArg, out var nextCount) ? Math.Max(1, nextCount) : 1;
            var maps = GTBox.Core.Maps.MapCatalog.Load(game);
            foreach (var id in GTBox.Core.Maps.MapCatalog.Range(maps, mapId, count))
                mapFiles.Add(GTBox.Core.Maps.MapCatalog.FileNameOf(id));
            if (mapFiles.Count == 0) mapFiles.Add(GTBox.Core.Maps.MapCatalog.FileNameOf(mapId));
            Console.WriteLine($"地图范围：{string.Join(", ", mapFiles)}");
        }
        bool InMap(GTBox.Core.Models.Segment s) =>
            mapFiles.Count == 0 || mapFiles.Any(f => s.File.EndsWith(f, StringComparison.OrdinalIgnoreCase));

        // 只翻某种源语言（多语言混排的游戏用）
        var langCode = o.TryGetValue("lang", out var lc) ? lc : null;
        var wantLang = string.IsNullOrWhiteSpace(langCode) ? LangKind.Unknown : LangDetect.FromCode(langCode);
        bool InLang(Segment s) => string.IsNullOrWhiteSpace(langCode) || LangDetect.Detect(s.Original) == wantLang;
        if (!string.IsNullOrWhiteSpace(langCode))
            Console.WriteLine($"只翻 {LangDetect.NativeName(wantLang)}（--lang {langCode}）");

        var selected = project.Segments.Where(s => !s.Excluded && !s.HasTranslation && InMap(s) && InLang(s))
            .Take(limit).ToList();
        var selectedIds = selected.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        Console.WriteLine($"使用 {TranslationProviders.NameOf(settings.ProviderId)}，源 {settings.SourceLang} → {settings.TargetLang}，本次 {selected.Count} 条");

        var service = new TranslationService();
        var last = DateTime.Now;
        var progress = new Progress<TranslationProgress>(p =>
        {
            if ((DateTime.Now - last).TotalMilliseconds < 800 && p.Done < p.Total) return;
            last = DateTime.Now;
            Console.WriteLine($"  {p.Done}/{p.Total} 失败 {p.Failed}  {p.Message}");
        });
        try
        {
            service.RunAsync(project, settings, glossary, cache,
                    s => !s.Excluded && !s.HasTranslation && InMap(s) && InLang(s) &&
                         (limit == int.MaxValue || selectedIds.Contains(s.Id)),
                    progress, CancellationToken.None)
                .GetAwaiter().GetResult();
        }
        catch (ProjectSaveFailedException ex)
        {
            ProjectCliAccess.PrintSaveFailureHint(game.Id, ex.Message + "；请检查 data\\projects\\.conflicts\\。");
            return 2;
        }
        if (!ProjectStore.Save(project))
        {
            ProjectCliAccess.PrintSaveFailureHint(game.Id, "翻译结果保存失败或被外部版本冲突拒绝；磁盘未被覆盖，请检查 data\\projects\\.conflicts\\。");
            return 2;
        }
        Console.WriteLine($"完成：已翻译 {project.DoneCount}/{project.Total}，失败 {project.FailedCount}");
        return 0;
    }

    private static int Apply(Dictionary<string, string> o)
    {
        var r = Resolve(o);
        if (r is null) return 1;
        var (game, adapter) = r.Value;
        var project = ProjectStore.Load(game.Id);
        if (project is null) { Console.WriteLine("没有翻译项目。"); return 1; }
        if (o.TryGetValue("map", out var mapArg) && int.TryParse(mapArg, out var mapId))
        {
            var file = GTBox.Core.Maps.MapCatalog.FileNameOf(mapId);
            var filtered = new GTBox.Core.Models.TranslationProject
            {
                GameId = project.GameId, GameTitle = project.GameTitle, EngineId = project.EngineId,
                SourceLang = project.SourceLang, TargetLang = project.TargetLang, ProviderId = project.ProviderId,
                Segments = project.Segments.Where(s => s.File.EndsWith(file, StringComparison.OrdinalIgnoreCase)).ToList()
            };
            Console.WriteLine("只回写：" + file);
            project = filtered;
        }
        var metricStart = Stopwatch.GetTimestamp();
        PatchResult result;
        try
        {
            result = adapter.Apply(game, project, new PatchOptions { CreateBackup = !o.ContainsKey("no-backup") },
                new Progress<string>(m => Console.WriteLine("  " + m)), CancellationToken.None);
        }
        catch (Exception ex)
        {
            EmbedMetrics.TryRecordWriteback(false, game.Id, game.EngineId, EmbedMetrics.ElapsedMs(metricStart),
                filesChanged: 0, valuesChanged: 0, bytesWritten: 0,
                note: "apply-cli: " + ex.GetType().Name + ": " + ex.Message);
            throw;
        }
        EmbedMetrics.TryRecordWriteback(true, game.Id, game.EngineId, EmbedMetrics.ElapsedMs(metricStart),
            filesChanged: result.FilesChanged, valuesChanged: result.ValuesChanged,
            bytesWritten: EmbedMetrics.SumChangedFileBytes(game.RootDir, result.ChangedPaths),
            note: "apply-cli");
        Console.WriteLine(result.Summary);
        foreach (var w in result.Warnings.Take(20)) Console.WriteLine("  ! " + w);
        // Ren'Py：覆盖层没写成/未获允许/部分失败时不能再用 rc=0 假装成功。
        if (adapter is GTBox.Core.Engines.RenpyAdapter renpy && renpy.LastPatchFailed) return 2;
        return 0;
    }

    private static int Restore(Dictionary<string, string> o)
    {
        var r = Resolve(o);
        if (r is null) return 1;
        var (game, _) = r.Value;
        var svc = new BackupService();
        var list = svc.List(game.Id);
        if (list.Count == 0) { Console.WriteLine("没有备份。"); return 1; }
        var id = o.TryGetValue("backup", out var b) ? b : list[0].Id;
        var (ok, msg) = svc.Restore(game, id);
        Console.WriteLine(msg);
        return ok ? 0 : 1;
    }

    private static int Export(Dictionary<string, string> o)
    {
        var r = Resolve(o);
        if (r is null) return 1;
        var (game, _) = r.Value;
        var project = ProjectStore.Load(game.Id);
        if (project is null) { Console.WriteLine("没有翻译项目。"); return 1; }
        if (!o.TryGetValue("out", out var outPath)) { Console.WriteLine("缺少 --out"); return 1; }

        // 只导某一种源语言 / 只导未翻译
        IEnumerable<Segment> list = project.Segments;
        var filters = new List<string>();
        if (o.TryGetValue("lang", out var langCode) && !string.IsNullOrWhiteSpace(langCode))
        {
            var want = LangDetect.FromCode(langCode);
            list = list.Where(s => LangDetect.Detect(s.Original) == want);
            filters.Add("只导 " + LangDetect.NativeName(want));
        }
        if (o.ContainsKey("only-untranslated") || o.ContainsKey("untranslated"))
        {
            list = list.Where(s => !s.HasTranslation);
            filters.Add("只导未翻译");
        }
        var segments = list.ToList();
        if (segments.Count == 0) { Console.WriteLine("筛选后没有条目。"); return 1; }

        var glossary = new GlossaryStore();
        glossary.Load();
        var opt = new ExportOptions
        {
            ProtectControlCodes = o.ContainsKey("protect-codes"),
            WithGlossary = o.ContainsKey("with-glossary"),
            Glossary = glossary.Entries,
            GameId = game.Id,
            Language = project.SourceLang
        };
        if (o.ContainsKey("split-by-file"))
        {
            var split = PortableText.ExportSplit(project, outPath, opt, segments);
            Console.WriteLine($"已分片导出 {split.Files} 个文件、{split.Segments} 条到 {split.Directory}" +
                              (filters.Count > 0 ? "（" + string.Join("，", filters) + "）" : ""));
            Console.WriteLine("索引：" + split.IndexPath);
            return 0;
        }

        var n = PortableText.Export(project, outPath, opt, segments);
        Console.WriteLine($"已导出 {n} 条到 {outPath}" + (filters.Count > 0 ? "（" + string.Join("，", filters) + "）" : ""));
        if (opt.ProtectControlCodes)
        {
            var ext = Path.GetExtension(outPath).ToLowerInvariant();
            if (ext is ".json")
                Console.WriteLine("提示：.json 是「原文 → 译文」对照表、不带 id，所以**不做控制码保护**" +
                                  "（回填按原文匹配）。要保护控制码请用 .csv 或 .jsonl。");
            else
                Console.WriteLine("控制码已换成 ⟦G1⟧ 占位符，导入时自动还原。");
        }
        if (opt.WithGlossary) Console.WriteLine("术语表已随包导出：同名 .glossary.tsv（若术语表为空则不生成）");
        return 0;
    }

    private static int Import(Dictionary<string, string> o)
    {
        // 令牌格式错误一律 exit 2（不依赖 --game 是否能解析）；合法令牌在加载项目时精确匹配磁盘版本。
        var tokenState = OverwriteExternalOption.Parse(o, out _, out var tokenError);
        if (tokenState == OverwriteExternalParse.Invalid) { ProjectCliAccess.PrintTokenError(tokenError); return 2; }
        var r = Resolve(o);
        if (r is null) return 1;
        var (game, _) = r.Value;
        if (!ProjectCliAccess.TryLoad(o, game.Id, out var project, out var loadExit)) return loadExit;
        if (project is null) { Console.WriteLine("没有翻译项目。"); return 1; }
        if (!o.TryGetValue("in", out var inPath)) { Console.WriteLine("缺少 --in"); return 1; }
        var res = PortableText.Import(project, inPath);
        if (!ProjectStore.Save(project))
        {
            ProjectCliAccess.PrintSaveFailureHint(game.Id, "导入结果保存失败或被外部版本冲突拒绝；磁盘未被覆盖。");
            return 2;
        }
        Console.WriteLine("导入完成：" + res.Summary);
        if (res.Rejected > 0)
        {
            Console.Error.WriteLine($"错误：{res.Rejected} 条 runtime-template 译文占位符非法，已拒绝写入并保留旧译文/标Failed；" + GTBox.Core.Translation.TemplatePlaceholderGuard.InvalidMessage);
            return 2;
        }
        if (res.Updated == 0 && res.Matched == 0)
            Console.WriteLine("提示：一行都没匹配到。检查文件里的 id 或原文列是否和项目一致。");
        return 0;
    }
}

/// <summary>--overwrite-external 令牌解析结果：未提供 / 格式合法 / 格式非法。</summary>
public enum OverwriteExternalParse { Absent, Valid, Invalid }

/// <summary>已经过严格校验并规范化（哈希转大写）的期望版本令牌。</summary>
public readonly record struct OverwriteExternalToken(long Revision, string Hash);

/// <summary>
/// CLI 一次性期望版本令牌 --overwrite-external &lt;revision&gt;:&lt;64hex&gt; 的严格解析。
/// 绝不把裸参数（通用解析器补出的 "true"）当作真值；格式错误必须由调用方以 exit 2 拒绝。
/// </summary>
public static class OverwriteExternalOption
{
    public const string Name = "overwrite-external";
    public const string Usage = "--overwrite-external <revision>:<64位十六进制hash>";

    /// <summary>严格解析单个令牌文本：允许整体前后空白，只接受“非负十进制 long + 单个冒号 + 恰好 64 位十六进制”。</summary>
    public static bool TryParseValue(string? raw, out long revision, out string hash, out string error)
    {
        revision = 0; hash = ""; error = "";
        if (string.IsNullOrWhiteSpace(raw)) { error = "令牌为空（缺少 <revision>:<64位hex>）"; return false; }
        var text = raw.Trim();
        var colon = text.IndexOf(':');
        if (colon < 0) { error = "令牌缺少冒号，应为 <revision>:<64位hex>"; return false; }
        if (text.IndexOf(':', colon + 1) >= 0) { error = "令牌只能包含一个冒号"; return false; }
        var revPart = text[..colon];
        var hashPart = text[(colon + 1)..];
        if (revPart.Length == 0) { error = "缺少 revision"; return false; }
        foreach (var ch in revPart)
            if (ch is < '0' or > '9') { error = "revision 必须是非负十进制整数"; return false; }
        if (!long.TryParse(revPart, NumberStyles.None, CultureInfo.InvariantCulture, out revision))
        { error = "revision 超出 long 范围"; return false; }
        if (hashPart.Length != 64) { error = "hash 必须是恰好 64 位十六进制"; return false; }
        foreach (var ch in hashPart)
            if (!Uri.IsHexDigit(ch)) { error = "hash 必须是恰好 64 位十六进制"; return false; }
        hash = hashPart.ToUpperInvariant();
        return true;
    }

    public static OverwriteExternalParse Parse(IReadOnlyDictionary<string, string> options, out OverwriteExternalToken token, out string error)
    {
        token = default; error = "";
        // 通用参数解析器只认 --key value；若用户写了 --overwrite-external=... 会被当成一个未知 flag 静默忽略，
        // 这里显式识别并报错，避免“以为给了令牌其实走了普通 Load”的误解。
        foreach (var key in options.Keys)
        {
            if (key.StartsWith(Name + "=", StringComparison.OrdinalIgnoreCase))
            {
                error = "不支持 --overwrite-external=<令牌> 写法，请用空格分隔：" + Usage;
                return OverwriteExternalParse.Invalid;
            }
        }
        if (!options.TryGetValue(Name, out var raw)) return OverwriteExternalParse.Absent;
        if (!TryParseValue(raw, out var revision, out var hash, out error)) return OverwriteExternalParse.Invalid;
        token = new OverwriteExternalToken(revision, hash);
        return OverwriteExternalParse.Valid;
    }
}

/// <summary>
/// CLI 带写操作命令共用的项目加载/失败提示入口：
/// 未给 --overwrite-external 时仍是普通 ProjectStore.Load（fail-closed）；
/// 给了合法令牌时才走 ProjectStore.LoadExactVersion 一次性精确匹配；格式非法或不匹配均 exit 2。
/// 加载成功后返回的仍是普通 TranslationProject，后续保存继续走普通基线/租约 Guard。
/// </summary>
public static class ProjectCliAccess
{
    /// <summary>
    /// 让独立格式/运行时命令（xunity / renpyoverlay / godotoverlay 等）与 extract/translate 共用同一套新 .gtbproj 路由：
    /// 注册真实游戏根目录、激活 GameStorage、按 ResolveActive 绑定 AutoUse/Remembered/External；
    /// 非交互遇到多份有效工程或损坏工程时拒绝并打印原因（绝不挑最新/不覆盖）。legacy 未迁移项目保持旧路径并警告。
    /// </summary>
    public static bool TryBindProject(GameEntry game, string? targetLang = null)
    {
        ProjectStore.RegisterGame(game, targetLang);
        GameStorage.SetActiveGame(game.Id, game.RootDir);
        var resolved = ProjectFileService.ResolveActive(game);
        switch (resolved.State)
        {
            case ProjectResolveState.AutoUse:
            case ProjectResolveState.UseRemembered:
            case ProjectResolveState.UseExternal:
                ProjectStore.SetActiveProjectPath(game.Id, resolved.Path);
                return true;
            case ProjectResolveState.NeedsChoice:
                Console.WriteLine("✗ 游戏目录有多份有效 .gtbproj 翻译工程；非交互 CLI 不会自动选择或挑最新。请先移走多余工程/用 GTBox 选择记住后重试：");
                foreach (var c in resolved.Candidates)
                    Console.WriteLine($"  · {c.Path}  （{c.Language} · 已译 {c.Done}/{c.Total} · 修改 {c.ModifiedAt.ToLocalTime():yyyy-MM-dd HH:mm}）");
                return false;
            case ProjectResolveState.Corrupt:
                Console.WriteLine("✗ 游戏目录的 .gtbproj 翻译工程损坏/格式无效（原文件保留，未加载）：");
                foreach (var c in resolved.AllCandidates.Where(c => !c.Valid))
                    Console.WriteLine($"  · {c.Path}：{c.Error}");
                return false;
            default:
                var legacy = Path.Combine(AppPaths.ProjectsDir, game.Id + ".project.json");
                if (File.Exists(legacy))
                {
                    // 未迁移旧工程：本次保持 legacy 读取/写入并警告，避免 CLI 旧流程丢失项目；不自动迁移。
                    ProjectStore.UnregisterGameRoot(game.Id);
                    Console.WriteLine("警告：该游戏尚未迁移旧翻译工程，本次暂用旧路径（建议在 GTBox 确认迁移生成游戏目录 .gtbproj）：" + legacy);
                }
                return true;
        }
    }

    public static void PrintTokenError(string error)
    {
        Console.WriteLine("✗ --overwrite-external 令牌格式非法：" + error);
        Console.WriteLine("  用法：" + OverwriteExternalOption.Usage);
        Console.WriteLine("  未提供该参数时保持普通加载；提供时仅当磁盘 Revision 与规范化哈希同时匹配才加载，不会强制覆盖后续冲突。");
    }

    public static bool TryLoad(IReadOnlyDictionary<string, string> options, string gameId, out TranslationProject? project, out int exitCode)
    {
        project = null; exitCode = 0;
        var parsed = OverwriteExternalOption.Parse(options, out var token, out var error);
        if (parsed == OverwriteExternalParse.Invalid)
        {
            PrintTokenError(error);
            exitCode = 2;
            return false;
        }
        if (parsed == OverwriteExternalParse.Absent)
        {
            project = ProjectStore.Load(gameId);
            return true;
        }

        var result = ProjectStore.LoadExactVersion(gameId, token.Revision, token.Hash);
        if (!result.Ok)
        {
            Console.WriteLine("✗ 未按 --overwrite-external 令牌加载项目：" + result.Message);
            if (result.DiskHash is not null)
            {
                Console.WriteLine($"  当前磁盘版本：r{result.DiskRevision}:{result.DiskHash}");
                if (result.Status is ProjectExactLoadStatus.RevisionMismatch or ProjectExactLoadStatus.HashMismatch)
                    Console.WriteLine($"  确认要针对当前磁盘版本重试，请使用：--overwrite-external {result.DiskRevision}:{result.DiskHash}");
                else
                    Console.WriteLine("  当前磁盘版本无法用该令牌重试加载；请先检查/修复项目文件，原文件未被本次操作改写。");
            }
            else if (result.Status == ProjectExactLoadStatus.Corrupt)
            {
                Console.WriteLine("  当前项目文件已损坏或 Revision 非法，无法生成可重试令牌；原文件保留，本次未加载也未写盘。");
            }
            else if (result.Status == ProjectExactLoadStatus.NotFound)
            {
                Console.WriteLine("  当前没有可匹配的项目文件；请先运行 extract 创建项目（新建项目不需要该参数）。");
            }
            else
            {
                Console.WriteLine("  未能读取当前磁盘版本；原文件未被本次操作改写。");
            }
            exitCode = 2;
            return false;
        }
        project = result.Project;
        return true;
    }

    /// <summary>保存失败/冲突时打印可重试提示：从磁盘只读取得当前 r{rev}:{hash}，并给出一次性令牌参数。</summary>
    public static void PrintSaveFailureHint(string gameId, string failureText)
    {
        Console.WriteLine("✗ " + failureText);
        var disk = ProjectStore.ReadDiskVersion(gameId);
        if (disk.Readable && disk.Hash is not null)
        {
            Console.WriteLine($"  当前磁盘版本：r{disk.Revision}:{disk.Hash}");
            Console.WriteLine($"  确认要以本次结果覆盖该版本，请重试并在原命令后加：--overwrite-external {disk.Revision}:{disk.Hash}");
        }
        else if (disk.Exists)
        {
            Console.WriteLine("  当前项目文件损坏或 Revision 非法，无法生成 --overwrite-external 令牌；磁盘未被覆盖。");
        }
        else
        {
            Console.WriteLine("  未能读取当前磁盘版本（项目文件不存在、无法访问或被其他进程锁定），无法生成 --overwrite-external 令牌；磁盘未被覆盖。");
        }
    }
}
