using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.App;

/// <summary>
/// ① 内嵌校准「按游戏存」：有则用、无则回落全局；能落盘、能清除。
/// ② Ren'Py 覆盖层的语言块：默认 None / 指定语言块要带 config.language / 能按目标语言猜。
/// </summary>
public static partial class SelfTest
{
    private static void TestPerGameCalibration()
    {
        try
        {
            var s = SettingsStore.Load();
            var oldMap = s.EmbedCalibrationPerGame;
            // 三个全局值都要备份/恢复：只恢复 X 会让测试把 Y、缩放 泄漏给用户设置
            var oldX = s.EmbedCalibrationOffsetX;
            var oldY = s.EmbedCalibrationOffsetY;
            var oldScale = s.EmbedCalibrationScalePercent;
            try
            {
                s.EmbedCalibrationPerGame = new Dictionary<string, EmbedCalibration>();
                s.EmbedCalibrationOffsetX = 5;
                s.EmbedCalibrationOffsetY = -7;
                s.EmbedCalibrationScalePercent = 90;

                // 没有按游戏记录 → 用全局
                var fallback = s.GetEmbedCalibration("game-a");
                Check("内嵌校准：没存过就回落全局默认",
                    fallback.OffsetX == 5 && fallback.OffsetY == -7 && fallback.ScalePercent == 90,
                    $"{fallback.OffsetX},{fallback.OffsetY} {fallback.ScalePercent}%");

                // 存一份按游戏的 → 只有这个游戏变
                s.SetEmbedCalibration("game-a", new EmbedCalibration { OffsetX = 12, OffsetY = 13, ScalePercent = 110 });
                var a = s.GetEmbedCalibration("game-a");
                var b = s.GetEmbedCalibration("game-b");
                Check("内嵌校准：按游戏存的不影响别的游戏",
                    a.OffsetX == 12 && a.ScalePercent == 110 && b.OffsetX == 5 && b.ScalePercent == 90,
                    $"A={a.OffsetX},{a.OffsetY},{a.ScalePercent}%  B={b.OffsetX},{b.ScalePercent}%");

                // 落盘 + 读回
                SettingsStore.Save(s);
                var reread = SettingsStore.Load();
                Check("内嵌校准：按游戏存的能落盘",
                    reread.GetEmbedCalibration("game-a").OffsetX == 12, "重读 A.OffsetX=" + reread.GetEmbedCalibration("game-a").OffsetX);

                // 清除后回落
                reread.SetEmbedCalibration("game-a", null);
                SettingsStore.Save(reread);
                var cleared = SettingsStore.Load().GetEmbedCalibration("game-a");
                Check("内嵌校准：清除后回落全局", cleared.OffsetX == 5, "清除后 A.OffsetX=" + cleared.OffsetX);
            }
            finally
            {
                // 恢复用户设置
                var restore = SettingsStore.Load();
                restore.EmbedCalibrationPerGame = oldMap;
                restore.EmbedCalibrationOffsetX = oldX;
                restore.EmbedCalibrationOffsetY = oldY;
                restore.EmbedCalibrationScalePercent = oldScale;
                SettingsStore.Save(restore);
            }
        }
        catch (Exception ex)
        {
            Check("内嵌校准：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static void TestRenpyLanguageBlock(string root)
    {
        try
        {
            var dir = Path.Combine(root, "RenpyLangGame");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(Path.Combine(dir, "game", "tl", "schinese"));
            Directory.CreateDirectory(Path.Combine(dir, "game", "tl", "japanese"));
            var game = new GTBox.Core.Models.GameEntry
            {
                Id = "renpy-lang", RootDir = dir, ExePath = Path.Combine(dir, "g.exe"),
                EngineId = "renpy", EngineName = "Ren'Py", Title = "RenpyLang"
            };

            var pairs = new List<(string, string)> { ("Start", "开始") };

            // ① 默认语言：translate None，不带 config.language
            var none = RenpyTranslationOverlay.Build(pairs);
            Check("Ren'Py 语言块：默认写 translate None",
                none.Contains("translate None strings:") && !none.Contains("config.language"),
                none.Split('\n').Length + " 行");

            // ② 指定语言块：要带 init -999 python 切换语言
            var zh = RenpyTranslationOverlay.Build(pairs, "schinese");
            Check("Ren'Py 语言块：指定语言时写 translate <lang> 并切 config.language",
                zh.Contains("translate schinese strings:") &&
                zh.Contains("config.language = \"schinese\""),
                zh.Split('\n').Length + " 行");

            // ③ 语言目录检测 + 目标语言匹配
            var langs = RenpyTranslationOverlay.DetectLanguages(game);
            Check("Ren'Py 语言块：能从 game\\tl 列出语言",
                langs.Count == 2 && langs.Contains("schinese"), string.Join(",", langs));
            Check("Ren'Py 语言块：zh-CN 能匹配到 schinese",
                RenpyTranslationOverlay.MatchLanguage(langs, "zh-CN") == "schinese", "schinese");
            Check("Ren'Py 语言块：匹配不到时返回 null",
                RenpyTranslationOverlay.MatchLanguage(langs, "ko") is null, "null");
        }
        catch (Exception ex)
        {
            Check("Ren'Py 语言块：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(Path.Combine(root, "RenpyLangGame"), true); } catch { }
        }
    }
}
