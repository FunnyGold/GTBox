using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GTBox.Core.Saves;

public sealed class SaveField
{
    public string Group { get; set; } = "";
    public string Label { get; set; } = "";
    public string Path { get; set; } = "";
    public JsonKind Kind { get; set; }
    public string Value { get; set; } = "";
    public string NewValue { get; set; } = "";
    public JsonNodeInfo? Node { get; set; }
    /// <summary>RGSS 存档用的原始节点（MarshalScalar / MarshalString）</summary>
    public object? Handle { get; set; }
    public bool Changed => NewValue != Value;

    public string KindText => Kind switch
    {
        JsonKind.Number => "数字",
        JsonKind.Bool => "开关",
        JsonKind.String => "文本",
        _ => ""
    };
}

/// <summary>MV/MZ 存档：MV 是 LZString(Base64(JsonEx))，MZ 是明文 JSON。</summary>
public sealed class RpgMakerSave
{
    public string Path { get; private set; } = "";
    public string EngineId { get; private set; } = "mv";
    public string JsonText { get; private set; } = "";
    public JsonTextDocument Json { get; private set; } = null!;
    public bool Compressed => EngineId == "mv";

    public static string DetectEngine(string path)
        => System.IO.Path.GetExtension(path).Equals(".rmmzsave", StringComparison.OrdinalIgnoreCase) ? "mz" : "mv";

    public static RpgMakerSave Load(string path, string? engineId = null)
    {
        var engine = engineId ?? DetectEngine(path);
        var raw = File.ReadAllText(path, Encoding.UTF8);
        string json;
        if (engine == "mv")
        {
            json = LzString.DecompressFromBase64(raw.Trim())
                   ?? throw new InvalidDataException("LZString 解压失败（可能不是 MV 存档）");
        }
        else
        {
            json = raw.TrimStart('\uFEFF');
        }
        if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("存档内容为空");
        var doc = new RpgMakerSave { Path = path, EngineId = engine, JsonText = json, Json = JsonTextDocument.Parse(json) };
        return doc;
    }

    public string Encode()
        => EngineId == "mv" ? LzString.CompressToBase64(JsonText) : JsonText;

    public void SaveTo(string path)
    {
        File.WriteAllText(path, Encode(), new UTF8Encoding(false));
    }

    /// <summary>按"路径=新值"修改若干字段，返回修改条数与错误。</summary>
    public (int changed, List<string> errors) ApplyEdits(IEnumerable<SaveField> fields)
    {
        var errors = new List<string>();
        var edits = new List<(int start, int end, string literal)>();
        foreach (var f in fields.Where(x => x.Changed))
        {
            if (f.Node is null) { errors.Add(f.Path + "：节点已失效"); continue; }
            if (!TryBuildLiteral(f, out var literal, out var err)) { errors.Add(f.Path + "：" + err); continue; }
            edits.Add((f.Node.Start, f.Node.End, literal));
        }
        if (edits.Count == 0) return (0, errors);

        var text = JsonText;
        foreach (var e in edits.OrderByDescending(x => x.start))
            text = text[..e.start] + e.literal + text[e.end..];

        try
        {
            Json = JsonTextDocument.Parse(text);
            JsonText = text;
        }
        catch (Exception ex)
        {
            errors.Add("修改后 JSON 不再合法：" + ex.Message);
            return (0, errors);
        }
        return (edits.Count, errors);
    }

    public bool TrySet(string path, string value, out string error)
    {
        var node = Json.Find(path);
        if (node is null) { error = "找不到路径 " + path; return false; }
        var f = new SaveField { Path = path, Node = node, Kind = node.Kind, Value = ScalarText(node), NewValue = value };
        var (n, errs) = ApplyEdits(new[] { f });
        error = string.Join("；", errs);
        return n == 1;
    }

    public static string ScalarText(JsonNodeInfo node) => node.Kind switch
    {
        JsonKind.String => node.StringValue ?? "",
        JsonKind.Bool => node.Raw,
        JsonKind.Number => node.Raw,
        _ => ""
    };

