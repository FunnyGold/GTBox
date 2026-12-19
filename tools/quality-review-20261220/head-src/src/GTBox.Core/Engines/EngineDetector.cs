using GTBox.Core.Models;
using GTBox.Core.Saves;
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

/// <summary>目录扫描进度快照。Percent 在扫描结束前严格小于 100，最终一次回调为 100。</summary>
public sealed record ScanProgress(
    string CurrentDir,
    int DirectoriesScanned,
    int GamesFound,
    int PendingDirectories,
    double Percent,
    string Message);

public static class EngineDetector
{
    public static DetectedEngine Detect(string exePath)
    {
        var exe = Path.GetFullPath(exePath);
        var root = Path.GetDirectoryName(exe) ?? exe;
        var d = DetectInDirectory(root, exe);
        return new DetectedEngine
        {
            EngineId = d.EngineId,
            EngineName = d.EngineName,
            Confidence = d.Confidence,
            Reason = d.Reason,
            RootDir = root,
            ExePath = exe,
            Title = BuildTitle(root, exe)
        };
    }

    public static DetectedEngine DetectInDirectory(string root, string? exePath = null)
        => DetectInDirectoryCore(root, exePath, null);

    /// <param name="countScannable">
    /// ScanFolder 传入带缓存的计数器：同一棵子树只统计一次，避免每个候选目录都做一次全树递归。
    /// 其它调用方传 null，保持原有 CountScannable 行为与置信度完全不变。
    /// </param>
    private static DetectedEngine DetectInDirectoryCore(
        string root, string? exePath, Func<string, int>? countScannable, IReadOnlyList<string>? rootFiles = null)
    {
        // 本方法所有分支都通过这个局部包装返回：统一带上调用方给出的 exePath 与目录标题，
        // 避免 ScanFolder 拿到 EngineId 却 ExePath/Title 为空，导致后续按 exe 计算游戏 Id 失败。
        DetectedEngine Make(string id, int confidence, string reason, string r)
            => EngineDetector.Make(id, confidence, reason, r, exePath);

        // GTBox 自身/CLI/更新备份不是游戏：即使被直接传给 Detect/DetectInDirectory，也不按任何游戏引擎识别。
        // ScanFolder 侧还会在 FindCandidateExesCore 中提前排除，避免这些 exe 进入候选或影响同级游戏主程序选择。
        if (!string.IsNullOrWhiteSpace(exePath) && IsGtBoxOwnExecutable(exePath))
            return Make("generic", 0, "GTBox 自身/CLI/更新备份，不是游戏", root);

        // Twine 单文件 HTML：直接认，不需要 exe
        if (!string.IsNullOrWhiteSpace(exePath) && exePath!.EndsWith(".html", StringComparison.OrdinalIgnoreCase) &&
            TwineAdapter.LooksLikeTwine(exePath))
            return Make("twine", 95, "检测到 Twine/SugarCube 单文件 HTML", root);
        var htmlFiles = rootFiles is null
            ? SafeHtmlFiles(root)
            : rootFiles.Where(IsHtmlFile);
        foreach (var html in htmlFiles)
            if (TwineAdapter.LooksLikeTwine(html))
                return EngineDetector.Make("twine", 85, "目录里有 Twine 单文件 HTML（" + Path.GetFileName(html) + "）",
                    root, string.IsNullOrWhiteSpace(exePath) ? html : exePath);

        string R(string rel) => Path.Combine(root, rel);
        bool Has(string rel) => File.Exists(R(rel)) || Directory.Exists(R(rel));
        bool HasFile(string pattern)
        {
            // ScanFolder 已经枚举过当前目录的顶层文件：直接复用这份快照，避免 DetectInDirectory 每个通配符再枚举一次。
            if (rootFiles is not null)
                return rootFiles.Any(f => System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(
                    pattern, Path.GetFileName(f), ignoreCase: true));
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
        // 单独 exe 的 Godot：只认标准内嵌包页脚 [pck 数据][u64 pckSize]["GDPC"]，
        // 并核对 pck 起点头部；不再按头/尾 4MB 里任意 GDPC 子串判定（GTBox CLI 等会误报）。
        if (exePath is not null && File.Exists(exePath) && TryFindEmbeddedGodotPack(exePath))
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
                RootDir = root, ExePath = exePath ?? "", Title = BuildTitle(root, exePath)
            };
        if (Directory.Exists(R("pygame")) && HasFile("python3*.dll"))
            return new DetectedEngine
            {
                EngineId = "generic", EngineName = "pygame / Python（暂不支持）", Confidence = 20,
                Reason = "检测到 pygame + python3 dll：这是 Python 写的游戏，剧情在 .pyc / 自定义资源里。GTBox 暂不支持。",
                RootDir = root, ExePath = exePath ?? "", Title = BuildTitle(root, exePath)
            };
        if (File.Exists(R("nscript.dat")) || HasFile("*.nsa") || HasFile("*.ns2") || HasFile("*.ns3"))
            return new DetectedEngine
            {
                EngineId = "generic", EngineName = "NScripter（暂不支持）", Confidence = 20,
                Reason = "检测到 NScripter 的封包（nscript.dat / .nsa / .ns2）。GTBox 暂不支持该引擎。",
                RootDir = root, ExePath = exePath ?? "", Title = BuildTitle(root, exePath)
            };
        // MV 的数据被塞进 exe（www 在但没有 www/data）：解包不了，提取只能扫到零散文件
        if (Directory.Exists(R("www")) && !Directory.Exists(mvData))
            return new DetectedEngine
            {
                EngineId = "generic", EngineName = "资料打进 exe 的游戏（暂不支持）", Confidence = 20,
                Reason = "有 www/ 目录但没有 www/data/：数据被打包进 exe 里了，GTBox 解不开。提取会很少。",
                RootDir = root, ExePath = exePath ?? "", Title = BuildTitle(root, exePath)
            };

        // —— 兜底 ——
        var scannable = countScannable is null ? CountScannable(root) : countScannable(root);
        if (scannable > 0)
            return new DetectedEngine { EngineId = "generic", EngineName = "通用文本", Confidence = 30, Reason = $"未识别引擎，发现 {scannable} 个可扫描文本文件", RootDir = root, ExePath = exePath ?? "", Title = BuildTitle(root, exePath) };
        return new DetectedEngine { EngineId = "generic", EngineName = "通用文本", Confidence = 10, Reason = "未识别引擎，且没有可扫描的文本文件", RootDir = root, ExePath = exePath ?? "", Title = BuildTitle(root, exePath) };
    }

