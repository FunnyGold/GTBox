using System.IO;
using System.Text;
using GTBox.Core.Saves;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestSave(string root)
    {
        var g = Path.Combine(root, "SaveGame");
        var data = Path.Combine(g, "www", "data");
        var saveDir = Path.Combine(g, "www", "save");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(saveDir);
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");
        File.WriteAllText(Path.Combine(data, "Items.json"), "[null,{\"name\":\"やくそう\"},{\"name\":\"魔力の水\"},{\"name\":\"聖水\"}]");
        File.WriteAllText(Path.Combine(data, "Weapons.json"), "[null,{\"name\":\"銅の剣\"}]");
        File.WriteAllText(Path.Combine(data, "Actors.json"), "[null,{\"name\":\"アリス\"},{\"name\":\"ボブ\"}]");

        var json = "{\"system\":{\"@\":\"Game_System\",\"_saveCount\":3},\"switches\":{\"@\":\"Game_Switches\",\"_data\":[null,true,false,false,true]},\"variables\":{\"@\":\"Game_Variables\",\"_data\":[null,0,123,\"勇者の名前\",0]},\"party\":{\"@\":\"Game_Party\",\"_gold\":12345,\"_steps\":88,\"_items\":{\"1\":5,\"2\":0,\"3\":2},\"_weapons\":{\"1\":1},\"_armors\":{}},\"actors\":{\"@\":\"Game_Actors\",\"_data\":[null,{\"@\":\"Game_Actor\",\"_actorId\":1,\"_name\":\"アリス\",\"_classId\":1,\"_level\":7,\"_hp\":120,\"_mp\":30,\"_tp\":0,\"_exp\":{\"1\":1500}}]},\"map\":{\"@\":\"Game_Map\",\"_mapId\":5},\"player\":{\"@\":\"Game_Player\",\"_x\":12,\"_y\":8},\"timer\":{\"@\":\"Game_Timer\",\"_frames\":0}}";

        // ── MV：LZString 压缩 ──
        var mvPath = Path.Combine(saveDir, "file1.rpgsave");
        File.WriteAllText(mvPath, LzString.CompressToBase64(json), new UTF8Encoding(false));

        var save = RpgMakerSave.Load(mvPath, "mv");
        Check("存档：MV 解压", save.JsonText == json && save.Compressed, save.JsonText.Length + " 字符");

        // 快捷填充（只改 NewValue，不动原值）
        var quickFields = RpgMakerSaveScanner.Scan(save, GameDataNames.Load(g, "mv"));
        var goldFilled = SaveQuickActions.FillGold(quickFields);
        var levelFilled = SaveQuickActions.FillLevels(quickFields);
        var itemFilled = SaveQuickActions.FillItemCounts(quickFields);
        Check("存档：快捷满钱", goldFilled == 1 &&
              quickFields.First(f => f.Path == "party._gold").NewValue == SaveQuickActions.MaxGold.ToString(),
            quickFields.First(f => f.Path == "party._gold").NewValue);
        Check("存档：快捷满级", levelFilled >= 1 &&
              quickFields.Where(f => f.Label.EndsWith("· 等级")).All(f => f.NewValue == SaveQuickActions.MaxLevel.ToString()),
            $"{levelFilled} 个等级");
        Check("存档：快捷道具×99", itemFilled >= 1 &&
              quickFields.Where(SaveQuickActions.IsItemCount).All(f => f.NewValue == "99"),
            $"{itemFilled} 个道具");
        var names = GameDataNames.Load(g, "mv");
        var fields = RpgMakerSaveScanner.Scan(save, names);
        Check("存档：字段扫描", fields.Count >= 10, $"{fields.Count} 个字段");
        Check("存档：金钱", fields.Any(f => f.Path == "party._gold" && f.Value == "12345"));
        Check("存档：道具名称", fields.Any(f => f.Path == "party._items.1" && f.Label == "やくそう"),
            string.Join(" / ", fields.Where(f => f.Group == "道具").Select(f => f.Label)));
        Check("存档：只列非零数量", !fields.Any(f => f.Path == "party._items.2"), "数量 0 的道具不应出现");
        Check("存档：角色字段", fields.Any(f => f.Label == "アリス · 等级" && f.Value == "7"));
        Check("存档：经验（职业 id）", fields.Any(f => f.Path == "actors._data[1]._exp.1" && f.Value == "1500"));
        Check("存档：只列已开启的开关", fields.Count(f => f.Group == "开关") == 2,
            string.Join(",", fields.Where(f => f.Group == "开关").Select(f => f.Path)));
        Check("存档：只列非空变量", fields.Count(f => f.Group == "变量") == 2,
            string.Join(",", fields.Where(f => f.Group == "变量").Select(f => f.Path)));
        Check("存档：位置", fields.Any(f => f.Path == "map._mapId" && f.Value == "5") &&
                          fields.Any(f => f.Path == "player._x" && f.Value == "12"));

        // 精确修改：只动数值本身
        var goldNode = save.Json.Find("party._gold")!;
        var beforeText = save.JsonText;
        Check("存档：改金钱", save.TrySet("party._gold", "777", out var err1), err1);
        var afterText = save.JsonText;
        Check("存档：只改目标字节",
            afterText.Length == beforeText.Length - 2 &&
            afterText[..goldNode.Start] == beforeText[..goldNode.Start] &&
            afterText[(goldNode.Start + 3)..] == beforeText[(goldNode.End)..],
            $"长度 {beforeText.Length} → {afterText.Length}");

        Check("存档：非法数字被拒", !save.TrySet("party._gold", "abc", out var err2) && err2.Contains("数字"), err2);
        Check("存档：不存在的路径被拒", !save.TrySet("party._nothing", "1", out var err3) && err3.Contains("找不到"), err3);
        Check("存档：开关可改", save.TrySet("switches._data[2]", "true", out var err4), err4);

        var backup = SaveBackup.Create(mvPath, "test-save", "自测");
        Check("存档：备份", File.Exists(backup.BackupPath) && new FileInfo(backup.BackupPath).Length > 0);

        save.SaveTo(mvPath);
        var reloaded = RpgMakerSave.Load(mvPath, "mv");
        Check("存档：写入并回读", reloaded.JsonText == save.JsonText &&
              reloaded.Json.Find("party._gold")?.AsNumber() == 777,
            "gold=" + reloaded.Json.Find("party._gold")?.Raw);

        var restored = SaveBackup.Restore(backup, mvPath);
        Check("存档：备份还原", restored.ok && File.ReadAllText(mvPath) != save.Encode() &&
              RpgMakerSave.Load(mvPath, "mv").Json.Find("party._gold")?.AsNumber() == 12345, restored.message);

        // ── MZ：明文 JSON ──
        var mzPath = Path.Combine(saveDir, "file1.rmmzsave");
        File.WriteAllText(mzPath, json, new UTF8Encoding(false));
        var mz = RpgMakerSave.Load(mzPath, "mz");
        Check("存档：MZ 读取", !mz.Compressed && mz.JsonText == json);
        Check("存档：MZ 修改", mz.TrySet("variables._data[2]", "9999", out var err5), err5);
        mz.SaveTo(mzPath);
        Check("存档：MZ 明文写回", File.ReadAllText(mzPath).Contains("\"_data\":[null,0,9999,"),
            "写回后仍是明文 JSON");

        // ── 自定义字段（单独一份存档）──
        var customJson = "{\"party\":{\"@\":\"Game_Party\",\"_gold\":1},\"myPlugin\":{\"_custom\":42,\"_flag\":true,\"_label\":\"hello\"}}";
        var customPath = Path.Combine(saveDir, "file2.rpgsave");
        File.WriteAllText(customPath, LzString.CompressToBase64(customJson), new UTF8Encoding(false));
        var custom = RpgMakerSave.Load(customPath, "mv");
        var known = RpgMakerSaveScanner.Scan(custom, names);
        var all = RpgMakerSaveScanner.Scan(custom, names, includeAll: true);
        Check("存档：默认不列自定义字段", !known.Any(f => f.Path == "myPlugin._custom"),
            string.Join(",", known.Select(f => f.Path)));
        Check("存档：全部字段列出自定义值", all.Any(f => f.Path == "myPlugin._custom" && f.Value == "42") &&
              all.Any(f => f.Path == "myPlugin._flag" && f.Value == "true") &&
              all.Any(f => f.Path == "myPlugin._label" && f.Value == "hello"), $"{all.Count} 个字段");

        // ── 存档目录猜测 ──
        Check("存档：猜游戏根目录", RpgMakerSaveScanner.GuessGameRoot(mvPath) == g,
            RpgMakerSaveScanner.GuessGameRoot(mvPath) ?? "null");
    }
}
