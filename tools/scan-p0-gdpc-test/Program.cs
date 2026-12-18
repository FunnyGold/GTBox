using System.Buffers.Binary;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Saves;

// P0-4 回归宿主（只读扫描 + 临时目录夹具测试；不写 H，不启动任何被测 exe）。
// 用法：
//   dotnet run --project tools\scan-p0-gdpc-test\ScanP04Harness.csproj -- test
//   dotnet run --project tools\scan-p0-gdpc-test\ScanP04Harness.csproj -- scan H:\Game\Other

if (args.Length == 0 || args[0].Equals("test", StringComparison.OrdinalIgnoreCase))
    return RunTests();

if (args[0].Equals("scan", StringComparison.OrdinalIgnoreCase))
{
    var root = args.Length > 1 ? args[1] : @"H:\Game\Other";
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var found = EngineDetector.ScanFolder(root, int.MaxValue, null, CancellationToken.None);
    sw.Stop();
    Console.WriteLine($"ROOT {root}");
    Console.WriteLine($"FOUND {found.Count} in {sw.ElapsedMilliseconds}ms");
    foreach (var g in found.GroupBy(x => x.EngineId).OrderByDescending(x => x.Count()))
        Console.WriteLine($"ENGINE {g.Key} {g.Count()}");
    foreach (var g in found.OrderBy(x => x.ExePath, StringComparer.OrdinalIgnoreCase))
        Console.WriteLine($"HIT engine={g.EngineId} conf={g.Confidence} exe={g.ExePath} title={g.Title} reason={g.Reason}");
    return 0;
}

Console.Error.WriteLine("未知命令；支持 test / scan [目录]");
return 2;

