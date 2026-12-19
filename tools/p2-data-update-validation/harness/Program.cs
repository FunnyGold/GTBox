using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

// P2-C 独立验证工具：不读写真实用户数据目录；全部临时目录由本进程创建。
// 角色：worker（真实独立 OS 进程）/ hold-lock / hold-glossary-mutex / 默认父进程编排全部场景。
Console.OutputEncoding = new UTF8Encoding(false);
if (args.Length > 0 && args[0] == "probe") { var pd = Path.Combine(Path.GetTempPath(), "gtbox-p2c-probe-" + Guid.NewGuid().ToString("N")[..6]); Directory.CreateDirectory(pd); AppPaths.Initialize(pd); Console.WriteLine("candidate=" + pd); Console.WriteLine("DataDir=" + AppPaths.DataDir); Console.WriteLine("Warning=" + AppPaths.InitializeWarning); return 0; }
if (args.Length > 0 && args[0] == "worker") { Worker(args); return 0; }
if (args.Length > 0 && args[0] == "hold-lock") { HoldLock(args); return 0; }
if (args.Length > 0 && args[0] == "hold-glossary-mutex") { HoldGlossaryMutex(args); return 0; }

var passed = 0; var failed = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) passed++; else failed++;
    Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " | " + detail : ""));
}
string shared = Path.Combine(Path.GetTempPath(), "gtbox-p2c-hold-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")[..6]);
Directory.CreateDirectory(shared);
var root = Path.Combine(Path.GetTempPath(), "GTBoxP2C-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
Directory.CreateDirectory(root);
Console.WriteLine("隔离根目录：" + root);
string NewDir(string name) { var d = Path.Combine(root, name); Directory.CreateDirectory(d); return d; }
void Activate(string name)
{
    var d = NewDir(name);
    AppPaths.Initialize(d);
    if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(d), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("隔离目录初始化失败，拒绝继续：" + AppPaths.InitializeWarning);
}
string ReadShared(string p)
{
    using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    using var sr = new StreamReader(fs, Encoding.UTF8, true);
    return sr.ReadToEnd();
}
byte[] ReadBytes(string p)
{
    using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    using var ms = new MemoryStream(); fs.CopyTo(ms); return ms.ToArray();
}
bool SameBytes(byte[] a, byte[] b) => a.AsSpan().SequenceEqual(b);
bool WaitFile(string p, int timeoutMs = 30000)
{
    var sw = Stopwatch.StartNew();
    while (sw.ElapsedMilliseconds < timeoutMs) { if (File.Exists(p)) return true; Thread.Sleep(10); }
    return false;
}
var exeArg = Environment.ProcessPath!;
ProcessStartInfo WorkerPsi(string mode, string dir, string tag, int rounds, string barrier, int round)
{
    var psi = new ProcessStartInfo(exeArg) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
    // apphost 直接运行工作进程；不依赖 dotnet run，保证两个真实 OS 进程。
    psi.ArgumentList.Add("worker"); psi.ArgumentList.Add(mode); psi.ArgumentList.Add(dir); psi.ArgumentList.Add(tag);
    psi.ArgumentList.Add(rounds.ToString()); psi.ArgumentList.Add(barrier);
    psi.ArgumentList.Add(round.ToString());
    return psi;
}
Process StartWorker(string mode, string dir, string tag, int rounds, string barrier, int round, out StringBuilder output)
{
    var psi = WorkerPsi(mode, dir, tag, rounds, barrier, round);
    var p = Process.Start(psi)!; var sb = new StringBuilder();
    p.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (sb) sb.AppendLine(e.Data); };
    p.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (sb) sb.AppendLine("ERR: " + e.Data); };
    p.BeginOutputReadLine(); p.BeginErrorReadLine();
    output = sb; return p;
}
Process StartHold(string mode, string dir, string fileKey, out string ready, out string release)
{
    ready = Path.Combine(shared, mode + "-" + fileKey + "-ready-" + Guid.NewGuid().ToString("N")[..6]);
    release = ready.Replace("-ready-", "-release-");
    var psi = new ProcessStartInfo(exeArg) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
    psi.ArgumentList.Add(mode); psi.ArgumentList.Add(dir); psi.ArgumentList.Add(fileKey); psi.ArgumentList.Add(ready); psi.ArgumentList.Add(release);
    return Process.Start(psi)!;
}
(int code, string output) RunExe(string exe, params string[] list)
{
    var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
    foreach (var a in list) psi.ArgumentList.Add(a);
    using var p = Process.Start(psi)!;
    var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
    p.WaitForExit();
    return (p.ExitCode, o);
}
bool DenyNewFiles(string dir)
{
    var r = RunExe("icacls.exe", dir, "/deny", Environment.UserName + ":(WD,AD)");
    if (r.code != 0) Console.WriteLine("icacls deny 失败：" + r.output.Trim());
    return r.code == 0;
}
void AllowNewFiles(string dir) { RunExe("icacls.exe", dir, "/remove:d", Environment.UserName); }