    private static bool TryBuildLiteral(SaveField f, out string literal, out string error)
    {
        literal = "";
        error = "";
        switch (f.Kind)
        {
            case JsonKind.Number:
                if (!double.TryParse(f.NewValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
                {
                    error = "不是合法数字";
                    return false;
                }
                literal = JsonTextDocument.NumberLiteral(d);
                return true;
            case JsonKind.Bool:
                var b = f.NewValue.Trim().ToLowerInvariant();
                if (b is "true" or "1" or "开" or "是") literal = "true";
                else if (b is "false" or "0" or "关" or "否") literal = "false";
                else { error = "开关只接受 true/false"; return false; }
                return true;
            case JsonKind.String:
                literal = JsonTextDocument.StringLiteral(f.NewValue);
                return true;
            default:
                error = "该节点不支持修改";
                return false;
        }
    }
}

/// <summary>从游戏 data 里读 id → 名称，给存档编辑器做可读标签。</summary>
public sealed class GameDataNames
{
    public Dictionary<int, string> Items { get; } = new();
    public Dictionary<int, string> Weapons { get; } = new();
    public Dictionary<int, string> Armors { get; } = new();
    public Dictionary<int, string> Actors { get; } = new();
    public Dictionary<int, string> Skills { get; } = new();
    public Dictionary<int, string> States { get; } = new();
    public Dictionary<int, string> Classes { get; } = new();

    public static GameDataNames Load(string gameRoot, string engineId)
    {
        var names = new GameDataNames();
        var dataDir = engineId == "mv" ? System.IO.Path.Combine(gameRoot, "www", "data") : System.IO.Path.Combine(gameRoot, "data");
        names.Read(dataDir, "Items.json", names.Items);
        names.Read(dataDir, "Weapons.json", names.Weapons);
        names.Read(dataDir, "Armors.json", names.Armors);
        names.Read(dataDir, "Actors.json", names.Actors);
        names.Read(dataDir, "Skills.json", names.Skills);
        names.Read(dataDir, "States.json", names.States);
        names.Read(dataDir, "Classes.json", names.Classes);
        return names;
    }

    private void Read(string dir, string file, Dictionary<int, string> target)
    {
        try
        {
            var path = System.IO.Path.Combine(dir, file);
            if (!File.Exists(path)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var i = 0;
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String)
                    target[i] = name.GetString() ?? "";
                i++;
            }
        }
        catch { }
    }

    public string Name(Dictionary<int, string> map, int id, string fallback)
    {
        if (map.TryGetValue(id, out var n) && !string.IsNullOrWhiteSpace(n)) return n;
        return fallback + " #" + id;
    }
}

public static class RpgMakerSaveScanner
{
    public static string? GuessGameRoot(string savePath)
    {
        var dir = System.IO.Path.GetDirectoryName(savePath);
        for (int i = 0; i < 4 && dir != null; i++)
        {
            if (File.Exists(System.IO.Path.Combine(dir, "Game.exe")) || Directory.Exists(System.IO.Path.Combine(dir, "www")))
                return dir;
            dir = System.IO.Path.GetDirectoryName(dir);
        }
        return null;
    }

