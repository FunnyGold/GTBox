using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Saves;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// 「运行时宿主」的翻译准备（RuntimeTranslationPrep）自测：
/// Godot 分支要能生成覆盖包并返回 --main-pack 参数；Unity 分支在没装 XUnity 时要给提示而不是崩。
///
/// 为什么要造样本：真实 Godot 样本里能过安全闸的只有 Going Flat，而那游戏在本机会自己崩
/// （带不带覆盖包都崩，exit -1073741819），没法拿它做画面验收。
/// </summary>
public static partial class SelfTest
{
    private static void TestRuntimePrep()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-runtimeprep");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);

            // 造一个「支持 --main-pack」的 Godot 4.4（pck v2）游戏
            var gameDir = Path.Combine(root, "godot-game");
            var srcDir = Path.Combine(root, "godot-src");
            Directory.CreateDirectory(srcDir);
            File.WriteAllText(Path.Combine(srcDir, "strings.json"),
                """{"a":"Start New Game"}""", new UTF8Encoding(false));
            var pck = GodotPck.FromDirectory(srcDir, 2, "4.4.1");
            Directory.CreateDirectory(gameDir);
            File.WriteAllBytes(Path.Combine(gameDir, "game.exe"),
                Encoding.ASCII.GetBytes("fake godot exe without the disable marker"));
            File.WriteAllBytes(Path.Combine(gameDir, "game.pck"), pck.Build());

            var game = new GameEntry
            {
                Id = "godotprep", Title = "GodotPrep", EngineId = "godot", EngineName = "Godot",
                RootDir = gameDir, ExePath = Path.Combine(gameDir, "game.exe")
            };
            var project = new TranslationProject
            {
                GameId = "godotprep", GameTitle = "GodotPrep", EngineId = "godot",
                SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
                Segments = new List<Segment>
                {
                    new() { Id = "1", File = "pck|strings.json", Locator = "a",
                            Original = "Start New Game", Translated = "开始新游戏", Kind = "message" }
                }
            };

            var prep = RuntimeTranslationPrep.Prepare(game, project);
            Check("运行时准备：Godot 会生成覆盖包并带上 --main-pack",
                prep.ExtraArgs.Contains("--main-pack") && File.Exists(GTBox.Core.Engines.GodotOverlay.OverlayPath(game)),
                prep.Summary);
            Check("运行时准备：Godot 成功时不要求写回文件", !prep.NeedsFileWriteback, prep.Summary);
            prep.Dispose();

            // 没有译文时应该退回写回
            var empty = RuntimeTranslationPrep.Prepare(game, new TranslationProject
            {
                GameId = "godotprep", GameTitle = "GodotPrep", EngineId = "godot",
                SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
                Segments = new List<Segment>()
            });
            Check("运行时准备：没有译文时退回写回", empty.NeedsFileWriteback, empty.Summary);
            empty.Dispose();

            // ①b 覆盖包被安全闸拦：要能区分「被拦」和「构建失败」
            var serDir = Path.Combine(root, "godot3-game");
            var serSrc = Path.Combine(root, "godot3-src");
            Directory.CreateDirectory(serSrc);
            File.WriteAllText(Path.Combine(serSrc, "a.json"), """{"a":"Hi"}""", new UTF8Encoding(false));
            var serPck = GodotPck.FromDirectory(serSrc, 1, "3.3.2");   // v1 = Godot 3 → 被闸拦
            Directory.CreateDirectory(serDir);
            File.WriteAllBytes(Path.Combine(serDir, "g.exe"), Encoding.ASCII.GetBytes("fake exe no marker"));
            File.WriteAllBytes(Path.Combine(serDir, "g.pck"), serPck.Build());
            var serGame = new GameEntry
            {
                Id = "godot3", Title = "Godot3", EngineId = "godot", EngineName = "Godot",
                RootDir = serDir, ExePath = Path.Combine(serDir, "g.exe")
            };
            var serPrep = RuntimeTranslationPrep.Prepare(serGame, new TranslationProject
            {
                GameId = "godot3", GameTitle = "Godot3", EngineId = "godot",
                SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
                Segments = new List<Segment>
                {
                    new() { Id = "1", File = "pck|a.json", Locator = "a", Original = "Hi", Translated = "嗨", Kind = "message" }
                }
            });
            // 新行为：覆盖包被安全闸拦下后，不再自动建议全量写回，而是生成只改安全文本的运行副本。
            Check("运行时准备：Godot3 覆盖包被安全闸拦下时改用安全运行副本",
                serPrep.Failure == RuntimeTranslationPrep.GodotFailure.None &&
                !serPrep.NeedsFileWriteback &&
                serPrep.RunCopyGame is not null &&
                File.Exists(serPrep.RunCopyGame.ExePath) &&
                serPrep.RunCopyGame.RootDir.StartsWith(Path.Combine(AppPaths.DataDir, "godot-run"), StringComparison.OrdinalIgnoreCase) &&
                serPrep.Summary.Contains("安全运行副本") && serPrep.Hint.Contains(".gdc"),
                serPrep.Failure + " / " + serPrep.Summary);
            Check("运行时准备：Godot3 原游戏 exe/pck 字节不变，运行副本在独立数据目录",
                File.Exists(Path.Combine(serDir, "g.exe")) &&
                new FileInfo(Path.Combine(serDir, "g.exe")).Length == Encoding.ASCII.GetBytes("fake exe no marker").Length &&
                serPrep.RunCopyGame is not null &&
                !serPrep.RunCopyGame.ExePath.StartsWith(serDir, StringComparison.OrdinalIgnoreCase),
                serPrep.RunCopyGame?.ExePath ?? "none");
            serPrep.Dispose();