static int RunTests()
{
    int pass = 0, fail = 0, skip = 0;
    void Check(string name, bool ok, string detail = "")
    {
        if (ok) pass++; else fail++;
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(detail.Length > 0 ? " | " + detail : "")}");
    }
    void Skip(string name, string detail) { skip++; Console.WriteLine($"SKIP {name} | {detail}"); }

    var temp = Path.Combine(Path.GetTempPath(), "gtbox-p04-gdpc-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(temp);
    try
    {
        byte[] Prefix() => Encoding.ASCII.GetBytes("MZ").Concat(new byte[2048]).ToArray();
        byte[] BuildEmbedded(uint version, string godotVersion)
        {
            var src = Path.Combine(temp, $"pck-src-{version}-{Guid.NewGuid():N}");
            Directory.CreateDirectory(src);
            File.WriteAllText(Path.Combine(src, "hello.txt"), "hello p0-4");
            var pckBytes = GodotPck.FromDirectory(src, version, godotVersion).Build();
            using var ms = new MemoryStream();
            ms.Write(Prefix());
            ms.Write(pckBytes);
            ms.Write(BitConverter.GetBytes((ulong)pckBytes.Length));
            ms.Write("GDPC"u8);
            return ms.ToArray();
        }
        string WriteExe(string dir, string name, byte[] bytes)
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, name);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        // ── 1. 有效内嵌 PCK：Godot 3/4 常见结构版本 1/2/3/4 都应识别 ──
        for (uint ver = 1; ver <= 4; ver++)
        {
            var godotVer = ver switch { 1 => "3.3.2", 2 => "4.2.0", 3 => "4.4.1", _ => "4.5.0" };
            var dir = Path.Combine(temp, "valid-embedded", "v" + ver);
            byte[] bytes;
            try { bytes = BuildEmbedded(ver, godotVer); }
            catch (Exception ex) { Check($"有效内嵌 PCK v{ver} 生成", false, ex.GetType().Name + ": " + ex.Message); continue; }
            var exe = WriteExe(dir, "Game.exe", bytes);
            var det = EngineDetector.Detect(exe);
            var scan = EngineDetector.ScanFolder(dir);
            Check($"有效内嵌 PCK v{ver}：Detect 识别为 godot", det.EngineId == "godot" && det.Confidence == 80, $"{det.EngineId}/{det.Confidence} {det.Reason}");
            Check($"有效内嵌 PCK v{ver}：ScanFolder 收录 1 条", scan.Count == 1 && scan[0].EngineId == "godot", $"count={scan.Count}");
        }

        // ── 2. GTBox 自身/CLI/备份文件名：即便内容是完全合法的内嵌 Godot 包也不能入库 ──
        var validBytes = BuildEmbedded(3, "4.4.1");
        var namesRoot = Path.Combine(temp, "own-names");
        string[] ownNames = { "GTBox.exe", "gtbox-cli.exe", "backup-gtbox-cli.exe", "backup-GTBox.exe" };
        foreach (var n in ownNames)
        {
            var d = Path.Combine(namesRoot, "own-" + n.Replace('.', '-').ToLowerInvariant());
            var exe = WriteExe(d, n, validBytes);
            var candidates = EngineDetector.FindCandidateExes(d);
            Check($"GTBox 自有名 {n}：不进入候选", candidates.Count == 0, $"candidates={string.Join(",", candidates.Select(Path.GetFileName))}");
            Check($"GTBox 自有名 {n}：Detect 也不判 Godot 游戏（只做结构校验）", EngineDetector.Detect(exe).EngineId != "godot");
        }
        var controlDir = Path.Combine(namesRoot, "control-game");
        WriteExe(controlDir, "Game.exe", validBytes);
        var namesScan = EngineDetector.ScanFolder(namesRoot);
        Check("GTBox 自有名全部排除，仅保留同字节的普通 Game.exe", namesScan.Count == 1 &&
            string.Equals(namesScan[0].ExePath, Path.Combine(controlDir, "Game.exe"), StringComparison.OrdinalIgnoreCase),
            $"count={namesScan.Count} hit={string.Join(";", namesScan.Select(x => x.ExePath))}");

        // ── 3. 缓存/更新备份目录跳过，普通目录不受影响 ──
        var dirsRoot = Path.Combine(temp, "skip-dirs");
        string[] skippedDirs = { "pre-update-20261219-000000", "webview2", "node_modules", ".cache" };
        foreach (var s in skippedDirs) WriteExe(Path.Combine(dirsRoot, s), "Game.exe", validBytes);
        var keptDir = Path.Combine(dirsRoot, "data", "real-game");
        WriteExe(keptDir, "Game.exe", validBytes);
        var dirsScan = EngineDetector.ScanFolder(dirsRoot);
        Check("pre-update-*/webview2/node_modules/点目录被跳过，普通子目录保留", dirsScan.Count == 1 &&
            string.Equals(dirsScan[0].RootDir, keptDir, StringComparison.OrdinalIgnoreCase),
            $"count={dirsScan.Count} hit={string.Join(";", dirsScan.Select(x => x.RootDir))}");

        // ── 4. 任意含 GDPC / 伪造页脚 / 坏边界都不能误判 ──
        var badRoot = Path.Combine(temp, "bad-gdpc");
        var harmless = Encoding.ASCII.GetBytes("MZ").Concat(Encoding.ASCII.GetBytes("harmless-GDPC-string")).ToArray();
        WriteExe(Path.Combine(badRoot, "harmless"), "launcher.exe", harmless);
        using (var ms = new MemoryStream())
        {
            ms.Write(Prefix()); ms.Write(validBytes.AsSpan(Prefix().Length, validBytes.Length - Prefix().Length - 12));
            ms.Write(Encoding.ASCII.GetBytes("trailing garbage, no footer"));
            WriteExe(Path.Combine(badRoot, "mid-pck-no-footer"), "launcher.exe", ms.ToArray());
        }
        // 只伪造尾部魔数，pckSize 指向的位置不是 GDPC 头。
        using (var ms = new MemoryStream())
        {
            ms.Write(new byte[4096]);
            ms.Write(BitConverter.GetBytes((ulong)64));
            ms.Write("GDPC"u8);
            WriteExe(Path.Combine(badRoot, "trailer-only"), "launcher.exe", ms.ToArray());
        }
        // pckSize=0。
        using (var ms = new MemoryStream())
        {
            ms.Write(validBytes.AsSpan(0, validBytes.Length - 12));
            ms.Write(BitConverter.GetBytes((ulong)0));
            ms.Write("GDPC"u8);
            WriteExe(Path.Combine(badRoot, "zero-size"), "launcher.exe", ms.ToArray());
        }
        // pckSize 溢出，按长度倒推起点会下溢/越界。
        using (var ms = new MemoryStream())
        {
            ms.Write(new byte[128]);
            ms.Write(BitConverter.GetBytes(ulong.MaxValue - 3));
            ms.Write("GDPC"u8);
            WriteExe(Path.Combine(badRoot, "size-overflow"), "launcher.exe", ms.ToArray());
        }
        // 页脚/长度/起点 magic 都对，但 pck 头里的结构版本非法。
        byte[] BadHeader(uint format, uint major, uint minor, uint patch)
        {
            using var ms = new MemoryStream();
            ms.Write("GDPC"u8);
            ms.Write(BitConverter.GetBytes(format));
            ms.Write(BitConverter.GetBytes(major));
            ms.Write(BitConverter.GetBytes(minor));
            ms.Write(BitConverter.GetBytes(patch));
            ms.Write(new byte[64]);
            var pckLen = (ulong)ms.Length;
            ms.Write(BitConverter.GetBytes(pckLen));
            ms.Write("GDPC"u8);
            return ms.ToArray();
        }
        WriteExe(Path.Combine(badRoot, "bad-format"), "launcher.exe", BadHeader(99, 4, 0, 0));
        WriteExe(Path.Combine(badRoot, "zero-version"), "launcher.exe", BadHeader(3, 0, 0, 0));
        WriteExe(Path.Combine(badRoot, "absurd-version"), "launcher.exe", BadHeader(3, 4000, 0, 0));
        using (var ms = new MemoryStream())
        {
            ms.Write(Prefix());
            var bogus = BadHeader(3, 4, 4, 1);
            ms.Write(bogus.AsSpan(0, bogus.Length - 12));
            ms.Write(BitConverter.GetBytes((ulong)bogus.Length));
            ms.Write("GDPC"u8);
            // 前 4 字节被覆盖为 XXXX，起点处没有 GDPC。
            var arr = ms.ToArray(); arr[Prefix().Length] = (byte)'X';
            WriteExe(Path.Combine(badRoot, "bad-start-magic"), "launcher.exe", arr);
        }
        foreach (var d in Directory.EnumerateDirectories(badRoot))
        {
            var exe = Path.Combine(d, "launcher.exe");
            var det = EngineDetector.Detect(exe);
            var scan = EngineDetector.ScanFolder(d);
            Check($"非 Godot 样本 {Path.GetFileName(d)}：不识别为 godot且不入库", det.EngineId != "godot" && scan.Count == 0,
                $"detect={det.EngineId}/{det.Confidence} scan={scan.Count}");
        }

        // ── 5. 外部 .pck：仍按 *.pck 识别（有效包来自真实打包器，不用伪造字节） ──
        var extRoot = Path.Combine(temp, "external-pck");
        var extDir = Path.Combine(extRoot, "MyGodotGame");
        WriteExe(extDir, "Game.exe", harmless);
        var extSrc = Path.Combine(temp, "external-src");
        Directory.CreateDirectory(extSrc);
        File.WriteAllText(Path.Combine(extSrc, "readme.txt"), "external pck");
        File.WriteAllBytes(Path.Combine(extDir, "game.pck"), GodotPck.FromDirectory(extSrc, 3, "4.4.1").Build());
        var extDet = EngineDetector.Detect(Path.Combine(extDir, "Game.exe"));
        var extScan = EngineDetector.ScanFolder(extRoot);
        Check("外部 .pck：仍识别为 godot(88)", extDet.EngineId == "godot" && extDet.Confidence == 88 && extScan.Count == 1,
            $"{extDet.EngineId}/{extDet.Confidence} scan={extScan.Count} {extDet.Reason}");

        // ── 6. 本机既有真实样本（只读；不存在则明确 SKIP，不冒充通过） ──
        void RealEmbedded(string label, string path)
        {
            if (!File.Exists(path)) { Skip($"真实内嵌样本 {label}", "本机不存在: " + path); return; }
            var det = EngineDetector.Detect(path);
            var start = GodotPck.TryFindEmbedded(path);
            Check($"真实内嵌样本 {label}：Detect=godot 且页脚起点可解析", det.EngineId == "godot" && start is not null,
                $"{det.EngineId}/{det.Confidence} size={new FileInfo(path).Length} pckStart={start}");
        }
        RealEmbedded("Going Flat (v2)", @"E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe");
        RealEmbedded("InterdimensionalTFRogueWIN (v3)", @"E:\Other\Game\F95Zon\未玩\InterdimensionalTFRogueWIN\InterdimensionalTFRogueWIN.exe");
        RealEmbedded("ZombieSurvivalGame (v4)", @"E:\Other\Game\F95Zon\未玩\ZombieSurvivalGame-v0.2-windows\ZombieSurvivalGame.exe");
        RealEmbedded("Project Hadal V0.3141", @"E:\Other\Game\F95Zon\完结\Project Hadal V0.2.5\Project Hadal V0.3141.exe");

        var realPck = @"E:\Other\Game\合集\New\魅魔庄园 - SUCCUBUS MANORV0.97\Succ.pck";
        if (!File.Exists(realPck)) Skip("真实外部样本 Succ.pck", "本机不存在: " + realPck);
        else
        {
            var dir = Path.GetDirectoryName(realPck)!;
            var det = EngineDetector.DetectInDirectory(dir);
            Check("真实外部样本 Succ.pck：目录识别为 godot(88)", det.EngineId == "godot" && det.Confidence == 88, $"{det.EngineId}/{det.Confidence} {det.Reason}");
        }

        // ── 7. 本机 H 的 GTBox 自有 exe 只读验证（不写入；不存在则 SKIP） ──
        string[] hOwn = { @"H:\Game\Other\backup-gtbox-cli.exe", @"H:\Game\Other\GTBox\gtbox-cli.exe",
                          @"H:\Game\Other\GTBox\GTBox.exe", @"H:\Game\Other\backup-GTBox.exe" };
        foreach (var p in hOwn)
        {
            if (!File.Exists(p)) { Skip("H 自有 exe " + Path.GetFileName(p), "不存在: " + p); continue; }
            var det = EngineDetector.Detect(p);
            var listed = EngineDetector.ScanFolder(Path.GetDirectoryName(p)!) // 根目录/安装目录只读
                .Any(x => string.Equals(x.ExePath, p, StringComparison.OrdinalIgnoreCase));
            Check($"H 自有 exe {Path.GetFileName(p)}：Detect 非 godot 且扫描目录不收录", det.EngineId != "godot" && !listed,
                $"detect={det.EngineId}/{det.Confidence} listed={listed}");
        }
    }
    finally
    {
        try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
    }

    Console.WriteLine($"SUMMARY pass={pass} fail={fail} skip={skip}");
    return fail == 0 ? 0 : 1;
}
