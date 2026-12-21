using System.IO;
using System.Text;
using GTBox.Core.CommandLine;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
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
    }
}
