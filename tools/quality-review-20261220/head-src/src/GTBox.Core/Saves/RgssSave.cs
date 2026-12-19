using System.Globalization;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Rgss;

namespace GTBox.Core.Saves;

/// <summary>从 RGSS 的 Data/*.rvdata2 里取 id → 名称（按数组顺序）。</summary>
public sealed class RgssDataNames
{
    public Dictionary<int, string> Items { get; } = new();
    public Dictionary<int, string> Weapons { get; } = new();
    public Dictionary<int, string> Armors { get; } = new();
    public Dictionary<int, string> Actors { get; } = new();
    public Dictionary<int, string> Skills { get; } = new();
    public Dictionary<int, string> States { get; } = new();

    public static RgssDataNames Load(string gameRoot)
    {
        var names = new RgssDataNames();
        var dir = System.IO.Path.Combine(gameRoot, "Data");
        names.Read(dir, "Items", names.Items, "RPG::Item");
        names.Read(dir, "Weapons", names.Weapons, "RPG::Weapon");
        names.Read(dir, "Armors", names.Armors, "RPG::Armor");
        names.Read(dir, "Actors", names.Actors, "RPG::Actor");
        names.Read(dir, "Skills", names.Skills, "RPG::Skill");
        names.Read(dir, "States", names.States, "RPG::State");
        return names;
    }

    private void Read(string dir, string baseName, Dictionary<int, string> target, string className)
    {
        try
        {
            var file = new[] { ".rvdata2", ".rvdata", ".rxdata" }
                .Select(ext => System.IO.Path.Combine(dir, baseName + ext))
                .FirstOrDefault(File.Exists);
            if (file is null) return;
            var doc = MarshalDocument.Parse(File.ReadAllBytes(file));
            var enc = RgssAdapter.DetectEncoding(doc);
            int index = 0;
            foreach (var s in doc.Strings)
            {
                if (s.ClassName != className || s.Ivar != "@name") continue;
                target[index] = s.Decode(enc);
                index++;
            }
        }
        catch { }
    }

    public string Name(Dictionary<int, string> map, int id, string fallback)
        => map.TryGetValue(id, out var n) && !string.IsNullOrWhiteSpace(n) ? n : fallback + " #" + id;
}

/// <summary>RGSS（XP/VX/Ace）存档：Ruby Marshal，改整数/布尔/字符串，其余字节原样保留。</summary>
public sealed class RgssSaveDocument
{
    public string Path { get; private set; } = "";
    public byte[] Raw { get; private set; } = Array.Empty<byte>();
    public MarshalDocument Doc { get; private set; } = null!;
    public Encoding Encoding { get; private set; } = new UTF8Encoding(false);
    public bool Complete => Doc.Complete;

    public static bool IsRgssSave(string path)
    {
        var ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
        return ext is ".rvdata2" or ".rvdata" or ".rxdata";
    }

    public static RgssSaveDocument Load(string path)
    {
        var raw = File.ReadAllBytes(path);
        var doc = MarshalDocument.Parse(raw);
        return new RgssSaveDocument
        {
            Path = path,
            Raw = raw,
            Doc = doc,
            Encoding = RgssAdapter.DetectEncoding(doc)
        };
    }

    // ───────────────────────── 扫描 ─────────────────────────

