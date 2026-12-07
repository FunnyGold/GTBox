using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Maps;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestMapOnly(string root)
    {
        var g = Path.Combine(root, "MapGame");
        var data = Path.Combine(g, "www", "data");
        var js = Path.Combine(g, "www", "js");
        var saveDir = Path.Combine(g, "www", "save");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(js);
        Directory.CreateDirectory(saveDir);
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");
        File.WriteAllText(Path.Combine(js, "rpg_core.js"), "//");
        File.WriteAllText(Path.Combine(js, "plugins.js"), "var $plugins = [" + Environment.NewLine + "];");
        File.WriteAllText(Path.Combine(data, "System.json"), "{\"gameTitle\":\"MapTest\"}");
        File.WriteAllText(Path.Combine(data, "MapInfos.json"),
            "[null,{\"id\":1,\"name\":\"始まりの村\"},{\"id\":2,\"name\":\"魔王城\"}]", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(data, "Map001.json"),
            "{\"displayName\":\"始まりの村\",\"events\":[{\"id\":1,\"name\":\"NPC\",\"pages\":[{\"list\":[" +
            "{\"code\":401,\"parameters\":[\"村へようこそ。\"]},{\"code\":0,\"parameters\":[]}]}]}]}", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(data, "Map002.json"),
            "{\"displayName\":\"魔王城\",\"events\":[{\"id\":1,\"name\":\"魔王\",\"pages\":[{\"list\":[" +
            "{\"code\":401,\"parameters\":[\"よく来たな。\"]},{\"code\":401,\"parameters\":[\"勝負だ。\"]},{\"code\":0,\"parameters\":[]}]}]}]}", new UTF8Encoding(false));

        // 存档里当前地图 = 2
        var saveJson = "{\"map\":{\"@\":\"Game_Map\",\"_mapId\":2},\"player\":{\"@\":\"Game_Player\",\"_x\":3,\"_y\":4}}";
        File.WriteAllText(Path.Combine(saveDir, "file1.rpgsave"), LzString.CompressToBase64(saveJson), new UTF8Encoding(false));

        var game = new GameEntry
        {
            Id = "test-map", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "mv", EngineName = "RPG Maker MV", Title = "MapTest"
        };

        var maps = MapCatalog.Load(game);
        Check("地图：MapInfos 解析", maps.Count == 2 && maps[0].Id == 1 && maps[0].Name == "始まりの村" &&
              maps[1].Display.Contains("魔王城"), string.Join(" / ", maps.Select(m => m.Display)));
        Check("地图：文件名规则", MapCatalog.FileNameOf(1) == "Map001.json" && MapCatalog.FileNameOf(12) == "Map012.json");
        Check("地图：从存档读当前地图", MapCatalog.CurrentMapFromSaves(game) == 2,
            MapCatalog.CurrentMapFromSaves(game)?.ToString() ?? "null");

        // 提取 + 只翻地图 1
        var adapter = EngineRegistry.Get("mv");
        var result = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        var project = new TranslationProject { GameId = game.Id, GameTitle = "MapTest", EngineId = "mv", Segments = result.Segments };
        var settings = AppSettings.CreateDefault();
        settings.ProviderId = "echo";
        settings.CacheEnabled = false;
        settings.ContextScope = "map";
        var service = new TranslationService();
        var mapFile = MapCatalog.FileNameOf(1);
        service.RunAsync(project, settings, new GlossaryStore(), new TranslationCache(),
            s => !s.Excluded && !s.HasTranslation && s.File.EndsWith(mapFile, StringComparison.OrdinalIgnoreCase),
            null, CancellationToken.None).GetAwaiter().GetResult();

        var map1 = project.Segments.Where(s => s.File.EndsWith("Map001.json")).ToList();
        var map2 = project.Segments.Where(s => s.File.EndsWith("Map002.json")).ToList();
        Check("地图：只翻指定地图", map1.Count > 0 && map1.All(s => s.HasTranslation), $"{map1.Count(s => s.HasTranslation)}/{map1.Count}");
        Check("地图：不碰其它地图", map2.Count > 0 && map2.All(s => !s.HasTranslation), $"{map2.Count(s => s.HasTranslation)}/{map2.Count}");
        Check("地图：其它地图仍可后续翻译", map2.All(s => !s.Failed && !s.Excluded), "状态干净");

        // 连翻范围：从 1 往后 3 张（只有 1、2）
        var range = MapCatalog.Range(maps, 1, 3);
        Check("地图：连翻范围", range.Count == 2 && range[0] == 1 && range[1] == 2, string.Join(",", range));
        var gapped = new List<MapInfoItem> { new() { Id = 1 }, new() { Id = 2 }, new() { Id = 5 } };
        var range2 = MapCatalog.Range(gapped, 2, 2);
        Check("地图：连翻跳过缺号", range2.Count == 2 && range2[0] == 2 && range2[1] == 5, string.Join(",", range2));
        var toEnd = MapCatalog.From(gapped, 2);
        Check("地图：翻到地图尾", toEnd.Count == 2 && toEnd[0] == 2 && toEnd[1] == 5, string.Join(",", toEnd));
        Check("地图：尾部之后为空", MapCatalog.From(gapped, 9).Count == 0);

        var entries = new List<QueueEntry>
        {
            new() { GameId = game.Id, GameName = "MapTest", Label = "第一组", Mode = "translate", MapIds = new List<int> { 1, 2 } },
            new() { GameId = "other-game", GameName = "另一个游戏", Label = "第二组", Mode = "apply", MapIds = new List<int> { 5 } }
        };
        QueueStore.Save(entries);
        var loaded = QueueStore.Load();
        Check("队列：持久化往返（跨游戏）", loaded.Count == 2 && loaded[0].Label == "第一组" &&
              loaded[0].MapIds.SequenceEqual(new[] { 1, 2 }) && loaded[1].MapIds[0] == 5 && loaded[1].Mode == "apply" &&
              loaded[1].GameId == "other-game" && loaded[1].GameName == "另一个游戏",
            string.Join(" / ", loaded.Select(e => e.Label)));
        QueueStore.Clear();
        Check("队列：删除持久化", QueueStore.Load().Count == 0);

        var order = new List<int> { 1, 2, 3, 4 };
        QueueOrder.Move(order, 0, 2);
        Check("队列：拖拽排序", order.SequenceEqual(new[] { 2, 3, 1, 4 }), string.Join(",", order));
        QueueOrder.Move(order, 3, 99);
        Check("队列：排序越界夹取", order.SequenceEqual(new[] { 2, 3, 1, 4 }), string.Join(",", order));

        QueueStore.Save(new List<QueueEntry> { new() { GameId = game.Id, Label = "停用项", Enabled = false } });
        Check("队列：启用状态持久化", QueueStore.Load()[0].Enabled == false);
        QueueStore.Clear();

        var qa1 = new QueueItem { Label = "A1", GameName = "A", MapIds = new List<int> { 1 } };
        var qb1 = new QueueItem { Label = "B1", GameName = "B", MapIds = new List<int> { 2 } };
        var qa2 = new QueueItem { Label = "A2", GameName = "A", MapIds = new List<int> { 3 } };
        var qlist = new List<QueueItem> { qa1, qb1, qa2 };
        var moved = QueueOrder.MoveWithinGroup(qlist, qa2, q => q.GameLabel, -1);
        Check("队列：组内上移", moved && qlist[0] == qa2 && qlist[1] == qa1 && qlist[2] == qb1,
            string.Join(",", qlist.Select(q => q.Label)));
        var qa3 = new QueueItem { Label = "A3", GameName = "A", MapIds = new List<int> { 4 } };
        var edgeList = new List<QueueItem> { qa1, qb1, qa2, qa3 };
        var toTopOk = QueueOrder.MoveToGroupEdge(edgeList, qa2, q => q.GameLabel, true);
        Check("队列：组内置顶", toTopOk && edgeList[0] == qa2, string.Join(",", edgeList.Select(q => q.Label)));
        var toBottomOk = QueueOrder.MoveToGroupEdge(edgeList, qa2, q => q.GameLabel, false);
        var groupA = edgeList.Where(q => q.GameLabel == "A").ToList();
        Check("队列：组内置底", toBottomOk && groupA[^1] == qa2,
            string.Join(",", edgeList.Select(q => q.Label)));

        QueueHistoryStore.Clear();
        QueueHistoryStore.Append(new QueueHistoryEntry
        {
            GameId = "g1", GameName = "G", Label = "T1", Mode = "apply", Source = "manual",
            Result = "完成", Done = 3, Total = 3, MapIds = new List<int> { 1, 2 }
        });
        QueueHistoryStore.Append(new QueueHistoryEntry { GameId = "g2", GameName = "G2", Label = "T2", Result = "已翻完" });
        var hist = QueueHistoryStore.Load();
        Check("队列历史：追加与读取", hist.Count == 2 && hist[0].Label == "T2" && hist[1].Label == "T1" &&
              hist[1].GameId == "g1" && hist[1].Mode == "apply" && hist[1].Source == "manual" &&
              hist[1].MapIds.SequenceEqual(new[] { 1, 2 }),
            string.Join(",", hist.Select(h => h.Label)));
        Check("队列历史：显示来源", hist[1].Display.Contains("[手动]") && hist[0].Display.Contains("已翻完"),
            hist[1].Display);
        QueueHistoryStore.Clear();
        Check("队列历史：清空", QueueHistoryStore.Load().Count == 0);
        Check("队列：组内边界", !QueueOrder.MoveWithinGroup(qlist, qa2, q => q.GameLabel, -1));
        // 备份清理
        var tmpSave = Path.Combine(root, "cleanup-test.rpgsave");
        File.WriteAllText(tmpSave, "x");
        for (int i = 0; i < 3; i++) GTBox.Core.Saves.SaveBackup.Create(tmpSave, "selftest-cleanup");
        var beforeCount = GTBox.Core.Saves.SaveBackup.List("selftest-cleanup").Count;
        var (deletedCount, cleanupMsg) = GTBox.Core.Saves.SaveBackup.Cleanup("selftest-cleanup", 2);
        var afterCount = GTBox.Core.Saves.SaveBackup.List("selftest-cleanup").Count;
        Check("备份：清理旧份", beforeCount == 3 && deletedCount == 1 && afterCount == 2,
            $"{beforeCount}->{afterCount} 删除{deletedCount}");
        try { Directory.Delete(Path.Combine(GTBox.Core.AppPaths.SaveEditsDir, "selftest-cleanup"), true); } catch { }
        Check("队列：分组标签", new QueueItem { GameName = "" }.GameLabel == "未分类" &&
              new QueueItem { GameName = "乙女游戏" }.GameLabel == "乙女游戏");

        var qi = new QueueItem { Label = "测试", MapIds = new List<int> { 1, 2, 3 } };
        qi.Label = "改名后";
        Check("队列：重命名", qi.Display.Contains("改名后") && !qi.Display.Contains("测试"), qi.Display);
        Check("队列：显示与状态", qi.Display.Contains("改名后") && qi.Display.Contains("3 张") && qi.Status == "待处理",
            qi.Display + " / " + qi.Status);

        // 只回写地图 1：Map001 写入、Map002 不动
        var only1 = new TranslationProject
        {
            GameId = project.GameId, GameTitle = project.GameTitle, EngineId = project.EngineId,
            SourceLang = project.SourceLang, TargetLang = project.TargetLang, ProviderId = project.ProviderId,
            Segments = project.Segments.Where(s => s.File.EndsWith("Map001.json", StringComparison.OrdinalIgnoreCase)).ToList()
        };
        var patch = adapter.Apply(game, only1, new PatchOptions { CreateBackup = true }, null, CancellationToken.None);
        var text1 = File.ReadAllText(Path.Combine(data, "Map001.json"));
        var text2 = File.ReadAllText(Path.Combine(data, "Map002.json"));
        Check("地图：只回写单张地图", patch.FilesChanged == 1 && text1.Contains("【译】") && !text2.Contains("【译】"),
            patch.Summary);
        var restored = new GTBox.Core.Storage.BackupService().Restore(game, patch.BackupId!);
        Check("地图：单图回写可还原", restored.ok && !File.ReadAllText(Path.Combine(data, "Map001.json")).Contains("【译】"),
            restored.message);
    }
}
