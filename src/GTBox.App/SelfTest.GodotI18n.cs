using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.App;

/// <summary>Godot 官方 i18n 表（i18n/&lt;locale&gt;.json）的提取自测。</summary>
public static partial class SelfTest
{
    private static void TestGodotI18n(string root)
    {
        var src = Path.Combine(root, "GodotI18nSrc");
        var g = Path.Combine(root, "GodotI18nGame");
        if (Directory.Exists(g)) Directory.Delete(g, true);
        if (Directory.Exists(src)) Directory.Delete(src, true);
        Directory.CreateDirectory(Path.Combine(src, "i18n"));
        Directory.CreateDirectory(g);

        File.WriteAllText(Path.Combine(src, "i18n", "en.json"),
            "{\"a1\":\"Start New Game\",\"a2\":\"Would you like to load your save?\",\"a3\":\"GPS\"}", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(src, "i18n", "zh_CN.json"),
            "{\"a1\":\"开始新游戏\",\"a2\":\"要读取存档吗？\",\"a3\":\"GPS\"}", new UTF8Encoding(false));

        // 造一个独立 pck（非内嵌），放进假游戏目录
        var made = GodotPck.FromDirectory(src, 2, "4.4.1");
        File.WriteAllBytes(Path.Combine(g, "game.pck"), made.Build());
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");

        var game = new GameEntry
        {
            Id = "test-godot-i18n", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "godot", EngineName = "Godot", Title = "Test Godot i18n"
        };
        var adapter = EngineRegistry.Get("godot");
        var res = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);

        var i18n = res.Segments.Where(s => s.File.StartsWith("i18n/", StringComparison.OrdinalIgnoreCase)).ToList();
        Check("Godot i18n 表被当作文本源提取", i18n.Count >= 2, $"i18n 条目 {i18n.Count} 条");
        Check("Godot i18n 取的是源语言（en）",
            i18n.Any(s => s.Original == "Start New Game") &&
            i18n.Any(s => s.Original.StartsWith("Would you like", StringComparison.Ordinal)),
            string.Join(" / ", i18n.Select(s => s.Original).Take(4)));
        Check("Godot i18n 不会把译文当原文",
            i18n.All(s => s.Original != "开始新游戏"), string.Join(" / ", i18n.Select(s => s.Original).Take(4)));
        Check("Godot i18n 的 Locator 是哈希键",
            i18n.Count > 0 && i18n.All(s => s.Locator.Length > 0 && !s.Locator.Contains('/')),
            i18n.FirstOrDefault()?.Locator ?? "(无)");
    }
}
