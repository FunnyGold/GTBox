using System.IO;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.CommandLine;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>XUnity.AutoTranslator 译文表的导出 / 导入往返自测（Unity 游戏的运行时汉化用）。</summary>
public static partial class SelfTest
{
    private static void TestXUnity(string root)
    {
        var dir = Path.Combine(root, "XUnity");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);

        var project = new TranslationProject
        {
            GameId = "test-unity", GameTitle = "Test Unity", EngineId = "unity",
            SourceLang = "en", TargetLang = "zh-CN",
            Segments =
            {
                new Segment { Id = "a", File = "x", Locator = "1", Original = "Start New Game", Translated = "开始新游戏", Kind = "message" },
                new Segment { Id = "b", File = "x", Locator = "2", Original = "Load Game", Translated = "读取存档", Kind = "message" },
                new Segment { Id = "c", File = "x", Locator = "3", Original = "Not Translated", Translated = "", Kind = "message" },
            }
        };

        var (count, path) = UnityXUnity.Export(project, dir);
        Check("XUnity 导出条数正确（只导已翻译）", count == 2, $"导出 {count} 条 → {Path.GetFileName(path)}");
        var text = File.ReadAllText(path);
        Check("XUnity 导出格式为 原文=译文", text.Contains("Start New Game=开始新游戏"), "含 Start New Game=开始新游戏");
        Check("XUnity 导出不包含未翻译条目", !text.Contains("Not Translated"), "");

        // T4-D（Round133）：游戏内译文目录解析（AutoTranslatorConfig.ini 的 Language 优先，缺省项目目标语言/zh）。
        var cfgDir = Path.Combine(root, "XUnityCfg");
        if (Directory.Exists(cfgDir)) Directory.Delete(cfgDir, true);
        Directory.CreateDirectory(Path.Combine(cfgDir, "BepInEx", "config"));
        File.WriteAllText(Path.Combine(cfgDir, "BepInEx", "config", "AutoTranslatorConfig.ini"),
            "[General]\r\nLanguage=zh\r\n", new UTF8Encoding(false));
        var trWithCfg = XUnityCommand.ResolveGameTranslationDir(cfgDir, "zh-CN");
        var trNoCfg = XUnityCommand.ResolveGameTranslationDir(Path.Combine(root, "XUnityNoCfg"), "zh-CN");
        Check("XUnity 译文目录解析：配置 Language 优先、缺省用项目目标语言",
            trWithCfg.EndsWith(Path.Combine("BepInEx", "Translation", "zh"), StringComparison.OrdinalIgnoreCase) &&
            trNoCfg.EndsWith(Path.Combine("BepInEx", "Translation", "zh-CN"), StringComparison.OrdinalIgnoreCase),
            $"withCfg={trWithCfg} noCfg={trNoCfg}");

        // Round137（T4-C）：--play 就绪判断（BepInEx core + Doorstop 代理 + XUnity 插件）与配置端口解析。
        var playRoot = Path.Combine(root, "XUnityPlay");
        if (Directory.Exists(playRoot)) Directory.Delete(playRoot, true);
        Directory.CreateDirectory(playRoot);
        var playBefore = XUnityCommand.HasInstalledXUnity(playRoot);
        Directory.CreateDirectory(Path.Combine(playRoot, "BepInEx", "core"));
        Directory.CreateDirectory(Path.Combine(playRoot, "BepInEx", "plugins", "XUnity.AutoTranslator"));
        File.WriteAllText(Path.Combine(playRoot, "BepInEx", "core", "BepInEx.Preloader.dll"), "stub");
        File.WriteAllText(Path.Combine(playRoot, "BepInEx", "plugins", "XUnity.AutoTranslator", "XUnity.AutoTranslator.Plugin.BepInEx.dll"), "stub");
        Directory.CreateDirectory(Path.Combine(playRoot, "BepInEx", "config"));
        File.WriteAllText(Path.Combine(playRoot, "BepInEx", "config", "AutoTranslatorConfig.ini"),
            "[General]\r\nLanguage=zh\r\n[Custom]\r\nUrl=http://127.0.0.1:18791/\r\n", new UTF8Encoding(false));
        var playNoDoorstop = XUnityCommand.HasInstalledXUnity(playRoot);
        File.WriteAllText(Path.Combine(playRoot, "winhttp.dll"), "stub");
        var playAfter = XUnityCommand.HasInstalledXUnity(playRoot);
        var playPort = XUnityBackendServer.ReadConfiguredPort(playRoot);
        Check("XUnity --play 就绪判断与端口解析：缺 Doorstop 为 false、DLL 齐全为 true、读回本地 Url 端口 18791",
            !playBefore && !playNoDoorstop && playAfter && playPort == 18791,
            $"before={playBefore} noDoorstop={playNoDoorstop} after={playAfter} port={playPort}");
        try { Directory.Delete(playRoot, true); } catch { }