// ═══════════ 1. 真实双独立 OS 进程并发写（每轮两个新进程、用文件栅栏确保都先 Load 再同时写）═══════════
const int Rounds = 12;
async Task<bool> RunPair(string mode, string dir, int round, StringBuilder errs)
{
    string barrier = Path.Combine(shared, $"bar-{mode}-{round}-{Guid.NewGuid():N}");
    var pa = StartWorker(mode, dir, "A", 1, barrier + "-A", round, out var oa);
    var readyA = barrier + "-A-ready"; var readyB = barrier + "-B-ready";
    // 顺序启动并等待 A 完成 AppPaths.Initialize（其写 .write-probe 探针）后再启动 B，避免探针文件互相删除导致初始化回退到默认数据目录。
    // 栅栏保证：A 完成 Load 后停在 Go 上，B 才启动；因此二者写入前持有同一份基线。
    var okA = WaitFile(readyA);
    StringBuilder ob = new();
    Process? pb = null;
    var okB = false;
    if (okA) { pb = StartWorker(mode, dir, "B", 1, barrier + "-B", round, out ob); okB = WaitFile(readyB); }
    if (!okA || !okB)
    {
        lock (errs) errs.AppendLine($"round {round}: ready 超时 A={okA} B={okB}; A: {oa}; B: {ob}");
        try { pa.Kill(true); pb?.Kill(true); } catch { }
        return false;
    }
    // 两个子进程此时均已完成 Load 并停在 Go 文件上；同一时刻放行。
    File.WriteAllText(barrier + "-A-go", "go"); File.WriteAllText(barrier + "-B-go", "go");
    var doneA = WaitFile(barrier + "-A-done", 20000); var doneB = WaitFile(barrier + "-B-done", 20000);
    pa.WaitForExit(20000); pb!.WaitForExit(20000);
    if (!pa.HasExited) { try { pa.Kill(true); } catch { } }
    if (!pb.HasExited) { try { pb.Kill(true); } catch { } }
    bool ok = doneA && doneB && pa.ExitCode == 0 && pb.ExitCode == 0;
    if (!ok) { lock (errs) errs.AppendLine($"round {round}: doneA={doneA}({pa.ExitCode}) doneB={doneB}({pb.ExitCode}) A: {oa} B: {ob}"); }
    return ok;
}

Console.WriteLine("\n== 1. 真实独立 OS 进程并发：Settings ==");
{
    const string n = "mp-settings"; var dir = NewDir(n); Activate(n);
    var seed = SettingsStore.Load(); seed.SourceLang = "seed"; seed.TargetLang = "seed"; seed.Concurrency = 1; seed.TimeoutSeconds = 1;
    var op = seed.Providers.First(p => p.Id == "openai"); op.BaseUrl = "https://seed.example"; op.Extra = "seed-extra"; op.Model = "seed-model";
    SettingsStore.Save(seed);
    var errs = new StringBuilder(); var okAll = true;
    for (int r = 1; r <= Rounds; r++) okAll &= await RunPair("settings", dir, r, errs);
    var s = SettingsStore.Load();
    var opf = s.Providers.First(p => p.Id == "openai");
    bool ok = okAll && s.SourceLang == "A12" && s.Concurrency == 112 && s.TargetLang == "B12" && s.TimeoutSeconds == 212
              && opf.BaseUrl == "https://a12.example" && opf.Extra == "b-extra-12" && opf.Model == "model-b-12";
    Check($"Settings：{Rounds} 轮双进程并发写，双方不同字段/同一 Provider 不同字段全部保留", ok,
        $"workersOk={okAll}; src={s.SourceLang}; conc={s.Concurrency}; tgt={s.TargetLang}; timeout={s.TimeoutSeconds}; base={opf.BaseUrl}; extra={opf.Extra}; model={opf.Model}");
    if (errs.Length > 0) Console.WriteLine(errs.ToString());
}

Console.WriteLine("\n== 2. 真实独立 OS 进程并发：Library ==");
{
    const string n = "mp-library"; var dir = NewDir(n); Activate(n);
    var seed = new LibraryStore();
    seed.AddOrUpdate(new GameEntry { Id = "shared", ExePath = "C:\\fake\\shared.exe", RootDir = "C:\\fake\\shared", Title = "共享游戏", Notes = "seed-note", Favorite = false });
    var errs = new StringBuilder(); var okAll = true;
    for (int r = 1; r <= Rounds; r++) okAll &= await RunPair("library", dir, r, errs);
    var l = new LibraryStore(); l.Load();
    var sh = l.Get("shared");
    bool bothNew = Enumerable.Range(1, Rounds).All(r => l.Get("A-" + r) is not null && l.Get("B-" + r) is not null);
    bool ok = okAll && bothNew && l.Games.Count == 1 + 2 * Rounds && sh is not null && sh.Favorite && sh.Notes == "note-B12";
    Check($"Library：{Rounds} 轮双进程并发新增+同一游戏不同字段，全部保留且无整库丢失", ok,
        $"workersOk={okAll}; games={l.Games.Count}; bothNew={bothNew}; shared.Favorite={sh?.Favorite}; shared.Notes={sh?.Notes}");
    if (errs.Length > 0) Console.WriteLine(errs.ToString());
}

