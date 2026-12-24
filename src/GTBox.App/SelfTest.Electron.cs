using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Electron / ASAR：索引、读取、只提 game/**/*.json、跳过 i18n、重打包与写回。</summary>
    private static void TestElectronAsar()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-electron");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var resDir = Path.Combine(root, "resources");
            Directory.CreateDirectory(resDir);
            File.Copy(Path.Combine(FindFixture("GameAsar"), "resources", "app.asar"),
                Path.Combine(resDir, "app.asar"), true);

            var asarPath = Path.Combine(resDir, "app.asar");
            var archive = AsarArchive.Open(asarPath);
            Check("asar：读出索引", archive.Entries.Count == 5,
                $"{archive.Entries.Count} 个文件：" + string.Join("，", archive.Entries.Select(e => e.Name)));

            var testJson = archive.Entries.First(e => e.Name == "game/levels/test.json");
            var text = Encoding.UTF8.GetString(archive.ReadEntry(testJson));
            Check("asar：能读出条目内容", text.Contains("The lamp is turned down low"),
                text.Split('\n').FirstOrDefault() ?? "");

            var extracted = Path.Combine(AppPaths.DataDir, "selftest-electron-out");
            if (Directory.Exists(extracted)) Directory.Delete(extracted, true);
            var n = archive.ExtractTo(extracted, e => e.Name.StartsWith("game/"));
            Check("asar：解包到目录", n == 3 && File.Exists(Path.Combine(extracted, "game", "levels", "test.json")),
                $"解出 {n} 个文件");
            Directory.Delete(extracted, true);

            // ── 重打包：只替换一个 JSON，其它条目逐字节不动 ──
            var pkgBefore = Encoding.UTF8.GetString(archive.ReadEntry(archive.Entries.First(e => e.Name == "package.json")));
            var replaced = Encoding.UTF8.GetBytes(
                text.Replace("The lamp is turned down low.", "灯被调得很暗。"));
            var tmpRepack = Path.Combine(AppPaths.DataDir, "selftest-electron-repack.asar");
            archive.Repack(tmpRepack, new Dictionary<string, byte[]> { ["game/levels/test.json"] = replaced });

            var check = AsarArchive.Open(tmpRepack);
            var afterText = Encoding.UTF8.GetString(check.ReadEntry(check.Entries.First(e => e.Name == "game/levels/test.json")));
            var pkgAfter = Encoding.UTF8.GetString(check.ReadEntry(check.Entries.First(e => e.Name == "package.json")));
            Check("asar：重打包后条目数不变、内容已改",
                check.Entries.Count == archive.Entries.Count && afterText.Contains("灯被调得很暗"),
                $"{check.Entries.Count} 个条目，含新译文={afterText.Contains("灯被调得很暗")}");
            Check("asar：未替换的条目逐字节保留", pkgBefore == pkgAfter, $"package.json 长度 {pkgAfter.Length}");
            File.Delete(tmpRepack);

            // ── 识别 + 提取 ──
            var game = new GameEntry
            {
                Id = "selftest-electron", Title = "Asar", EngineId = "electron", EngineName = "Electron",
                ExePath = Path.Combine(root, "game.exe"), RootDir = root
            };
            var detected = EngineDetector.DetectInDirectory(root, game.ExePath);
            Check("asar：识别为 Electron", detected.EngineId == "electron",
                detected.EngineId + " / " + detected.Reason);

            var adapter = new ElectronAdapter();
            var result = adapter.Extract(game, new ExtractionOptions(), new Progress<string>(), default);
            var onlyGameJson = result.Segments.All(s => s.File.Contains("game/") && !s.File.Contains("i18n"));
            Check("asar：只提取 game/**/*.json（跳过 i18n 与 package.json）",
                result.FilesScanned == 2 && result.Segments.Count >= 5 && onlyGameJson,
                $"{result.FilesScanned} 个文件 → {result.Segments.Count} 条；样例：" +
                string.Join(" | ", result.Segments.Take(3).Select(s => s.Original)));
            Check("asar：可写回（CanPatch=true）", adapter.CanPatch, "CanPatch=" + adapter.CanPatch);

            // 模板字符串硬编码 UI（innerHTML 欢迎页/按钮短标签）：JsLiterals 跳过模板串，这里单独收。
            var sampleJs = "const xn=`0.38.2`;let a=(e)=>e;r.innerHTML=`<div style=\"color:#fff\">A GAME BY DEV · v${xn}</div>" +
                           "<div>Thank you for playing!<br>Sunmeadow Ranch is made by a solo developer. Every update,\\n and more.</div>" +
                           "<div>Follow the development on <b style=\"color:#ff7a5c\">Patreon</b> to see the updates.</div>`;" +
                           "a(`Support on Patreon`);a(`Continue`);const css=`display:flex;color:red`;";
            var tpl = ElectronAdapter.ExtractTemplateUiTexts(sampleJs, new ExtractionOptions());
            Check("Electron模板UI：提取innerHTML块文本与短按钮标签（Continue/Support）",
                tpl.Contains("Thank you for playing!") && tpl.Contains("Continue") && tpl.Contains("Support on Patreon") &&
                tpl.Any(t => t.StartsWith("Follow the development on Patreon to see")) &&
                tpl.Contains("A GAME BY DEV · v0.38.2"),
                string.Join(" | ", tpl));
            var dynTpl = ElectronAdapter.ExtractTemplateUiTexts("const s=`Hello ${who}, welcome home!`;const h=`<div>Hi ${who}</div>`;", new ExtractionOptions());
            Check("Electron模板UI：跳未解析插值/样式、内联标签并入整句",
                !tpl.Any(t => t.Contains("${xn}") || t.Contains("display:flex") || t.Contains("<b")) && dynTpl.Count == 0,
                $"{tpl.Count} 条");
            var attrTpl = ElectronAdapter.ExtractTemplateUiTexts(
                "const h=`<div id=\"app\">Welcome</div>`;const t=`Player ${id} joined`;const who=\"Guest\";const u=`Hello ${who}`;",
                new ExtractionOptions());
            Check("Electron模板UI：只折 JS 字符串常量，不把 HTML 属性 id=\"app\" 折进可见 ${id}",
                attrTpl.Contains("Welcome") && attrTpl.Contains("Hello Guest") &&
                !attrTpl.Any(t => t.Contains("Player app") || t.Contains("${id}")),
                string.Join(" | ", attrTpl));
            var lineCommentTpl = ElectronAdapter.ExtractTemplateUiTexts(
                "// const xn = \"0.0.0\";\nconst xn = \"0.38.2\"; r.innerHTML=`<div>A GAME v${xn}</div>`;",
                new ExtractionOptions());
            Check("Electron模板UI：行注释里的旧赋值不覆盖真实常量",
                lineCommentTpl.Contains("A GAME v0.38.2") && !lineCommentTpl.Any(t => t.Contains("v0.0.0")),
                string.Join(" | ", lineCommentTpl));
            var blockCommentTpl = ElectronAdapter.ExtractTemplateUiTexts(
                "/* var xn = '1.2.3'; */\nvar xn = '4.5.6'; r.innerHTML=`<div>Build v${xn}</div>`;",
                new ExtractionOptions());
            Check("Electron模板UI：块注释里的旧赋值不覆盖真实常量",
                blockCommentTpl.Contains("Build v4.5.6") && !blockCommentTpl.Any(t => t.Contains("v1.2.3")),
                string.Join(" | ", blockCommentTpl));
            var multilineTpl = ElectronAdapter.ExtractTemplateUiTexts(
                "const xn =\n  \"0.38.2\"; r.innerHTML=`<div>Build v${xn}</div>`;",
                new ExtractionOptions());
            Check("Electron模板UI：跨行赋值的字符串常量仍可折",
                multilineTpl.Contains("Build v0.38.2") && !multilineTpl.Any(t => t.Contains("${xn}")),
                string.Join(" | ", multilineTpl));
            var entityTpl = ElectronAdapter.ExtractTemplateUiTexts(
                "const x = `<div>Use &amp;lt;b&amp;gt; to make bold</div>`;const y = `<div>Use &lt;b&gt; now</div>`;",
                new ExtractionOptions());
            Check("Electron模板UI：HTML 实体只单次解码（&amp;lt;→&lt;，&lt;→<）",
                entityTpl.Contains("Use &lt;b&gt; to make bold") && entityTpl.Contains("Use <b> now") &&
                !entityTpl.Any(t => t.Contains("Use <b> to make bold")),
                string.Join(" | ", entityTpl));

            // ── 写回：备份 + 重打包 + 原子替换 ──
            var project = new TranslationProject
            {
                GameId = game.Id, GameTitle = game.Title, EngineId = "electron",
                SourceLang = "en", TargetLang = "zh-CN"
            };
            var seg = result.Segments.First(s => s.Original.Contains("lamp is turned down"));
            seg.Translated = "灯被调得很暗。";
            project.Segments.Add(seg);
            var keySeg = result.Segments.FirstOrDefault(s => s.Kind == "other");
            if (keySeg is not null) { keySeg.Translated = "别动这个键"; project.Segments.Add(keySeg); }

            var patch = adapter.Apply(game, project, new PatchOptions(), new Progress<string>(), default);
            var after = AsarArchive.Open(asarPath);
            var jsonNow = Encoding.UTF8.GetString(after.ReadEntry(after.Entries.First(e => e.Name == "game/levels/test.json")));
            var backupDir = Path.Combine(AppPaths.BackupsDir, game.Id);
            // 现在备份走 BackupService（manifest + files/），能在「备份」页看到、能一键还原
            var hasBackup = patch.BackupId is not null &&
                            File.Exists(Path.Combine(backupDir, patch.BackupId, "manifest.json")) &&
                            new BackupService().List(game.Id).Any(m => m.Id == patch.BackupId && m.Files.Count > 0);
            Check("asar：写回成功且游戏文件已更新",
                patch.FilesChanged == 1 && jsonNow.Contains("灯被调得很暗") && after.Entries.Count == 5,
                $"{patch.Summary}；含新译文={jsonNow.Contains("灯被调得很暗")}");
            Check("asar：写回前有备份", hasBackup && patch.BackupId is not null,
                "备份 " + patch.BackupId);
            Check("asar：写回后仍是合法 asar 且 i18n 未被改",
                after.Entries.Any(e => e.Name == "game/i18n/zh/levels/test.json"), "i18n 条目仍在");

            if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true);
            Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("asar：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
        TestElectronAttachDiscovery();
    }

    /// <summary>Round53：显式附加已运行 Electron 的纯解析/校验/所有权决策（不启动任何进程）。</summary>
    private static void TestElectronAttachDiscovery()
    {
        try
        {
            Check("Electron附加解析：--remote-debugging-port=9333/空格9444/大小写/引号/多次取最后；0/65536/负数/非法/无值/缺省→null",
                ElectronAttachDiscovery.ParseRemoteDebuggingPort("Game.exe --remote-debugging-port=9333 --user-data-dir=C:\\x") == 9333
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("\"C:\\G\\Game.exe\" --remote-debugging-port 9444") == 9444
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("--REMOTE-DEBUGGING-PORT=9555") == 9555
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("--remote-debugging-port=\"9666\"") == 9666
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("--remote-debugging-port=9222 --remote-debugging-port=9333") == 9333
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("--remote-debugging-port=9333 --remote-debugging-port=0") == null
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("--remote-debugging-port=0") == null
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("--remote-debugging-port=65536") == null
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("--remote-debugging-port=-1") == null
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("--remote-debugging-port=abc") == null
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("--remote-debugging-port --user-data-dir=x") == null
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("Game.exe --remote-debugging-port=9333 --remote-debugging-address=0.0.0.0") == 9333
                && ElectronAttachDiscovery.HasUnsafeDebugAddress("--remote-debugging-address=0.0.0.0")
                && !ElectronAttachDiscovery.HasUnsafeDebugAddress("--remote-debugging-address=127.0.0.1")
                && ElectronAttachDiscovery.ParseRemoteDebuggingPort("Game.exe --user-data-dir=x") == null, "parser matrix");
            var rows = new (int Pid, string? ExePath, string? CommandLine)[]
            {
                (11, @"C:\Games\App\Game.exe", "\"C:\\Games\\App\\Game.exe\" --remote-debugging-port=9333"),
                (12, @"C:\Games\App\Game.exe", "\"C:\\Games\\App\\Game.exe\" --type=renderer --remote-debugging-port=9333"),
                (13, @"C:\Games\Other\Game.exe", "\"C:\\Games\\Other\\Game.exe\" --remote-debugging-port=9222"),
                (14, @"c:\games\app\game.exe", "\"C:\\Games\\App\\Game.exe\" --user-data-dir=x"),
                (15, @"C:\Games\App\Game.exe", "\"C:\\Games\\App\\Game.exe\" --remote-debugging-port=0"),
                (16, @"C:\Games\App\Game.exe", "\"C:\\Games\\App\\Game.exe\" --remote-debugging-port 9444 --user-data-dir=y")
            };
            var got = ElectronAttachDiscovery.FilterSameExeWithPort(@"C:\Games\App\Game.exe", rows);
            Check("Electron附加候选筛选：只同exe全路径+非--type子进程+有效显式端口；其它exe/无端口/=0/子进程全跳过",
                got.Count == 2 && got.Any(g => g.Pid == 11 && g.Port == 9333) && got.Any(g => g.Pid == 16 && g.Port == 9444)
                && got.All(g => g.Pid != 12 && g.Pid != 13 && g.Pid != 14 && g.Pid != 15), $"候选={got.Count} [{string.Join(",", got.Select(g => g.Pid + ":" + g.Port))}]");
            var okFile = ElectronAttachDiscovery.IsValidAttachTarget(@"C:\Games\App", 9333,
                "file:///C:/Games/App/resources/app.asar/index.html", "ws://127.0.0.1:9333/devtools/page/ABC", out _);
            var okHttp = ElectronAttachDiscovery.IsValidAttachTarget(@"C:\Games\App", 9333,
                "http://127.0.0.1:5173/index.html", "ws://localhost:9333/devtools/page/ABC", out _);
            var okApp = ElectronAttachDiscovery.IsValidAttachTarget(@"C:\Games\App", 9333,
                "app://game/game.html?campaign=sunmeadow-ranch", "ws://127.0.0.1:9333/devtools/page/ABC", out _);
            var badWsHost = ElectronAttachDiscovery.IsValidAttachTarget(@"C:\Games\App", 9333,
                "file:///C:/Games/App/resources/app.asar/index.html", "ws://192.168.1.5:9333/devtools/page/ABC", out _);
            var badWsPort = ElectronAttachDiscovery.IsValidAttachTarget(@"C:\Games\App", 9333,
                "file:///C:/Games/App/resources/app.asar/index.html", "ws://127.0.0.1:9444/devtools/page/ABC", out _);
            var badPage = ElectronAttachDiscovery.IsValidAttachTarget(@"C:\Games\App", 9333,
                "file:///C:/Windows/win.ini", "ws://127.0.0.1:9333/devtools/page/ABC", out _);
            var badRemoteHttp = ElectronAttachDiscovery.IsValidAttachTarget(@"C:\Games\App", 9333,
                "https://example.com/", "ws://127.0.0.1:9333/devtools/page/ABC", out _);
            var badBlank = ElectronAttachDiscovery.IsValidAttachTarget(@"C:\Games\App", 9333,
                "about:blank", "ws://127.0.0.1:9333/devtools/page/ABC", out _);
            Check("Electron附加目标校验：本地ws端口+游戏目录file/loopback http/Electron app://通过；非loopback/错端口/目录外file/远程http/about拒绝；AdoptedExisting停止永不杀",
                okFile && okHttp && okApp && !badWsHost && !badWsPort && !badPage && !badRemoteHttp && !badBlank
                && !ElectronRuntimeSession.ShouldKillOnStop(true, true) && !ElectronRuntimeSession.ShouldKillOnStop(true, false)
                && ElectronRuntimeSession.ShouldKillOnStop(false, true) && !ElectronRuntimeSession.ShouldKillOnStop(false, false),
                $"file={okFile},http={okHttp},app={okApp},wsHost={badWsHost},wsPort={badWsPort},page={badPage},remote={badRemoteHttp},blank={badBlank}");
            var adoptFailCopy = ElectronOverlayCopy.CloseToolbarConfirm(adoptExisting: true, startFailed: true);
            var defaultCopy = ElectronOverlayCopy.CloseToolbarConfirmDefault;
            Check("Electron关闭工具栏确认：startFailed(adopt/normal)失败态=附加失败/未建立CDP/不会启动结束改动且不含游戏会继续运行；startFailed=false(adopt/normal)原文逐字不变",
                adoptFailCopy.Contains("附加失败") && adoptFailCopy.Contains("当前未建立 CDP 连接")
                && adoptFailCopy.Contains("不会启动、结束或改动任何游戏进程")
                && !adoptFailCopy.Contains("游戏会继续运行") && !adoptFailCopy.Contains("仅断开 CDP 连接")
                && ElectronOverlayCopy.CloseToolbarConfirm(true, false) == defaultCopy
                && ElectronOverlayCopy.CloseToolbarConfirm(false, false) == defaultCopy
                && ElectronOverlayCopy.CloseToolbarConfirm(false, true) == adoptFailCopy
                && ElectronOverlayCopy.CloseToolbarConfirm(true, true) == adoptFailCopy
                && defaultCopy == "关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。\n\n确定关闭悬浮工具栏吗？",
                adoptFailCopy.Replace("\n", " | "));
            var rowsDiag = new (int Pid, string? ExePath, string? CommandLine)[]
            {
                (21, @"C:\Games\App\Game.exe", "\"C:\\Games\\App\\Game.exe\" --remote-debugging-port=9222 --remote-debugging-address=0.0.0.0"),
                (22, @"C:\Games\App\Game.exe", "\"C:\\Games\\App\\Game.exe\" --remote-debugging-port=0"),
                (23, @"C:\Games\App\Game.exe", "\"C:\\Games\\App\\Game.exe\" --user-data-dir=x"),
                (24, @"C:\Games\App\Game.exe", "\"C:\\Games\\App\\Game.exe\" --type=renderer --remote-debugging-port=9222"),
                (25, @"C:\Other\Game.exe", "\"C:\\Other\\Game.exe\" --remote-debugging-port=9333")
            };
            var diag = ElectronAttachDiscovery.AnalyzeRows(@"C:\Games\App\Game.exe", rowsDiag);
            Check("Electron不可附加诊断：同exe计数=3（跳过子进程/它exe），unsafe地址=1、port0=1、候选=0；原因优先级unsafe>port0>无端口>未检测到且无端口原文保留",
                diag.SameExeCount == 3 && diag.UnsafeAddressCount == 1 && diag.InvalidPortZeroCount == 1 && diag.CandidateCount == 0
                && ElectronAttachDiscovery.HasRemoteDebuggingPortSwitch("--remote-debugging-port=0")
                && !ElectronAttachDiscovery.HasRemoteDebuggingPortSwitch("--user-data-dir=x")
                && ElectronAttachDiscovery.DiagnoseUnavailable(0, 3, 1, 1) == ElectronAttachUnavailable.UnsafeAddress
                && ElectronAttachDiscovery.DiagnoseUnavailable(0, 3, 0, 1) == ElectronAttachUnavailable.InvalidPort
                && ElectronAttachDiscovery.DiagnoseUnavailable(0, 3, 0, 0) == ElectronAttachUnavailable.NoPort
                && ElectronAttachDiscovery.DiagnoseUnavailable(0, 0, 0, 0) == ElectronAttachUnavailable.NoProcess
                && ElectronAttachDiscovery.DiagnoseUnavailable(1, 3, 1, 1) == ElectronAttachUnavailable.None,
                $"diag=same{diag.SameExeCount}/unsafe{diag.UnsafeAddressCount}/invalid{diag.InvalidPortZeroCount}/cand{diag.CandidateCount}");
        }
        catch (Exception ex) { Check("Electron附加解析：自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
