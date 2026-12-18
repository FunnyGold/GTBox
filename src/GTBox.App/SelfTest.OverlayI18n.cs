using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Overlay;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>路线 B（实验）：从关卡 JSON 的 textKeys 配译文，产出 i18n 表；以及 index.json 注册。</summary>
    private static void TestOverlayI18n()
    {
        try
        {
            // 造一个和游戏关卡同构的 JSON：text + textKeys 一一对应
            var levelJson = """
            {
              "format": "luminati-level",
              "objects": [
                { "id": "sign_1", "text": ["Morning, love!", "The Old Mine"],
                  "textKeys": { "text": ["AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB"] } },
                { "id": "npc", "text": "Chunchunmaru Dev",
                  "textKeys": { "text": ["CCCCCCCCCCCCCCCCCCCCCCCCCCCCCCCC"] } }
              ]
            }
            """;

            var dir = Path.Combine(AppPaths.DataDir, "selftest-i18n");
            Directory.CreateDirectory(Path.Combine(dir, "game", "levels"));
            File.WriteAllText(Path.Combine(dir, "game", "levels", "farm.json"), levelJson);

            var translations = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [OverlayPackage.Normalize("Morning, love!")] = "早上好，亲爱的！",
                [OverlayPackage.Normalize("The Old Mine")] = "老矿洞",
                [OverlayPackage.Normalize("Chunchunmaru Dev")] = "春春丸工作室"
            };

            var game = new GameEntry
            {
                Id = "selftest-i18n", Title = "i18n", EngineId = "electron",
                ExePath = Path.Combine(dir, "Game.exe"), RootDir = dir
            };
            var pack = ElectronI18nPack.Build(game, translations);
            Check("路线B：能按 textKeys 配对译出 units",
                pack.Units.Count == 3 && pack.SourceCount == 3 && pack.UnmatchedCount == 0,
                $"units {pack.Units.Count} / 原文 {pack.SourceCount} / 未匹配 {pack.UnmatchedCount}");

            var tableJson = pack.ToTableJson();
            using (var doc = JsonDocument.Parse(tableJson))
            {
                var root = doc.RootElement;
                var units = root.GetProperty("units");
                var ok = root.GetProperty("format").GetString() == "luminati-i18n" &&
                         root.GetProperty("version").GetInt32() == 3 &&
                         root.GetProperty("lang").GetString() == "zh" &&
                         keyOk(units, "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "早上好，亲爱的！");
                Check("路线B：表 JSON 结构正确（format/version/units 配对）", ok, tableJson.Length + " 字符");

                static bool keyOk(JsonElement units, string key, string expect)
                {
                    if (!units.TryGetProperty(key, out var unit)) return false;
                    return unit.GetProperty("target").GetString() == expect &&
                           unit.GetProperty("source").GetString()?.Length > 0;
                }
            }

            // index.json 注册（用游戏真实结构）
            var index = """{"format":"luminati-i18n-index","version":1,"languages":{"zh":{"tables":["common"]}}}""";
            var patched = ElectronI18nPack.PatchIndex(index, "zh", "levels/gtbox");
            var twice = ElectronI18nPack.PatchIndex(patched, "zh", "levels/gtbox");
            using var doc2 = JsonDocument.Parse(twice);
            var tables = doc2.RootElement.GetProperty("languages").GetProperty("zh").GetProperty("tables");
            var count = tables.GetArrayLength();
            Check("路线B：index.json 能注册我们的表（重复注册不重复加）",
                count == 2 && patched.Contains("levels/gtbox"), $"{count} 张表");

            Directory.Delete(dir, true);
        }
        catch (Exception ex)
        {
            Check("路线B：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