Console.WriteLine("\n== 3. 真实独立 OS 进程并发：TagStore ==");
{
    const string n = "mp-tags"; var dir = NewDir(n); Activate(n);
    var seed = new LibraryTagStore(); seed.Load();
    var made = seed.TryCreate("shared", "#101010", out var st, out var se);
    if (!made || st is null) Console.WriteLine("标签种子创建失败：" + se);
    File.WriteAllText(Path.Combine(AppPaths.DataDir, "shared-tag-id.txt"), st?.Id ?? "");
    var errs = new StringBuilder(); var okAll = true;
    for (int r = 1; r <= Rounds; r++) okAll &= await RunPair("tags", dir, r, errs);
    var t = new LibraryTagStore(); t.Load();
    var sh = t.FindById(st?.Id);
    bool bothNew = Enumerable.Range(1, Rounds).All(r => t.Tags.Any(x => x.Name == "tag-A-" + r) && t.Tags.Any(x => x.Name == "tag-B-" + r));
    bool ok = okAll && bothNew && t.Tags.Count == 1 + 2 * Rounds && sh is not null && sh.Name == "shared-B12" && sh.Color == "#AA0C00";
    Check($"TagStore：{Rounds} 轮双进程并发新增+同一标签改名/改色，全部保留且无整库丢失", ok,
        $"workersOk={okAll}; tags={t.Tags.Count}; bothNew={bothNew}; shared.Name={sh?.Name}; shared.Color={sh?.Color}");
    if (errs.Length > 0) Console.WriteLine(errs.ToString());
}

Console.WriteLine("\n== 4. 真实独立 OS 进程并发：GlossaryStore ==");
{
    const string n = "mp-glossary"; var dir = NewDir(n); Activate(n);
    var seed = new GlossaryStore(); seed.Load();
    seed.Entries.Add(new GlossaryEntry { Source = "seed-term", Target = "种子", Enabled = true }); seed.Save();
    var errs = new StringBuilder(); var okAll = true;
    for (int r = 1; r <= Rounds; r++) okAll &= await RunPair("glossary", dir, r, errs);
    var g = new GlossaryStore(); g.Load();
    var missingA = Enumerable.Range(1, Rounds).Where(r => !g.Entries.Any(e => e.Source == "src-A-" + r)).ToList();
    var missingB = Enumerable.Range(1, Rounds).Where(r => !g.Entries.Any(e => e.Source == "src-B-" + r)).ToList();
    bool jsonValid = true; try { using var _ = JsonDocument.Parse(File.ReadAllText(AppPaths.GlossaryFile, Encoding.UTF8)); } catch { jsonValid = false; }
    bool ok = okAll && missingA.Count == 0 && missingB.Count == 0 && g.Entries.Any(e => e.Source == "seed-term");
    Check($"GlossaryStore：{Rounds} 轮双进程并发新增，双方条目全部保留且无损坏", ok,
        $"workersOk={okAll}; entries={g.Entries.Count}（期望 {1 + 2 * Rounds}）; missingA={missingA.Count}; missingB={missingB.Count}; jsonValid={jsonValid}; 仅锁串行而无合并 => 每轮后写者覆盖先写者");
    if (errs.Length > 0) Console.WriteLine(errs.ToString());
}

// ═══════════ 5. 锁：另一真实进程独占 .lock 或 Glossary 命名锁 ═══════════
Console.WriteLine("\n== 5. 外部进程持锁：禁写/保留旧数据 ==");
{
    const string n = "lock-settings"; var dir = NewDir(n); Activate(n);
    var init = SettingsStore.Load(); init.Concurrency = 7; SettingsStore.Save(init);
    var raw = ReadShared(AppPaths.SettingsFile);
    var holder = StartHold("hold-lock", dir, "settings", out var ready, out var release);
    try
    {
        if (!WaitFile(ready, 10000)) Check("持锁进程就绪", false, "hold-lock 未就绪");
        var s = SettingsStore.Load();
        bool blocked = SettingsStore.IsWriteBlocked(s) && !string.IsNullOrEmpty(SettingsStore.LastLoadError);
        bool threw = false; try { s.Concurrency = 99; SettingsStore.Save(s); } catch (StorageWriteException) { threw = true; }
        Check("Settings：外部进程持 .lock 时 Load 进入禁写、Save 抛 StorageWriteException 且原文件内容不变", blocked && threw && ReadShared(AppPaths.SettingsFile) == raw,
            $"blocked={blocked}; threw={threw}; err={SettingsStore.LastLoadError}");
    }
    finally { File.WriteAllText(release, "release"); holder.WaitForExit(5000); }
    var retry = SettingsStore.Load();
    Check("Settings：释放锁后重新 Load 恢复可写", retry.Concurrency == 7, "conc=" + retry.Concurrency);

    const string n2 = "lock-library"; var dir2 = NewDir(n2); Activate(n2);
    var ls = new LibraryStore(); ls.AddOrUpdate(new GameEntry { Id = "G", ExePath = "C:\\fake\\g.exe", RootDir = "C:\\fake\\g", Title = "G" });
    var raw2 = ReadShared(AppPaths.LibraryFile);
    var holder2 = StartHold("hold-lock", dir2, "library", out var ready2, out var release2);
    try
    {
        WaitFile(ready2, 10000);
        var l2 = new LibraryStore(); l2.Load();
        bool blocked = l2.IsWriteBlocked && !l2.TrySave(out var err) && l2.Get("G") is null && l2.Games.Count == 0;
        Check("Library：外部进程持 .lock 时 Load 禁写、TrySave=false 且旧库字节不变", blocked && ReadShared(AppPaths.LibraryFile) == raw2, l2.LastLoadError ?? "");
    }
    finally { File.WriteAllText(release2, "release"); holder2.WaitForExit(5000); }

    const string n3 = "lock-tags"; var dir3 = NewDir(n3); Activate(n3);
    var ts = new LibraryTagStore(); ts.Load(); ts.TryCreate("旧标签", "#112233", out _, out _);
    var raw3 = ReadShared(AppPaths.TagsFile);
    var holder3 = StartHold("hold-lock", dir3, "tags", out var ready3, out var release3);
    try
    {
        WaitFile(ready3, 10000);
        var t2 = new LibraryTagStore(); t2.Load();
        bool blocked = t2.IsWriteBlocked && !t2.TryCreate("不应写入", "#223344", out _, out var err) && !t2.Save();
        Check("TagStore：外部进程持 .lock 时 Load 禁写、TryCreate/Save 拒绝且旧标签字节不变", blocked && ReadShared(AppPaths.TagsFile) == raw3, t2.LastLoadError ?? "");
    }
    finally { File.WriteAllText(release3, "release"); holder3.WaitForExit(5000); }

    const string n4 = "lock-glossary"; var dir4 = NewDir(n4); Activate(n4);
    var gs = new GlossaryStore(); gs.Load();
    gs.Entries.Add(new GlossaryEntry { Source = "old", Target = "旧", Enabled = true }); gs.Save();
    var raw4 = ReadShared(AppPaths.GlossaryFile);
    var holder4 = StartHold("hold-glossary-mutex", dir4, "glossary", out var ready4, out var release4);
    try
    {
        WaitFile(ready4, 10000);
        gs.Entries.Add(new GlossaryEntry { Source = "blocked", Target = "不应写入", Enabled = true });
        gs.Save();
        var rawAfter = ReadShared(AppPaths.GlossaryFile);
        Check("Glossary：另一进程持命名锁时 Save 在超时后放弃、原文件字节不变且不损坏", rawAfter == raw4, "wait≈10s; size=" + rawAfter.Length);
    }
    finally { File.WriteAllText(release4, "release"); holder4.WaitForExit(5000); }
}

