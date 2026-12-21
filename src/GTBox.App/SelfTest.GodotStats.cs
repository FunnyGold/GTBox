using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.App;

/// <summary>Godot 覆盖统计：Excluded 已填译文不写入、不计入 Filled/Written，但仍计入项目覆盖总量。</summary>
public static partial class SelfTest
{
    private static void TestGodotPatchStats(string root)
    {
        var dir = Path.Combine(root, "GodotStatsExcluded");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        var src = Path.Combine(dir, "src");
        Directory.CreateDirectory(Path.Combine(src, "i18n"));
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(src, "keep.json"), """{"Hello":"Hello"}""", utf8);
        File.WriteAllText(Path.Combine(src, "excluded.json"), """{"Secret":"Secret"}""", utf8);
        File.WriteAllText(Path.Combine(src, "same.json"), """{"Same":"Same"}""", utf8);
        File.WriteAllText(Path.Combine(src, "secret.tscn"), "[node] Secret", utf8);
        File.WriteAllText(Path.Combine(src, "empty.tscn"), "[node] Empty", utf8);
        File.WriteAllText(Path.Combine(src, "i18n", "en.json"), """{"Hello":"Hello"}""", utf8);
        var pckPath = Path.Combine(dir, "game.pck");
        File.WriteAllBytes(pckPath, GodotPck.FromDirectory(src).Build());
        File.WriteAllBytes(Path.Combine(dir, "game.exe"), new byte[16]);
        var game = new GameEntry
        {
            Id = "selftest-godot-stats", RootDir = dir, ExePath = Path.Combine(dir, "game.exe"),
            EngineId = "godot", EngineName = "Godot", Title = "GodotStats"
        };
        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = game.Title, EngineId = "godot", SourceLang = "en", TargetLang = "zh-CN",
            Segments =
            {
                new Segment { File = "pck|keep.json", Locator = "0", Original = "Hello", Translated = "你好", Kind = "message" },
                new Segment { File = "pck|excluded.json", Locator = "0", Original = "Secret", Translated = "机密", Kind = "message", Excluded = true },
                new Segment { File = "pck|same.json", Locator = "0", Original = "Same", Translated = "Same", Kind = "message" },
                new Segment { File = "pck|secret.tscn", Locator = "0", Original = "Secret", Translated = "秘密", Kind = "message", Excluded = true },
                new Segment { File = "pck|empty.tscn", Locator = "0", Original = "Empty", Translated = "", Kind = "message", Excluded = true },
                new Segment { File = "i18n/en.json", Locator = "Hello", Original = "Hello", Translated = "你好", Kind = "message", Excluded = true },
            }
        };

        var stats = new GodotPatchStats();
        var patch = new GodotAdapter().ApplyCore(game, project, new PatchOptions { CreateBackup = false }, null,
            CancellationToken.None, mergeI18nInPlace: true, safeTextOnly: true, statsArg: stats);
        var after = GodotPck.Read(pckPath);
        string Read(string name) => Encoding.UTF8.GetString(after.ReadData(after.Find(name)!));
        var warn = string.Join(" | ", patch.Warnings);
        Check("Godot 统计：Excluded 已填译文不写入、不计入 FilledTotal/Written，但保留在覆盖总量",
            patch.ValuesChanged == 1 && patch.FilesChanged == 1 && stats.Committed &&
            stats.Written == 1 && stats.FilledTotal == 2 && stats.SameAsOriginal == 1 &&
            stats.ExcludedFilled == 3 && stats.ExcludedUnsafeFilled == 1 &&
            stats.AllByExt.GetValueOrDefault(".json") == 3 && stats.AllByExt.GetValueOrDefault(".tscn") == 2 &&
            stats.AllByExt.GetValueOrDefault("i18n/*.json") == 1 && stats.AllByExt.Values.Sum() == 6 &&
            stats.FilledByExt.GetValueOrDefault(".json") == 2 && stats.FilledByExt.Values.Sum() == 2 &&
            stats.WrittenByExt.GetValueOrDefault(".json") == 1 && stats.WrittenByExt.Values.Sum() == 1 &&
            stats.UnsafeAllByExt.GetValueOrDefault(".tscn") == 2 && stats.UnsafeFilledByExt.Count == 0 &&
            stats.UnwrittenByReason.Values.Sum() == stats.SameAsOriginal &&
            Read("keep.json").Contains("你好") && Read("excluded.json") == """{"Secret":"Secret"}""" &&
            Read("secret.tscn") == "[node] Secret" && Read("empty.tscn") == "[node] Empty" &&
            Read("i18n/en.json") == """{"Hello":"Hello"}""" && after.Find("i18n/zh_CN.json") is null &&
            warn.Contains("已填译文 2 条：实际写入 1 条，跳过/未匹配 1 条") &&
            warn.Contains("已排除 3 条已填译文") && warn.Contains("项目共 6 条，只有 2 条已填译文，其余 1 条尚未翻译"),
            $"filled={stats.FilledTotal} written={stats.Written} excludedFilled={stats.ExcludedFilled} excludedUnsafe={stats.ExcludedUnsafeFilled} values={patch.ValuesChanged} warn={warn}");
    }
}
