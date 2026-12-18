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

            // 批量扫描：两个子目录各一个 MV，深度 1 应扫到 2 个
            for (var i = 1; i <= 2; i++)
            {
                var sub = Path.Combine(root, $"Batch{i}");
                var subData = Path.Combine(sub, "www", "data");
                Directory.CreateDirectory(subData);
                File.WriteAllBytes(Path.Combine(sub, "Game.exe"), [0x4D, 0x5A, 0x90, 0x00]);
                File.WriteAllText(Path.Combine(subData, "System.json"),
                    $$"""{"gameTitle":"Batch {{i}}","currencyUnit":"Gold"}""", new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(subData, "Map001.json"),
                    """{"events":[{"pages":[{"list":[{"code":401,"parameters":["A quiet road."]}]}]}]}""",
                    new UTF8Encoding(false));
            }
            var scanned = AssessCommand.Scan(root, 1, 30, true);
            var scannedIds = scanned.Select(r => r.EngineId).ToList();
            Check("体检：批量扫描能扫到多个游戏且识别引擎",
                scanned.Count >= 2 && scannedIds.Count(id => id == "mv") >= 2,
                $"{scanned.Count} 个：{string.Join(",", scannedIds)}");
            var scannedNoExtract = AssessCommand.Scan(root, 1, 30, false);
            Check("体检：--no-extract 不跑提取（条数为 0 且有说明）",
                scannedNoExtract.Count > 0 && scannedNoExtract.All(r => r.Segments == 0) &&
                scannedNoExtract[0].Notes.Any(n => n.Contains("未实测")),
                scannedNoExtract.FirstOrDefault()?.Notes.FirstOrDefault() ?? "");

            // 分类目录（「完结」这类）被当成游戏时，标题要用 exe 名
            var catDir = Path.Combine(root, "完结");
            var catData = Path.Combine(catDir, "www", "data");
            Directory.CreateDirectory(catData);
            File.WriteAllBytes(Path.Combine(catDir, "SomeGame.exe"), [0x4D, 0x5A, 0x90, 0x00]);
            File.WriteAllText(Path.Combine(catData, "System.json"), """{"gameTitle":"X","currencyUnit":"Y"}""", new UTF8Encoding(false));
            var catReport = AssessCommand.Probe(catDir, 30);
            Check("体检：分类目录用 exe 名当标题", catReport.Title == "SomeGame", catReport.Title);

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
