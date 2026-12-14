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
