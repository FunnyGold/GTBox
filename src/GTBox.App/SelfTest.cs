using System.IO;
using System.Text;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>无界面自测：用临时构造的假游戏跑通“识别 → 提取 → 翻译 → 回写 → 备份 → 还原”。</summary>
public static partial class SelfTest
{
    private static readonly StringBuilder Report = new();
    private static int _pass, _fail;

    /// <summary>从 bin 目录往上找到仓库根，再定位 tests/fixtures/&lt;name&gt;。</summary>
    private static string FindFixture(string name)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && dir is not null; i++)
        {
            var candidate = Path.Combine(dir.FullName, "tests", "fixtures", name);
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return Path.Combine(AppContext.BaseDirectory, "tests", "fixtures", name);
    }

    /// <summary>
    /// 清掉上一次自测遗留的目录，避免"被中断过一次 → 之后每次自测都红"。
    /// 只清 data\ 与 backups\ 下名字以 <c>selftest-</c> / <c>test-</c> 开头的目录。
    ///
    /// **无条件清**（不加时间保护）：清扫发生在任何用例跑之前，此刻存在的
    /// selftest-* / test-* 目录只可能来自上一次自测（或被中断的那次），
    /// 所以清掉是安全的 —— 这样每次运行都从干净状态开始，计数类断言不会再被残留干扰。
    /// </summary>
    private static void SweepStaleTestDirs(bool quiet = false)
    {
        int removed = 0;
        var names = new List<string>();
        foreach (var dir in new[] { AppPaths.DataDir, AppPaths.BackupsDir })
        {
            if (!Directory.Exists(dir)) continue;
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    var name = Path.GetFileName(sub);
                    if (!name.StartsWith("selftest-", StringComparison.OrdinalIgnoreCase) &&
                        !name.StartsWith("test-", StringComparison.OrdinalIgnoreCase)) continue;
                    if (name.Equals("selftest-work", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        Directory.Delete(sub, true);
                        removed++;
                        names.Add(name);
                    }
                    catch { }
                }
            }
            catch { }
        }
        if (removed > 0)
            Report.AppendLine($"· 已清理 {removed} 个上次自测遗留的目录：" +
                              string.Join("、", names.Take(8)) + (names.Count > 8 ? " …" : ""));
    }

    /// <summary>
    /// 自测会创建大量临时游戏的翻译项目（data\projects\*.project.json），
    /// 以前每跑一次就留下几十个（实测攒了 137 个 DemoMv）。这里用"跑前快照 → 跑后删新增"来收口。
    /// </summary>
    private static HashSet<string> SnapshotProjectFiles()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "projects");
            if (Directory.Exists(dir))
                foreach (var f in Directory.EnumerateFiles(dir, "*.project.json")) set.Add(Path.GetFileName(f));
        }
        catch { }
        return set;
    }

    private static void CleanupNewProjectFiles(HashSet<string> before)
    {
        int removed = 0;
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "projects");
            if (!Directory.Exists(dir)) return;
            foreach (var f in Directory.EnumerateFiles(dir, "*.project.json"))
            {
                if (before.Contains(Path.GetFileName(f))) continue;
                try { File.Delete(f); removed++; } catch { }
            }
        }
        catch { }
        if (removed > 0) Report.AppendLine($"· 已清理本次自测新建的 {removed} 个项目文件");
    }

    public static int Run(string[] args)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "selftest-work");
        if (Directory.Exists(root)) Directory.Delete(root, true);
        Directory.CreateDirectory(root);

        Report.AppendLine("GTBox 自测  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        Report.AppendLine("工作目录：" + root);
        // 一次性卫生：清掉上次自测遗留的 selftest-* / test-* 目录（data 与 backups 两处）。
        // 以前这里写死只清 test-mv/mz/renpy/tyrano，别的用例（twine/wholepack/backup-*）留下的
        // manifest 与 blob 会一直堆着，甚至让"数个数"的用例计数断言出错（v1.84.0 就是这么挂的）。
        SweepStaleTestDirs();
        var projectSnapshot = SnapshotProjectFiles();
        var backupSnapshot = SnapshotBackupDirs();
        Report.AppendLine(new string('=', 72));

        try
        {
            TestMv(root);
            TestMz(root);
            TestRenpy(root);
            TestRenpyOverlayCombos();
            TestTyrano(root);
            TestRgss(root);
            TestFont(root);
            TestXp3(root);
            TestSave(root);
            TestRgssSave(root);
            TestCheat(root);
            TestContext(root);
            TestMapOnly(root);
            TestGlossarySuggest(root);
            TestGlossaryIoRetry(root);
            TestCommandRefresh();
            TestBusyLeases();
            TestTrialDemo();
            TestPatchPreview(root);
        TestRgssCheat(root);
        TestRgssFontFix();
            TestExternal(root);
            TestExternalVm(root);
            TestGodotPck(root);
            TestLocalServer();
            TestLangAndDuplicates();
            TestLangVm();
            TestAuditFixes(root);
            TestGlossaryFixes();
            TestGlossaryAdvanced();
            TestGlossaryReplace();
            TestControlCodes();
            TestGlossaryInspect();
            TestGlossaryTools();
            TestGlossaryScanFlow();
            TestGlossaryUx();
            TestGlossaryTabs();
            TestRpaArchive();
            TestRenpyArchiveExtract();
            TestElectronAsar();
            TestGodotPck();
            TestGodotNativeBuckets();
            TestGodotNativeStartupMapFile();
            TestGodotNativeMap();
            TestPortableRestoreKit();
            TestUnityBundle();
            TestRpycScanner();
            TestDataMigration();
            TestGlossaryAudit();
            TestGlossaryStep2();
            TestGlossaryCandidates();
            TestOverlay();
            TestOverlayI18n();
            TestTwine();
            TestTwineGuardV2();
            TestTwineMarkupGuard();
            TestBackupDedupe();
            TestBackupSafety();
            TestMzSpeakerAndScroll();
            TestRuntimeHost();
            TestImportDiagnostics();
            TestHiddenUpdateAndExtractGuard();
            TestBugfix1691();
            TestPerfAndEdges();
            TestThinkingAutoHeal();
            TestEngineDiagnostics();
            TestPortableExport();
            TestAuditRound2();
            TestWholePack();
            TestWholePackApply(root);
            TestProgressGranularity();
            TestPerfKnobs();
            TestUpdates();
            TestCovers(root);
            TestLan();
            TestPortableText(root);
            TestDetection(root);
            TestResidueScanner(root);
            TestTwineMarkup(root);
            TestBsscript(root);
            TestXUnity(root);
            TestXUnityTmpCjkFont(root);
            TestUnityLiterals(root);
            TestGodotI18n(root);
            TestInjectionScripts(root);
            TestRuntimeInjectionP0(root);
            TestNativeMemoryProduct();
        TestG1Bridge();
        TestG1BridgeTransport();
        TestG1OwnedJob();
        TestG1BridgeChild();
        TestBridgeTools();
        TestEmbedMetrics();
        TestFontProbe();
        TestFontLayout();
        TestFontFallbackFinder();
        TestRenpyExtbFallback();
        TestFontProbeJson();
        TestFontProbeGodotData();
        TestGodotScriptBridge();
        TestRenpyEmojiFallback();
        TestOcrCommandMatch();
        TestOcrCommandOut();
            TestMvSaveBridge();
            TestScanFolderRecursion();
            TestRenpyCheats(root);
            TestGenericTextFilter(root);
            TestGenericJsonTolerance(root);
            TestPackedDataWarning(root);
            TestFilePackProbe(root);
            TestGodotEncryptedPack(root);
            TestGodotOverlay(root);
            TestGodotOverlayGate();
            TestGodotPatchStats(root);
            TestGodotRunCopyGuard(root);
            TestOcr();
            TestXUnityExport();
            TestUnitySettings();
            TestRuntimePrep();
            TestPerGameCalibration();
            TestTranslationSanitizer();
            TestCleanPlanner();
            TestProjectBackup();
            TestRunModeChoices();
            TestProjectFiles();
            TestProjectSaveQueue();
            TestRuntimeHostPlanner(root);
            TestLzGuard(root);
            TestDesignAspect(root);
            TestGameLogTail(root);
            TestEmbedDisplay();
            TestTranslationTransfer();
            TestNaninovelEmptySettingsGuard(root);
            TestGodotGdcZstd();
            TestAssess();
            TestLibraryOps();
            TestLibraryTags();
            TestOwnLocaleSupport();
            TestG1EarlyInjector();
            TestG1Session();
            TestRgssG1CoreModels();
            TestRgssG1OutboundPipe();
            TestRgssG1Product();
            TestMemoryScanProduct();
            TestRgssProbeBuild();
            TestRgssAudit();
            TestRgssStateDigest();
            TestRgssAuditRobustness();
            TestProofread();
            TestElectronI18nRule();
            TestGodotI18nSource();
            TestTextFilterCoverage();
            TestResidueLangCoverage(root);
            TestPatchFailure(root);
            TestBackupRestore2();
            TestSaveBackup2();
            TestRpycPickle(root);
            TestRenpyOverlay(root);
            TestRenpyLanguageBlock(root);
            TestMvMzDedupe(root);
            TestMarshalFloat();
            TestHostOverlaySettings();
            TestMvMzMapProbe();
            TestMvMzMapAnalysis();
            TestMapEventClassifier();
            TestRgssMapProbe();
            TestRgssTeleportReached();
            TestMvMzModifier();
            TestRgssModifier();
            TestEngineBoundaryPreflight();
            TestTranslationUsage();
            TestCommandPaletteLogic();
            TestStorageRelocation();
            TestTemplateGuardPaths();
        }
        catch (Exception ex)
        {
            _fail++;
            Report.AppendLine("[异常] " + ex);
            Log.Error("自测异常：" + ex);
        }

        Report.AppendLine(new string('=', 72));
        Report.AppendLine($"结果：通过 {_pass} / {_pass + _fail}" + (_fail == 0 ? "  ✔ 全部通过" : $"  失败 {_fail}"));

        CleanupNewProjectFiles(projectSnapshot);
        CleanupNewBackupDirs(backupSnapshot);

        var text = Report.ToString();
        Console.WriteLine(text);
        // 跑完也清一遍：让磁盘上不留测试残渣（开头那遍保证"从干净状态开始"，这遍保证"不留垃圾"）
        SweepStaleTestDirs(quiet: true);
        try
        {
            Directory.CreateDirectory(AppPaths.LogsDir);
            var path = Path.Combine(AppPaths.LogsDir, $"selftest-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            File.WriteAllText(path, text, new UTF8Encoding(false));
            Console.WriteLine("日志：" + path);
        }
        catch { }
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "selftest.log"), text, new UTF8Encoding(false)); } catch { }
        return _fail == 0 ? 0 : 1;
    }

    private static HashSet<string> SnapshotBackupDirs()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (Directory.Exists(AppPaths.BackupsDir))
                foreach (var d in Directory.EnumerateDirectories(AppPaths.BackupsDir))
                    set.Add(Path.GetFileName(d));
        }
        catch { }
        return set;
    }

    /// <summary>删掉自测期间新产生的备份目录（夹具游戏 DemoMv 等不该在用户 data\backups 里留垃圾）。</summary>
    private static void CleanupNewBackupDirs(HashSet<string> before)
    {
        int removed = 0;
        try
        {
            if (!Directory.Exists(AppPaths.BackupsDir)) return;
            foreach (var d in Directory.EnumerateDirectories(AppPaths.BackupsDir))
            {
                var name = Path.GetFileName(d);
                if (before.Contains(name)) continue;
                try { Directory.Delete(d, true); removed++; } catch { }
            }
        }
        catch { }
        if (removed > 0) Log.Info($"自测清理：删除了 {removed} 个自测新建的备份目录");
    }


    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _pass++; Report.AppendLine($"[PASS] {name}" + (detail.Length > 0 ? "  — " + detail : "")); }
        else { _fail++; Report.AppendLine($"[FAIL] {name}" + (detail.Length > 0 ? "  — " + detail : "")); }
    }

    // ───────────────────────── MV ─────────────────────────

    private static void TestMv(string root)
    {
        var g = Path.Combine(root, "MvGame");
        var data = Path.Combine(g, "www", "data");
        var js = Path.Combine(g, "www", "js");
        var plugins = Path.Combine(js, "plugins");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(plugins);
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");
        File.WriteAllText(Path.Combine(js, "rpg_core.js"), "// rpg_core");
        File.WriteAllText(Path.Combine(js, "plugins.js"), "var $plugins = [" + Environment.NewLine + "];");

        WriteJson(Path.Combine(data, "System.json"), @"{
  ""gameTitle"": ""勇者の冒険"",
  ""currencyUnit"": ""ゴールド"",
  ""terms"": { ""basic"": [""レベル"", ""HP""], ""commands"": [""戦う"", ""逃げる""], ""params"": [""攻撃力""], ""messages"": [""%1は戦った！""] },
  ""armorTypes"": [{ ""name"": ""盾"" }],
  ""weaponTypes"": [{ ""name"": ""剣"" }],
  ""elements"": [{ ""name"": ""炎"" }],
  ""skillTypes"": [{ ""name"": ""魔法"" }],
  ""switches"": [""イベントスイッチ1""],
  ""variables"": [""変数1""]
}");
        WriteJson(Path.Combine(data, "Actors.json"), @"[null,{""name"":""アリス"",""nickname"":""アリス"",""profile"":""勇者である。"",""note"":""""}]");
        WriteJson(Path.Combine(data, "Items.json"), @"[null,{""name"":""やくそう"",""description"":""HPを50回復する。"",""note"":""""}]");
        WriteJson(Path.Combine(data, "Map001.json"), @"{
  ""displayName"": ""始まりの村"",
  ""events"": [
    { ""id"": 1, ""name"": ""村人"", ""pages"": [ { ""list"": [
      { ""code"": 101, ""parameters"": [""なし"",0,0,2] },
      { ""code"": 401, ""parameters"": [""こんにちは、旅の人。""] },
      { ""code"": 401, ""parameters"": [""この村は平和だ。""] },
      { ""code"": 401, ""parameters"": [""\\n<\\c[4]男>""] },
      { ""code"": 102, ""parameters"": [[""はい"",""いいえ""],0,0,2,0] },
      { ""code"": 108, ""parameters"": [""<Mini Label: 温室>""] },
      { ""code"": 122, ""parameters"": [5,5,0,4,""\""勇者の叫び\""""] },
      { ""code"": 0, ""parameters"": [] }
    ] } ] }
  ]
}");
        WriteJson(Path.Combine(data, "CommonEvents.json"), @"[{""id"":1,""name"":""共通イベント"",""list"":[{""code"":401,""parameters"":[""共通のテキスト""]},{""code"":0,""parameters"":[]}]}]");
        WriteJson(Path.Combine(data, "MapInfos.json"), @"[null,{""id"":1,""name"":""始まりの村"",""parentId"":0}]");

        var det = EngineDetector.Detect(Path.Combine(g, "Game.exe"));
        Check("MV 引擎识别", det.EngineId == "mv", det.Reason);

        var game = new GameEntry
        {
            Id = "test-mv", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "mv", EngineName = "RPG Maker MV", Title = "Test MV"
        };
        var adapter = EngineRegistry.Get("mv");
        var result = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("MV 文本提取", result.Segments.Count >= 10, result.Summary);
        Check("MV 对白提取", result.Segments.Any(s => s.Kind == "message" && s.Original.Contains("こんにちは")));
        Check("MV 选项提取", result.Segments.Any(s => s.Kind == "choice" && s.Original == "はい"));
        Check("MV 系统用语提取", result.Segments.Any(s => s.Locator == "terms.commands[0]"));
        // 提取完整性（1.82.1）：插件注释标签里的文案、变量里存的台词、控制码包着的正文都不能丢
        Check("MV 插件注释标签提取", result.Segments.Any(s => s.Original.Contains("温室")),
            result.Segments.FirstOrDefault(s => s.Original.Contains("温室"))?.Original ?? "未提取");
        Check("MV 变量台词提取（去掉 JS 引号）",
            result.Segments.Any(s => s.Original == "勇者の叫び" && s.Kind == "message"),
            result.Segments.FirstOrDefault(s => s.Original.Contains("勇者の叫び"))?.Original ?? "未提取");
        Check("MV 控制码包着的正文不被当纯控制码丢弃",
            result.Segments.Any(s => s.Original.Contains("\\c[4]") && s.Original.Contains("男")),
            result.Segments.FirstOrDefault(s => s.Original.Contains("\\c[4]"))?.Original ?? "未提取");

        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = "Test MV", EngineId = "mv",
            SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo", Segments = result.Segments
        };

        var settings = AppSettings.CreateDefault();
        settings.ProviderId = "echo";
        settings.Concurrency = 4;
        settings.CacheEnabled = false;
        var glossary = new GlossaryStore();
        glossary.Entries.Clear();
        var cache = new TranslationCache();
        var service = new TranslationService();
        service.RunAsync(project, settings, glossary, cache, s => !s.HasTranslation, null, CancellationToken.None)
            .GetAwaiter().GetResult();
        Check("MV 翻译（回显引擎）", project.DoneCount > 0, $"{project.DoneCount}/{project.Total}");

        var before = File.ReadAllText(Path.Combine(data, "Map001.json"));
        var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = true }, null, CancellationToken.None);
        Check("MV 回写", patch.FilesChanged >= 3 && patch.ValuesChanged > 5, patch.Summary);
        var after = File.ReadAllText(Path.Combine(data, "Map001.json"));
        Check("MV 回写内容正确", after.Contains("【译】こんにちは、旅の人。"));
        Check("MV 回写保留结构", after.Contains("\"code\"") && after.Contains("parameters"));
        // 变量里的台词写回后必须重新变成带引号的 JS 字符串字面量，否则游戏里 \V[N] 显示会出问题
        var quotedOk = after.Contains("\\\"【译】勇者の叫び\\\"");
        Check("MV 变量台词回写仍带 JS 引号", quotedOk, quotedOk ? "已写成 \"台词\" 形态" : "引号形态不对");
        Check("MV 插件注释标签回写", after.Contains("【译】<Mini Label: 温室>") || after.Contains("<Mini Label: 【译】温室>"),
            "标签值已随整串翻译");

        Check("MV 备份已创建", patch.BackupId is not null && Directory.Exists(Path.Combine(AppPaths.BackupsDir, game.Id, patch.BackupId!)) && new BackupService().List(game.Id).Count >= 1, patch.BackupId ?? "");

        var (ok, msg) = new BackupService().Restore(game, patch.BackupId!);
        var restored = File.ReadAllText(Path.Combine(data, "Map001.json"));
        Check("MV 还原备份", ok && restored == before, msg);

        // 运行时覆盖
        var overlay = (IRuntimeOverlay)adapter;
        var (iok, imsg) = overlay.InstallOverlay(game, project);
        Check("MV 运行时覆盖安装", iok &&
              File.Exists(Path.Combine(g, "www", "js", "plugins", "GTBoxTranslator.js")) &&
              File.Exists(Path.Combine(g, "www", "GTBoxTranslations.json")) &&
              File.ReadAllText(Path.Combine(g, "www", "js", "plugins.js")).Contains("GTBoxTranslator"), imsg);
        var (uok, umsg) = overlay.UninstallOverlay(game);
        Check("MV 运行时覆盖卸载", uok &&
              !File.Exists(Path.Combine(g, "www", "js", "plugins", "GTBoxTranslator.js")) &&
              !File.ReadAllText(Path.Combine(g, "www", "js", "plugins.js")).Contains("GTBoxTranslator"), umsg);

        // D：注入可用时「写插件」降级为备选——界面上会先劝一次，用户坚持才写文件
        var webRoot = Path.Combine(g, "www");
        var idxPath = Path.Combine(webRoot, "index.html");
        if (!File.Exists(idxPath)) File.WriteAllText(idxPath, "<!doctype html><html><body></body></html>");
        var hostPlan = GTBox.Core.Runtime.RuntimeHostPlanner.Plan(game);
        Check("D：MV 上「写插件」是备选（注入可用，写前先劝）",
            hostPlan.Supported, hostPlan.Reason);
    }

    // ───────────────────────── MZ ─────────────────────────

    private static void TestMz(string root)
    {
        var g = Path.Combine(root, "MzGame");
        var data = Path.Combine(g, "data");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(Path.Combine(g, "js"));
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");
        File.WriteAllText(Path.Combine(g, "js", "rmmz_core.js"), "// rmmz_core");
        WriteJson(Path.Combine(data, "System.json"), @"{""gameTitle"":""MZのゲーム"",""terms"":{""basic"":[""レベル""]}}");
        WriteJson(Path.Combine(data, "Map002.json"), @"{
  ""displayName"": ""街"",
  ""events"": [ { ""id"": 2, ""name"": ""商人"", ""pages"": [ { ""list"": [
      { ""code"": 401, ""parameters"": [""いらっしゃいませ。""] },
      { ""code"": 0, ""parameters"": [] } ] } ] } ]
}");

        var det = EngineDetector.Detect(Path.Combine(g, "Game.exe"));
        Check("MZ 引擎识别", det.EngineId == "mz", det.Reason);

        var game = new GameEntry { Id = "test-mz", ExePath = Path.Combine(g, "Game.exe"), RootDir = g, EngineId = "mz", EngineName = "RPG Maker MZ", Title = "Test MZ" };
        var adapter = EngineRegistry.Get("mz");
        var result = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("MZ 文本提取", result.Segments.Count >= 3, result.Summary);

        var project = new TranslationProject { GameId = game.Id, GameTitle = "Test MZ", EngineId = "mz", Segments = result.Segments };
        foreach (var s in project.Segments) s.Translated = "译:" + s.Original;
        var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        Check("MZ 回写", patch.ValuesChanged >= 3, patch.Summary);
        var text = File.ReadAllText(Path.Combine(data, "Map002.json"));
        Check("MZ 回写内容正确", text.Contains("译:いらっしゃいませ。"));
    }

    // ───────────────────────── Ren'Py ─────────────────────────

    private static void TestRenpy(string root)
    {
        var g = Path.Combine(root, "RenpyGame");
        var gameDir = Path.Combine(g, "game");
        Directory.CreateDirectory(gameDir);
        var script = Path.Combine(gameDir, "script.rpy");
        var original = string.Join("\n", new[]
        {
            "define e = Character(\"Eileen\")",
            "",
            "label start:",
            "    scene bg room",
            "    e \"こんにちは、よく来たね。\"",
            "    \"ここはどこ？\"",
            "    menu:",
            "        \"はい\":",
            "            jump next",
            "        \"いいえ\":",
            "            return",
            "",
            "label next:",
            "    e \"またね。\"",
            ""
        });
        File.WriteAllText(script, original, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(g, "game.exe"), "MZ");

        var det = EngineDetector.DetectInDirectory(g, Path.Combine(g, "game.exe"));
        Check("Ren'Py 引擎识别", det.EngineId == "renpy", det.Reason);

        var game = new GameEntry { Id = "test-renpy", ExePath = Path.Combine(g, "game.exe"), RootDir = g, EngineId = "renpy", EngineName = "Ren'Py", Title = "Test RenPy" };
        var adapter = EngineRegistry.Get("renpy");
        var result = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("Ren'Py 提取", result.Segments.Count == 5, $"提取 {result.Segments.Count} 条（期望 5）");
        Check("Ren'Py 不误抓 define", result.Segments.All(s => !s.Original.Contains("Eileen")));

        var project = new TranslationProject { GameId = game.Id, GameTitle = "Test RenPy", EngineId = "renpy", Segments = result.Segments };
        foreach (var s in project.Segments) s.Translated = "译:" + s.Original;
        var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = true }, null, CancellationToken.None);
        var patched = File.ReadAllText(script);
        var overlayPath = Path.Combine(gameDir, "gtbox_translations.rpy");
        var overlayText = File.Exists(overlayPath) ? File.ReadAllText(overlayPath) : "";
        Check("Ren'Py 回写：不改原始松散 .rpy（颜色/资源/语法零污染）", patched == original && File.Exists(overlayPath) && patch.FilesChanged == 1, patch.Summary);
        Check("Ren'Py 回写：生成 say_menu_text_filter 对白字典覆盖层", patch.ValuesChanged == 5 &&
            overlayText.Contains("config.say_menu_text_filter") &&
            overlayText.Contains("译:こんにちは、よく来たね。"), patch.Summary);
        Check("Ren'Py 回写：菜单选项保留在覆盖层（原文/译文成对）",
            overlayText.Contains("\"はい\": \"译:はい\"") && overlayText.Contains("\"いいえ\": \"译:いいえ\""), "菜单项进入字典");
        var (removedOk, removedMsg) = RenpyTranslationOverlay.Remove(game);
        Check("Ren'Py 还原：删除覆盖层后释放（原始脚本始终未改）",
            removedOk && !File.Exists(overlayPath) && File.ReadAllText(script) == original, removedMsg);

        // 新增回归：松散脚本里的颜色、资源路径、样式/transform/屏幕属性不得进项目或覆盖层；
        // 真实 say/menu 与 _()/__() 人类标签保留；对白走运行时字典、UI 走 translate strings。
        var ng = Path.Combine(root, "RenpyNoiseGame");
        var noiseGameDir = Path.Combine(ng, "game");
        Directory.CreateDirectory(noiseGameDir);
        var noiseScript = string.Join("\n", new[]
        {
            "screen demo():",
            "    vbox:",
            "        color \"#78ebff\"",
            "        add \"gui/logo.png\"",
            "        idle \"gui/button/idle_[prefix_]thumb.png\"",
            "        textbutton _(\"Back\") action Return()",
            "        text _(\"Save [slot]\") style \"button_text\"",
            "transform glow:",
            "    color \"#78ebff\"",
            "    xalign 0.5",
            "label start:",
            "    e \"Hello \\\"world\\\".\\nSecond line.\"",
            "    menu:",
            "        \"Yes\" if flag:",
            "            jump next",
            "label next:",
            "    return",
            ""
        });
        File.WriteAllText(Path.Combine(noiseGameDir, "script.rpy"), noiseScript, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(ng, "game.exe"), "MZ");
        var noiseEntry = new GameEntry { Id = "test-renpy-noise", ExePath = Path.Combine(ng, "game.exe"), RootDir = ng, EngineId = "renpy", EngineName = "Ren'Py", Title = "RenpyNoise" };
        var noiseExtract = adapter.Extract(noiseEntry, new ExtractionOptions(), null, CancellationToken.None);
        var noiseOriginals = noiseExtract.Segments.Select(s => s.Original).ToList();
        Check("Ren'Py 新过滤：只收 say/menu 与 _() UI，不收颜色/资源/样式属性",
            noiseExtract.Segments.Count == 4 &&
            noiseOriginals.Contains("Back") && noiseOriginals.Contains("Save [slot]") && noiseOriginals.Contains("Yes") &&
            noiseOriginals.Any(o => o.StartsWith("Hello ")) &&
            !noiseOriginals.Any(o => o.Contains("#78ebff") || o.Contains("gui/") || o.Contains("[prefix_]")),
            $"提取 {noiseExtract.Segments.Count} 条：" + string.Join(" | ", noiseOriginals));
        var noiseProject = new TranslationProject { GameId = noiseEntry.Id, GameTitle = "RenpyNoise", EngineId = "renpy", Segments = noiseExtract.Segments };
        foreach (var s in noiseProject.Segments) s.Translated = "译:" + s.Original;
        var noisePatch = adapter.Apply(noiseEntry, noiseProject, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        var noiseOverlay = Path.Combine(noiseGameDir, "gtbox_translations.rpy");
        var noiseOverlayText = File.Exists(noiseOverlay) ? File.ReadAllText(noiseOverlay) : "";
        Check("Ren'Py 新回写：松散脚本原样保留、只写覆盖层",
            File.ReadAllText(Path.Combine(noiseGameDir, "script.rpy")) == noiseScript && noisePatch.FilesChanged == 1 && noiseOverlayText.Length > 0,
            noisePatch.Summary);
        var noisePlan = RenpyTranslationOverlay.PlanForProject(noiseEntry, noiseProject);
        Check("Ren'Py 新覆盖层：对白/选项走 say_menu_text_filter、UI 走 strings，无噪声",
            noisePlan.SayEntries == 2 && noisePlan.StringEntries == 2 && noisePlan.SkippedInvalid == 0 &&
            noiseOverlayText.Contains("config.say_menu_text_filter") && noiseOverlayText.Contains("translate None strings:") &&
            !noiseOverlayText.Contains("#78ebff") && !noiseOverlayText.Contains("gui/logo.png") && !noiseOverlayText.Contains("[prefix_]"),
            $"say={noisePlan.SayEntries} strings={noisePlan.StringEntries}");
        // 旧项目里历史遗留的颜色/路径条目：回写阶段也要拒绝，不能靠重新提取才安全。
        var legacy = new TranslationProject
        {
            GameId = noiseEntry.Id, GameTitle = "Legacy", EngineId = "renpy",
            Segments = new List<Segment>
            {
                new() { Id = "legacy-color", File = "game/screens.rpy", Locator = "25", Original = "#78ebff", Translated = "【译】#78ebff", Kind = "message" },
                new() { Id = "legacy-path", File = "game/screens.rpy", Locator = "70", Original = "gui/slider/horizontal_[prefix_]thumb.png", Translated = "坏图", Kind = "message" },
            }
        };
        var legacyPlan = RenpyTranslationOverlay.PlanForProject(noiseEntry, legacy);
        Check("Ren'Py 旧项目防污染：历史颜色/路径条目在回写阶段也被拒绝", 
            legacyPlan.SayEntries == 0 && legacyPlan.StringEntries == 0 && legacyPlan.SkippedInvalid == 2 && legacyPlan.Content.Length == 0,
            $"invalid={legacyPlan.SkippedInvalid}");

        // 非 say 自定义 screen/名称屏：直接 text 常量与 renpy.input 提示进入 runtime 字典；拼接表达式/普通 say 不混入。
        var rtg = Path.Combine(root, "RenpyRuntimeGame");
        var rtDir = Path.Combine(rtg, "game");
        Directory.CreateDirectory(rtDir);
        var rtScript = string.Join("\n", new[]
        {
            "screen demo():",
            "    text \"Enabled!\" color \"#fff\"",
            "    text \"[x] \" + suffix",
            "label start:",
            "    $ n = renpy.input(\"Enter your name:\")",
            "    e \"Hello\"",
            ""
        });
        File.WriteAllText(Path.Combine(rtDir, "script.rpy"), rtScript, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(rtg, "game.exe"), "MZ");
        var rtEntry = new GameEntry { Id = "test-renpy-rt", ExePath = Path.Combine(rtg, "game.exe"), RootDir = rtg, EngineId = "renpy", EngineName = "Ren'Py", Title = "RenpyRuntime" };
        var rtExtract = adapter.Extract(rtEntry, new ExtractionOptions(), null, CancellationToken.None);
        var rtOriginals = rtExtract.Segments.Where(s => s.Kind == "runtime").Select(s => s.Original).ToList();
        Check("Ren'Py screen/input：直接 text 常量与 renpy.input 提示进 runtime，拼接不收",
            rtOriginals.Count == 2 && rtOriginals.Contains("Enabled!") && rtOriginals.Contains("Enter your name:"),
            "runtime=" + string.Join(" | ", rtOriginals));
        var rtProject = new TranslationProject { GameId = rtEntry.Id, GameTitle = "RenpyRuntime", EngineId = "renpy", Segments = rtExtract.Segments };
        foreach (var s in rtProject.Segments) s.Translated = "译:" + s.Original;
        var rtPlan = RenpyTranslationOverlay.PlanForProject(rtEntry, rtProject);
        Check("Ren'Py screen/input：runtime 进独立字典 + Text/renpy.input 钩子，不混入 say/strings",
            rtPlan.RuntimeEntries == 2 && rtPlan.SayEntries == 1 && rtPlan.StringEntries == 0 &&
            rtPlan.Content.Contains("_gtbox_rt_translations") && rtPlan.Content.Contains("_gtbox_text_init_rt") && rtPlan.Content.Contains("_gtbox_input_rt") &&
            !rtPlan.Content.Contains("[x] "),
            $"say={rtPlan.SayEntries} strings={rtPlan.StringEntries} runtime={rtPlan.RuntimeEntries}");

        // 游戏自带 tl/None 已注册的字符串不能重复声明（FromWifetoWench P0：Quit already exists）。
        var tlNone = Path.Combine(noiseGameDir, "tl", "None");
        Directory.CreateDirectory(tlNone);
        File.WriteAllText(Path.Combine(tlNone, "common.rpym"),
            "translate None strings:\n\n    old \"Back\"\n    new \"Back\"\n\n    old \"Save [slot]\"\n    new \"Save [slot]\"\n", new UTF8Encoding(false));
        var dupPlan = RenpyTranslationOverlay.PlanForProject(noiseEntry, noiseProject);
        Check("Ren'Py 覆盖层去重：游戏自带 tl\\None 已定义的 old 跳过，不重复注册",
            dupPlan.StringEntries == 0 && dupPlan.SkippedExisting == 2 && dupPlan.SayEntries == 2 && !dupPlan.Content.Contains("translate None strings:"),
            $"existing={dupPlan.SkippedExisting} strings={dupPlan.StringEntries} say={dupPlan.SayEntries}");
        // 归档 .rpa 内 .rpy 的对白：源码字面量先解码再进运行时字典（归档/翻译 ID 都不动）。
        var arcGame = new GameEntry { Id = "test-renpy-arc", RootDir = Path.Combine(root, "RenpyArcPlanGame"), ExePath = Path.Combine(root, "RenpyArcPlanGame", "g.exe") };
        var arcPlan = RenpyTranslationOverlay.PlanForProject(arcGame, new TranslationProject
        {
            GameId = arcGame.Id, GameTitle = "Arc", EngineId = "renpy",
            Segments = new List<Segment>
            {
                new() { Id = "a1", File = "scripts.rpa|script.rpy", Locator = "12", Original = "Hello \\\"world\\\".\\nSecond line.", Translated = "你好“世界”。\n第二行。", Kind = "message" },
                new() { Id = "a2", File = "scripts.rpa|script.rpy", Locator = "13", Original = "Quit\\nNow", Translated = "立即退出\n现在", Kind = "choice" },
            }
        });
        Check("Ren'Py 归档对白：归档内对白/选项写入运行时字典（不改 rpa、不依赖翻译 ID）",
            arcPlan.SayEntries == 2 && arcPlan.StringEntries == 0 &&
            arcPlan.Content.Contains("config.say_menu_text_filter") &&
            arcPlan.Content.Contains("你好“世界”。\\n第二行。") &&
            arcPlan.Content.Contains("\"Quit\\nNow\": \"立即退出\\n现在\""),
            $"say={arcPlan.SayEntries}");
    }

    // ───────────────────────── Tyrano ─────────────────────────

    private static void TestTyrano(string root)
    {
        var g = Path.Combine(root, "TyranoGame");
        var scenario = Path.Combine(g, "data", "scenario");
        Directory.CreateDirectory(scenario);
        var ks = Path.Combine(scenario, "first.ks");
        var original = string.Join("\n", new[]
        {
            "*start",
            "#アリス",
            "こんにちは[p]",
            "[l]",
            "[cm]",
            "さようなら[p]",
            ""
        });
        File.WriteAllText(ks, original, new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(g, "game.exe"), "MZ");

        var det = EngineDetector.DetectInDirectory(g, Path.Combine(g, "game.exe"));
        Check("Tyrano 引擎识别", det.EngineId == "tyrano", det.Reason);

        var game = new GameEntry { Id = "test-tyrano", ExePath = Path.Combine(g, "game.exe"), RootDir = g, EngineId = "tyrano", EngineName = "Tyrano", Title = "Test Tyrano" };
        var adapter = EngineRegistry.Get("tyrano");
        var result = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("Tyrano 提取", result.Segments.Count == 2, $"提取 {result.Segments.Count} 条（期望 2）");

        var project = new TranslationProject { GameId = game.Id, GameTitle = "Test Tyrano", EngineId = "tyrano", Segments = result.Segments };
        foreach (var s in project.Segments) s.Translated = "译:" + s.Original;
        var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        var patched = File.ReadAllText(ks);
        Check("Tyrano 回写并保留标签", patch.ValuesChanged == 2 && patched.Contains("译:こんにちは[p]"), patch.Summary);
    }

    // ───────────────────────── 导出/导入 ─────────────────────────

    private static void TestPortableText(string root)
    {
        var project = new TranslationProject
        {
            GameId = "pt", GameTitle = "Portable", EngineId = "mv",
            Segments = new List<Segment>
            {
                new() { Id = "a", File = "f.json", Locator = "p", Original = "原文A", Translated = "译文A" },
                new() { Id = "b", File = "f.json", Locator = "q", Original = "原文B", Translated = "" }
            }
        };
        var jsonPath = Path.Combine(root, "manual.json");
        var n = PortableText.ExportJson(project, jsonPath);
        Check("导出 JSON", n == 2 && File.Exists(jsonPath), $"{n} 条");

        var node = JsonNode.Parse(File.ReadAllText(jsonPath)) as JsonObject;
        node!["原文B"] = "手工译文B";
        File.WriteAllText(jsonPath, node.ToJsonString());
        var changed = PortableText.Import(project, jsonPath);
        Check("导入 JSON", changed.Updated == 1 && project.Segments[1].Translated == "手工译文B",
            changed.Summary);

        var csvPath = Path.Combine(root, "manual.csv");
        PortableText.ExportCsv(project, csvPath);
        var csv = File.ReadAllText(csvPath);
        var csvBytes = File.ReadAllBytes(csvPath);
        Check("导出 CSV（带 BOM）", csvBytes.Length > 3 && csvBytes[0] == 0xEF && csvBytes[1] == 0xBB && csvBytes[2] == 0xBF && csv.Contains("原文A"));
    }

    // ───────────────────────── 识别边界 ─────────────────────────

    private static void TestDetection(string root)
    {
        var empty = Path.Combine(root, "Empty");
        Directory.CreateDirectory(empty);
        File.WriteAllText(Path.Combine(empty, "Game.exe"), "MZ");
        var det = EngineDetector.DetectInDirectory(empty, Path.Combine(empty, "Game.exe"));
        Check("未知引擎不误判", det.EngineId == "generic" && det.Confidence < 60, det.Reason);

        var kirikiri = Path.Combine(root, "Kiri");
        Directory.CreateDirectory(kirikiri);
        File.WriteAllText(Path.Combine(kirikiri, "data.xp3"), "XP3");
        var det2 = EngineDetector.DetectInDirectory(kirikiri);
        Check("Kirikiri 识别", det2.EngineId == "kirikiri", det2.Reason);

        var wolf = Path.Combine(root, "Wolf");
        Directory.CreateDirectory(wolf);
        File.WriteAllText(Path.Combine(wolf, "Data.wolf"), "WOLF");
        var det3 = EngineDetector.DetectInDirectory(wolf);
        Check("WOLF 识别", det3.EngineId == "wolf", det3.Reason);

        // WOLF 补强（Ruins of Mist 结构）：Data\BasicData\ 下 WOLF 专有 .dat 组合；普通 Data 目录/单个孤证不误判。
        var wolfDat = Path.Combine(root, "WolfDatBasic");
        Directory.CreateDirectory(Path.Combine(wolfDat, "Data", "BasicData"));
        foreach (var n in new[] { "CDataBase.dat", "CommonEvent.dat", "DataBase.dat", "Game.dat" })
            File.WriteAllText(Path.Combine(wolfDat, "Data", "BasicData", n), "WOLF");
        var detWolfDat = EngineDetector.DetectInDirectory(wolfDat);
        Check("WOLF 识别：Data\\BasicData 下 WOLF 专有 .dat 组合（Ruins of Mist 结构）",
            detWolfDat.EngineId == "wolf" && detWolfDat.Reason.Contains("Data/BasicData") && detWolfDat.Reason.Contains("CDataBase.dat"),
            detWolfDat.Reason);

        var plainDataDir = Path.Combine(root, "PlainDataDir");
        Directory.CreateDirectory(Path.Combine(plainDataDir, "Data", "BasicData"));
        File.WriteAllText(Path.Combine(plainDataDir, "Data", "BasicData", "custom.dat"), "x");
        File.WriteAllText(Path.Combine(plainDataDir, "Data", "Actor.dat"), "x");
        File.WriteAllText(Path.Combine(plainDataDir, "Game.exe"), "EXE");
        var detPlainData = EngineDetector.DetectInDirectory(plainDataDir);
        Check("WOLF 不误判：普通 Data\\ 或非专有 .dat 仍归 generic/低置信",
            detPlainData.EngineId != "wolf" && detPlainData.EngineId == "generic", detPlainData.EngineId + "｜" + detPlainData.Reason);

        var oneWolfDat = Path.Combine(root, "OneWolfFile");
        Directory.CreateDirectory(Path.Combine(oneWolfDat, "Data", "BasicData"));
        File.WriteAllText(Path.Combine(oneWolfDat, "Data", "BasicData", "Game.dat"), "x");
        File.WriteAllText(Path.Combine(oneWolfDat, "Data", "BasicData", "custom.dat"), "x");
        var detOneWolf = EngineDetector.DetectInDirectory(oneWolfDat);
        Check("WOLF 不误判：Data\\BasicData 仅单个专有 .dat 孤证不认 WOLF",
            detOneWolf.EngineId != "wolf", detOneWolf.EngineId + "｜" + detOneWolf.Reason);

        // 认得出但暂不支持的引擎：要明确报名字，别静默落进「通用文本」让用户以为提取坏了
        var bishop = Path.Combine(root, "Bishop");
        Directory.CreateDirectory(Path.Combine(bishop, "GameData"));
        File.WriteAllText(Path.Combine(bishop, "Game.exe"), "EXE");
        File.WriteAllText(Path.Combine(bishop, "GameData", "data0.pack"), "PACK");
        var det4 = EngineDetector.DetectInDirectory(bishop);
        Check("BISHOP 引擎被点名（不再静默当通用文本）",
            det4.EngineName.Contains("BISHOP") && det4.Reason.Contains("不支持"), det4.EngineName + "｜" + det4.Reason);

        var pg = Path.Combine(root, "Pygame");
        Directory.CreateDirectory(Path.Combine(pg, "pygame"));
        File.WriteAllText(Path.Combine(pg, "Game.exe"), "EXE");
        File.WriteAllText(Path.Combine(pg, "python313.dll"), "DLL");
        var det5 = EngineDetector.DetectInDirectory(pg);
        Check("pygame 引擎被点名", det5.EngineName.Contains("pygame"), det5.EngineName);
    }

    private static void TestGenericTextFilter(string root)
    {
        var dir = Path.Combine(root, "GenericGuard");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        void W(string rel, string content)
        {
            var p = Path.Combine(dir, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllText(p, content, new UTF8Encoding(false));
        }
        // —— 噪声：日志/说明/许可/教程/模板/第三方库/DataTL/MTool/主题/名单/启动器元数据 ——
        W("data/bakinplayer_log.txt", "20:34:19 Find localization: ja / Supported languages: zh\n12:00:01 ERROR missing texture\n");
        W("data/翻译文件.json", "{\"ボス用_1\":\"头目用_1\"}");
        W("README.md", "# Read me\nHow to mod dialogue in\n");
        W("dialogue/story.md", "Hello there, traveler!\nStart Game\n");
        W("マニュアル.txt", "ゲームの遊び方\n...");
        W("ライセンス情報.txt", "ライセンス情報\n...");
        W("MTool挂载翻译文件&使用教程.txt", "MTool挂载说明\n");
        W("modingstarterpack/howto.txt", "How to mod dialogue in\n");
        W("pygame_gui/data/translations/fr.json", "{\"hello_world\":\"Bonjour le monde\"}");
        W("assets/ui/theme.json", "{\"background_color\":\"#FFFFFF\",\"accent\":\"#00CED1\",\"font_size\":24}");
        W("DataTL/dump/common/a.json", "{\"command\":\"アイテムを増減させます。\"}");
        W("dialogue/names.json", "{\"names\":[\"Olivia\",\"Charlotte\",\"Emma\"]}");
        W("templates/dialogue.json", "{\"intro\":[\"intro 1\",\"intro 2\"]}");
        W("steam_appid.txt", "464335");
        // —— 应保留：真正的对白 JSON、语言/UI 文本；混合文件里夹带颜色/数字/URL/路径/标识符/日志行 ——
        W("dialogue/scene.json", "{\"lines\":[\"Greetings, human! I cum in peace!\",\"Where are you going?\",\"こんにちは、冒険者！\"]}");
        W("language/lang_english.txt", "English (US)\nCREDITS\nThis game contains explicit content intended for adults only.\nFullscreen\nBGM\nVolume\nNEW LOVER\nX-Ray View\nAre you sure you want to quit?");
        W("ui/menu.txt", "Start Game\nContinue\nSettings");
        W("ui/mixed.txt", "#FFFFFF\n#00CED1\n#fff\n12345\n1.2.3\n1920x1080\nhttps://example.com/a\nC:\\Games\\foo\\bar.png\nassets/ui/background.png\nsnake_case_identifier\ncamelCaseIdentifier\nsome.namespace.value\npygame_gui\n[INFO] loading texture\nException: NullReferenceException\nCopyright (c) 2026 Example\nbgm_volume\nbtn12\n%s\nWelcome back, traveler!\nPress any key to continue.");

        var game = new GameEntry { Id = "test-generic-guard", RootDir = dir, ExePath = Path.Combine(dir, "Game.exe"), EngineId = "generic", EngineName = "通用文本", Title = "GenericGuard" };
        var res = new GenericAdapter().Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        var files = res.Segments.Select(s => s.File).Distinct().OrderBy(x => x).ToArray();
        Check("通用过滤：只保留 dialogue/scene.json、language、ui/menu、ui/mixed 共 4 个文件",
            files.SequenceEqual(new[] { "dialogue/scene.json", "language/lang_english.txt", "ui/menu.txt", "ui/mixed.txt" }),
            $"{res.Segments.Count} 条 / {res.Summary}｜{string.Join(",", files)}");
        Check("通用过滤：夹具提取 3+7+3+2=15 条且保留真实对白/UI（Greetings/Fullscreen/BGM/Welcome back）",
            res.Segments.Count == 15 && res.Segments.Any(s => s.Original == "Greetings, human! I cum in peace!") &&
            res.Segments.Any(s => s.Original == "Fullscreen") && res.Segments.Any(s => s.Original == "BGM") &&
            res.Segments.Any(s => s.Original == "Welcome back, traveler!"),
            $"{res.Segments.Count} 条：{string.Join(" | ", res.Segments.Select(s => s.Original).Take(20))}");
        var noiseLeaked = res.Segments.FirstOrDefault(s =>
            s.File.Contains("bakinplayer_log") || s.File.Contains("翻译文件") || s.File.Contains("names.json") ||
            s.File.Contains("theme.json") || s.File.Contains("pygame_gui") || s.File.Contains("templates/") ||
            s.Original.StartsWith("#") || s.Original.Contains("snake_case") || s.Original.Contains("camelCase") ||
            s.Original.Contains("example.com") || s.Original.Contains("bgm_volume") || s.Original == "12345" || s.Original == "1.2.3");
        Check("通用过滤：日志/说明/模板/第三方库/DataTL/MTool/颜色/纯数字/路径/标识符 全部未泄漏且给出有限支持提示",
            noiseLeaked is null && string.Join(" | ", res.Warnings).Contains("有限/非完整支持") && res.Summary.Contains("已跳过"),
            noiseLeaked?.Original ?? res.Summary);
        Check("通用过滤：.md 不再是通用扫描扩展名（不枚举、不产出条目、文案不虚报）",
            !GenericTextFilter.Extensions.Contains(".md") &&
            !GenericTextFilter.IsAllowedFile("dialogue/story.md") &&
            !files.Any(f => f.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) &&
            !string.Join(" | ", res.Warnings).Contains("MD") &&
            !EngineCatalog.Get("generic").Note.Contains("MD"),
            string.Join(",", GenericTextFilter.Extensions));

        var noiseDir = Path.Combine(root, "GenericNoiseOnly");
        if (Directory.Exists(noiseDir)) Directory.Delete(noiseDir, true);
        Directory.CreateDirectory(Path.Combine(noiseDir, "pygame_gui", "data"));
        Directory.CreateDirectory(Path.Combine(noiseDir, "data"));
        File.WriteAllText(Path.Combine(noiseDir, "data", "bakinplayer_log.txt"), "20:34:19 Find localization: ja\n");
        File.WriteAllText(Path.Combine(noiseDir, "README.txt"), "Read this manual before playing.\n");
        File.WriteAllText(Path.Combine(noiseDir, "pygame_gui", "data", "fr.json"), "{\"hello_world\":\"Bonjour le monde\"}");
        File.WriteAllText(Path.Combine(noiseDir, "theme.json"), "{\"color\":\"#FFFFFF\"}");
        var noiseGame = new GameEntry { Id = "test-generic-noise", RootDir = noiseDir, ExePath = Path.Combine(noiseDir, "Game.exe"), EngineId = "generic", EngineName = "通用文本", Title = "GenericNoiseOnly" };
        var noiseAdapter = new GenericAdapter();
        var noiseRes = noiseAdapter.Extract(noiseGame, new ExtractionOptions(), null, CancellationToken.None);
        var noiseWarn = string.Join(" | ", noiseRes.Warnings);
        Check("通用过滤：纯噪声夹具 0 条且提示未提取到正文/有限兜底不支持",
            noiseRes.Segments.Count == 0 && noiseWarn.Contains("未提取到可确认的游戏正文/UI 文本") && noiseWarn.Contains("有限/非完整支持") &&
            noiseAdapter.SkippedNoise >= 4, $"{noiseRes.Summary}｜跳过 {noiseAdapter.SkippedNoise}");

        // Apply：旧项目里混入日志/颜色条目不回写；真实对白 JSON 仍可写回。
        var target = Path.Combine(dir, "dialogue", "scene.json");
        var logPath = Path.Combine(dir, "data", "bakinplayer_log.txt");
        var logBefore = File.ReadAllText(logPath, new UTF8Encoding(false));
        var greet = res.Segments.First(s => s.Original == "Greetings, human! I cum in peace!");
        greet.Translated = "你好，人类！";
        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = game.Title, EngineId = "generic",
            Segments = new List<Segment>
            {
                greet,
                new Segment { Id = "old-log", File = "data/bakinplayer_log.txt", Locator = "1", Original = "20:34:19 Find localization: ja / Supported languages: zh", Translated = "译:日志" },
                new Segment { Id = "old-color", File = "dialogue/scene.json", Locator = "lines[1]", Original = "#FFFFFF", Translated = "白色" }
            }
        };
        var patch = new GenericAdapter().Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        var patchWarn = string.Join(" | ", patch.Warnings);
        var afterScene = File.ReadAllText(target, new UTF8Encoding(false));
        Check("通用回写：只回写真实对白 JSON；日志文件与颜色/非匹配条目被跳过并告警",
            patch.ValuesChanged == 1 && afterScene.Contains("你好，人类！") && File.ReadAllText(logPath, new UTF8Encoding(false)) == logBefore &&
            patchWarn.Contains("不会回写") && patchWarn.Contains("非正文内容"),
            $"{patch.Summary}｜{patchWarn}");

        var info = EngineCatalog.Get("generic");
        Check("能力展示：generic 标注有限/非完整支持，不再等同完整适配；wolf 只读标注正确",
            EngineCatalog.IsLimitedSupport("generic") && !EngineCatalog.IsLimitedSupport("wolf") &&
            info.Note.Contains("有限/非完整支持") && EngineCatalog.CapabilityText("generic").Contains("非已适配引擎") &&
            EngineCatalog.CapabilityText("wolf").Contains("只读") && EngineCatalog.CapabilityText("wolf").Contains("不支持回写"),
            info.Note);
    }

    private static void WriteJson(string path, string json)
        => File.WriteAllText(path, json, new UTF8Encoding(false));
}