    public List<SaveField> Scan(RgssDataNames? names = null)
    {
        names ??= new RgssDataNames();
        var fields = new List<SaveField>();

        void AddInt(string group, string label, MarshalScalar? s)
        {
            if (s is null) return;
            fields.Add(new SaveField
            {
                Group = group, Label = label, Path = s.Path, Kind = JsonKind.Number,
                Value = s.IntValue.ToString(CultureInfo.InvariantCulture),
                NewValue = s.IntValue.ToString(CultureInfo.InvariantCulture),
                Handle = s
            });
        }

        void AddBool(string group, string label, MarshalScalar? s)
        {
            if (s is null) return;
            var v = s.BoolValue ? "true" : "false";
            fields.Add(new SaveField
            {
                Group = group, Label = label, Path = s.Path, Kind = JsonKind.Bool,
                Value = v, NewValue = v, Handle = s
            });
        }

        void AddString(string group, string label, MarshalString? s)
        {
            if (s is null) return;
            var v = s.Decode(Encoding);
            fields.Add(new SaveField
            {
                Group = group, Label = label, Path = s.Path, Kind = JsonKind.String,
                Value = v, NewValue = v, Handle = s
            });
        }

        var ints = Doc.Scalars.Where(s => s.Kind == "int").ToList();
        var bools = Doc.Scalars.Where(s => s.Kind == "bool").ToList();

        // 队伍
        AddInt("队伍", "金钱", ints.FirstOrDefault(s => s.ClassName == "Game_Party" && s.Ivar == "@gold"));
        AddInt("队伍", "步数", ints.FirstOrDefault(s => s.ClassName == "Game_Party" && s.Ivar == "@steps"));

        // 道具/武器/防具（只列非零）
        void AddCounts(string ivar, string group, Dictionary<int, string> nameMap, string fallback)
        {
            foreach (var s in ints.Where(x => x.ClassName == "Game_Party" && x.Ivar == ivar))
            {
                if (s.IntValue <= 0) continue;
                var id = int.TryParse(s.Key, out var k) ? k : -1;
                AddInt(group, names.Name(nameMap, id, fallback), s);
            }
        }
        AddCounts("@items", "道具", names.Items, "道具");
        AddCounts("@weapons", "武器", names.Weapons, "武器");
        AddCounts("@armors", "防具", names.Armors, "防具");

        // 角色：按路径前缀分组（[actors].@data[N]）
        var actorGroups = ints.Where(s => s.ClassName == "Game_Actor" && s.Path.Contains(".@data["))
            .GroupBy(s => s.Path[..s.Path.LastIndexOf(".@", StringComparison.Ordinal)]);
        foreach (var g in actorGroups)
        {
            var nameNode = Doc.Strings.FirstOrDefault(s => s.ClassName == "Game_Actor" && s.Ivar == "@name" &&
                                                           s.Path.StartsWith(g.Key + ".@", StringComparison.Ordinal));
            var who = nameNode?.Decode(Encoding) ?? "角色";
            foreach (var (ivar, label) in new[] { ("@level", "等级"), ("@hp", "HP"), ("@mp", "MP"), ("@tp", "TP") })
                AddInt("角色", who + " · " + label, g.FirstOrDefault(s => s.Ivar == ivar));
            AddString("角色", who + " · 名字", nameNode);
            var exp = g.FirstOrDefault(s => s.Ivar == "@exp");
            if (exp != null) AddInt("角色", who + " · 经验", exp);
        }

        // 开关 / 变量
        foreach (var s in bools.Where(x => x.ClassName == "Game_Switches" && x.Ivar == "@data" && x.BoolValue))
            AddBool("开关", "开关 #" + IndexOf(s.Path), s);

        int varIndex = 0;
        foreach (var s in Doc.Scalars.Where(x => x.ClassName == "Game_Variables" && x.Ivar == "@data"))
        {
            if (s.Kind == "int")
            {
                if (s.IntValue == 0) { varIndex++; continue; }
                AddInt("变量", "变量 #" + IndexOf(s.Path), s);
            }
            varIndex++;
        }
        foreach (var s in Doc.Strings.Where(x => x.ClassName == "Game_Variables" && x.Ivar == "@data" && x.PayloadLength > 0))
            AddString("变量", "变量 #" + IndexOf(s.Path), s);

        // 位置 / 其它
        AddInt("位置", "地图 ID", ints.FirstOrDefault(s => s.ClassName == "Game_Map" && s.Ivar == "@map_id"));
        AddInt("位置", "X", ints.FirstOrDefault(s => s.ClassName == "Game_Player" && s.Ivar == "@x"));
        AddInt("位置", "Y", ints.FirstOrDefault(s => s.ClassName == "Game_Player" && s.Ivar == "@y"));
        AddInt("其它", "存档次数", ints.FirstOrDefault(s => s.ClassName == "Game_System" && s.Ivar == "@save_count"));
        AddInt("其它", "计时器（帧）", ints.FirstOrDefault(s => s.ClassName == "Game_Timer" && s.Ivar == "@frames"));

        return fields;
    }

    private static int IndexOf(string path)
    {
        var open = path.LastIndexOf('[');
        var close = path.LastIndexOf(']');
        if (open < 0 || close <= open) return -1;
        return int.TryParse(path[(open + 1)..close], out var n) ? n : -1;
    }

    // ───────────────────────── 修改 ─────────────────────────

    public (int changed, List<string> errors) ApplyEdits(IEnumerable<SaveField> fields)
    {
        var errors = new List<string>();
        var edits = new List<(int Start, int End, byte[] Bytes)>();

        foreach (var f in fields.Where(x => x.Changed))
        {
            try
            {
                if (f.Handle is MarshalScalar sc)
                {
                    if (f.Kind == JsonKind.Number)
                    {
                        if (!long.TryParse(f.NewValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v))
                        { errors.Add(f.Path + "：不是整数"); continue; }
                        var lit = new byte[] { (byte)'i' }.Concat(MarshalWriter.WriteLong(v)).ToArray();
                        edits.Add((sc.Start, sc.End, lit));
                    }
                    else if (f.Kind == JsonKind.Bool)
                    {
                        var b = f.NewValue.Trim().ToLowerInvariant() is "true" or "1" or "开" or "是";
                        edits.Add((sc.Start, sc.End, new[] { (byte)(b ? 'T' : 'F') }));
                    }
                }
                else if (f.Handle is MarshalString str)
                {
                    var bytes = Encoding.GetBytes(f.NewValue);
                    var len = MarshalWriter.WriteLong(bytes.Length);
                    edits.Add((str.LengthPrefixStart, str.PayloadStart + str.PayloadLength, len.Concat(bytes).ToArray()));
                }
            }
            catch (Exception ex) { errors.Add(f.Path + "：" + ex.Message); }
        }

        if (edits.Count == 0) return (0, errors);

        var output = Doc.SpliceRaw(edits);
        MarshalDocument reparsed;
        try { reparsed = MarshalDocument.Parse(output); }
        catch (Exception ex) { errors.Add("修改后 Marshal 解析失败：" + ex.Message); return (0, errors); }
        if (!reparsed.Complete) { errors.Add("修改后文件不完整，已放弃"); return (0, errors); }

        Raw = output;
        Doc = reparsed;
        return (edits.Count, errors);
    }

    /// <summary>按路径直接改一个值（命令行/脚本用）。</summary>
    public bool TrySet(string path, string value, out string error)
    {
        var field = Scan().FirstOrDefault(f => f.Path == path);
        if (field is null) { error = "找不到路径 " + path; return false; }
        field.NewValue = value;
        var (n, errs) = ApplyEdits(new[] { field });
        error = string.Join("；", errs);
        return n == 1;
    }
    public void SaveTo(string path) => File.WriteAllBytes(path, Raw);
}
