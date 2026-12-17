using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GTBox.App;

/// <summary>
/// MV 桌面版（NW.js）存档在 save\*.rpgsave（LZString Base64 文本）；MZ 桌面版在 save\*.rmmzsave（pako 压缩串按 UTF-8 落盘）。
/// 页面脚本前把本地文件导入 localStorage，并覆写 MV Storage.prototype / MZ StorageManager，把页面保存/删除写回本地文件，
/// 解决 GTBox 注入运行看不到原版存档，以及 GTBox 内保存原版 Game.exe 读不到的问题。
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
            foreach (var file in Directory.EnumerateFiles(dir, "*.rmmzsave", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var saveName = Path.GetFileNameWithoutExtension(file);
                    var b64 = Convert.ToBase64String(File.ReadAllBytes(file));
                    sb.Append("(function(){try{var __b=atob(").Append(JsonSerializer.Serialize(b64))
                      .Append("),__a=new Uint8Array(__b.length);for(var __i=0;__i<__b.length;__i++)__a[__i]=__b.charCodeAt(__i);localStorage.setItem('gtbox-mzsave:'+")
                      .Append(JsonSerializer.Serialize(saveName)).Append(",new TextDecoder('utf-8').decode(__a));}catch(e){}})();\n");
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
var __gtbMZPatch = function() {
    try {
        var S = window.StorageManager;
        if (!S || !S.saveToForage || S.__gtbBridged) return;
        S.__gtbBridged = true;
        S.saveToForage = function(saveName, zip) {
            try { localStorage.setItem('gtbox-mzsave:' + saveName, zip); } catch(e){}
            __gtbPost({source:'gtbox-mz-save', saveName:String(saveName), value:String(zip)});
            return Promise.resolve();
        };
        S.loadFromForage = function(saveName) {
            var v = localStorage.getItem('gtbox-mzsave:' + saveName);
            return Promise.resolve(v === null ? null : v);
        };
        S.forageExists = function(saveName) {
            return localStorage.getItem('gtbox-mzsave:' + saveName) !== null;
        };
        S.removeForage = function(saveName) {
            try { localStorage.removeItem('gtbox-mzsave:' + saveName); } catch(e){}
            __gtbPost({source:'gtbox-mz-save', saveName:String(saveName), removed:true});
            return Promise.resolve();
        };
        S.updateForageKeys = function() {
            try {
                var gameId = $dataSystem.advanced.gameId;
                var keys = [];
                for (var i = 0; i < localStorage.length; i++) {
                    var k = localStorage.key(i);
                    if (k && k.indexOf('gtbox-mzsave:') === 0) keys.push('rmmzsave.' + gameId + '.' + k.slice(13));
                }
                this._forageKeys = keys;
            } catch(e) { this._forageKeys = []; }
            this._forageKeysUpdated = true;
            return Promise.resolve(0);
        };
    } catch(e){}
};
__gtbMZPatch();
var __gtbMZTimer = setInterval(__gtbMZPatch, 1);
setTimeout(function(){ clearInterval(__gtbMZTimer); }, 15000);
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
            if (!root.TryGetProperty("source", out var src)) return false;
            var source = src.GetString() ?? "";
            if (source == "gtbox-mz-save")
            {
                if (!root.TryGetProperty("saveName", out var snp)) return false;
                var saveName = snp.GetString() ?? "";
                if (saveName.Length == 0 || saveName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || saveName.Contains("..")) return false;
                var mzDir = Path.Combine(serveRoot, "save");
                Directory.CreateDirectory(mzDir);
                var mzPath = Path.Combine(mzDir, saveName + ".rmmzsave");
                if (root.TryGetProperty("removed", out var mzRem) && mzRem.ValueKind == JsonValueKind.True)
                {
                    if (File.Exists(mzPath)) File.Delete(mzPath);
                    return true;
                }
                if (!root.TryGetProperty("value", out var mzVal)) return false;
                File.WriteAllText(mzPath, mzVal.GetString() ?? "", new UTF8Encoding(false));
                return true;
            }
            if (source != "gtbox-save") return false;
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