// ═══════════ 6. 目标文件被共享占用（模拟只读/拒绝替换）═══════════
Console.WriteLine("\n== 6. 共享占用（只读共享）时保存失败且原文件不变，解除后可重试 ==");
{
    Activate("io-settings"); var s0 = SettingsStore.Load(); s0.Concurrency = 3; SettingsStore.Save(s0);
    var raw = ReadShared(AppPaths.SettingsFile); var s = SettingsStore.Load(); s.Concurrency = 88; bool threw = false;
    using (new FileStream(AppPaths.SettingsFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
    { try { SettingsStore.Save(s); } catch (StorageWriteException) { threw = true; } }
    Check("Settings：目标被共享读占用时 Save 抛错、原文件不变、关闭后可重试", threw && ReadShared(AppPaths.SettingsFile) == raw && SettingsStore.Load().Concurrency == 3, $"threw={threw}");
    SettingsStore.Save(s); Check("Settings：解除占用后重试成功", SettingsStore.Load().Concurrency == 88);

    Activate("io-library"); var l0 = new LibraryStore(); l0.AddOrUpdate(new GameEntry { Id = "G", ExePath = "C:\\fake\\g.exe", RootDir = "C:\\fake\\g", Title = "G" });
    var rawL = ReadShared(AppPaths.LibraryFile); var l = new LibraryStore(); l.Load(); l.Get("G")!.Notes = "pending";
    bool okSave; string err;
    using (new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { okSave = l.TrySave(out err); }
    Check("Library：目标被共享占用时 TrySave=false、原文件不变", !okSave && ReadShared(AppPaths.LibraryFile) == rawL, err);
    Check("Library：解除占用后重试成功", l.TrySave(out err) && l.Get("G")?.Notes == "pending", err);

    Activate("io-tags"); var t0 = new LibraryTagStore(); t0.Load(); t0.TryCreate("T", "#123456", out _, out _);
    var rawT = ReadShared(AppPaths.TagsFile); var t = new LibraryTagStore(); t.Load(); LibraryTag? nt;
    bool created; string terr;
    using (new FileStream(AppPaths.TagsFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { created = t.TryCreate("T2", "#654321", out nt, out terr); }
    Check("TagStore：目标被共享占用时 TryCreate 拒绝并回滚内存、原文件不变", !created && ReadShared(AppPaths.TagsFile) == rawT && t.FindById(nt?.Id) is null, terr);

    Activate("io-glossary"); var g0 = new GlossaryStore(); g0.Load(); g0.Entries.Add(new GlossaryEntry { Source = "x", Target = "y" }); g0.Save();
    var rawG = ReadShared(AppPaths.GlossaryFile); var g = new GlossaryStore(); g.Load(); g.Entries.Add(new GlossaryEntry { Source = "pending", Target = "pending" });
    using (new FileStream(AppPaths.GlossaryFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { g.Save(); }
    Check("Glossary：目标被共享占用时 Save 放弃、原文件不变", ReadShared(AppPaths.GlossaryFile) == rawG);
}

// ═══════════ 7. 损坏 JSON：唯一留档 + 恢复；留档失败禁写 ═══════════
Console.WriteLine("\n== 7. 损坏 JSON：唯一留档、恢复与归档失败禁写 ==");
{
    Activate("corrupt-settings"); var p = AppPaths.SettingsFile; File.WriteAllText(p, "{bad-settings-1"); File.SetAttributes(p, FileAttributes.Normal);
    var d1 = SettingsStore.Load(); var a1 = Directory.GetFiles(AppPaths.DataDir, "settings.json.corrupt-*");
    bool firstOk = a1.Length == 1 && ReadShared(a1[0]) == "{bad-settings-1" && d1.TargetLang == "zh-CN" && !SettingsStore.IsWriteBlocked(d1);
    File.WriteAllText(p, "{bad-settings-2");
    SettingsStore.Load(); var a2 = Directory.GetFiles(AppPaths.DataDir, "settings.json.corrupt-*");
    Check("Settings：损坏自动恢复默认、坏内容唯一留档；第二次损坏不覆盖首个留档", firstOk && a2.Length == 2 && a2.Any(x => ReadShared(x) == "{bad-settings-2") && a2.Any(x => ReadShared(x) == "{bad-settings-1"), $"archives={a1.Length}->{a2.Length}");

    Activate("corrupt-library"); var lp = AppPaths.LibraryFile; File.WriteAllText(lp, "[{\"Id\":\"broken\""); var ls = new LibraryStore(); ls.Load();
    var la = ls.LastCorruptArchivePath; bool lFirst = la is not null && ReadShared(la) == "[{\"Id\":\"broken\"" && !ls.IsWriteBlocked;
    var beforeOriginal = ReadShared(lp);
    ls.AddOrUpdate(new GameEntry { Id = "N1", ExePath = "C:\\fake\\n1.exe", RootDir = "C:\\fake\\n1", Title = "新条目" });
    var lr = new LibraryStore(); lr.Load();
    Check("Library：损坏留档后原文件暂保留，新建后可继续且原坏内容仍在留档", lFirst && beforeOriginal == "[{\"Id\":\"broken\"" && lr.Get("N1") is not null && ReadShared(la!) == "[{\"Id\":\"broken\"");

    Activate("corrupt-tags"); var tp = AppPaths.TagsFile; File.WriteAllText(tp, "{bad-tags"); var ts = new LibraryTagStore(); ts.Load();
    var ta = ts.LastCorruptArchivePath; string terr = ""; bool tOk = ta is not null && ReadShared(ta) == "{bad-tags" && !ts.IsWriteBlocked && ts.TryCreate("重建", "#112233", out _, out terr);
    var tr = new LibraryTagStore(); tr.Load();
    Check("TagStore：损坏留档后可重建，留档保留原坏内容", tOk && tr.Tags.Count == 1 && tr.Tags[0].Name == "重建", terr);

    Activate("corrupt-glossary"); var gp = AppPaths.GlossaryFile; File.WriteAllText(gp, "{bad-glossary"); var gs = new GlossaryStore(); gs.Load();
    var ga = Directory.GetFiles(AppPaths.DataDir, "glossary.json.corrupt-*");
    bool gOk = ga.Length == 1 && ReadShared(ga[0]) == "{bad-glossary";
    gs.Entries.Add(new GlossaryEntry { Source = "after", Target = "后" }); gs.Save();
    var gr = new GlossaryStore(); gr.Load();
    Check("Glossary：损坏留档后保存新表，留档保留原坏内容", gOk && gr.Entries.Any(e => e.Source == "after") && ReadShared(ga[0]) == "{bad-glossary", $"archives={ga.Length}");

    // 归档失败：目录拒绝新建/写入文件（WD,AD）；预先建好 .lock 以便仍能取得锁并真正走到留档失败分支。
    Activate("archive-fail-settings"); var fd = AppPaths.DataDir; File.WriteAllText(AppPaths.SettingsFile, "{bad-archive-fail"); File.WriteAllText(AppPaths.SettingsFile + ".lock", "");
    var denied = DenyNewFiles(fd);
    try
    {
        var blocked = SettingsStore.Load();
        bool savedThrew = false; try { SettingsStore.Save(blocked); } catch (StorageWriteException) { savedThrew = true; }
        var archives = 0; try { archives = Directory.GetFiles(fd, "settings.json.corrupt-*").Length; } catch { archives = -1; }
        Check("Settings：归档目录不可写时留档失败→返回禁写默认实例、Save 拒绝、原坏文件保留", denied && SettingsStore.IsWriteBlocked(blocked) && savedThrew && archives == 0 && ReadShared(AppPaths.SettingsFile) == "{bad-archive-fail", SettingsStore.LastLoadError ?? "");
    }
    finally { AllowNewFiles(fd); }
    var retry = SettingsStore.Load();
    Check("Settings：恢复目录可写后重新 Load 完成留档并解除禁写", !SettingsStore.IsWriteBlocked(retry) && Directory.GetFiles(fd, "settings.json.corrupt-*").Length == 1);
}

// ═══════════ 8. 只读属性（ReadOnly）+ 重试 ═══════════
Console.WriteLine("\n== 8. 文件只读属性：写入失败不破坏原文件 ==");
{
    Activate("ro-settings"); var s = SettingsStore.Load(); s.Concurrency = 11; SettingsStore.Save(s);
    var raw = ReadShared(AppPaths.SettingsFile); var s2 = SettingsStore.Load(); s2.Concurrency = 22; File.SetAttributes(AppPaths.SettingsFile, FileAttributes.ReadOnly);
    bool threw = false; try { SettingsStore.Save(s2); } catch (StorageWriteException) { threw = true; }
    var same = ReadShared(AppPaths.SettingsFile) == raw;
    File.SetAttributes(AppPaths.SettingsFile, FileAttributes.Normal);
    bool retryOk = false; try { SettingsStore.Save(s2); retryOk = SettingsStore.Load().Concurrency == 22; } catch (Exception ex) { Console.WriteLine("Settings 重试异常：" + ex.Message); }
    Check("Settings：只读文件时 Save 抛 StorageWriteException、内容不变；清除只读后可保存", threw && same && retryOk, $"threw={threw}; unchanged={same}; retryOk={retryOk}");

    Activate("ro-library"); var l0 = new LibraryStore(); l0.AddOrUpdate(new GameEntry { Id = "G", ExePath = "C:\\fake\\g.exe", RootDir = "C:\\fake\\g", Title = "G" });
    var rawL = ReadShared(AppPaths.LibraryFile); var l = new LibraryStore(); l.Load(); l.Get("G")!.Notes = "ro"; File.SetAttributes(AppPaths.LibraryFile, FileAttributes.ReadOnly);
    var okSave = l.TrySave(out var err); var sameL = ReadShared(AppPaths.LibraryFile) == rawL; File.SetAttributes(AppPaths.LibraryFile, FileAttributes.Normal);
    Check("Library：只读文件时 TrySave=false、内容不变；解除后重试成功", !okSave && sameL && l.TrySave(out err), err);

    Activate("ro-tags"); var t0 = new LibraryTagStore(); t0.Load(); t0.TryCreate("T", "#123456", out _, out _);
    var rawT = ReadShared(AppPaths.TagsFile); var t = new LibraryTagStore(); t.Load(); File.SetAttributes(AppPaths.TagsFile, FileAttributes.ReadOnly);
    var created = t.TryCreate("T2", "#654321", out var nt, out var terr); var sameT = ReadShared(AppPaths.TagsFile) == rawT; File.SetAttributes(AppPaths.TagsFile, FileAttributes.Normal);
    Check("TagStore：只读文件时 TryCreate 拒绝并回滚、内容不变；解除后重试成功", !created && sameT && t.TryCreate("T2", "#654321", out _, out terr), terr);

    Activate("ro-glossary"); var g0 = new GlossaryStore(); g0.Load(); g0.Entries.Add(new GlossaryEntry { Source = "x", Target = "y" }); g0.Save();
    var rawG = ReadShared(AppPaths.GlossaryFile); var g = new GlossaryStore(); g.Load(); g.Entries.Add(new GlossaryEntry { Source = "ro", Target = "只读" });
    File.SetAttributes(AppPaths.GlossaryFile, FileAttributes.ReadOnly); g.Save(); var sameG = ReadShared(AppPaths.GlossaryFile) == rawG; File.SetAttributes(AppPaths.GlossaryFile, FileAttributes.Normal);
    Check("Glossary：只读文件时 Save 放弃、原文件内容不变", sameG, "日志由 Core 内部记录，工具未断言具体日志文本");
}

// ═══════════ 9. P1-B 新逻辑回归：Usage / Cache 代次 / Glossary RefreshIfChanged ═══════════
Console.WriteLine("\n== 9. P1-B 新增逻辑回归（隔离目录）==");
{
    var usage = new AppSettings();
    bool a = UsageLedger.Accumulate(usage, 110, 62, 0, 1);
    Check("UsageLedger：total=0 时用 p+c 入账，且 total_tokens=0 仍计一次", a && usage.UsagePromptTokensTotal == 110 && usage.UsageCompletionTokensTotal == 62 && usage.UsageRequestsTotal == 1,
        $"p={usage.UsagePromptTokensTotal}; c={usage.UsageCompletionTokensTotal}; req={usage.UsageRequestsTotal}");
    bool b = UsageLedger.Accumulate(usage, 110, 62, 177, 1);
    Check("UsageLedger：真实 total 累加（第二轮 110/62/177/1）", b && usage.UsagePromptTokensTotal == 220 && usage.UsageCompletionTokensTotal == 124 && usage.UsageRequestsTotal == 2);
    bool zero = UsageLedger.Accumulate(usage, 0, 0, 0, 3);
    Check("UsageLedger：无 token 不入账、请求数不增加；预算等号触发", !zero && usage.UsageRequestsTotal == 2 && UsageLedger.IsBudgetReached(344, 344) && !UsageLedger.IsBudgetReached(344, 0) && !UsageLedger.IsBudgetReached(343, 344));

    Activate("cache-generation");
    var c0 = new TranslationCache(); c0.Load(); c0.Set("old", "OLD"); c0.Save(force: true);
    var ca = new TranslationCache(); var cb = new TranslationCache(); ca.Load(); cb.Load();
    cb.Clear();
    ca.Set("newA", "NEWA"); ca.Save(force: true);
    var cr = new TranslationCache(); cr.Load();
    bool oldGone = !cr.TryGet("old", out _); bool newThere = cr.TryGet("newA", out var nv) && nv == "NEWA";
    Check("TranslationCache：A Load 后 B Clear，A 再 Save 不复活 old 且保留 A 的新 key", oldGone && newThere && cr.Count == 1, $"oldGone={oldGone}; newThere={newThere}; count={cr.Count}; file={ReadShared(AppPaths.CacheFile)}");
    bool aOldGone = !ca.TryGet("old", out _);
    var cb2 = new TranslationCache(); cb2.Load(); bool cbFresh = cb2.TryGet("old", out _) is false && cb2.TryGet("newA", out _);
    Check("TranslationCache：旧实例 A 立即不再命中旧 key；新实例只见 Clear 后写入", aOldGone && cbFresh);

    Activate("glossary-refresh");
    var ga = new GlossaryStore(); ga.Load(); // 首次生成示例并 Save
    var gb = new GlossaryStore(); gb.Load();
    bool noChange = !ga.RefreshIfChanged();
    gb.Entries.Add(new GlossaryEntry { Source = "勇者", Target = "勇士A" }); gb.Save();
    bool changed = ga.RefreshIfChanged();
    bool seen = ga.ActiveFor(null).Any(e => e.Source == "勇者" && e.Target == "勇士A");
    bool again = !ga.RefreshIfChanged();
    Check("Glossary.RefreshIfChanged：文件未变 false；另一实例保存后 true 并读到新译文；再次 false", noChange && changed && seen && again, $"noChange={noChange}; changed={changed}; seen={seen}; again={again}");
}

// ═══════════ 10. 恢复回滚：ProjectStore.RestoreBackup / BackupService 批量恢复 ═══════════
Console.WriteLine("\n== 10. 恢复回滚：备份写入失败中止；存档批量恢复后续失败整体回滚 ==");
{
    Activate("restore-project"); var gameId = "project-1";
    var currentPath = ProjectStore.PathFor(gameId); Directory.CreateDirectory(Path.GetDirectoryName(currentPath)!);
    File.WriteAllText(currentPath, "{\"GameId\":\"" + gameId + "\",\"GameTitle\":\"CURRENT\",\"Revision\":5,\"UpdatedAt\":5,\"Segments\":[]}");
    var backupDir = ProjectStore.BackupDirFor(gameId); Directory.CreateDirectory(backupDir);
    var backupFile = Path.Combine(backupDir, "20261219-000000-000.json");
    File.WriteAllText(backupFile, "{\"GameId\":\"" + gameId + "\",\"GameTitle\":\"OLD-BACKUP\",\"Revision\":2,\"UpdatedAt\":2,\"Segments\":[]}");
    var rawCurrent = ReadShared(currentPath);
    var denied = DenyNewFiles(backupDir);
    try
    {
        var (ok, msg, proj) = ProjectStore.RestoreBackup(gameId);
        Check("ProjectStore.RestoreBackup：覆盖前备份写入失败时返回 false、当前项目不变、不谎称已备份", denied && !ok && proj is null && ReadShared(currentPath) == rawCurrent && !msg.Contains("也备份了"), msg);
    }
    finally { AllowNewFiles(backupDir); }
    var (ok2, msg2, proj2) = ProjectStore.RestoreBackup(gameId);
    Check("ProjectStore.RestoreBackup：目录可写后恢复成功且新增覆盖前备份", ok2 && proj2 is not null && proj2.GameTitle == "OLD-BACKUP" && ReadShared(currentPath).Contains("OLD-BACKUP") && Directory.GetFiles(backupDir, "*.json").Length >= 2, msg2);

    Activate("restore-save");
    var game = new GameEntry { Id = "game-save", Title = "SaveGame", RootDir = Path.Combine(root, "fake-game"), ExePath = Path.Combine(root, "fake-game", "game.exe") };
    Directory.CreateDirectory(game.RootDir);
    var source = Path.Combine(root, "save-source"); Directory.CreateDirectory(Path.Combine(source, "slot"));
    File.WriteAllText(Path.Combine(source, "save1.rpgsave"), "NEW-ONE");
    File.WriteAllText(Path.Combine(source, "slot", "save2.rpgsave"), "NEW-TWO");
    File.WriteAllText(Path.Combine(source, "save3.rpgsave"), "NEW-THREE");
    var svc = new BackupService(); var made = svc.CreateSaveBackup(game, source, "事务测试备份");
    bool madeOk = made is not null && Directory.Exists(made.Path);
    var bdir = made!.Path;
    var target = Path.Combine(root, "save-target"); Directory.CreateDirectory(Path.Combine(target, "slot"));
    File.WriteAllText(Path.Combine(target, "save1.rpgsave"), "OLD-ONE");
    File.WriteAllText(Path.Combine(target, "slot", "save2.rpgsave"), "OLD-TWO");
    var lockPath = Path.Combine(target, "save3.rpgsave"); File.WriteAllText(lockPath, "OLD-LOCKED");
    var metaPath = Path.Combine(bdir, "backup.json");
    var meta = JsonNode.Parse(ReadShared(metaPath))!; var entriesNode = meta["Entries"]!.AsArray();
    var list = entriesNode.Select(n => n!.DeepClone()).ToList(); JsonArray ordered = new();
    foreach (var node in list.OrderBy(n => n!["Path"]!.GetValue<string>() == "save3.rpgsave" ? 1 : 0)) ordered.Add(node);
    meta["Entries"] = ordered;
    File.WriteAllText(metaPath, meta.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    var before = Snapshot(target);
    var info = svc.ListSaveBackups(game.Id).First(b => Path.GetFullPath(b.Path) == Path.GetFullPath(bdir));
    (bool ok, string message) res;
    using (new FileStream(lockPath, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        res = svc.RestoreSaveBackup(game, info, target);
        var after = Snapshot(target);
        bool same = before.Count == after.Count && before.All(kv => after.TryGetValue(kv.Key, out var v) && v == kv.Value);
        Check("BackupService.RestoreSaveBackup：后续文件被占用失败时返回 false 并声明已回滚，前面已替换/新增文件全部恢复", madeOk && !res.ok && res.message.Contains("已回滚") && same, res.message);
        Check("BackupService：回滚后无 .gtbox-restore-* 临时目录残留", Directory.GetDirectories(root, ".gtbox-restore-*").Length == 0);
        Console.WriteLine("  部分失败消息：" + res.message);
    }
    var res2 = svc.RestoreSaveBackup(game, info, target); var after2 = Snapshot(target);
    Check("BackupService：解除占用后重试恢复成功，三个文件为新内容", res2.ok && after2["save1.rpgsave"] == "NEW-ONE" && after2[Path.Combine("slot", "save2.rpgsave")] == "NEW-TWO" && after2["save3.rpgsave"] == "NEW-THREE", res2.message);
}

Console.WriteLine($"\nSUMMARY passed={passed} failed={failed}; root={root}");
try { AllowNewFiles(root); Directory.Delete(root, true); Directory.Delete(shared, true); } catch (Exception ex) { Console.WriteLine("清理临时目录提示：" + ex.Message); }
return failed == 0 ? 0 : 1;

// ───────── 子进程：真实 OS 进程 ─────────
static void Worker(string[] args)
{
    var mode = args[1]; var dir = args[2]; var tag = args[3]; var rounds = int.Parse(args[4]); var barrier = args[5];
    var rr = int.Parse(args[6]);
    AppPaths.Initialize(dir);
    if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("worker 隔离目录初始化回退到默认目录，拒绝读写：" + AppPaths.InitializeWarning);
    Console.OutputEncoding = new UTF8Encoding(false);
    for (int r = 1; r <= rounds; r++)
    {
        string WaitGo()
        {
            var ready = barrier + "-ready"; File.WriteAllText(ready, Environment.ProcessId.ToString());
            var go = barrier + "-go"; var sw = Stopwatch.StartNew();
            while (!File.Exists(go)) { if (sw.ElapsedMilliseconds > 30000) throw new TimeoutException("等待 go 超时: " + go); Thread.Sleep(2); }
            return barrier + "-done";
        }
        switch (mode)
        {
            case "settings":
            {
                var s = SettingsStore.Load();
                var done = WaitGo();
                var p = s.Providers.First(x => x.Id == "openai");
                if (tag == "A") { s.SourceLang = "A" + rr; s.Concurrency = 100 + rr; p.BaseUrl = $"https://a{rr}.example"; }
                else { s.TargetLang = "B" + rr; s.TimeoutSeconds = 200 + rr; p.Extra = $"b-extra-{rr}"; p.Model = $"model-b-{rr}"; }
                SettingsStore.Save(s); File.WriteAllText(done, "ok");
                break;
            }
            case "library":
            {
                var l = new LibraryStore(); l.Load();
                var done = WaitGo();
                if (tag == "A") l.Get("shared")!.Favorite = true; else l.Get("shared")!.Notes = $"note-B{rr}";
                l.AddOrUpdate(new GameEntry { Id = $"{tag}-{rr}", ExePath = $"C:\\fake\\{tag}-{rr}.exe", RootDir = $"C:\\fake\\{tag}-{rr}", Title = $"{tag}{rr}" });
                File.WriteAllText(done, "ok");
                break;
            }
            case "tags":
            {
                var t = new LibraryTagStore(); t.Load();
                var sharedId = File.ReadAllText(Path.Combine(AppPaths.DataDir, "shared-tag-id.txt")).Trim();
                var done = WaitGo();
                var sh = t.FindById(sharedId)!;
                if (tag == "A") sh.Color = $"#AA{rr:X2}00"; else sh.Name = $"shared-B{rr}";
                if (!t.TryCreate($"tag-{tag}-{rr}", "#334455", out _, out var err)) throw new IOException("TryCreate 失败: " + err);
                File.WriteAllText(done, "ok");
                break;
            }
            case "glossary":
            {
                var g = new GlossaryStore(); g.Load();
                var done = WaitGo();
                g.Entries.Add(new GlossaryEntry { Source = $"src-{tag}-{rr}", Target = $"dst-{tag}-{rr}", Enabled = true });
                g.Save(); File.WriteAllText(done, "ok");
                break;
            }
            default: throw new ArgumentException("未知 worker 模式: " + mode);
        }
    }
}

static void HoldLock(string[] args)
{
    var dir = args[1]; var key = args[2]; var ready = args[3]; var release = args[4];
    AppPaths.Initialize(dir);
    if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("hold-lock 隔离目录初始化回退，拒绝继续：" + AppPaths.InitializeWarning);
    var path = key switch { "settings" => AppPaths.SettingsFile, "library" => AppPaths.LibraryFile, "tags" => AppPaths.TagsFile, _ => throw new ArgumentException(key) };
    using var fs = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    File.WriteAllText(ready, Environment.ProcessId.ToString());
    var sw = Stopwatch.StartNew(); while (!File.Exists(release)) { if (sw.ElapsedMilliseconds > 90000) break; Thread.Sleep(10); }
}

static void HoldGlossaryMutex(string[] args)
{
    var dir = args[1]; var key = args[2]; var ready = args[3]; var release = args[4];
    AppPaths.Initialize(dir);
    if (!string.Equals(Path.GetFullPath(AppPaths.DataDir), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("hold-glossary 隔离目录初始化回退，拒绝继续：" + AppPaths.InitializeWarning);
    var path = AppPaths.GlossaryFile;
    var name = "Local\\GTBox_Glossary_" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(path)))[..24];
    using var mutex = new Mutex(false, name);
    if (!mutex.WaitOne(TimeSpan.FromSeconds(5))) { Console.Error.WriteLine("未取得 Glossary 命名锁"); return; }
    try
    {
        File.WriteAllText(ready, Environment.ProcessId.ToString());
        var sw = Stopwatch.StartNew(); while (!File.Exists(release)) { if (sw.ElapsedMilliseconds > 90000) break; Thread.Sleep(10); }
    }
    finally { try { mutex.ReleaseMutex(); } catch { } }
}

static Dictionary<string, string> Snapshot(string dir)
{
    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) map[Path.GetRelativePath(dir, f)] = File.ReadAllText(f, Encoding.UTF8);
    return map;
}
