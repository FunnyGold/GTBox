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

        // ── 写回：生成 i18n/zh_CN.json ──
        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = "Test Godot i18n", EngineId = "godot",
            SourceLang = "en", TargetLang = "zh-CN", Segments = res.Segments
        };
        foreach (var s in project.Segments)
            if (s.Original == "Start New Game") s.Translated = "开始新游戏";
            else if (s.Original.StartsWith("Would you like", StringComparison.Ordinal)) s.Translated = "要读取存档吗？";

        var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        Check("Godot i18n 写回成功", patch.ChangedPaths.Count == 1 && patch.ValuesChanged >= 2, patch.Summary);

        var after = GodotPck.Read(Path.Combine(g, "game.pck"));
        var zhEntry = after.Find("i18n/zh_CN.json");
        Check("Godot i18n 生成了目标语言表", zhEntry is not null, zhEntry?.Path ?? "(没有 zh_CN.json)");
        if (zhEntry is not null)
        {
            var text = System.Text.Encoding.UTF8.GetString(after.ReadData(zhEntry));
            Check("Godot i18n 表内容是译文",
                text.Contains("开始新游戏") && text.Contains("要读取存档吗？"), text[..Math.Min(80, text.Length)]);
            Check("Godot i18n 表保留原键", text.Contains("\"a1\"") && text.Contains("\"a2\""), "");
        }

        // ── 内嵌 pck：造一个 exe（512 字节前缀 + pck + trailer），验证重写 ──
        var g2 = Path.Combine(root, "GodotEmbedded");
        if (Directory.Exists(g2)) Directory.Delete(g2, true);
        Directory.CreateDirectory(g2);
        var pckBytes = made.Build();
        var exePath = Path.Combine(g2, "Embedded.exe");
        using (var fs = File.Create(exePath))
        {
            var prefix = new byte[512];
            for (int i = 0; i < prefix.Length; i++) prefix[i] = (byte)(i & 0xFF);
            fs.Write(prefix);
            fs.Write(pckBytes);
            var trailer = new byte[12];
            BitConverter.GetBytes((ulong)pckBytes.Length).CopyTo(trailer, 0);
            BitConverter.GetBytes(0x43504447u).CopyTo(trailer, 8);
            fs.Write(trailer);
        }
        var beforePrefix = File.ReadAllBytes(exePath)[..512];

        var game2 = new GameEntry
        {
            Id = "test-godot-embedded", ExePath = exePath, RootDir = g2,
            EngineId = "godot", EngineName = "Godot", Title = "Test Godot embedded"
        };
        var res2 = adapter.Extract(game2, new ExtractionOptions(), null, CancellationToken.None);
        var proj2 = new TranslationProject
        {
            GameId = game2.Id, GameTitle = "Test Godot embedded", EngineId = "godot",
            SourceLang = "en", TargetLang = "zh-CN", Segments = res2.Segments
        };
        foreach (var s in proj2.Segments)
            if (s.Original == "Start New Game") s.Translated = "开始新游戏";

        var patch2 = adapter.Apply(game2, proj2, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        Check("Godot 内嵌 pck 的 exe 可写回", patch2.ChangedPaths.Count == 1, patch2.Summary);

        var afterExe = GodotPck.Read(exePath);
        Check("Godot 内嵌 exe 重写后仍能解析", afterExe.IsEmbedded && afterExe.Find("i18n/zh_CN.json") is not null,
            $"内嵌={afterExe.IsEmbedded}，条目 {afterExe.Entries.Count}");
        var afterPrefix = File.ReadAllBytes(exePath)[..512];
        Check("Godot 内嵌 exe 的前缀字节未被改动", afterPrefix.AsSpan().SequenceEqual(beforePrefix), "");
    }

    /// <summary>
    /// Godot 的 i18n 源语言选择：优先 --from（SourceLang），再按 en/ja/jp/ru/ko 兜底。
    /// 原来写死 en→ja→jp→ru→ko，导致 zh/es/fr/de 做原文的游戏整表跳过。
    /// 方法在 Core 里是 internal，这里用反射测。
    /// </summary>
    private static void TestGodotI18nSource()
    {
        var method = typeof(GTBox.Core.Engines.GodotAdapter).GetMethod("PickI18nSource",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (method is null)
        {
            Check("Godot i18n：找到源语言选择方法", false, "找不到 PickI18nSource");
            return;
        }
        string? Pick(string[] keys, string? src)
            => (string?)method.Invoke(null, new object?[] { keys, src });

        Check("Godot i18n：显式 --from ja 时选 ja 表",
            Pick(new[] { "en", "ja", "zh_CN" }, "ja") == "ja", "");
        Check("Godot i18n：--from es 这类非默认语言也能选（以前直接整表跳过）",
            Pick(new[] { "es", "fr", "de" }, "es") == "es", "");
        Check("Godot i18n：--from 支持带地区（pt-BR → pt_BR 表）",
            Pick(new[] { "pt_BR", "en" }, "pt-BR") == "pt_BR", "");
        Check("Godot i18n：没给 --from 时按 en 兜底",
            Pick(new[] { "ja", "en" }, null) == "en", "");
        Check("Godot i18n：en 缺失时按 ja/jp/ru/ko 兜底",
            Pick(new[] { "fr", "ja" }, null) == "ja", "");
        Check("Godot i18n：只有 zh 表时宁可不提（不把译文当原文）",
            Pick(new[] { "zh_CN" }, "en") is null, "");
        Check("Godot i18n：全是未知语言时也不瞎猜",
            Pick(new[] { "xx", "yy" }, null) is null, "");
    }
}