            // ①c 禁用了路径覆盖：原因应是 PathOverridesDisabled
            var disDir = Path.Combine(root, "godot-disabled");
            Directory.CreateDirectory(disDir);
            File.WriteAllText(Path.Combine(disDir, "g.exe"),
                "fake exe without support for path overrides", new UTF8Encoding(false));
            File.WriteAllBytes(Path.Combine(disDir, "g.pck"), serPck.Build());
            var disGame = new GameEntry
            {
                Id = "godotdis", Title = "GodotDis", EngineId = "godot", EngineName = "Godot",
                RootDir = disDir, ExePath = Path.Combine(disDir, "g.exe")
            };
            var disPrep = RuntimeTranslationPrep.Prepare(disGame, new TranslationProject
            {
                GameId = "godotdis", GameTitle = "GodotDis", EngineId = "godot",
                SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
                Segments = new List<Segment>
                {
                    new() { Id = "1", File = "pck|a.json", Locator = "a", Original = "Hi", Translated = "嗨", Kind = "message" }
                }
            });
            Check("运行时准备：禁用路径覆盖时改用安全运行副本（不再要求全量写回）",
                disPrep.Failure == RuntimeTranslationPrep.GodotFailure.None &&
                !disPrep.NeedsFileWriteback &&
                disPrep.RunCopyGame is not null &&
                File.Exists(disPrep.RunCopyGame.ExePath) &&
                disPrep.RunCopyGame.RootDir.StartsWith(Path.Combine(AppPaths.DataDir, "godot-run"), StringComparison.OrdinalIgnoreCase) &&
                disPrep.Summary.Contains("安全运行副本"),
                disPrep.Failure + " / " + disPrep.Summary);
            Check("运行时准备：禁用路径覆盖时原 exe 仍保留 disable 标记（未改原件）",
                File.ReadAllText(Path.Combine(disDir, "g.exe"), Encoding.UTF8).Contains("without support for path overrides"),
                disPrep.RunCopyGame?.ExePath ?? "none");
            disPrep.Dispose();

            // ①d Ren'Py：有译文时应该写覆盖层而不是要求整套写回
            var rpDir = Path.Combine(root, "renpy-game");
            Directory.CreateDirectory(Path.Combine(rpDir, "game"));
            File.WriteAllText(Path.Combine(rpDir, "game", "script.rpyc"), "dummy");
            var rpGame = new GameEntry
            {
                Id = "renpytest", Title = "RenpyTest", EngineId = "renpy", EngineName = "Ren'Py",
                RootDir = rpDir, ExePath = Path.Combine(rpDir, "g.exe")
            };
            var rpPrep = RuntimeTranslationPrep.Prepare(rpGame, new TranslationProject
            {
                GameId = "renpytest", GameTitle = "RenpyTest", EngineId = "renpy",
                SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
                Segments = new List<Segment>
                {
                    new() { Id = "1", File = "game|script.rpyc", Locator = "1", Original = "Start Game", Translated = "开始游戏", Kind = "message" }
                }
            });
            var rpOverlay = Path.Combine(rpDir, "game", "gtbox_translations.rpy");
            Check("运行时准备：Ren'Py 有译文时写覆盖层、不要求整套写回",
                !rpPrep.NeedsFileWriteback && File.Exists(rpOverlay) &&
                File.ReadAllText(rpOverlay).Contains("开始游戏"),
                rpPrep.Summary);
            Check("运行时准备：Ren'Py 覆盖层的说明里给出卸载方式",
                rpPrep.Hint.Contains("remove") || rpPrep.Hint.Contains("删"), rpPrep.Hint);
            rpPrep.Dispose();

            // Unity 没装 BepInEx：要给提示、不崩、不写回
            var unityDir = Path.Combine(root, "unity-game");
            Directory.CreateDirectory(unityDir);
            File.WriteAllBytes(Path.Combine(unityDir, "game.exe"), Array.Empty<byte>());
            var unityGame = new GameEntry
            {
                Id = "unityprep", Title = "UnityPrep", EngineId = "unity", EngineName = "Unity",
                RootDir = unityDir, ExePath = Path.Combine(unityDir, "game.exe")
            };
            var unityPrep = RuntimeTranslationPrep.Prepare(unityGame, new TranslationProject
            {
                GameId = "unityprep", GameTitle = "UnityPrep", EngineId = "unity",
                SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
                Segments = new List<Segment>
                {
                    new() { Id = "1", File = "mono|x", Locator = "1", Original = "Start", Translated = "开始", Kind = "message" }
                }
            });
            Check("运行时准备：Unity 没装 XUnity 时给提示而不是崩",
                unityPrep.Summary.Contains("没装") && !unityPrep.NeedsFileWriteback, unityPrep.Summary);
            unityPrep.Dispose();
        }
        catch (Exception ex)
        {
            Check("运行时准备：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