    /// <summary>
    /// 判断 exe 是否带 Godot 标准内嵌资源包。格式为 [exe 前缀][pck 数据][uint64 pckSize]["GDPC"]；
    /// 只读取文件尾部 12 字节、按 pckSize 定位起点，再读起点头部，不整文件读 650MB。
    /// 必须同时满足：页脚魔数、pckSize 非零且不越界、起点处为 GDPC、pck 结构版本/Godot 版本字段合理。
    /// </summary>
    private static bool TryFindEmbeddedGodotPack(string exePath)
    {
        try
        {
            // 与真正读取内嵌 pck 共用同一套页脚/起点/边界规则，避免“扫描认得出、解析找不到”。
            var start = GodotPck.TryFindEmbedded(exePath);
            if (start is null) return false;
            using var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var len = fs.Length;
            if (start.Value < 12 || start.Value + 12 > (ulong)len) return false;
            fs.Seek((long)start.Value, SeekOrigin.Begin);
            Span<byte> head = stackalloc byte[20];
            if (fs.Read(head) != head.Length) return false;
            // pck 头：magic(4) + format_version(4) + godot major/minor/patch(各4)。均为小端。
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head) != GodotPck.Magic) return false;
            var formatVersion = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[4..]);
            // 结构版本范围与 GodotPck 读取器一致；随机垃圾即使碰巧带 GDPC 也极难同时命中合理版本。
            if (formatVersion is < 1 or > 4) return false;
            var major = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[8..]);
            var minor = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[12..]);
            var patch = System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(head[16..]);
            return major is >= 1 and <= 99 && minor <= 999 && patch <= 999;
        }
        catch { return false; }
    }

    private static DetectedEngine Make(string id, int confidence, string reason, string root, string? exePath = null) => new()
    {
        EngineId = id,
        EngineName = EngineCatalog.Get(id).Name,
        Confidence = confidence,
        Reason = reason,
        RootDir = root,
        ExePath = exePath ?? "",
        Title = BuildTitle(root, exePath)
    };

    /// <summary>
    /// 与 Detect(exePath) 的标题规则一致：优先用游戏根目录名；根目录取不到名字（如盘符根）时退回 exe/HTML 文件名。
    /// </summary>
    private static string BuildTitle(string root, string? exePath)
    {
        var dirName = Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
        if (!string.IsNullOrWhiteSpace(dirName)) return dirName;
        return string.IsNullOrWhiteSpace(exePath) ? "" : Path.GetFileNameWithoutExtension(exePath);
    }

    /// <summary>补全/校正扫描结果的 ExePath 与 Title；不改变 EngineId、置信度和原因。</summary>
    private static DetectedEngine WithExecutable(DetectedEngine det, string exePath) => new()
    {
        EngineId = det.EngineId,
        EngineName = det.EngineName,
        Confidence = det.Confidence,
        Reason = det.Reason,
        RootDir = det.RootDir,
        ExePath = exePath,
        Title = string.IsNullOrWhiteSpace(det.Title) ? BuildTitle(det.RootDir, exePath) : det.Title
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
            // 一次枚举顶楼文件再按扩展名分流；旧实现每个通配符各枚举一遍。
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
            {
                if (IsHtmlFile(f))
                    list.Add(f);
            }
        }
        catch { }
        return list;
    }

    private static bool IsHtmlFile(string path)
        => path.EndsWith(".html", StringComparison.OrdinalIgnoreCase)
           || path.EndsWith(".htm", StringComparison.OrdinalIgnoreCase);

    /// <summary>在目录里找候选游戏主程序。</summary>
    public static List<string> FindCandidateExes(string dir) => FindCandidateExesCore(dir, null);

    private static List<string> FindCandidateExesCore(string dir, List<string>? fileSnapshot)
    {
        var bad = new[] { "unins", "setup", "config", "tool", "维持", "updater", "crash", "vcredist", "dxsetup", "redist" };
        var selfExe = CurrentProcessExecutable();
        var result = new List<string>();
        try
        {
            // 一次枚举完成 Twine HTML 与 exe 筛选；保持“HTML 在前、exe 在后”的旧顺序。
            var exes = new List<string>();
            foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.TopDirectoryOnly))
            {
                fileSnapshot?.Add(f);
                if (IsHtmlFile(f))
                {
                    if (TwineAdapter.LooksLikeTwine(f)) result.Add(f);
                }
                else if (f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    // GTBox 自身/CLI/更新备份不是游戏：即使内容碰巧满足 Godot 包结构也不进入候选。
                    // 版本化备份如 gtbox-cli.exe.1.85.32.bak 本就不是 .exe 候选；这里按首个点号前的产品名统一排除。
                    if (IsGtBoxOwnExecutable(f)) continue;
                    if (selfExe is not null && string.Equals(Path.GetFullPath(f), selfExe, StringComparison.OrdinalIgnoreCase)) continue;
                    var name = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    if (bad.Any(b => name.Contains(b))) continue;
                    exes.Add(f);
                }
            }
            result.AddRange(exes);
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

    /// <summary>当前进程的可执行文件（App 宿主下即正在运行的 GTBox），避免扫描到自身。</summary>
    private static string? CurrentProcessExecutable()
    {
        try { return Environment.ProcessPath is { } p ? Path.GetFullPath(p) : null; }
        catch { return null; }
    }

    /// <summary>
    /// 按文件名识别 GTBox 自有程序：gtbox.exe / gtbox-cli.exe / backup-gtbox(.exe|-cli) /
    /// 版本化备份 gtbox-cli.exe.1.85.32.bak 等。只认首个点号前的完整产品名，不按子串匹配，
    /// 避免误伤名字里只是含 gtbox 的普通游戏 exe。
    /// </summary>
    private static bool IsGtBoxOwnExecutable(string path)
    {
        var fileName = Path.GetFileName(path);
        var hasExeMarker = fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || fileName.Contains(".exe.", StringComparison.OrdinalIgnoreCase);
        if (!hasExeMarker) return false;
        var product = fileName.Split('.')[0];
        return product.Equals("gtbox", StringComparison.OrdinalIgnoreCase)
            || product.Equals("gtbox-cli", StringComparison.OrdinalIgnoreCase)
            || product.Equals("backup-gtbox", StringComparison.OrdinalIgnoreCase)
            || product.Equals("backup-gtbox-cli", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>旧签名兼容：无进度、不可取消、不限深度。</summary>
    public static List<DetectedEngine> ScanFolder(string dir, int maxDepth = int.MaxValue)
        => ScanFolder(dir, maxDepth, null, CancellationToken.None);

    /// <summary>
    /// 迭代（队列 BFS）扫描目录，支持深度限制、进度与取消。
    /// 旧实现每个候选目录都会调用 CountScannable 做四次全树递归，嵌套候选目录会 O(N²)；
    /// 这里改用带后序缓存的 ScannableCounter：每个目录最多统计一次，整个扫描的统计成本降到 O(N)。
    /// 进度百分比按 已扫描/(已扫描+队列待扫描) 估算并做单调钳制，结束前不报 100，结束后固定补报 100。
    /// </summary>
    public static List<DetectedEngine> ScanFolder(string dir, int maxDepth, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var found = new List<DetectedEngine>();
        var queue = new Queue<(string Path, int Depth)>();
        if (maxDepth >= 0) queue.Enqueue((dir, 0));
        var counter = new ScannableCounter(ct);
        var scanned = 0;
        var lastPercent = 0.0;
        var reportWatch = System.Diagnostics.Stopwatch.StartNew();
        var firstReport = true;

        while (queue.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            var (path, depth) = queue.Dequeue();
            try
            {
                var files = new List<string>();
                var exes = FindCandidateExesCore(path, files);
                if (exes.Count > 0)
                {
                    var det = DetectInDirectoryCore(path, exes[0], counter.Count, files);
                    // 双保险：无论 DetectInDirectoryCore 的哪个分支返回，扫描结果都带上候选主程序与标题。
                    det = WithExecutable(det, exes[0]);
                    if (det.Confidence >= 60 || det.EngineId != "generic")
                        found.Add(det);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { /* 单个目录不可读/识别异常不应中断整次扫描 */ }

            ct.ThrowIfCancellationRequested();
            if (depth < maxDepth)
            {
                try
                {
                    foreach (var sub in Directory.EnumerateDirectories(path))
                    {
                        var name = Path.GetFileName(sub);
                        if (ShouldSkipDirectoryName(name)) continue;
                        try
                        {
                            if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0) continue; // 避免符号链接循环
                        }
                        catch { continue; }
                        queue.Enqueue((sub, depth + 1));
                    }
                }
                catch { }
            }

            scanned++;
            if (progress is not null)
            {
                var pending = queue.Count;
                var raw = scanned * 100.0 / Math.Max(1, scanned + pending);
                var percent = Math.Min(99.9, Math.Max(lastPercent, raw));
                lastPercent = percent;
                // 控件回调限流：首目录立即报告一次，之后最多约每 40ms 一次；队列清空时补报最后一条中间进度。
                if (firstReport || reportWatch.ElapsedMilliseconds >= 40 || pending == 0)
                {
                    firstReport = false;
                    reportWatch.Restart();
                    progress.Report(new ScanProgress(
                        path, scanned, found.Count, pending, percent,
                        $"扫描中 {scanned}/{scanned + pending} 个目录 · 已发现 {found.Count} 个游戏 · 当前: {path}"));
                }
            }
        }

        var result = found.GroupBy(x => x.RootDir, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        progress?.Report(new ScanProgress(
            "", scanned, result.Count, 0, 100,
            $"扫描完成 · 共扫描 {scanned} 个目录 · 找到 {result.Count} 个游戏"));
        return result;
    }

    private static bool ShouldSkipDirectoryName(string name)
        => name.StartsWith('.')
           || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)
           || name.Equals("__pycache__", StringComparison.OrdinalIgnoreCase)
           || name.Equals("$RECYCLE.BIN", StringComparison.OrdinalIgnoreCase)
           || name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase)
           // GTBox 更新回滚备份（data\pre-update-*）与 WebView2 运行时缓存，都不是游戏目录。
           || name.StartsWith("pre-update-", StringComparison.OrdinalIgnoreCase)
           || name.Equals("webview2", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 供 ScanFolder 使用的“可扫描文本文件数”缓存计数器。
    /// 值为 min(20, 某扩展名文件数) 对四个扩展名（json/csv/txt/ks）的和，与旧实现四个 Take(20) 完全一致；
    /// 四个 0..20 的计数压缩进一个 int。按后序计算整棵子树，之后的候选目录命中缓存，不再重复走树。
    /// </summary>
    private sealed class ScannableCounter
    {
        private readonly Dictionary<string, int> _cache = new(StringComparer.OrdinalIgnoreCase);
        private readonly CancellationToken _ct;
        private static readonly string[] Extensions = { ".json", ".csv", ".txt", ".ks" };
        private const int Cap = 20;

        public ScannableCounter(CancellationToken ct) => _ct = ct;

        public int Count(string root)
        {
            if (_cache.TryGetValue(root, out var cached)) return DecodeTotal(cached);
            var stack = new Stack<(string Path, bool Expanded)>();
            stack.Push((root, false));
            while (stack.Count > 0)
            {
                _ct.ThrowIfCancellationRequested();
                var (path, expanded) = stack.Pop();
                if (_cache.ContainsKey(path)) continue;
                if (!expanded)
                {
                    stack.Push((path, true));
                    foreach (var child in EnumerateChildDirectories(path))
                        if (!_cache.ContainsKey(child)) stack.Push((child, false));
                    continue;
                }

                var packed = 0;
                try
                {
                    // 旧 CountScannable 每个扩展名各做一次 AllDirectories；这里每个目录只枚举一次顶楼文件。
                    foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.TopDirectoryOnly))
                    {
                        var ext = Path.GetExtension(file);
                        var index = -1;
                        for (int i = 0; i < Extensions.Length; i++)
                            if (ext.Equals(Extensions[i], StringComparison.OrdinalIgnoreCase)) { index = i; break; }
                        if (index < 0) continue;
                        var shift = index * 5;
                        var c = ((packed >> shift) & 31) + 1;
                        if (c > Cap) c = Cap;
                        packed = (packed & ~(31 << shift)) | (c << shift);
                    }
                }
                catch { }
                foreach (var child in EnumerateChildDirectories(path))
                {
                    if (!_cache.TryGetValue(child, out var childPacked)) continue;
                    for (int i = 0; i < Extensions.Length; i++)
                    {
                        var shift = i * 5;
                        var sum = Math.Min(Cap, ((packed >> shift) & 31) + ((childPacked >> shift) & 31));
                        packed = (packed & ~(31 << shift)) | (sum << shift);
                    }
                }
                _cache[path] = packed;
            }
            return _cache.TryGetValue(root, out var value) ? DecodeTotal(value) : 0;
        }

        private static List<string> EnumerateChildDirectories(string path)
        {
            var result = new List<string>();
            try
            {
                foreach (var child in Directory.EnumerateDirectories(path, "*", SearchOption.TopDirectoryOnly))
                {
                    // 与 ScanFolder 一样跳过重解析点，避免目录联接/符号链接造成的循环与重复计数。
                    try { if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) continue; }
                    catch { continue; }
                    result.Add(child);
                }
            }
            catch { }
            return result;
        }

        private static int DecodeTotal(int packed)
            => (packed & 31) + ((packed >> 5) & 31) + ((packed >> 10) & 31) + ((packed >> 15) & 31);
    }
}