    public static List<SaveField> Scan(RpgMakerSave save, GameDataNames? names = null, bool includeAll = false)
    {
        names ??= new GameDataNames();
        var fields = new List<SaveField>();
        var json = save.Json;

        void Add(string group, string label, JsonNodeInfo? node)
        {
            if (node is null || !node.IsScalar) return;
            fields.Add(new SaveField
            {
                Group = group, Label = label, Path = node.Path, Kind = node.Kind,
                Value = RpgMakerSave.ScalarText(node), NewValue = RpgMakerSave.ScalarText(node), Node = node
            });
        }

        // 队伍
        Add("队伍", "金钱", json.Find("party._gold"));
        Add("队伍", "步数", json.Find("party._steps"));

        // 道具/武器/防具（只列数量 > 0 的）
        void AddCounts(string key, string group, Dictionary<int, string> nameMap, string fallback)
        {
            var container = json.Find("party." + key);
            if (container is null) return;
            foreach (var child in container.Children)
            {
                if (child.Kind != JsonKind.Number || !int.TryParse(child.Key, out var id)) continue;
                if (child.AsNumber() is not > 0) continue;
                Add(group, names.Name(nameMap, id, fallback), child);
            }
        }
        AddCounts("_items", "道具", names.Items, "道具");
        AddCounts("_weapons", "武器", names.Weapons, "武器");
        AddCounts("_armors", "防具", names.Armors, "防具");

        // 角色
        var actors = json.Find("actors._data");
        if (actors != null)
        {
            for (int ai = 0; ai < actors.Children.Count; ai++)
            {
                var actor = actors.Children[ai];
                if (actor.Kind != JsonKind.Object) continue;
                int actorId = actor.Key != null && int.TryParse(actor.Key, out var k) ? k : ai;
                var nameNode = actor.Children.FirstOrDefault(c => c.Key == "_name" && c.Kind == JsonKind.String);
                var who = nameNode?.StringValue ?? names.Name(names.Actors, actorId, "角色");
                foreach (var (iv, label) in new[] { ("_level", "等级"), ("_hp", "HP"), ("_mp", "MP"), ("_tp", "TP") })
                    Add("角色", who + " · " + label, actor.Children.FirstOrDefault(c => c.Key == iv));
                Add("角色", who + " · 名字", nameNode);

                // 经验：_exp 以职业 id 为键
                var classId = actor.Children.FirstOrDefault(c => c.Key == "_classId")?.AsNumber();
                var exp = actor.Children.FirstOrDefault(c => c.Key == "_exp");
                if (exp != null && classId.HasValue)
                    Add("角色", who + " · 经验", exp.Children.FirstOrDefault(c => c.Key == ((int)classId.Value).ToString()));
            }
        }

        // 开关 / 变量：只列非默认值
        var switches = json.Find("switches._data");
        if (switches != null)
        {
            int i = 0;
            foreach (var s in switches.Children)
            {
                if (s.Kind == JsonKind.Bool && s.Raw == "true") Add("开关", "开关 #" + i, s);
                i++;
            }
        }
        var variables = json.Find("variables._data");
        if (variables != null)
        {
            int i = 0;
            foreach (var v in variables.Children)
            {
                if (!v.IsScalar || v.Kind == JsonKind.Null) { i++; continue; }
                var text = RpgMakerSave.ScalarText(v);
                if (v.Kind == JsonKind.Number && (v.AsNumber() ?? 0) == 0) { i++; continue; }
                if (v.Kind == JsonKind.String && text.Length == 0) { i++; continue; }
                Add("变量", "变量 #" + i, v);
                i++;
            }
        }

        // 位置
        Add("位置", "地图 ID", json.Find("map._mapId"));
        Add("位置", "X", json.Find("player._x"));
        Add("位置", "Y", json.Find("player._y"));

        // 计时器
        Add("其它", "计时器（帧）", json.Find("timer._frames"));

        if (includeAll)
        {
            // 自定义存档兼容：把没被上面识别到的标量也列出来（跳过 JsonEx 的 @ 类标记）
            var known = new HashSet<string>(fields.Select(f => f.Path), StringComparer.Ordinal);
            foreach (var node in json.Scalars)
            {
                if (known.Contains(node.Path)) continue;
                if (node.Key == "@") continue;
                if (fields.Count(f => f.Group == "全部字段") >= 800) break;
                var label = node.Path.Length > 44 ? "…" + node.Path[^44..] : node.Path;
                fields.Add(new SaveField
                {
                    Group = "全部字段", Label = label, Path = node.Path, Kind = node.Kind,
                    Value = RpgMakerSave.ScalarText(node), NewValue = RpgMakerSave.ScalarText(node), Node = node
                });
            }
        }

        return fields;
    }
}
