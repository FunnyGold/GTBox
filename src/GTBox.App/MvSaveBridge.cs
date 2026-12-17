using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GTBox.App;

/// <summary>
/// MV 桌面版（NW.js）存档在 save\*.rpgsave（LZString Base64 文本）；MZ 桌面版在 save\*.rmmzsave（pako 压缩串按 UTF-8 落盘）。
/// 每次页面导航从本地服务器 /__gtbox_save_snapshot 读取磁盘最新存档（不再内嵌旧快照），并无损灌入 localStorage；
/// 页面保存/删除经 WebView2 postMessage 原子写回本地文件，解决 GTBox 注入运行与直接运行 Game.exe 之间的存档互通。
/// </summary>
public static class MvSaveBridge
{
    private const string MzBridgeMarker = "/*__GTBOX_MZ_BRIDGE__*/";

    /// <summary>实时读取磁盘存档生成 JSON：{mv:{RPG键:文本}, mz:{saveName:原始文件UTF-8字节的Base64}}。</summary>
    public static byte[] BuildSnapshotPayload(string serveRoot)
    {
        var mv = new Dictionary<string, string>(StringComparer.Ordinal);
        var mz = new Dictionary<string, string>(StringComparer.Ordinal);
        var dir = Path.Combine(serveRoot, "save");
        if (Directory.Exists(dir))
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, "*.rpgsave*", SearchOption.TopDirectoryOnly))
                {
                    var name = Path.GetFileName(file);
                    var lower = name.ToLowerInvariant();
                    if (!(lower.EndsWith(".rpgsave", StringComparison.Ordinal) || lower.EndsWith(".rpgsave.bak", StringComparison.Ordinal))) continue;
                    var key = FileToKey(name);
                    if (key is null) continue;
                    try { mv[key] = File.ReadAllText(file, Encoding.UTF8); } catch { }
                }
            }
            catch { }
            try
            {
                foreach (var file in Directory.EnumerateFiles(dir, "*.rmmzsave", SearchOption.TopDirectoryOnly))
                {
                    var saveName = Path.GetFileNameWithoutExtension(file);
                    try { mz[saveName] = Convert.ToBase64String(File.ReadAllBytes(file)); } catch { }
                }
            }
            catch { }
        }
        return JsonSerializer.SerializeToUtf8Bytes(new { mv, mz });
    }

    public static string BuildDocumentScript(string serveRoot)
    {
        return """
(function(){
try {
    // 每次导航先清空桥接命名空间，再按磁盘最新文件重建（外部删除的档不会在 localStorage 复活）。
    try {
        for (var __i = localStorage.length - 1; __i >= 0; __i--) {
            var __k = localStorage.key(__i);
            if (__k && (__k.indexOf('gtbox-mzsave:') === 0 || /^RPG (Config|Global|File\d+)(bak)?$/.test(__k))) localStorage.removeItem(__k);
        }
    } catch(e){}
    try {
        var __x = new XMLHttpRequest();
        __x.open('GET', '/__gtbox_save_snapshot', false);
        __x.send();
        if (__x.status === 200) {
            var __d = JSON.parse(__x.responseText);
            if (__d.mv) {
                for (var __k1 in __d.mv) { try { localStorage.setItem(__k1, __d.mv[__k1]); } catch(e){} }
            }
            if (__d.mz) {
                for (var __s in __d.mz) {
                    try {
                        var __b = atob(__d.mz[__s]), __a = new Uint8Array(__b.length);
                        for (var __j = 0; __j < __b.length; __j++) __a[__j] = __b.charCodeAt(__j);
                        localStorage.setItem('gtbox-mzsave:' + __s, new TextDecoder('utf-8', {fatal:true}).decode(__a));
                    } catch(e){}
                }
            }
        }
    } catch(e){}
} catch(e){}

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

var __gtbMZInstall = function() {
    try {
        var S = window.StorageManager;
        if (!S || !S.saveToForage || S.__gtbBridged) return;
        S.__gtbBridged = true;
        S.forageKey = function(saveName) { return 'gtbox-mzsave:' + saveName; };
        S.saveToForage = function(saveName, zip) {
            var stored = true;
            try { localStorage.setItem('gtbox-mzsave:' + saveName, zip); } catch(e){ stored = false; }
            __gtbPost({source:'gtbox-mz-save', saveName:String(saveName), value:String(zip)});
            try { this.updateForageKeys(); } catch(e){}
            return stored ? Promise.resolve() : Promise.reject(new Error('GTBox save storage full'));
        };
        S.loadFromForage = function(saveName) {
            var v = null;
            try { v = localStorage.getItem('gtbox-mzsave:' + saveName); } catch(e){}
            return Promise.resolve(v === null ? null : v);
        };
        S.forageExists = function(saveName) {
            try { return localStorage.getItem('gtbox-mzsave:' + saveName) !== null; } catch(e) { return false; }
        };
        S.removeForage = function(saveName) {
            try { localStorage.removeItem('gtbox-mzsave:' + saveName); } catch(e){}
            __gtbPost({source:'gtbox-mz-save', saveName:String(saveName), removed:true});
            try { this.updateForageKeys(); } catch(e){}
            return Promise.resolve();
        };
        S.updateForageKeys = function() {
            var keys = [];
            try {
                for (var i = 0; i < localStorage.length; i++) {
                    var k = localStorage.key(i);
                    if (k && k.indexOf('gtbox-mzsave:') === 0) keys.push(k);
                }
            } catch(e){}
            this._forageKeys = keys;
            this._forageKeysUpdated = true;
            return Promise.resolve(0);
        };
    } catch(e){}
};
window.__gtbMZInstall = __gtbMZInstall;
__gtbMZInstall();
var __gtbMZTimer = setInterval(__gtbMZInstall, 50);
setTimeout(function(){ clearInterval(__gtbMZTimer); }, 15000);
})();
""";
    }

    /// <summary>
    /// MZ 通过动态 &lt;script&gt; 加载 rmmz_managers.js；只靠定时器可能抢不到 Scene_Boot。
    /// 给该脚本末尾同步追加桥接安装调用，保证 StorageManager 定义后立刻安装（幂等）。
    /// </summary>
    public static byte[]? BuildPatchedManagersJs(string serveRoot)
    {
        try
        {
            var path = Path.Combine(serveRoot, "js", "rmmz_managers.js");
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path, Encoding.UTF8);
            if (!text.Contains(MzBridgeMarker, StringComparison.Ordinal))
                text += "\n;" + MzBridgeMarker + "try{window.__gtbMZInstall&&window.__gtbMZInstall();}catch(e){}\n";
            return new UTF8Encoding(false).GetBytes(text);
        }
        catch { return null; }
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
                if (!IsSafeSaveName(saveName)) return false;
                var mzDir = Path.Combine(serveRoot, "save");
                Directory.CreateDirectory(mzDir);
                var mzPath = Path.Combine(mzDir, saveName + ".rmmzsave");
                if (root.TryGetProperty("removed", out var mzRem) && mzRem.ValueKind == JsonValueKind.True)
                {
                    if (File.Exists(mzPath)) File.Delete(mzPath);
                    return true;
                }
                if (!root.TryGetProperty("value", out var mzVal)) return false;
                return AtomicWrite(mzPath, mzVal.GetString() ?? "");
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
            return AtomicWrite(path, vp.GetString() ?? "");
        }
        catch { return false; }
    }

    private static bool IsSafeSaveName(string saveName)
    {
        if (string.IsNullOrWhiteSpace(saveName) || saveName.Length > 180) return false;
        if (saveName.Contains("..") || saveName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return false;
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9" };
        return !reserved.Contains(saveName.TrimEnd('.', ' '));
    }

    /// <summary>同目录临时文件写完再替换，避免 File.WriteAllText 先截断目标导致崩溃时留下半截存档。</summary>
    private static bool AtomicWrite(string path, string value)
    {
        var tmp = path + ".gtbox-tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.WriteAllText(tmp, value, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                try { File.Replace(tmp, path, null, true); }
                catch { File.Move(tmp, path, true); }
            }
            else File.Move(tmp, path);
            return true;
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            return false;
        }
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
