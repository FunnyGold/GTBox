using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core.Models;
using GTBox.Core.Engines;

namespace GTBox.Core.Overlay;

/// <summary>
/// 外挂 i18n 语言包（路线 B）：利用游戏自己的 i18n 渲染译文。
///
/// 关键事实（从游戏 JS 逆出来的）：
/// <list type="bullet">
/// <item>i18n 表通过 <c>fetch('i18n/&lt;lang&gt;/&lt;table&gt;.json')</c> 加载，表结构
/// <c>{format:"luminati-i18n", version:3, lang, source, extends:[], terms:{}, units:{key:{source,target}}}</c></item>
/// <item>对话文本走 <c>units</c>：key 是关卡 JSON 里 <c>textKeys</c> 的 32 位十六进制值，source 是同一位置的 <c>text</c></item>
/// <item>表格来源由 <c>i18n/index.json</c> 的 <c>languages[lang].tables</c> 决定</item>
/// </list>
///
/// 所以只要：① 从关卡 JSON 里把 (text, textKeys) 配起来 ② 用已有译文组成 units
/// ③ 让 <c>index.json</c> 多列一张表、并把这张表的内容喂给游戏，就能零改动让剧情变中文。
/// </summary>
public sealed class ElectronI18nPack
{
    public string TableId { get; init; } = "levels/gtbox";
    public string Lang { get; init; } = "zh";
    /// <summary>unit key(=关卡里的 textKeys 值) → {source, target}</summary>
    public Dictionary<string, (string source, string target)> Units { get; } = new(StringComparer.Ordinal);
    public int SourceCount { get; set; }
    public int UnmatchedCount { get; set; }

    /// <summary>从游戏目录（或 asar 里）的关卡 JSON + 译文表，构建语言包。</summary>
    public static ElectronI18nPack Build(GameEntry game, IReadOnlyDictionary<string, string> translations,
        Action<string>? log = null)
    {
        var pack = new ElectronI18nPack();
        foreach (var (path, bytes) in EnumerateLevelJson(game, log))
        {
            JsonNode? root;
            try { root = JsonNode.Parse(bytes); } catch { continue; }
            Walk(root, pack, translations);
        }
        return pack;
    }

    /// <summary>关卡 JSON：有 app.asar 读包里，没有就读磁盘。</summary>
    private static IEnumerable<(string path, byte[] bytes)> EnumerateLevelJson(GameEntry game, Action<string>? log)
    {
        var asarPath = Path.Combine(game.RootDir, "resources", "app.asar");
        if (File.Exists(asarPath))
        {
            AsarArchive? archive = null;
            try { archive = AsarArchive.Open(asarPath); } catch (Exception ex) { log?.Invoke("打开 asar 失败：" + ex.Message); }
            if (archive is not null)
            {
                foreach (var entry in archive.Entries)
                {
                    var name = entry.Name.Replace('\\', '/');
                    if (!name.StartsWith("game/")) continue;
                    if (!name.Contains("/levels/") && !name.Contains("/campaigns/")) continue;
                    if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
                    if (entry.Size == 0 || entry.Size > 4 * 1024 * 1024) continue;
                    byte[] bytes;
                    try { bytes = archive.ReadEntry(entry); } catch { continue; }
                    yield return (name, bytes);
                }
                yield break;
            }
        }

        foreach (var dir in new[] { Path.Combine(game.RootDir, "game", "levels"), Path.Combine(game.RootDir, "levels") })
        {
            if (!Directory.Exists(dir)) continue;
            foreach (var file in Directory.EnumerateFiles(dir, "*.json", SearchOption.AllDirectories))
            {
                byte[] bytes;
                try { bytes = File.ReadAllBytes(file); } catch { continue; }
                yield return (file, bytes);
            }
        }
    }

    /// <summary>递归找带 textKeys 的对象，把 text 数组和 key 数组配对。</summary>
    private static void Walk(JsonNode? node, ElectronI18nPack pack, IReadOnlyDictionary<string, string> translations)
    {
        switch (node)
        {
            case JsonObject obj:
                if (obj.TryGetPropertyValue("textKeys", out var keysNode) && keysNode is JsonObject keys)
                {
                    foreach (var (field, keyArray) in keys)
                    {
                        if (keyArray is not JsonArray keysArr) continue;
                        if (!obj.TryGetPropertyValue(field, out var textNode)) continue;
                        var texts = textNode switch
                        {
                            JsonArray arr => arr.Select(AsString).ToList(),
                            JsonValue v => new List<string> { SafeString(v) },
                            _ => new List<string>()
                        };
                        for (int i = 0; i < texts.Count && i < keysArr.Count; i++)
                        {
                            var key = AsString(keysArr[i]);
                            var text = texts[i];
                            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(text)) continue;
                            pack.SourceCount++;
                            var norm = OverlayPackage.Normalize(text);
                            if (translations.TryGetValue(norm, out var zh) && !string.IsNullOrWhiteSpace(zh))
                                pack.Units[key] = (text, zh);
                            else
                                pack.UnmatchedCount++;
                        }
                    }
                }
                foreach (var (_, child) in obj) Walk(child, pack, translations);
                break;
            case JsonArray arr:
                foreach (var child in arr) Walk(child, pack, translations);
                break;
        }
    }

    /// <summary>把任意 JsonNode 安全地取成字符串（不是字符串就给空）。</summary>
    private static string AsString(JsonNode? node)
        => node is JsonValue v ? SafeString(v) : "";

    private static string SafeString(JsonValue v)
    {
        try
        {
            return v.TryGetValue<string>(out var s) ? s : "";
        }
        catch { return ""; }
    }

    /// <summary>表 JSON（游戏那边解析的格式）。</summary>
    public string ToTableJson()
    {
        var units = new JsonObject();
        foreach (var (key, (source, target)) in Units)
            units[key] = new JsonObject { ["source"] = source, ["target"] = target };
        var table = new JsonObject
        {
            ["format"] = "luminati-i18n",
            ["version"] = 3,
            ["lang"] = Lang,
            ["source"] = TableId,
            ["extends"] = new JsonArray(),
            ["terms"] = new JsonObject(),
            ["units"] = units
        };
        return table.ToJsonString(new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }

    /// <summary>把这张表注册进 index.json（已注册则原样返回）。</summary>
    public static string PatchIndex(string originalIndexJson, string lang, string tableId)
    {
        try
        {
            var root = JsonNode.Parse(originalIndexJson) as JsonObject;
            if (root is null) return originalIndexJson;
            if (root["languages"] is not JsonObject langs) return originalIndexJson;
            if (langs[lang] is not JsonObject langObj)
            {
                langObj = new JsonObject { ["tables"] = new JsonArray() };
                langs[lang] = langObj;
            }
            if (langObj["tables"] is not JsonArray tables)
            {
                tables = new JsonArray();
                langObj["tables"] = tables;
            }
            foreach (var t in tables)
                if (t?.GetValue<string>() == tableId) return root.ToJsonString();
            tables.Add(tableId);
            return root.ToJsonString(new JsonSerializerOptions
            {
                Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            });
        }
        catch { return originalIndexJson; }
    }
}