        // Round133（T4-D 发现）：复制游戏目录后随目录带过来的 .gtbproj 内 GameId 是旧路径 id；
        // 加载应按当前游戏目录重绑，否则保存写到旧 id 的 legacy 路径并误判“外部版本冲突”。
        var rebindRoot = Path.Combine(root, "XUnityRebind");
        if (Directory.Exists(rebindRoot)) Directory.Delete(rebindRoot, true);
        Directory.CreateDirectory(rebindRoot);
        var staleId = "stale-" + Guid.NewGuid().ToString("N")[..8];
        var newId = "new-" + Guid.NewGuid().ToString("N")[..8];
        var staleProject = new TranslationProject
        {
            GameId = staleId, GameTitle = "Rebind", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN",
            Segments = { new Segment { Id = "r1", File = "x", Locator = "1", Original = "Hello", Translated = "", Kind = "message" } }
        };
        var rbPath = Path.Combine(rebindRoot, "Rebind.zh-CN.gtbproj");
        var rbSeed = ProjectStore.SaveCopyToPath(staleProject, rbPath, out var rbErr);
        ProjectStore.RegisterGameRoot(newId, rebindRoot, "Rebind", "zh-CN");
        TranslationProject? rbLoaded = null; var rbSaved = false; TranslationProject? rbAfter = null;
        try
        {
            rbLoaded = ProjectStore.Load(newId);
            if (rbLoaded is not null)
            {
                rbLoaded.Segments[0].Translated = "你好";
                rbSaved = ProjectStore.Save(rbLoaded);
            }
            rbAfter = ProjectStore.Load(newId);
        }
        finally { ProjectStore.UnregisterGameRoot(newId); }
        Check("项目 GameId 重绑：复制游戏目录后加载按当前目录重绑，保存成功且不误判外部冲突",
            rbSeed && rbLoaded is not null && rbLoaded.GameId == newId && rbSaved
            && rbAfter is not null && rbAfter.GameId == newId && rbAfter.Segments[0].Translated == "你好",
            $"seed={rbSeed} loadedGameId={rbLoaded?.GameId} saved={rbSaved} afterGameId={rbAfter?.GameId} err={rbErr}");
        try { Directory.Delete(rebindRoot, true); } catch { }

