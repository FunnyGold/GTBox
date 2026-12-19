using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GTBox.Core;

/// <summary>
/// 轻量 JSON 路径：`a.b[0].c`。用于在 RPG Maker 数据里精确定位一条文本，
/// 保证“提取 — 翻译 — 回写”三步指向同一个节点。
/// </summary>
public static class JsonPath
{
    public sealed record Token(string? Name, int? Index);

    public static List<Token> Parse(string path)
    {
        var tokens = new List<Token>();
        var cur = new StringBuilder();
        int i = 0;
        while (i < path.Length)
        {
            var c = path[i];
            if (c == '.')
            {
                if (cur.Length > 0) { tokens.Add(new Token(cur.ToString(), null)); cur.Clear(); }
                i++;
            }
            else if (c == '[')
            {
                if (cur.Length > 0) { tokens.Add(new Token(cur.ToString(), null)); cur.Clear(); }
                int end = path.IndexOf(']', i);
                if (end < 0) throw new FormatException("JSON 路径缺少 ]: " + path);
                var num = path.Substring(i + 1, end - i - 1);
                tokens.Add(new Token(null, int.Parse(num)));
                i = end + 1;
            }
            else { cur.Append(c); i++; }
        }
        if (cur.Length > 0) tokens.Add(new Token(cur.ToString(), null));
        return tokens;
    }

    public static JsonNode? Resolve(JsonNode? root, string path)
    {
        var node = root;
        foreach (var t in Parse(path))
        {
            if (node is null) return null;
            if (t.Name is not null) node = node[t.Name];
            else node = node[t.Index!.Value];
        }
        return node;
    }

    public static bool TrySet(JsonNode? root, string path, string value)
    {
        var tokens = Parse(path);
        if (tokens.Count == 0) return false;
        var parent = root;
        for (int i = 0; i < tokens.Count - 1; i++)
        {
            if (parent is null) return false;
            parent = tokens[i].Name is not null ? parent[tokens[i].Name!] : parent[tokens[i].Index!.Value];
        }
        if (parent is null) return false;
        var last = tokens[^1];
        if (last.Name is not null)
        {
            if (parent[last.Name] is null) return false;
            parent[last.Name] = JsonValue.Create(value);
            return true;
        }
        if (last.Index is null) return false;
        var arr = parent.AsArray();
        if (last.Index.Value < 0 || last.Index.Value >= arr.Count) return false;
        arr[last.Index.Value] = JsonValue.Create(value);
        return true;
    }

    public static string? AsString(JsonNode? node)
    {
        if (node is null) return null;
        try
        {
            if (node is JsonValue v)
            {
                if (v.TryGetValue<string>(out var s)) return s;
                return null;
            }
        }
        catch { }
        return null;
    }
}
