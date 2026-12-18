using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Kirikiri;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestXp3(string root)
    {
        var g = Path.Combine(root, "KiriGame");
        Directory.CreateDirectory(g);
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");

        var script = string.Join("\n", new[]
        {
            "*start",
            "#アリス",
            "こんにちは[p]",
            "[l]",
            "[cm]",
            "さようなら[p]",
            ""
        });
        var scriptBytes = Encoding.UTF8.GetBytes(script);
        var readme = Encoding.ASCII.GetBytes("this entry must stay byte-identical");
        var xp3Path = Path.Combine(g, "scenario.xp3");
        Xp3Builder.Build(xp3Path, new List<Xp3NewEntry>
        {
            Xp3NewEntry.FromData("scenario/start.ks", scriptBytes, compress: true),
            Xp3NewEntry.FromData("image/readme.txt", readme, compress: false)
        });

        // 1) 自己写出来的归档能被自己读回来
        var arc = Xp3Archive.Open(xp3Path);
        Check("XP3 读取（自建归档）", arc.Entries.Count == 2 && arc.WideChunks,
            string.Join(" / ", arc.Entries.Select(e => e.Name)));
        var rt = arc.Read(arc.Entries.First(e => e.Name.EndsWith(".ks")));
        Check("XP3 读取内容正确", Encoding.UTF8.GetString(rt) == script);

        var det = EngineDetector.Detect(Path.Combine(g, "Game.exe"));
        Check("XP3 引擎识别", det.EngineId == "kirikiri", det.Reason);

        var game = new GameEntry
        {
            Id = "test-xp3", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "kirikiri", EngineName = "Kirikiri 2 / Z", Title = "Test XP3"
        };
        var adapter = EngineRegistry.Get("kirikiri");
        var result = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("XP3 提取", result.Segments.Count == 2 &&
              result.Segments.All(s => s.File == "scenario.xp3::scenario/start.ks"),
            result.Summary);
        Check("XP3 行号定位", result.Segments[0].Locator == "3" && result.Segments[1].Locator == "6",
            string.Join(",", result.Segments.Select(s => s.Locator)));

        var beforeBytes = File.ReadAllBytes(xp3Path);
        var beforeReadme = Xp3Archive.Open(xp3Path).ReadPackedSegments(
            Xp3Archive.Open(xp3Path).Entries.First(e => e.Name.EndsWith("readme.txt")));

        var project = new TranslationProject { GameId = game.Id, GameTitle = "Test XP3", EngineId = "kirikiri", Segments = result.Segments };
        foreach (var s in project.Segments) s.Translated = "译:" + s.Original;
        var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = true }, null, CancellationToken.None);
        Check("XP3 回写（重打包）", patch.FilesChanged == 1 && patch.ValuesChanged == 2, patch.Summary);

        var after = Xp3Archive.Open(xp3Path);
        Check("XP3 重打包后可解析", after.Entries.Count == 2);
        var ksAfter = Encoding.UTF8.GetString(after.Read(after.Entries.First(e => e.Name.EndsWith(".ks"))));
        Check("XP3 译文写入正确", ksAfter.Contains("译:こんにちは[p]") && ksAfter.Contains("译:さようなら[p]"),
            ksAfter.Replace("\n", "\\n"));
        Check("XP3 控制标签保留", ksAfter.Contains("[l]") && ksAfter.Contains("[cm]"));

        var afterReadme = after.ReadPackedSegments(after.Entries.First(e => e.Name.EndsWith("readme.txt")));
        Check("XP3 未修改条目字节不变",
            beforeReadme.Count == afterReadme.Count && beforeReadme.Zip(afterReadme).All(p => p.First.SequenceEqual(p.Second)));

        // 小脚本压缩后反而更大，会被自动改成 stored —— 这里单独验证"可压缩的内容确实压缩了"
        var compData = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("こんにちは、いい天気ですね。", 300)));
        var compPath = Path.Combine(g, "scenario2.xp3");
        Xp3Builder.Build(compPath, new List<Xp3NewEntry>
        {
            Xp3NewEntry.FromData("s/comp.ks", compData, compress: true)
        });
        var compArc = Xp3Archive.Open(compPath);
        var compEntry = compArc.Entries[0];
        Check("XP3 压缩条目", compEntry.Segments[0].IsCompressed && compEntry.PackedSize < compData.Length &&
              compArc.Read(compEntry).SequenceEqual(compData),
            $"{compData.Length} → {compEntry.PackedSize} 字节，flags={compEntry.Segments[0].Flags}");
        File.Delete(compPath);

        var restore = new BackupService().Restore(game, patch.BackupId!);
        Check("XP3 还原", restore.ok && File.ReadAllBytes(xp3Path).SequenceEqual(beforeBytes), restore.message);

        // 2) 损坏的归档要给出明确错误
        var bad = Path.Combine(root, "bad.xp3");
        File.WriteAllBytes(bad, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19 });
        var threw = false;
        try { Xp3Archive.Open(bad); } catch (InvalidDataException) { threw = true; }
        Check("XP3 损坏文件报错", threw);

        // 3) 散装 .ks 也走同一个适配器
        var loose = Path.Combine(g, "scenario");
        Directory.CreateDirectory(loose);
        File.WriteAllText(Path.Combine(loose, "extra.ks"), "*start\nこんにちは[p]\n", new UTF8Encoding(false));
        var result2 = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("XP3 适配器兼容散装脚本", result2.Segments.Any(s => s.File.EndsWith("extra.ks")),
            result2.Summary);
    }
}
