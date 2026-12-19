using System.Diagnostics;
using System.Reflection;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

// P2-C 真实双 OS 进程回归：
//   GlossaryTwoProc.exe                  → 父进程：跑 12 轮双进程并发新增 + 双进程不同字段修改
//   GlossaryTwoProc.exe add ...          → 子进程：Load → 添加一条 → 等另一进程也 Load 完 → Save
//   GlossaryTwoProc.exe fields ...       → 子进程：Load → 改不同字段 → 屏障 → Save
// 全程只用独立临时数据目录（AppPaths.Initialize 传入），不碰真实数据。

if (args.Length > 0 && args[0] == "add") return WorkerAdd(args);
if (args.Length > 0 && args[0] == "fields") return WorkerFields(args);
if (args.Length > 0 && args[0] == "stats") return WorkerStats(args);
return await ParentAsync();

static int WorkerAdd(string[] a)
{
    // add <dataDir> <worker> <round> <syncDir>
    var dataDir = a[1]; var worker = a[2]; var round = a[3]; var syncDir = a[4];
    InitData(dataDir);
    var g = new GlossaryStore();
    g.Load();   // 两个进程都先 Load 同一基线
    g.Entries.Add(new GlossaryEntry
    {
        Source = $"R{round}{worker}", Target = $"译文{round}{worker}", Enabled = true, Origin = "双进程回归"
    });
    SignalAndWait(syncDir, worker);
    g.Save();
    return 0;
}

static int WorkerFields(string[] a)
{
    // fields <dataDir> <worker:A|B> <syncDir>
    var dataDir = a[1]; var worker = a[2]; var syncDir = a[3];
    InitData(dataDir);
    var g = new GlossaryStore();
    g.Load();
    var hero = g.Entries.First(e => e.Source == "Hero");
    if (worker == "A") hero.Target = "勇者";
    else { hero.Note = "B备注"; hero.Enabled = false; }
    SignalAndWait(syncDir, worker);
    g.Save();
    return 0;
}

static void SignalAndWait(string syncDir, string worker)
{
    Directory.CreateDirectory(syncDir);
    File.WriteAllText(Path.Combine(syncDir, "ready-" + worker + ".flag"), "1");
    var sp = Stopwatch.StartNew();
    while (sp.ElapsedMilliseconds < 20000)
    {
        if (File.Exists(Path.Combine(syncDir, "ready-A.flag")) && File.Exists(Path.Combine(syncDir, "ready-B.flag"))) return;
        Thread.Sleep(5);
    }
    throw new TimeoutException("等待另一进程 Load 完成超时：" + syncDir);
}

static void InitData(string dataDir)
{
    AppPaths.Initialize(dataDir);
    // 可写探针失败时 AppPaths 会静默回退到 LocalAppData；测试必须拒绝回退，否则会读写错目录/污染真实数据。
    if (AppPaths.InitializeWarning is not null)
        throw new InvalidOperationException("测试数据目录不可用（已拒绝回退）：" + AppPaths.InitializeWarning);
    if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(dataDir), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("数据目录未指向测试目录：" + AppPaths.DataDir);
}