        // T4-B（Round136）：下载包 SHA-256 校验——已知源哈希常量齐全、匹配通过、不匹配/格式非法拒绝。
        var hashDir = Path.Combine(root, "XUnityHash");
        if (Directory.Exists(hashDir)) Directory.Delete(hashDir, true);
        Directory.CreateDirectory(hashDir);
        var hashFile = Path.Combine(hashDir, "pkg.bin");
        File.WriteAllBytes(hashFile, Encoding.UTF8.GetBytes("gtbox-download-hash-selftest"));
        string HashOf(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        var hashExpected = HashOf(File.ReadAllBytes(hashFile));
        var hashOk = XUnityInstallCommand.VerifySha256(hashFile, hashExpected.ToUpperInvariant(), out var hashActual, out _);
        var hashBad = XUnityInstallCommand.VerifySha256(hashFile, new string('0', 64), out _, out var hashBadErr);
        var hashBadFmt = XUnityInstallCommand.VerifySha256(hashFile, "xyz", out _, out _);
        var hashMissing = XUnityInstallCommand.VerifySha256(Path.Combine(hashDir, "nope.bin"), hashExpected, out _, out _);
        var knownHashesOk = new[] { XUnityInstallCommand.BepInEx5Url, XUnityInstallCommand.XUnityBepInExUrl,
                XUnityInstallCommand.BepInEx6Il2CppUrl, XUnityInstallCommand.XUnityIl2CppUrl }
            .All(u => XUnityInstallCommand.ExpectedSha256For(u) is { Length: 64 } h && h.All(c => Uri.IsHexDigit(c)));
        Check("XUnity 下载包 SHA-256：已知源哈希常量齐全/匹配通过/不匹配拒绝/格式非法与缺失文件拒绝",
            knownHashesOk && hashOk && hashActual == hashExpected && !hashBad && hashBadErr.Contains("不匹配")
            && !hashBadFmt && hashBadFmt == false && !hashMissing,
            $"knownOk={knownHashesOk} ok={hashOk} bad={hashBad} badFmt={hashBadFmt} missing={hashMissing}");
        try { Directory.Delete(hashDir, true); } catch { }

        // Round140：一键准备 GUI 入口的参数构建——默认 --install；verb=--prepare 时替换为 xunity --prepare 并保留其它参数。
        var installArgsStr = string.Join(" ", XUnityInstallRunner.BuildCliArguments(@"C:\game", 18791, null, null, false));
        var prepareArgsStr = string.Join(" ", XUnityInstallRunner.BuildCliArguments(@"C:\game", 18791, "font.ttf", null, false, "--prepare"));
        Check("XUnity 安装/准备参数：默认 --install；--prepare 时替换为 xunity --prepare 且保留 --game/--port/--font/--no-il2cpp-auto",
            installArgsStr.StartsWith("xunity --install --game ") && installArgsStr.EndsWith("--no-il2cpp-auto")
            && prepareArgsStr.StartsWith("xunity --prepare --game ") && prepareArgsStr.Contains("--port 18791")
            && prepareArgsStr.Contains("--font font.ttf") && prepareArgsStr.EndsWith("--no-il2cpp-auto")
            && !prepareArgsStr.Contains("--install"),
            $"install=[{installArgsStr}] prepare=[{prepareArgsStr}]");

        // T4-B（Round129）：安装事务备份（游戏目录内 _gtbox_backup）→ 破坏/新增 → 回滚恢复。
        var txDir = Path.Combine(root, "XUnityTx");
        if (Directory.Exists(txDir)) Directory.Delete(txDir, true);
        Directory.CreateDirectory(txDir);
        File.WriteAllText(Path.Combine(txDir, "winhttp.dll"), "orig-proxy");
        Directory.CreateDirectory(Path.Combine(txDir, "BepInEx", "plugins"));
        File.WriteAllText(Path.Combine(txDir, "BepInEx", "plugins", "old.dll"), "old");
        var txBackup = XUnityTransaction.CreateBackup(txDir, out var txBackupDir, out var txErr);
        File.WriteAllText(Path.Combine(txDir, "winhttp.dll"), "changed-proxy");
        File.Delete(Path.Combine(txDir, "BepInEx", "plugins", "old.dll"));
        File.WriteAllText(Path.Combine(txDir, "BepInEx", "plugins", "new.dll"), "new");
        File.WriteAllText(Path.Combine(txDir, "doorstop_config.ini"), "new-config");
        var txRb = txBackup is not null ? XUnityTransaction.Rollback(txDir, txBackup) : (ok: false, msg: txErr);
        var txRestored = File.ReadAllText(Path.Combine(txDir, "winhttp.dll")) == "orig-proxy"
            && File.Exists(Path.Combine(txDir, "BepInEx", "plugins", "old.dll"))
            && !File.Exists(Path.Combine(txDir, "BepInEx", "plugins", "new.dll"))
            && !File.Exists(Path.Combine(txDir, "doorstop_config.ini"));
        Check("XUnity 安装事务：备份到游戏目录内（_gtbox_backup）并回滚恢复原文件/删除新增项", txRb.ok && txRestored,
            $"backup={(txBackup is not null)} dirUnderGame={txBackupDir.StartsWith(txDir, StringComparison.OrdinalIgnoreCase)} rb={txRb.ok} restored={txRestored}");
        try { Directory.Delete(txDir, true); } catch { }

        // 导入回一个新项目
        var target = new TranslationProject
        {
            GameId = "test-unity", GameTitle = "Test Unity", EngineId = "unity",
            SourceLang = "en", TargetLang = "zh-CN",
            Segments =
            {
                new Segment { Id = "a", File = "x", Locator = "1", Original = "Start New Game", Kind = "message" },
                new Segment { Id = "b", File = "x", Locator = "2", Original = "Load Game", Kind = "message" },
                new Segment { Id = "c", File = "x", Locator = "3", Original = "Unknown Line", Kind = "message" },
            }
        };
        var (matched, entries, files) = UnityXUnity.Import(target, dir);
        Check("XUnity 导入匹配数正确", matched == 2 && entries == 2 && files.Count == 1,
            $"匹配 {matched} / 条目 {entries} / 文件 {files.Count}");
        Check("XUnity 导入还原译文",
            target.Segments.First(s => s.Original == "Start New Game").Translated == "开始新游戏" &&
            target.Segments.First(s => s.Original == "Load Game").Translated == "读取存档",
            target.Segments.First(s => s.Original == "Start New Game").Translated);
        Check("XUnity 导入不会误填未知原文",
            string.IsNullOrEmpty(target.Segments.First(s => s.Original == "Unknown Line").Translated), "");

        // 多行文本要能往返
        var multi = Path.Combine(root, "XUnityMulti");
        if (Directory.Exists(multi)) Directory.Delete(multi, true);
        var p2 = new TranslationProject
        {
            GameId = "test-unity2", GameTitle = "T", EngineId = "unity", TargetLang = "zh-CN",
            Segments = { new Segment { Id = "m", File = "x", Locator = "1", Original = "line1\nline2", Translated = "第一行\n第二行", Kind = "message" } }
        };
        UnityXUnity.Export(p2, multi);
        var back = new TranslationProject
        {
            GameId = "test-unity2", GameTitle = "T", EngineId = "unity", TargetLang = "zh-CN",
            Segments = { new Segment { Id = "m2", File = "x", Locator = "1", Original = "line1\nline2", Kind = "message" } }
        };
        UnityXUnity.Import(back, multi);
        Check("XUnity 多行文本往返", back.Segments[0].Translated == "第一行\n第二行",
            (back.Segments[0].Translated ?? "(空)").Replace("\n", "\\n"));

        // 旧版 Extract 把英文 Unity 项目 SourceLang 错写成模型默认 ja；Import 只在几乎全英文、无 CJK 片段时纠正。
        var legacyEn = new TranslationProject
        {
            GameId = "test-unity-en", GameTitle = "T", EngineId = "unity", SourceLang = "ja", TargetLang = "zh-CN",
            Segments = Enumerable.Range(0, 24).Select(i => new Segment
            {
                Id = "s" + i, File = "x", Locator = i.ToString(), Original = $"Line number {i} is an English sentence.", Kind = "message"
            }).ToList()
        };
        Check("XUnity 旧项目源语言纠偏：英文 Unity 项目 ja→en",
            UnityXUnity.NormalizeLegacySourceLanguage(legacyEn) && legacyEn.SourceLang == "en", legacyEn.SourceLang ?? "");
        var legacyJa = new TranslationProject
        {
            GameId = "test-unity-ja", GameTitle = "T", EngineId = "unity", SourceLang = "ja", TargetLang = "zh-CN",
            Segments = Enumerable.Range(0, 24).Select(i => new Segment
            {
                Id = "j" + i, File = "x", Locator = i.ToString(), Original = $"これは日本語の台詞です {i}", Kind = "message"
            }).ToList()
        };
        Check("XUnity 源语言纠偏：含日文原文的旧项目保持 ja",
            !UnityXUnity.NormalizeLegacySourceLanguage(legacyJa) && legacyJa.SourceLang == "ja", legacyJa.SourceLang ?? "");

        // 安装日志文案：离线包自带 XUnity 时，首次安装是“随 BepInEx 一并复制安装”，不能说“已装，跳过”。
        var firstInstallNote = XUnityInstallCommand.DescribeXUnityInstall(false, true, false);
        Check("XUnity 安装文案：首次离线安装不再误报已装跳过",
            firstInstallNote.Contains("随 BepInEx") && !firstInstallNote.Contains("跳过"), firstInstallNote);

        // 后端命中历史：连续 3 次命中（同一 500ms 窗口内多条）都应能逐条取出；未命中 200 仍返回原文并计 Misses。
        using var srv = new XUnityBackendServer { MissStatus = 200 };
        srv.Load(project);
        srv.Start(0);
        string Get(string text)
        {
            using var wc = new System.Net.WebClient { Encoding = Encoding.UTF8 };
            return wc.DownloadString(srv.Url + "?from=en&to=zh&text=" + Uri.EscapeDataString(text));
        }
        var r1 = Get("Start New Game");
        var r2 = Get("Load Game");
        var r3 = Get("Start New Game");
        var r4 = Get("Not Translated");
        var drained = new List<(string source, string translated)>();
        while (srv.TryTakeHit(out var hit)) drained.Add(hit);
        Check("XUnity 后端：多条命中逐条入历史不丢行",
            srv.Hits == 3 && drained.Count == 3 && drained.Count(h => h.source == "Start New Game") == 2 &&
            drained.Count(h => h.source == "Load Game" && h.translated == "读取存档") == 1 &&
            r1 == "开始新游戏" && r2 == "读取存档" && r3 == "开始新游戏",
            $"hits={srv.Hits} drained={drained.Count}");
        Check("XUnity 后端：未命中 200 返回原文仍计 Misses（不停翻行为不变）",
            r4 == "Not Translated" && srv.Misses == 1 && srv.MissStatus == 200 &&
            srv.TryTakeMiss(out var missKey) && missKey == "Not Translated",
            $"r4={r4} misses={srv.Misses}");

        // P2：GUI 不消费历史时每队列只保留最近 512 条，丢最旧；累计统计与逐条取出语义不变。
        using var bounded = new XUnityBackendServer { MissStatus = 200 };
        bounded.Load(project);
        Check("XUnity 后端：有界历史测试服务可启动", bounded.Start(0), bounded.Url);
        string GetBounded(string text)
        {
            using var wc = new System.Net.WebClient { Encoding = Encoding.UTF8 };
            return wc.DownloadString(bounded.Url + "?from=en&to=zh&text=" + Uri.EscapeDataString(text));
        }
        const int burst = 520;
        for (var i = 0; i < burst; i++) GetBounded("Miss " + i);
        for (var i = 0; i < burst; i++) GetBounded(i % 2 == 0 ? "Start New Game" : "Load Game");
        var keptHits = new List<(string source, string translated)>();
        while (bounded.TryTakeHit(out var keptHit)) keptHits.Add(keptHit);
        var keptMisses = new List<string>();
        while (bounded.TryTakeMiss(out var keptMiss)) keptMisses.Add(keptMiss);
        Check("XUnity 后端：不消费的命中/未命中历史各限 512 条、保留最新且累计统计不变",
            bounded.Hits == burst && bounded.Misses == burst &&
            keptHits.Count == 512 && keptHits[0] == ("Start New Game", "开始新游戏") &&
            keptHits[^1] == ("Load Game", "读取存档") && bounded.LastHit == ("Load Game", "读取存档") &&
            keptMisses.Count == 512 && keptMisses[0] == "Miss " + (burst - 512) && keptMisses[^1] == "Miss " + (burst - 1) &&
            !bounded.TryTakeHit(out _) && !bounded.TryTakeMiss(out _),
            $"hits={bounded.Hits} misses={bounded.Misses} keptHits={keptHits.Count} keptMisses={keptMisses.Count}");

        // XUnity 文本表转义：key/value 中的 '=' 会写成 '\='（TMP 富文本 <color\=#..>/<sprite\=31>）；只能按第一个未转义的 '=' 切分。
        var escDir = Path.Combine(root, "XUnityEscape");
        if (Directory.Exists(escDir)) Directory.Delete(escDir, true);
        var richKey = "All companions start with +1 <sprite=5>";
        var escProject = new TranslationProject
        {
            GameId = "test-unity-esc", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN",
            Segments = { new Segment { Id = "e1", File = "x", Locator = "1", Original = richKey, Translated = "【GT译】" + richKey, Kind = "message" } }
        };
        var (_, escPath) = UnityXUnity.Export(escProject, escDir);
        var escText = File.ReadAllText(escPath);
        var escBack = new TranslationProject
        {
            GameId = "test-unity-esc", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN",
            Segments = { new Segment { Id = "e2", File = "x", Locator = "1", Original = richKey, Kind = "message" } }
        };
        var (escMatched, escEntries, _) = UnityXUnity.Import(escBack, escDir);
        Check("XUnity 富文本 key 含 '=' 导出写成 \\= 并导入还原",
            escText.Contains("<sprite\\=5>=【GT译】") && escMatched == 1 && escEntries == 1 && escBack.Segments[0].Translated == "【GT译】" + richKey,
            $"matched={escMatched} entries={escEntries}");

        var autoDir = Path.Combine(root, "XUnityEscapeAuto");
        if (Directory.Exists(autoDir)) Directory.Delete(autoDir, true);
        Directory.CreateDirectory(Path.Combine(autoDir, "Text"));
        var combinedKey = "<color=#B67844>Ben:</color> Oh. Well, there it is. ";
        var autoFile = Path.Combine(autoDir, "Text", "_AutoGeneratedTranslations.txt");
        File.WriteAllText(autoFile,
            "<color\\=#B67844>Ben:</color> Oh. Well, there it is. =<color\\=#B67844>Ben:</color> Oh. Well, there it is. \n", new UTF8Encoding(false));
        var autoProject = new TranslationProject { GameId = "test-unity-auto", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
        var (am, ae, _) = UnityXUnity.Import(autoProject, autoDir, out var aAdded);
        Check("XUnity 解析真实自缓存 \\= 转义：回填完整富文本对话 key（不截断）",
            aAdded == 1 && autoProject.Segments.Count == 1 && autoProject.Segments[0].Original == combinedKey &&
            string.IsNullOrEmpty(autoProject.Segments[0].Translated) && !autoProject.Segments.Any(s => s.Original.StartsWith("<color\\")),
            $"added={aAdded} original={autoProject.Segments.FirstOrDefault()?.Original ?? "(无)"}");
        var purgedEsc = UnityXUnity.PurgeSelfCachedAutoGenerated(autoDir);
        Check("XUnity 清理含 \\= 键的自缓存占位（真译文另测保留）",
            purgedEsc == 1 && !File.ReadAllText(autoFile).Contains("Oh. Well"), $"purged={purgedEsc}");

        // P1 回归（ponytail-review）：Escape 必须先转义 '\'；真实 XUnity 用 \\ / \= / \n，尾部反斜杠不能吃掉赋值 '='。
        var slashDir = Path.Combine(root, "XUnityEscapeSlash");
        if (Directory.Exists(slashDir)) Directory.Delete(slashDir, true);
        var slashKey1 = "Has \\";
        var slashVal1 = "译\\";
        var slashKey2 = "two\\\\";
        var slashVal2 = "贰\\\\";
        var slashProject = new TranslationProject
        {
            GameId = "test-unity-slash", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN",
            Segments =
            {
                new Segment { Id = "s1", File = "x", Locator = "1", Original = slashKey1, Translated = slashVal1, Kind = "message" },
                new Segment { Id = "s2", File = "x", Locator = "2", Original = slashKey2, Translated = slashVal2, Kind = "message" },
            }
        };
        var (slashCount, slashPath) = UnityXUnity.Export(slashProject, slashDir);
        var slashText = File.ReadAllText(slashPath);
        var slashBack = new TranslationProject
        {
            GameId = "test-unity-slash", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN",
            Segments =
            {
                new Segment { Id = "b1", File = "x", Locator = "1", Original = slashKey1, Kind = "message" },
                new Segment { Id = "b2", File = "x", Locator = "2", Original = slashKey2, Kind = "message" },
            }
        };
        var (slashMatched, slashEntries, _) = UnityXUnity.Import(slashBack, slashDir);
        Check("XUnity 转义往返：尾部反斜杠 key（单个/两个）不丢失",
            slashCount == 2 && slashMatched == 2 && slashEntries == 2 &&
            slashBack.Segments[0].Translated == slashVal1 && slashBack.Segments[1].Translated == slashVal2 &&
            slashText.Contains("Has \\\\=译\\\\") && slashText.Contains("two\\\\\\\\=贰\\\\\\\\"),
            $"count={slashCount} matched={slashMatched} entries={slashEntries}");

        var mixDir = Path.Combine(root, "XUnityEscapeMix");
        if (Directory.Exists(mixDir)) Directory.Delete(mixDir, true);
        var mixCases = new (string key, string val)[]
        {
            ("Has \\=x", "译：Has \\=x"),
            ("A\\nB", "甲\\n乙"),
            ("Path C:\\Temp\\=1\nLine2 \\n literal\\", "路径 C:\\Temp\\=1\n第二行 \\n 字面量\\"),
        };
        var mixProject = new TranslationProject { GameId = "test-unity-mix", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
        for (var i = 0; i < mixCases.Length; i++)
            mixProject.Segments.Add(new Segment { Id = "m" + i, File = "x", Locator = i.ToString(), Original = mixCases[i].key, Translated = mixCases[i].val, Kind = "message" });
        var (mixCount, _) = UnityXUnity.Export(mixProject, mixDir);
        var mixBack = new TranslationProject { GameId = "test-unity-mix", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
        for (var i = 0; i < mixCases.Length; i++)
            mixBack.Segments.Add(new Segment { Id = "b" + i, File = "x", Locator = i.ToString(), Original = mixCases[i].key, Kind = "message" });
        var (mixMatched, mixEntries, _) = UnityXUnity.Import(mixBack, mixDir);
        var mixRoundTrip = mixBack.Segments.Count == mixCases.Length &&
            mixCases.All(c => mixBack.Segments.Any(s => s.Original == c.key && s.Translated == c.val)) &&
            mixBack.Segments.All(s => !s.Original.StartsWith("Has \\") || s.Original == "Has \\=x");
        Check("XUnity 转义往返：含反斜杠+等号、字面 \\n、换行/等号/尾反斜杠混合全部一致",
            mixCount == mixCases.Length && mixMatched == mixCases.Length && mixEntries == mixCases.Length && mixRoundTrip,
            $"count={mixCount} matched={mixMatched} entries={mixEntries}");

        var pairDir = Path.Combine(root, "XUnityEscapePair");
        if (Directory.Exists(pairDir)) Directory.Delete(pairDir, true);
        Directory.CreateDirectory(Path.Combine(pairDir, "Text"));
        var pairAuto = Path.Combine(pairDir, "Text", "_AutoGeneratedTranslations.txt");
        File.WriteAllText(pairAuto, string.Join("\n", @"Has \\=译", @"Tail \\=two \\\\") + "\n", new UTF8Encoding(false));
        var pairProject = new TranslationProject { GameId = "test-unity-pair", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
        UnityXUnity.Import(pairProject, pairDir, out var pairAdded);
        Check("XUnity 切分规则：\\\\= 是转义反斜杠+分隔符，不是 key 里的 \\=",
            pairAdded == 2 && pairProject.Segments.Count == 2 &&
            pairProject.Segments.Any(s => s.Original == "Has \\" && s.Translated == "译") &&
            pairProject.Segments.Any(s => s.Original == "Tail \\" && s.Translated == "two \\\\"),
            string.Join(" | ", pairProject.Segments.Select(s => s.Original + " => " + s.Translated)));

        var oldDir = Path.Combine(root, "XUnityEscapeOldReal");
        if (Directory.Exists(oldDir)) Directory.Delete(oldDir, true);
        Directory.CreateDirectory(Path.Combine(oldDir, "Text"));
        var oldAuto = Path.Combine(oldDir, "Text", "_AutoGeneratedTranslations.txt");
        // 前三行来自 2026-12-21/22 实测 XUnity 5.6.1 的 _AutoGeneratedTranslations.txt（\= 与 \n 转义），第 4 行是同格式带译文行。
        var oldLines = new[]
        {
            "v6d=v6d",
            @"<sprite\=31> x 0\n<color\=#CCFFCC>100% </color>=<sprite\=31> x 0\n<color\=#CCFFCC>100% </color>",
            @"<color\=#B67844>Ben:</color> Oh. Well, there it is. =<color\=#B67844>Ben:</color> Oh. Well, there it is. ",
            @"<color\=#FFCC99><size\=14>Attention!</size></color>\n\n\nThis game is intended FOR ADULTS ONLY!\nYou must be over the age of 18 to continue past this point.=【GT译】<color\=#FFCC99><size\=14>Attention!</size></color>\n\n\nThis game is intended FOR ADULTS ONLY!\nYou must be over the age of 18 to continue past this point.",
        };
        File.WriteAllText(oldAuto, string.Join("\n", oldLines) + "\n", new UTF8Encoding(false));
        var oldProject = new TranslationProject { GameId = "test-unity-oldcache", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
        var (_, oldEntries, _) = UnityXUnity.Import(oldProject, oldDir, out var oldAdded);
        var oldSprite = "<sprite=31> x 0\n<color=#CCFFCC>100% </color>";
        var oldBen = "<color=#B67844>Ben:</color> Oh. Well, there it is. ";
        var oldAttentionStart = "<color=#FFCC99><size=14>Attention!</size></color>\n\n\nThis game";
        Check("XUnity 真实旧缓存样例：\\= / \\n 行 Import 原样解码（不产生伪 key）",
            oldEntries == 4 && oldAdded == 4 &&
            oldProject.Segments.Any(s => s.Original == "v6d" && string.IsNullOrEmpty(s.Translated)) &&
            oldProject.Segments.Any(s => s.Original == oldSprite && string.IsNullOrEmpty(s.Translated)) &&
            oldProject.Segments.Any(s => s.Original == oldBen && string.IsNullOrEmpty(s.Translated)) &&
            oldProject.Segments.Any(s => s.Original.StartsWith(oldAttentionStart) && (s.Translated ?? "").StartsWith("【GT译】" + oldAttentionStart)) &&
            !oldProject.Segments.Any(s => s.Original.Contains("\\=")),
            $"entries={oldEntries} added={oldAdded}");
        var oldPurged = UnityXUnity.PurgeSelfCachedAutoGenerated(oldDir);
        var oldRemain = File.ReadAllText(oldAuto);
        Check("XUnity 真实旧缓存样例：Purge 只删 3 条自缓存占位、真译文保留",
            oldPurged == 3 && oldRemain.Contains("【GT译】") && !oldRemain.Contains("v6d=v6d") && !oldRemain.Contains("Ben:</color> Oh. Well, there it is. =<color"),
            $"purged={oldPurged}");

        // P2 边界：尾部三个反斜杠、双反斜杠+等号/单反斜杠+等号都必须往返一致。
        var p2Dir = Path.Combine(root, "XUnityEscapeP2");
        if (Directory.Exists(p2Dir)) Directory.Delete(p2Dir, true);
        var p2Cases = new (string key, string val)[]
        {
            ("tail" + new string('\\', 3), "尾" + new string('\\', 3)),
            ("Has " + new string('\\', 2) + "=", "译：Has " + new string('\\', 2) + "="),
            ("End \\=", "末 \\="),
        };
        var p2Project = new TranslationProject { GameId = "test-unity-p2", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
        foreach (var c in p2Cases)
            p2Project.Segments.Add(new Segment { Id = "p" + c.key.Length, File = "x", Locator = c.key.Length.ToString(), Original = c.key, Translated = c.val, Kind = "message" });
        var (p2Count, _) = UnityXUnity.Export(p2Project, p2Dir);
        var p2Back = new TranslationProject { GameId = "test-unity-p2", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
        foreach (var c in p2Cases)
            p2Back.Segments.Add(new Segment { Id = "b" + c.key.Length, File = "x", Locator = c.key.Length.ToString(), Original = c.key, Kind = "message" });
        var (p2Matched, p2Entries, _) = UnityXUnity.Import(p2Back, p2Dir);
        Check("XUnity 转义往返：尾部三个反斜杠、双反斜杠+等号、单反斜杠+等号一致",
            p2Count == p2Cases.Length && p2Matched == p2Cases.Length && p2Entries == p2Cases.Length &&
            p2Cases.All(c => p2Back.Segments.Any(s => s.Original == c.key && s.Translated == c.val)),
            $"count={p2Count} matched={p2Matched} entries={p2Entries}");

        // P2 边界：字面 \n、真实 LF 换行、孤立 CR（必须转义为 \r，不得写裸 0x0D 截断）、CRLF 按既有语义归 LF。
        var nlDir = Path.Combine(root, "XUnityEscapeNewline");
        if (Directory.Exists(nlDir)) Directory.Delete(nlDir, true);
        var nlCases = new (string key, string val)[]
        {
            ("Lit\\nKey", "字面\\n值"),
            ("Line1\nLine2", "第一行\n第二行"),
            ("CR1\rCR2", "回车甲\r回车乙"),
            ("Win1\r\nWin2", "温甲\r\n温乙"),
        };
        var nlProject = new TranslationProject { GameId = "test-unity-nl", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
        for (var i = 0; i < nlCases.Length; i++)
            nlProject.Segments.Add(new Segment { Id = "n" + i, File = "x", Locator = i.ToString(), Original = nlCases[i].key, Translated = nlCases[i].val, Kind = "message" });
        var (nlCount, nlPath) = UnityXUnity.Export(nlProject, nlDir);
        var nlText = File.ReadAllText(nlPath);
        var noNakedCr = nlText.Replace("\r\n", "").IndexOf('\r') < 0;
        var nlBack = new TranslationProject { GameId = "test-unity-nl", GameTitle = "T", EngineId = "unity", SourceLang = "en", TargetLang = "zh-CN" };
        var (_, nlEntries, _) = UnityXUnity.Import(nlBack, nlDir, out var nlAdded);
        var nlHas = new Func<string, string, bool>((k, v) => nlBack.Segments.Any(s => s.Original == k && s.Translated == v));
        Check("XUnity 转义往返：字面 \\n / 真实换行 / 孤立 \\r 保留 / CRLF 归 LF，导出无裸 CR",
            nlCount == 4 && nlAdded == 4 && nlEntries == 4 && noNakedCr && nlText.Contains("CR1\\rCR2") &&
            nlHas("Lit\\nKey", "字面\\n值") && nlHas("Line1\nLine2", "第一行\n第二行") &&
            nlHas("CR1\rCR2", "回车甲\r回车乙") && nlHas("Win1\nWin2", "温甲\n温乙") &&
            !nlBack.Segments.Any(s => s.Original == "Win1\r\nWin2" || s.Translated == "温甲\r\n温乙"),
            $"count={nlCount} entries={nlEntries} added={nlAdded} noNakedCr={noNakedCr}");
    }
}
