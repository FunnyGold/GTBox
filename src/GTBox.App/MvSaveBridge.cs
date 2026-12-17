using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GTBox.App;

/// <summary>
/// MV 桌面版（NW.js）存档在 save\*.rpgsave（LZString Base64 文本），WebView2 网页模式用 localStorage 同名压缩串。
/// 在页面脚本前把本地 .rpgsave 导入 localStorage，并把页面保存写回 .rpgsave，解决注入运行看不到原版存档。
/// MZ 使用 IndexedDB/localforage 异步存储，暂不在本桥接范围。
/// </summary>
public static class MvSaveBridge
{
    public static string BuildDocumentScript(string serveRoot)
    {
        var sb = new StringBuilder();
        sb.Append("(function(){try{\n");
        var dir = Path.Combine(serveRoot, "save");
        if (Directory.Exists(dir))
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*.rpgsave", SearchOption.TopDirectoryOnly))
            {
                var key = FileToKey(Path.GetFileName(file));
                if (key is null) continue;
                try
                {
                    var content = File.ReadAllText(file, Encoding.UTF8);
                    sb.Append("localStorage.setItem(").Append(JsonSerializer.Serialize(key)).Append(',')
                      .Append(JsonSerializer.Serialize(content)).Append(");\n");
                }
                catch { }
            }
        }
        sb.Append("""
var __gtbPost = function(o){ try { if(window.chrome && window.chrome.webview) window.chrome.webview.postMessage(o); } catch(e){} };
var __gtbSet = Storage.prototype.setItem;
var __gtbDel = Storage.prototype.removeItem;
Storage.prototype.setItem = function(k, v) {
    __gtbSet.call(this, k, v);
    try { if (this === window.localStorage) __gtbPost({source:'gtbox-save', key:String(k), value:String(v)}); } catch(e){}
};
Storage.prototype.removeItem = function(k) {
    __gtbDel.call(this, k);
    try { if (this === window.localStorage) __gtbPost({source:'gtbox-save', key:String(k), removed:true}); } catch(e){}
};
}catch(e){}})();
""");
        return sb.ToString();
    }

    public static bool HandleMessage(string json, string serveRoot)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("source", out var src) || src.GetString() != "gtbox-save") return false;
            if (!root.TryGetProperty("key", out var kp)) return false;
            var file = KeyToFileName(kp.GetString() ?? "");
            if (file is null) return false;
            var dir = Path.Combine(serveRoot, "save");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, file);
            if (root.TryGetProperty("removed", out var rem) && rem.ValueKind == JsonValueKind.True)
            {
                if (File.Exists(path)) File.Delete(path);
                return true;
            }
            if (!root.TryGetProperty("value", out var vp)) return false;
            var value = vp.GetString() ?? "";
            File.WriteAllText(path, value, new UTF8Encoding(false));
            return true;
        }
        catch { return false; }
    }

    private static string? FileToKey(string fileName)
    {
        var lower = fileName.ToLowerInvariant();
        if (lower == "config.rpgsave") return "RPG Config";
        if (lower == "global.rpgsave") return "RPG Global";
        var m = Regex.Match(lower, @"^file(\d+)\.rpgsave$");
        if (m.Success) return "RPG File" + m.Groups[1].Value;
        if (lower.EndsWith(".rpgsave.bak", StringComparison.Ordinal))
            return FileToKey(fileName[..^4]) is { } baseKey ? baseKey + "bak" : null;
        return null;
    }

    private static string? KeyToFileName(string key)
    {
        var backup = key.EndsWith("bak", StringComparison.Ordinal);
        var core = backup ? key[..^3] : key;
        string? file = core switch
        {
            "RPG Config" => "config.rpgsave",
            "RPG Global" => "global.rpgsave",
            _ => null
        };
        if (file is null)
        {
            var m = Regex.Match(core, @"^RPG File(\d+)$");
            if (m.Success) file = "file" + m.Groups[1].Value + ".rpgsave";
        }
        if (file is null) return null;
        return backup ? file + ".bak" : file;
    }
}
