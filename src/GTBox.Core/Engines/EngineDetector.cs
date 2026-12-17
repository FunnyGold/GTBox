using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

public sealed class DetectedEngine
{
    public string EngineId { get; init; } = "generic";
    public string EngineName { get; init; } = "";
    public int Confidence { get; init; }
    public string Reason { get; init; } = "";
    public string RootDir { get; init; } = "";
    public string ExePath { get; init; } = "";
    public string Title { get; init; } = "";
}

public static class EngineDetector
{
    public static DetectedEngine Detect(string exePath)
    {
        var exe = Path.GetFullPath(exePath);
        var root = Path.GetDirectoryName(exe) ?? exe;
        var title = Path.GetFileName(root);
        var d = DetectInDirectory(root, exe);
        return new DetectedEngine
        {
            EngineId = d.EngineId,
            EngineName = d.EngineName,
            Confidence = d.Confidence,
            Reason = d.Reason,
            RootDir = root,
            ExePath = exe,
            Title = string.IsNullOrWhiteSpace(title) ? Path.GetFileNameWithoutExtension(exe) : title
        };
    }

    public static DetectedEngine DetectInDirectory(string root, string? exePath = null)
    {
        // Twine 单文件 HTML：直接认，不需要 exe
        if (!string.IsNullOrWhiteSpace(exePath) && exePath!.EndsWith(".html", StringComparison.OrdinalIgnoreCase) &&
            TwineAdapter.LooksLikeTwine(exePath))
            return Make("twine", 95, "检测到 Twine/SugarCube 单文件 HTML", root);
        foreach (var html in SafeHtmlFiles(root))
            if (TwineAdapter.LooksLikeTwine(html))
                return Make("twine", 85, "目录里有 Twine 单文件 HTML（" + Path.GetFileName(html) + "）", root);

        string R(string rel) => Path.Combine(root, rel);
        bool Has(string rel) => File.Exists(R(rel)) || Directory.Exists(R(rel));
        bool HasFile(string pattern)
        {
            try { return Directory.EnumerateFiles(root, pattern, SearchOption.TopDirectoryOnly).Any(); }
            catch { return false; }
        }

        // —— RPG Maker MV / MZ ——
        var mzData = R("data");
        var mvData = R(Path.Combine("www", "data"));
        bool jsMz = Has(Path.Combine("js", "rmmz_core.js"));
        bool jsMv = Has(Path.Combine("www", "js", "rpg_core.js")) || Has(Path.Combine("js", "rpg_core.js"));
        if (Directory.Exists(mzData) && File.Exists(Path.Combine(mzData, "System.json")))
            return Make(jsMz ? "mz" : "mz", jsMz ? 98 : 88, jsMz ? "检测到 data/System.json 与 js/rmmz_core.js" : "检测到 data/System.json（MZ 结构）", root);
        if (Directory.Exists(mvData) && File.Exists(Path.Combine(mvData, "System.json")))
            return Make("mv", 98, "检测到 www/data/System.json", root);
        if (Directory.Exists(mzData) && jsMz)
            return Make("mz", 80, "检测到 js/rmmz_core.js", root);
        if (Directory.Exists(mvData) && jsMv)
            return Make("mv", 80, "检测到 www/js/rpg_core.js", root);

        // —— Ren'Py ——
        if (Directory.Exists(R("game")) &&
            (Has(Path.Combine("game", "script.rpy")) || Has(Path.Combine("game", "script.rpyc")) || Directory.Exists(R(Path.Combine("renpy", "common")))))
            return Make("renpy", 95, "检测到 game/ 与 Ren'Py 脚本/运行时", root);
        if (Directory.Exists(R("renpy")) && Directory.Exists(R("lib")))
            return Make("renpy", 80, "检测到 renpy/ 与 lib/", root);

        // —— Tyrano ——
        if (Directory.Exists(R(Path.Combine("data", "scenario"))))
            return Make("tyrano", 92, "检测到 data/scenario/ 剧本目录", root);
        if (Directory.Exists(R("tyrano")))
            return Make("tyrano", 70, "检测到 tyrano/ 运行时目录", root);

        // —— Kirikiri ——
        if (HasFile("*.xp3"))
            return Make("kirikiri", 85, "检测到 .xp3 封包", root);

        // —— BISHOP 的 BSScript（bsx.dat）：正文是 NUL 结尾的 SJIS/GBK 字符串，可提取可回写 ——
        if (File.Exists(R("bsx.dat")) || HasFile("*.bsx"))
            return Make("bsscript", 92, "检测到 bsx.dat（BISHOP BSScript 脚本）", root);

        // —— WOLF RPG ——
        if (File.Exists(R("Data.wolf")) || Directory.Exists(R("BasicData")) || Directory.Exists(R("Data")))
        {
            if (File.Exists(R("Data.wolf"))) return Make("wolf", 95, "检测到 Data.wolf", root);
            if (Directory.Exists(R("BasicData")))
                return Make("wolf", 90, "检测到 WOLF 的 BasicData/Data 目录", root);
        }

        // —— RPG Maker XP/VX/Ace ——
        foreach (var arc in new[] { "Game.rgss3a", "Game.rgss2a", "Game.rgssad" })
            if (File.Exists(R(arc)))
                return Make(arc.Contains("3") ? "vxace" : arc.Contains("2") ? "vx" : "xp", 95, "检测到 " + arc, root);
        if (Directory.Exists(R("Data")))
        {
            bool rv2 = Directory.EnumerateFiles(R("Data"), "*.rvdata2", SearchOption.TopDirectoryOnly).Any();
            bool rv1 = Directory.EnumerateFiles(R("Data"), "*.rvdata", SearchOption.TopDirectoryOnly).Any();
            if (rv2) return Make("vxace", 92, "检测到 Data/*.rvdata2", root);
            if (rv1)
            {
                bool rgss2 = File.Exists(R("RGSS202E.dll")) || File.Exists(R("RGSS200E.dll"));
                return Make(rgss2 ? "vx" : "xp", 85, "检测到 Data/*.rvdata", root);
            }
        }

        // —— RPG Maker 2000/2003 ——
        if (File.Exists(R("RPG_RT.ldb"))) return Make("rm2k", 95, "检测到 RPG_RT.ldb", root);

        // —— Unity / Godot / SRPG ——
        // Unity：UnityPlayer.dll / GameAssembly.dll / *_Data 里的 globalgamemanagers、*.unity3d、resources.assets
        var unityByDll = File.Exists(R("UnityPlayer.dll")) || File.Exists(R("GameAssembly.dll"));
        var unityByData = false;
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(root, "*_Data", SearchOption.TopDirectoryOnly))
            {
                if (File.Exists(Path.Combine(dir, "globalgamemanagers")) ||
                    File.Exists(Path.Combine(dir, "resources.assets")) ||
                    File.Exists(Path.Combine(dir, "data.unity3d")) ||
                    Directory.EnumerateFiles(dir, "*.unity3d", SearchOption.TopDirectoryOnly).Any())
                {
                    unityByData = true;
                    break;
                }
            }
        }
        catch { }

        if (unityByDll || unityByData)
            return Make("unity", 88, unityByDll ? "检测到 UnityPlayer/GameAssembly.dll" : "检测到 Unity 数据目录", root);
        // Electron：resources/app.asar（或根目录 app.asar）
        if (File.Exists(R(Path.Combine("resources", "app.asar"))) || Has(Path.Combine("app.asar")))
            return Make("electron", 92, "检测到 Electron 的 app.asar", root);
        if (HasFile("*.pck")) return Make("godot", 88, "检测到 .pck 资源包", root);
        // 单独 exe 的 Godot：资源包嵌在 exe 末尾（GDPC 魔数），前面判断不到
        if (exePath is not null && File.Exists(exePath) && HasGodotMagic(exePath))
            return Make("godot", 80, "exe 里嵌了 Godot 资源包（GDPC）", root);
        if (Directory.Exists(R(Path.Combine("Data", "V2"))) || HasFile("*.dts"))
            return Make("srpg", 70, "检测到 SRPG Studio 数据", root);

        // —— 能认出来、但 GTBox 暂不支持的引擎 ——
        // 以前这些会静默落进「通用文本」，用户看到"提取 0 条/很少几条"以为是提取坏了。
        // 这里明确报出引擎名与原因，避免误解成"提取不全"。
        if ((HasFile("*.bsa") || File.Exists(R("bsx.ini")) || File.Exists(R("scene.dat")) ||
             HasFile("*.bsx") || Directory.Exists(R(Path.Combine("GameData"))))
            && !File.Exists(R("bsx.dat")) && !HasFile("*.bsx"))
            return new DetectedEngine
            {
                EngineId = "generic", EngineName = "BISHOP 引擎（暂不支持）", Confidence = 20,
                Reason = "检测到 BISHOP 引擎的特征文件（.bsa/.bsx/scene.dat 或 GameData/）。" +
                         "GTBox 还没有这个引擎的解析器，只能扫到零散的 txt/json，所以提取会很少——不是提取坏了，是引擎不支持。",
                RootDir = root, ExePath = exePath ?? ""
            };
        if (Directory.Exists(R("pygame")) && HasFile("python3*.dll"))
            return new DetectedEngine
            {
                EngineId = "generic", EngineName = "pygame / Python（暂不支持）", Confidence = 20,
                Reason = "检测到 pygame + python3 dll：这是 Python 写的游戏，剧情在 .pyc / 自定义资源里。GTBox 暂不支持。",
                RootDir = root, ExePath = exePath ?? ""
            };
        if (File.Exists(R("nscript.dat")) || HasFile("*.nsa") || HasFile("*.ns2") || HasFile("*.ns3"))
            return new DetectedEngine
            {
                EngineId = "generic", EngineName = "NScripter（暂不支持）", Confidence = 20,
                Reason = "检测到 NScripter 的封包（nscript.dat / .nsa / .ns2）。GTBox 暂不支持该引擎。",
                RootDir = root, ExePath = exePath ?? ""
            };
        // MV 的数据被塞进 exe（www 在但没有 www/data）：解包不了，提取只能扫到零散文件
        if (Directory.Exists(R("www")) && !Directory.Exists(mvData))
            return new DetectedEngine
            {
                EngineId = "generic", EngineName = "资料打进 exe 的游戏（暂不支持）", Confidence = 20,
                Reason = "有 www/ 目录但没有 www/data/：数据被打包进 exe 里了，GTBox 解不开。提取会很少。",
                RootDir = root, ExePath = exePath ?? ""
            };

        // —— 兜底 ——
        var scannable = CountScannable(root);
        if (scannable > 0)
            return new DetectedEngine { EngineId = "generic", EngineName = "通用文本", Confidence = 30, Reason = $"未识别引擎，发现 {scannable} 个可扫描文本文件", RootDir = root, ExePath = exePath ?? "" };
        return new DetectedEngine { EngineId = "generic", EngineName = "通用文本", Confidence = 10, Reason = "未识别引擎，且没有可扫描的文本文件", RootDir = root, ExePath = exePath ?? "" };
    }

    /// <summary>Godot 把 .pck 附在 exe 末尾，只看头尾各几 MB 就够（不整文件读 650MB）。</summary>
    private static bool HasGodotMagic(string exePath)
    {
        try
        {
            using var fs = File.OpenRead(exePath);
            var len = fs.Length;
            var buf = new byte[Math.Min(4L * 1024 * 1024, len)];
            // 头
            var n = fs.Read(buf, 0, buf.Length);
            if (IndexOf(buf, n, "GDPC"u8) >= 0) return true;
            // 尾（Godot 的内嵌 pck 在文件末尾）
            if (len > buf.Length)
            {
                fs.Seek(-buf.Length, SeekOrigin.End);
                n = fs.Read(buf, 0, buf.Length);
                if (IndexOf(buf, n, "GDPC"u8) >= 0) return true;
            }
            return false;
        }
        catch { return false; }
    }

    private static int IndexOf(byte[] hay, int len, ReadOnlySpan<byte> needle)
    {
        for (int i = 0; i + needle.Length <= len; i++)
        {
            var ok = true;
            for (int j = 0; j < needle.Length; j++)
                if (hay[i + j] != needle[j]) { ok = false; break; }
            if (ok) return i;
        }
        return -1;
    }

    private static DetectedEngine Make(string id, int confidence, string reason, string root) => new()
    {
        EngineId = id,
        EngineName = EngineCatalog.Get(id).Name,
        Confidence = confidence,
        Reason = reason,
        RootDir = root
    };

    private static int CountScannable(string root)
    {
        try
        {
            int n = 0;
            foreach (var ext in new[] { "*.json", "*.csv", "*.txt", "*.ks" })
                n += Directory.EnumerateFiles(root, ext, SearchOption.AllDirectories).Take(20).Count();
            return n;
        }
        catch { return 0; }
    }

    /// <summary>根目录下的 .html/.htm（容错）。</summary>
    private static IEnumerable<string> SafeHtmlFiles(string dir)
    {
        var list = new List<string>();
        try
        {
            list.AddRange(Directory.EnumerateFiles(dir, "*.html", SearchOption.TopDirectoryOnly));
            list.AddRange(Directory.EnumerateFiles(dir, "*.htm", SearchOption.TopDirectoryOnly));
        }
        catch { }
        return list;
    }

    /// <summary>在目录里找候选游戏主程序。</summary>
    public static List<string> FindCandidateExes(string dir)
    {
        var bad = new[] { "unins", "setup", "config", "tool", "维持", "updater", "crash", "vcredist", "dxsetup", "redist" };
        var result = new List<string>();
        foreach (var html in SafeHtmlFiles(dir))
            if (TwineAdapter.LooksLikeTwine(html)) result.Add(html);
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*.exe", SearchOption.TopDirectoryOnly))
            {
                var name = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                if (bad.Any(b => name.Contains(b))) continue;
                result.Add(f);
            }
        }
        catch { }
        return result
            .OrderByDescending(f =>
            {
                var n = Path.GetFileName(f).ToLowerInvariant();
                int score = 0;
                if (n is "game.exe" or "game_x64.exe" or "nw.exe" or "start.exe" or "launch.exe") score += 50;
                try { score += (int)(new FileInfo(f).Length / 1024 / 1024); } catch { }
                return score;
            })
            .ToList();
    }

    public static List<DetectedEngine> ScanFolder(string dir, int maxDepth = int.MaxValue)
    {
        var found = new List<DetectedEngine>();
        void Walk(string path, int depth)
        {
            if (depth > maxDepth) return;
            var exes = FindCandidateExes(path);
            if (exes.Count > 0)
            {
                var det = DetectInDirectory(path, exes[0]);
                if (det.Confidence >= 60 || det.EngineId != "generic")
                    found.Add(det);
            }
            if (depth == maxDepth) return;
            try
            {
                foreach (var sub in Directory.EnumerateDirectories(path))
                {
                    var name = Path.GetFileName(sub);
                    if (name.StartsWith('.') || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("__pycache__", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue; // 避免符号链接循环
                    }
                    catch { continue; }
                    Walk(sub, depth + 1);
                }
            }
            catch { }
        }
        Walk(dir, 0);
        return found.GroupBy(x => x.RootDir, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
    }
}
