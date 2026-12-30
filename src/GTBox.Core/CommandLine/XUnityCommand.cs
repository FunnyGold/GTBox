using System.IO;
using System.Diagnostics;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.Core.CommandLine;

/// <summary>XUnity.AutoTranslator 译文表的导出 / 导入（Unity 游戏运行时汉化用）。</summary>
public static class XUnityCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        // --install 不要求 --game 之外的东西，且要在参数检查之前处理（否则只显示旧帮助）
        if (o.ContainsKey("prepare")) return XUnityInstallCommand.RunPrepare(args);
        if (o.ContainsKey("rollback")) return XUnityInstallCommand.RunRollback(args);
        if (o.ContainsKey("uninstall")) return XUnityInstallCommand.RunUninstall(args);
        if (o.ContainsKey("health")) return XUnityInstallCommand.RunHealth(args);
        if (o.ContainsKey("install")) return XUnityInstallCommand.Run(args);

        // 一次性期望版本令牌：格式非法在任何加载/写盘前 exit 2；裸参数不能被通用解析器当成 true。
        var tokenState = OverwriteExternalOption.Parse(o, out _, out var tokenError);
        if (tokenState == OverwriteExternalParse.Invalid) { ProjectCliAccess.PrintTokenError(tokenError); return 2; }

        if (!o.TryGetValue("game", out var gamePath) || string.IsNullOrWhiteSpace(gamePath))
        {
            Console.WriteLine("用法：");
            Console.WriteLine("  xunity --install --game <游戏目录> [--port 8731]     一键装 BepInEx + XUnity 并写好配置");
            Console.WriteLine("  xunity --prepare --game <游戏目录> [--from <BepInEx目录>] [--port 8731] [--tmp-cjk-font auto|none|<路径>]");
            Console.WriteLine("                                                        一键准备：事务安装/配置（失败回滚）→ 导出项目译文 → 健康检查");
            Console.WriteLine("  xunity --check   --game <游戏目录>                    看环境（装没装、译文该放哪）");
            Console.WriteLine("  xunity --health  --game <游戏目录>                    只读健康检查（Doorstop/BepInEx 版本/XUnity 插件/TMP/备份）");
            Console.WriteLine("  xunity --rollback --game <游戏目录> [--backup latest|<目录>]  回滚最近/指定安装备份（备份在游戏内 _gtbox_backup）");
            Console.WriteLine("  xunity --uninstall --game <游戏目录>                  卸载（有备份则回滚，否则删除安装项）");
            Console.WriteLine("  xunity --export  --game <游戏目录> --export auto      导出译文表到游戏内 BepInEx\\Translation\\<语言>");
            Console.WriteLine("                   --export <目录>                       或导出到指定目录");
            Console.WriteLine("  xunity --import  --game <游戏目录> --import <目录>    导入 XUnity 已有的译文");
            Console.WriteLine("                   --import auto                         从游戏内 BepInEx\\Translation\\<语言> 导入");
            Console.WriteLine("  xunity --sync    --game <游戏目录>                    补漏同步：导入运行时缓存回填项目 → 清理占位并重新导出");
            Console.WriteLine("  xunity --play    --game <游戏目录> [--port 8731]      一键启动：本地后端 + 启动游戏；游戏退出后自动停后端（需先 --prepare）");
            Console.WriteLine();
            Console.WriteLine("运行时翻译还要起后端：GTBox.exe --cli xunity-serve --game <游戏> [--port 8731]");
            return 1;
        }

        // 和 CLI 其它动词一样：目录 → 找主 exe → 识别引擎
        var probe = gamePath;
        if (Directory.Exists(probe))
        {
            var exes = GTBox.Core.Engines.EngineDetector.FindCandidateExes(probe);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + probe); return 1; }
            probe = exes[0];
        }
        if (!File.Exists(probe)) { Console.WriteLine("找不到文件：" + probe); return 1; }

        var det = GTBox.Core.Engines.EngineDetector.Detect(probe);
        var game = new GTBox.Core.Models.GameEntry
        {
            Id = GTBox.Core.Storage.LibraryStore.ComputeId(probe),
            ExePath = det.ExePath, RootDir = det.RootDir,
            EngineId = det.EngineId, EngineName = det.EngineName, Title = det.Title
        };
        // --check/export/import 都按项目工作：CLI extract 写游戏根 .gtbproj，必须先绑定新路由再 Load。
        if (!ProjectCliAccess.TryBindProject(game, o.GetValueOrDefault("to"))) return 2;
        if (game.EngineId != "unity")
        {
            // --check 是只读体检，给别的引擎跑只会输出一堆"没找到 *_Data / 没装 BepInEx"的噪音，
            // 还会把 Godot 游戏显示成"Unity 游戏"（实测踩到）。这里直接说清该用哪个工具。
            if (o.ContainsKey("check"))
            {
                Console.WriteLine($"✗ 这个游戏是 {game.EngineName}（{game.EngineId}），XUnity 只适用于 Unity。");
                var engine = (game.EngineId ?? "").ToLowerInvariant();
                Console.WriteLine(engine switch
                {
                    "godot" => "  Godot 请用：godotoverlay --game <游戏> --check（覆盖包）",
                    "renpy" => "  Ren'Py 请用：renpyoverlay --game <游戏> --check（官方 translate 覆盖层）",
                    "mv" or "mz" => "  该引擎直接用宿主注入：GTBox 里点「运行」，不需要 XUnity",
                    "kirikiri" or "vxace" or "vx" or "xp" or "wolf" or "bsscript" or "tyrano"
                        => "  该引擎走「提取 → 翻译 → 写回」，不需要 XUnity",
                    _ => "  其它引擎请用「提取 → 翻译 → 写回/宿主注入」"
                });
                return 1;
            }
            Console.WriteLine($"提示：这个游戏识别为 {game.EngineName}，XUnity 只对 Unity 游戏有意义；仍按你的要求继续。");
        }

        // --install / --check 要在"项目是否存在"之前处理：没提取过也要能装/看环境
        if (o.ContainsKey("check")) return Check(game, o);

        if (!ProjectCliAccess.TryLoad(o, game.Id, out var project, out var loadExit)) return loadExit;
        if (project is null || project.Segments.Count == 0)
        {
            Console.WriteLine("还没有项目：先跑一次 extract。");
            return 1;
        }

        if (o.TryGetValue("export", out var exportDir))
        {
            // export=auto / default：直接写进游戏的 BepInEx\Translation\<语言>（XUnity 就读这里）
            if (exportDir.Equals("auto", StringComparison.OrdinalIgnoreCase) ||
                exportDir.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                // 目录名必须和 AutoTranslatorConfig.ini 里的 [General] Language 一致，
                // 否则 XUnity 读不到（它按 Language 去找 Translation\<Language>\Text）。
                exportDir = ResolveGameTranslationDir(game.RootDir, project.TargetLang);
                Console.WriteLine("导出到游戏内的 XUnity 译文目录：" + exportDir);
            }
            var (count, path) = UnityXUnity.Export(project, exportDir);
            Console.WriteLine($"已导出 {count} 条译文 → {path}");
            Console.WriteLine("把 Translation 目录放到 BepInEx\\Translation\\ 下（或游戏根目录\\Translation\\），重启游戏即可。");
            return count > 0 ? 0 : 2;
        }

        if (o.TryGetValue("import", out var importDir))
        {
            if (importDir.Equals("auto", StringComparison.OrdinalIgnoreCase) ||
                importDir.Equals("default", StringComparison.OrdinalIgnoreCase))
            {
                importDir = ResolveGameTranslationDir(game.RootDir, project.TargetLang);
                Console.WriteLine("从游戏内的 XUnity 译文目录导入：" + importDir);
            }
            var (matched, entries, files) = UnityXUnity.Import(project, importDir, out var added);
            if (!ProjectStore.Save(project))
            {
                ProjectCliAccess.PrintSaveFailureHint(game.Id, "保存失败或被外部版本冲突拒绝；本次导入未覆盖磁盘。");
                return 2;
            }
            Console.WriteLine($"读了 {files.Count} 个文件、{entries} 条缓存条目，匹配到已有 {matched} 条片段" +
                              (added > 0 ? $"，回填新增 {added} 条待译/缓存原文" : "") + "（已保存项目）。");
            return 0;
        }

        // T4-D（Round133）：运行时补漏闭环——把 XUnity 运行时缓存（含 _AutoGeneratedTranslations）导入回填项目，
        // 再清理「原文=原文」自缓存占位并重新导出当前已译条目。新回填的原文保持待译，由用户在 GTBox 里补译。
        if (o.ContainsKey("sync"))
        {
            var trDir = ResolveGameTranslationDir(game.RootDir, project.TargetLang);
            if (!Directory.Exists(trDir))
            {
                Console.WriteLine("还没有运行时译文目录：" + trDir + "（先运行一次游戏，或先 xunity --prepare）");
                return 1;
            }
            var (matched, entries, files) = UnityXUnity.Import(project, trDir, out var added);
            if (!ProjectStore.Save(project))
            {
                ProjectCliAccess.PrintSaveFailureHint(game.Id, "保存失败或被外部版本冲突拒绝；本次同步未覆盖磁盘。");
                return 2;
            }
            Console.WriteLine($"补漏同步：读入 {files.Count} 个文件、{entries} 条缓存条目，匹配 {matched} 条，回填新增 {added} 条（项目共 {project.Segments.Count} 条）。");
            var pending = project.Segments.Count(s => !s.Excluded && !s.HasTranslation);
            var (count, path) = UnityXUnity.Export(project, trDir);
            if (count > 0) Console.WriteLine($"已导出 {count} 条译文 → {path}");
            else Console.WriteLine("项目暂无已译条目可导出；导入/保存已完成。");
            if (pending > 0)
                Console.WriteLine($"还有 {pending} 条待译：在 GTBox 里补译并保存后，再运行 xunity --sync（或 --export auto）；自缓存占位已在导出时清理。");
            else
                Console.WriteLine("项目已无待译条目，运行时缓存已同步。");
            // Round139：--sync 的职责是“导入回填 + 保存项目 + 导出当前译文”；导出 0 条不算失败（0 条已译是合法状态），
            // 只要导入/保存/导出流程完成就返回 0（旧版在导出 0 条时返回 2，会让自动化把成功的 sync 误判失败）。
            return 0;
        }

        // T4-C（Round137）：一键启动中文化——本地后端 + 启动游戏 + 命中/未命中日志；游戏退出后自动停后端（Ctrl+C 只停监控/后端，不杀游戏）。
        if (o.ContainsKey("play")) return Play(game, project, o);

        Console.WriteLine("需要 --export <目录> 或 --import <目录>");
        return 1;
    }

    /// <summary>XUnity 安装是否就绪（BepInEx core + Doorstop 代理 + XUnity 插件）。</summary>
    public static bool HasInstalledXUnity(string gameRoot)
    {
        try
        {
            var bep = Path.Combine(gameRoot, "BepInEx");
            if (!Directory.Exists(bep)) return false;
            if (!File.Exists(Path.Combine(gameRoot, "winhttp.dll")) && !File.Exists(Path.Combine(gameRoot, "version.dll"))) return false;
            if (!File.Exists(Path.Combine(bep, "core", "BepInEx.Preloader.dll"))) return false;
            var plugins = Path.Combine(bep, "plugins");
            return Directory.Exists(plugins) && Directory.EnumerateFiles(plugins, "*XUnity*", SearchOption.AllDirectories).Any();
        }
        catch { return false; }
    }

    /// <summary>一键启动：起本地 XUnity 后端（端口默认取游戏 AutoTranslatorConfig.ini 的本地 Url）→ 启动游戏主 exe → 打印命中/未命中 → 游戏退出后自动停后端。</summary>
    public static int Play(GameEntry game, TranslationProject project, IReadOnlyDictionary<string, string> options)
    {
        if (!string.Equals(game.EngineId, "unity", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine($"✗ --play 只适用于 Unity 游戏（识别为 {game.EngineName}/{game.EngineId}）。");
            return 1;
        }
        if (!HasInstalledXUnity(game.RootDir))
        {
            Console.WriteLine("✗ 还没装好 BepInEx/XUnity：先运行 xunity --prepare --game \"" + game.RootDir + "\" … 再 xunity --play。");
            return 1;
        }
        if (!File.Exists(game.ExePath))
        {
            Console.WriteLine("✗ 找不到游戏主程序：" + game.ExePath);
            return 1;
        }
        var configuredPort = XUnityBackendServer.ReadConfiguredPort(game.RootDir);
        var port = configuredPort ?? 8731;
        if (options.TryGetValue("port", out var portText) && int.TryParse(portText, out var requested) && requested > 0 && requested < 65536)
            port = requested;
        if (configuredPort is not null && configuredPort.Value != port)
            Console.WriteLine($"注意：AutoTranslatorConfig.ini 里本地 Url 端口是 {configuredPort}，本次后端监听 {port}（不一致时 XUnity 可能连不上；如要改端口请同时用 --install/--prepare --port {port} 重写配置）。");

        using var server = new XUnityBackendServer { MissStatus = 200 };
        server.Load(project);
        if (!server.Start(port))
        {
            Console.WriteLine($"端口 {port} 起不来（可能已被占用）；请换一个：xunity --play --game \"{game.RootDir}\" --port {port + 1}");
            return 1;
        }
        var usable = project.Segments.Count(s => !s.Excluded && s.HasTranslation);
        Console.WriteLine($"项目：{project.GameTitle}（{project.Segments.Count} 条，可用译文 {usable} 条）");
        Console.WriteLine($"XUnity 后端已启动：{server.Url}");
        Console.WriteLine("启动游戏：" + game.ExePath);
        Process? proc;
        try
        {
            proc = Process.Start(new ProcessStartInfo
            {
                FileName = game.ExePath,
                WorkingDirectory = game.RootDir,
                UseShellExecute = false,
            });
        }
        catch (Exception ex)
        {
            Console.WriteLine("启动游戏失败：" + ex.Message);
            return 1;
        }
        if (proc is null)
        {
            Console.WriteLine("启动游戏失败（Process.Start 返回 null）");
            return 1;
        }
        Console.WriteLine($"游戏 PID={proc.Id}；游戏退出后自动停止后端。Ctrl+C 只停止监控/后端，不杀游戏。");
        var stopping = false;
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stopping = true; };
        long lastMisses = 0;
        void Drain()
        {
            while (server.TryTakeHit(out var h))
                Console.WriteLine($"  命中 {Shorten(h.source, 44)}  →  {Shorten(h.translated, 28)}   [{server.Hits}/{server.Misses}]");
            while (server.TryTakeMiss(out var mk))
                Console.WriteLine($"  未命中 {Shorten(mk, 44)}");
            if (server.Misses != lastMisses)
            {
                Console.WriteLine($"  未命中累计 {server.Misses}");
                lastMisses = server.Misses;
            }
        }
        try
        {
            while (!stopping && !proc.HasExited)
            {
                Thread.Sleep(500);
                Drain();
            }
            Drain();
            if (stopping)
            {
                Console.WriteLine("已停止监控并关闭后端（游戏保持运行）。");
                return 0;
            }
            try { proc.WaitForExit(5000); } catch { }
            var code = proc.HasExited ? proc.ExitCode : 0;
            Console.WriteLine($"游戏已退出（exit {code}）；后端已停止。命中 {server.Hits} 次，未命中 {server.Misses} 次。");
            return code;
        }
        finally
        {
            server.Dispose();
        }
    }

    private static string Shorten(string s, int max)
    {
        s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
        return s.Length <= max ? s : s[..max] + "…";
    }

    /// <summary>游戏内 XUnity 译文目录：BepInEx\Translation\&lt;Language&gt;（Language 取 AutoTranslatorConfig.ini，缺省用项目目标语言/zh）。</summary>
    public static string ResolveGameTranslationDir(string gameRoot, string? projectTargetLang)
    {
        var lang = ReadConfiguredLanguage(gameRoot)
                   ?? (string.IsNullOrWhiteSpace(projectTargetLang) ? "zh" : projectTargetLang!);
        return Path.Combine(gameRoot, "BepInEx", "Translation", lang);
    }

    /// <summary>读游戏里 AutoTranslatorConfig.ini 的 [General] Language；没有就返回 null。</summary>
    private static string? ReadConfiguredLanguage(string gameRoot)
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

    /// <summary>
    /// 检查 Unity 游戏能不能走 XUnity.AutoTranslator 路线（Unity 唯一不改包的中文化方式）。
    /// 只读：不动游戏任何文件。
    /// </summary>
    private static int Check(GTBox.Core.Models.GameEntry game, IReadOnlyDictionary<string, string>? options = null)
    {
        var root = game.RootDir;
        string? dataDir = null;
        try
        {
            dataDir = Directory.EnumerateDirectories(root, "*_Data", SearchOption.TopDirectoryOnly).FirstOrDefault();
        }
        catch { }

        var bep = Path.Combine(root, "BepInEx");
        var doorstop = Directory.EnumerateFiles(root, "winhttp.dll", SearchOption.TopDirectoryOnly).FirstOrDefault()
                       ?? Directory.EnumerateFiles(root, "version.dll", SearchOption.TopDirectoryOnly).FirstOrDefault();
        var plugins = Path.Combine(bep, "plugins");
        var xunity = Directory.Exists(plugins)
            ? Directory.EnumerateFiles(plugins, "*XUnity*", SearchOption.AllDirectories).FirstOrDefault()
            : null;

        Console.WriteLine($"Unity 游戏：{game.Title}");
        Console.WriteLine($"  目录：{root}");
        Console.WriteLine($"  数据目录：{dataDir ?? "没找到 *_Data"}");
        Console.WriteLine("  这是 Unity 游戏：GTBox 只能提取文本，**不能回写**；");
        Console.WriteLine("  要显示中文请走 XUnity.AutoTranslator（运行时替换，不改包）。");
        Console.WriteLine();
        Console.WriteLine("  ① BepInEx 注入框架：" +
            ((Directory.Exists(bep) || doorstop is not null) ? "已装" + (doorstop is not null ? $"，Doorstop={Path.GetFileName(doorstop)}" : "") : "没装"));
        Console.WriteLine("  ② XUnity.AutoTranslator：" + (xunity is not null ? "已装 " + Path.GetFileName(xunity) : "没装"));
        // TMP 中文字体 fallback（内嵌插件）只读状态：不写盘、不改变既有返回码。
        Console.WriteLine("     " + GTBox.Core.Engines.XUnityTmpCjkFont.DescribeStatus(root, File.Exists(Path.Combine(root, "GameAssembly.dll"))));

        var trBep = Path.Combine(bep, "Translation");
        var trRoot = Path.Combine(root, "Translation");
        var tr = Directory.Exists(trBep) ? trBep : Directory.Exists(trRoot) ? trRoot : trBep;
        Console.WriteLine("  ③ 译文表位置：" + tr + (Directory.Exists(tr) ? "" : "（不存在，装完 BepInEx 再创建）"));
        Console.WriteLine();

        if (!Directory.Exists(bep) || xunity is null)
        {
            Console.WriteLine("  下一步：");
            Console.WriteLine("    1) 装 BepInEx（Mono 用 BepInEx 5 x64；IL2CPP 用 BepInEx 6 + Doorstop）");
            Console.WriteLine("    2) 把 XUnity.AutoTranslator 解压到游戏根目录");
            Console.WriteLine("    3) GTBox 导出译文：xunity --game <游戏> --export <BepInEx\\Translation>");
            Console.WriteLine("    （GTBox 只生成译文表，不打包/不注入第三方 dll）");
            return 3;
        }

        GTBox.Core.Models.TranslationProject? project;
        if (options is not null)
        {
            // --check 只读；若提供了 --overwrite-external 也只做精确版本校验加载，绝不写盘。
            if (!ProjectCliAccess.TryLoad(options, game.Id, out project, out var checkExit)) return checkExit;
        }
        else project = ProjectStore.Load(game.Id);
        var done = project?.Segments.Count(sg => !string.IsNullOrWhiteSpace(sg.Translated)) ?? 0;
        Console.WriteLine($"  项目：{(project is null ? "还没提取" : $"{done}/{project.Segments.Count} 条已译")}");
        if (done > 0)
            Console.WriteLine($"  可以导出：xunity --game \"{root}\" --export \"{tr}\"");
        return 0;
    }
}
