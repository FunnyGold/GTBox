using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.CommandLine;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>
/// 「新游戏接入体检」自测：assess 只读、能识别引擎、能试提取出条数、能力判定正确。
/// </summary>
public static partial class SelfTest
{
    private static void TestAssess()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-assess");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var gameDir = Path.Combine(root, "DemoMv");
            var dataDir = Path.Combine(gameDir, "www", "data");
            Directory.CreateDirectory(dataDir);
            // 一个最小 MV 结构：exe 占位 + www/data 里两个 json
            File.WriteAllBytes(Path.Combine(gameDir, "Game.exe"), [0x4D, 0x5A, 0x90, 0x00]);
            File.WriteAllText(Path.Combine(dataDir, "System.json"),
                """{"gameTitle":"Demo Quest","currencyUnit":"Gold"}""", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(dataDir, "Map001.json"),
                """{"events":[{"pages":[{"list":[{"code":401,"parameters":["The wind is cold tonight."]}]}]}]}""",
                new UTF8Encoding(false));

            var report = AssessCommand.Probe(gameDir, 60);
            Check("体检：识别出 MV 引擎", report.EngineId == "mv", $"{report.EngineId} / {report.EngineName}");
            Check("体检：能提取且条数 > 0",
                report.Error is null && report.CanExtract && report.Segments > 0,
                $"{report.Segments} 条 / {report.Files} 文件");
            Check("体检：MV 判定有运行时注入与作弊",
                report.RuntimeInjection && report.Cheats.Count > 0,
                string.Join("、", report.Cheats));
            Check("体检：打包信息与能力文案非空",
                report.Packaging.Contains("json") && report.Capabilities.Count >= 2,
                report.Packaging);

            // 不存在的路径要抛错（而不是静默返回空报告）
            var threw = false;
            try { _ = AssessCommand.Probe(Path.Combine(root, "nope"), 10); }
            catch (Exception) { threw = true; }
            Check("体检：路径不存在时报错", threw, "");

            // 作弊能力映射
            var mzCheats = AssessCommand.CheatKinds("mz").Count;
            var vxCheats = AssessCommand.CheatKinds("vxace").Count;
            var godotCheats = AssessCommand.CheatKinds("godot").Count;
            Check("体检：各引擎作弊映射", mzCheats > 0 && vxCheats > 0 && godotCheats == 0,
                $"mz {mzCheats} / vxace {vxCheats} / godot {godotCheats}");
        }
        catch (Exception ex)
        {
            Check("体检：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
