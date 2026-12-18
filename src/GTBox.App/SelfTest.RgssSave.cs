using System.IO;
using System.Text;
using GTBox.Core.Rgss;
using GTBox.Core.Saves;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestRgssSave(string root)
    {
        // 构造一个 Ace 风格存档：Hash{ :party, :actors, :switches, :variables, :map, :player }
        var bytes = M.Doc(M.Hash(
            (M.Sym("party"), M.Obj("Game_Party",
                ("@gold", M.Int(12345)),
                ("@steps", M.Int(88)),
                ("@items", M.Hash((M.Int(1), M.Int(5)), (M.Int(2), M.Int(0)))))),
            (M.Sym("actors"), M.Obj("Game_Actors",
                ("@data", M.Arr(M.Nil(),
                    M.Obj("Game_Actor",
                        ("@name", M.Str("アリス")),
                        ("@level", M.Int(7)),
                        ("@hp", M.Int(120)),
                        ("@exp", M.Hash((M.Int(1), M.Int(1500))))))))),
            (M.Sym("switches"), M.Obj("Game_Switches",
                ("@data", M.Arr(M.Nil(), M.Bool(true), M.Bool(false), M.Bool(true))))),
            (M.Sym("variables"), M.Obj("Game_Variables",
                ("@data", M.Arr(M.Nil(), M.Int(42), M.Int(0))))),
            (M.Sym("map"), M.Obj("Game_Map", ("@map_id", M.Int(5)))),
            (M.Sym("player"), M.Obj("Game_Player", ("@x", M.Int(12)), ("@y", M.Int(8))))
        ));

        var saveDir = Path.Combine(root, "SaveGame", "SaveData");
        Directory.CreateDirectory(saveDir);
        var savePath = Path.Combine(saveDir, "Save1.rvdata2");
        File.WriteAllBytes(savePath, bytes);

        var doc = RgssSaveDocument.Load(savePath);
        Check("RGSS 存档：解析完整", doc.Complete && doc.Doc.Scalars.Count > 8,
            $"complete={doc.Complete} scalars={doc.Doc.Scalars.Count}");

        var fields = doc.Scan();
        Check("RGSS 存档：字段扫描", fields.Count >= 10, $"{fields.Count} 个字段：{string.Join(" / ", fields.Take(6).Select(f => f.Label))}");
        Check("RGSS 存档：金钱", fields.Any(f => f.Label == "金钱" && f.Value == "12345"));
        Check("RGSS 存档：角色等级", fields.Any(f => f.Label == "アリス · 等级" && f.Value == "7"),
            string.Join(" / ", fields.Where(f => f.Group == "角色").Select(f => f.Label + "=" + f.Value)));
        Check("RGSS 存档：只列已开启开关", fields.Count(f => f.Group == "开关") == 2,
            string.Join(",", fields.Where(f => f.Group == "开关").Select(f => f.Label)));
        Check("RGSS 存档：只列非零变量", fields.Count(f => f.Group == "变量") == 1);
        Check("RGSS 存档：道具（非零）", fields.Any(f => f.Path.Contains("@items[1]") && f.Value == "5") &&
                                     !fields.Any(f => f.Path.Contains("@items[2]")), "items[2]=0 不应出现");
        Check("RGSS 存档：经验", fields.Any(f => f.Label.EndsWith("经验") && f.Value == "1500"));
        Check("RGSS 存档：位置", fields.Any(f => f.Label == "地图 ID" && f.Value == "5") &&
                              fields.Any(f => f.Label == "X" && f.Value == "12"));

        // 先备份原文件（后面要还原）
        var backup = SaveBackup.Create(savePath, "test-rgss", "自测");

        // 第一步：只改金钱，验证"其余字节一个不动"
        var gold = fields.First(f => f.Label == "金钱");
        var goldNode = (MarshalScalar)gold.Handle!;
        var before = doc.Raw.ToArray();
        gold.NewValue = "999";
        var (changed1, errors1) = doc.ApplyEdits(new[] { gold });
        Check("RGSS 存档：应用修改", changed1 == 1 && errors1.Count == 0, string.Join("；", errors1));
        Check("RGSS 存档：文件长度不变", doc.Raw.Length == before.Length, $"{before.Length} → {doc.Raw.Length}");
        Check("RGSS 存档：只改目标字节",
            doc.Raw.Take(goldNode.Start).SequenceEqual(before.Take(goldNode.Start)) &&
            doc.Raw.Skip(goldNode.End).SequenceEqual(before.Skip(goldNode.End)),
            "应只有金钱那 3 个字节不同");

        // 第二步：改等级和开关
        var rescan = doc.Scan();
        var level = rescan.First(f => f.Label.EndsWith("等级"));
        level.NewValue = "99";
        var sw = rescan.First(f => f.Group == "开关");
        sw.NewValue = "false";
        var (changed2, errors2) = doc.ApplyEdits(new[] { level, sw });
        Check("RGSS 存档：批量修改", changed2 == 2 && errors2.Count == 0, string.Join("；", errors2));

        doc.SaveTo(savePath);
        var reload = RgssSaveDocument.Load(savePath);
        var fields2 = reload.Scan();
        Check("RGSS 存档：写入并回读", fields2.Any(f => f.Label == "金钱" && f.Value == "999") &&
              fields2.Any(f => f.Label.EndsWith("等级") && f.Value == "99") &&
              fields2.Count(f => f.Group == "开关") == 1,
            string.Join(" / ", fields2.Where(f => f.Group is "队伍" or "开关").Select(f => f.Label + "=" + f.Value)));

        // 长字符串（>122 字节，会用到多字节长度前缀）+ 负数
        var longName = string.Concat(Enumerable.Repeat("あ", 80));
        var nameField = fields2.First(f => f.Label.EndsWith("名字"));
        nameField.NewValue = longName;
        var varField = fields2.First(f => f.Group == "变量");
        varField.NewValue = "-5";
        var (c3, e3) = reload.ApplyEdits(new[] { nameField, varField });
        Check("RGSS 存档：长文本与负数", c3 == 2 && e3.Count == 0, string.Join("；", e3));
        reload.SaveTo(savePath);
        var r3 = RgssSaveDocument.Load(savePath);
        var f3 = r3.Scan();
        Check("RGSS 存档：长文本回读", f3.Any(f => f.Label.EndsWith("名字") && f.Value == longName),
            "长度 " + (f3.FirstOrDefault(f => f.Label.EndsWith("名字"))?.Value.Length ?? -1));
        Check("RGSS 存档：负数回读", f3.Any(f => f.Group == "变量" && f.Value == "-5"),
            string.Join(",", f3.Where(f => f.Group == "变量").Select(f => f.Value)));
        // 备份还原
        var restore = SaveBackup.Restore(backup, savePath);
        var restored = RgssSaveDocument.Load(savePath);
        Check("RGSS 存档：备份还原", restore.ok && restored.Scan().Any(f => f.Label == "金钱" && f.Value == "12345"),
            restore.message);
    }
}