static async Task<int> ParentAsync()
{
    var baseDir = Path.Combine(Path.GetTempPath(), "gtbox-glossary-twoproc-" + Guid.NewGuid().ToString("N")[..8]);
    var dataDir = Path.Combine(baseDir, "data");
    var syncRoot = Path.Combine(baseDir, "sync");
    Directory.CreateDirectory(dataDir);
    Directory.CreateDirectory(syncRoot);
    InitData(dataDir);

    int passed = 0, failed = 0;
    void Check(string name, bool ok, string detail = "")
    {
        if (ok) passed++; else failed++;
        Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " :: " + detail : ""));
    }

    var dotnet = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH");
    if (string.IsNullOrEmpty(dotnet)) dotnet = "dotnet";
    var dll = Assembly.GetExecutingAssembly().Location;

    async Task<int> RunWorkerAsync(params string[] workerArgs)
    {
        var psi = new ProcessStartInfo
        {
            FileName = dotnet,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add(dll);
        foreach (var x in workerArgs) psi.ArgumentList.Add(x);
        using var p = Process.Start(psi)!;
        var stdout = await p.StandardOutput.ReadToEndAsync();
        var stderr = await p.StandardError.ReadToEndAsync();
        await p.WaitForExitAsync();
        if (p.ExitCode != 0) Console.WriteLine("  worker exit=" + p.ExitCode + " out=" + stdout + " err=" + stderr);
        return p.ExitCode;
    }

    // 先启动 A，等它完成 Initialize+Load 并写入 ready-A（此时 A 停在屏障，不会 Save），再启动 B。
    // 这样两个进程的 AppPaths.Initialize 可写探针不会互相踩到（探针冲突会回退到 LocalAppData，导致读错数据目录），
    // 同时仍保证两边都 Load 同一基线后才同时 Save，是真正的并发保存竞争。
    async Task<int[]> RunPairAsync(string[] a, string[] b, string syncDir)
    {
        Directory.CreateDirectory(syncDir);
        var tA = RunWorkerAsync(a);
        var sw = Stopwatch.StartNew();
        while (!File.Exists(Path.Combine(syncDir, "ready-A.flag")) && !tA.IsCompleted && sw.ElapsedMilliseconds < 20000)
            await Task.Delay(5);
        var tB = RunWorkerAsync(b);
        return await Task.WhenAll(tA, tB);
    }

    try
    {
        // 基线：1 条（12 轮 × 每轮 2 条不同新增 → 期望 25 条）
        File.Delete(AppPaths.GlossaryFile);
        File.Delete(AppPaths.GlossaryFile + ".bak");
        var seed = new GlossaryStore();
        seed.Entries.Clear();
        seed.Entries.Add(new GlossaryEntry { Source = "Base", Target = "基线", Enabled = true });
        seed.Save();
        Check("双进程：初始基线 1 条", ReadAll().Count == 1, "count=" + ReadAll().Count);

        var allWorkerExit0 = true;
        for (var round = 1; round <= 12; round++)
        {
            var syncDir = Path.Combine(syncRoot, "round-" + round);
            var codes = await RunPairAsync(
                new[] { "add", dataDir, "A", round.ToString(), syncDir },
                new[] { "add", dataDir, "B", round.ToString(), syncDir }, syncDir);
            if (codes.Any(c => c != 0)) allWorkerExit0 = false;
            var current = ReadAll();
            var expected = 1 + round * 2;
            if (current.Count != expected || !current.Any(e => e.Source == $"R{round}A") || !current.Any(e => e.Source == $"R{round}B"))
            {
                Check($"双进程：第 {round} 轮后应为 {expected} 条且双方新增都在", false,
                    "actual=" + current.Count + " missing=" + string.Join(",", new[] { $"R{round}A", $"R{round}B" }.Where(s => current.All(e => e.Source != s))));
                break;
            }
        }
        var final = ReadAll();
        var missing = new List<string>();
        for (var round = 1; round <= 12; round++)
            foreach (var w in new[] { "A", "B" })
                if (final.All(e => e.Source != $"R{round}{w}")) missing.Add($"R{round}{w}");
        Check("双进程：12 轮 × 2 进程并发新增后最终 25/25 条、无一条先写者丢失",
            allWorkerExit0 && final.Count == 25 && missing.Count == 0 && final.Any(e => e.Source == "Base"),
            $"count={final.Count} missing=[{string.Join(",", missing)}] workersExit0={allWorkerExit0}");

        // 同一条目不同字段并发修改（双方都 Load 同一基线后再分别改不同字段、屏障后同时 Save）
        File.Delete(AppPaths.GlossaryFile);
        File.Delete(AppPaths.GlossaryFile + ".bak");
        var baseline = new GlossaryStore();
        baseline.Entries.Clear();
        baseline.Entries.Add(new GlossaryEntry
        {
            Source = "Hero", Target = "英雄", Enabled = true, Note = "orig", Category = "人名", Aliases = "勇者样"
        });
        baseline.Save();
        var fSync = Path.Combine(syncRoot, "fields-1");
        var fc = await RunPairAsync(
            new[] { "fields", dataDir, "A", fSync }, new[] { "fields", dataDir, "B", fSync }, fSync);
        var merged = ReadAll();
        var hero = merged.FirstOrDefault(e => e.Source == "Hero");
        Check("双进程：同一条目不同字段并发修改（A 改 Target、B 改 Note/Enabled）双方修改都保留",
            fc.All(c => c == 0) && merged.Count == 1 && hero is not null && hero.Target == "勇者"
            && hero.Note == "B备注" && !hero.Enabled && hero.Category == "人名" && hero.Aliases == "勇者样",
            hero is null ? "Hero missing" : $"Target={hero.Target} Note={hero.Note} Enabled={hero.Enabled} Category={hero.Category} Aliases={hero.Aliases}");

        // 历史与命中统计并发：A 改 Target（记录旧译法），B 只命中 +1；最终应有 A 的改动 + B 的命中增量。
        File.Delete(AppPaths.GlossaryFile);
        File.Delete(AppPaths.GlossaryFile + ".bak");
        var b2 = new GlossaryStore();
        b2.Entries.Clear();
        b2.Entries.Add(new GlossaryEntry { Source = "Sword", Target = "剑", Enabled = true, Hits = 5 });
        b2.Save();
        var hSync = Path.Combine(syncRoot, "stats-1");
        var hc = await RunPairAsync(
            new[] { "stats", dataDir, "A", hSync }, new[] { "stats", dataDir, "B", hSync }, hSync);
        var s = ReadAll().FirstOrDefault(e => e.Source == "Sword");
        Check("双进程：A 改译文（旧译法进 History）与 B 命中 +1 并发保存都保留",
            hc.All(c => c == 0) && s is not null && s.Target == "勇者" && s.Hits == 6
            && s.History.Any(h => h.OldTarget == "剑"),
            s is null ? "Sword missing" : $"Target={s.Target} Hits={s.Hits} History=[{string.Join(",", s.History.Select(h => h.OldTarget))}]");
    }
    catch (Exception ex)
    {
        Check("双进程回归不崩", false, ex.ToString());
    }
    finally
    {
        try { Directory.Delete(baseDir, true); } catch { }
    }
    Console.WriteLine($"SUMMARY passed={passed} failed={failed}");
    return failed == 0 ? 0 : 1;

    List<GlossaryEntry> ReadAll()
    {
        var g = new GlossaryStore();
        g.Load();
        return g.Entries.ToList();
    }
}

static int WorkerStats(string[] a)
{
    var dataDir = a[1]; var worker = a[2]; var syncDir = a[3];
    InitData(dataDir);
    var g = new GlossaryStore();
    g.Load();
    var e = g.Entries.First(x => x.Source == "Sword");
    if (worker == "A") e.Target = "勇者";
    else e.RecordHit();
    SignalAndWait(syncDir, worker);
    g.Save();
    return 0;
}
