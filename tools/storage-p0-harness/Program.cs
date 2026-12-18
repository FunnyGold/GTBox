using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

// P0-2 / P0-6 隔离实测：所有数据目录都在系统临时目录下的唯一 GTBoxStorageP0-*，不触碰真实 data/H 盘。
var root = Path.Combine(Path.GetTempPath(), "GTBoxStorageP0-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
Directory.CreateDirectory(root);
Console.WriteLine("隔离根目录：" + root);
var passed = 0; var failed = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) { passed++; Console.WriteLine("[PASS] " + name); }
    else { failed++; Console.WriteLine("[FAIL] " + name + (detail.Length > 0 ? " | " + detail : "")); }
}
string NewDir(string name) { var d = Path.Combine(root, name); Directory.CreateDirectory(d); return d; }
void Activate(string name) { AppPaths.Initialize(NewDir(name)); }
string ReadBytes(string p) => Convert.ToHexString(File.ReadAllBytes(p));
string ReadShared(string p)
{
    using var fs = new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
    using var sr = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
    return sr.ReadToEnd();
}

(int code, string output) RunExe(string exe, params string[] args)
{
    var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
    foreach (var a in args) psi.ArgumentList.Add(a);
    using var p = Process.Start(psi)!;
    var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
    p.WaitForExit();
    return (p.ExitCode, o);
}
bool DenyWrite(string dir)
{
    // 只拒绝“新建文件/子目录”（WD,AD），仍允许枚举/读取——用于模拟留档/备份目录不可写。
    var r = RunExe("icacls.exe", dir, "/deny", Environment.UserName + ":(WD,AD)");
    if (r.code != 0) Console.WriteLine("icacls deny 失败：" + r.output);
    return r.code == 0;
}
void AllowWrite(string dir)
{
    var r = RunExe("icacls.exe", dir, "/remove:d", Environment.UserName);
    if (r.code != 0) Console.WriteLine("icacls remove 失败：" + r.output);
}

// ───────── P0-2 TagStore ─────────
Console.WriteLine("\n== TagStore：锁文件读失败禁写、不覆盖旧标签 ==");
{
    Activate("tag-lock");
    var path = AppPaths.TagsFile;
    var old = "[{\"Id\":\"old-1\",\"Name\":\"旧标签\",\"Color\":\"#112233\"}]";
    File.WriteAllText(path, old, new UTF8Encoding(false));
    var store = new LibraryTagStore();
    using (var hold = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        store.Load();
        Check("M1 复现：tags.json 被独占锁时 Load 标记禁写而不是空库可用", store.IsWriteBlocked && store.Tags.Count == 0, store.LastLoadError ?? "");
        var created = store.TryCreate("新标签", "#2563EB", out _, out var error);
        Check("M1 复现：锁定期间 TryCreate 拒绝", !created, error);
        Check("M1 复现：绕过 TryCreate 直接 Save 也拒绝", !store.Save());
        Check("读失败不会产生 .corrupt 留档", Directory.GetFiles(AppPaths.DataDir, "tags.json.corrupt-*").Length == 0);
    }
    Check("M1 复现：锁定期间所有写入均未改动旧标签文件", ReadShared(path) == old);
    store.Load();
    Check("解锁后重新 Load 恢复旧标签并解除禁写", !store.IsWriteBlocked && store.Tags.Count == 1 && store.Tags[0].Id == "old-1", "count=" + store.Tags.Count);
    var ok = store.TryCreate("新标签", "#2563EB", out var tag, out var err);
    Check("解锁后新建标签成功", ok && tag is not null, err);
    var reread = new LibraryTagStore(); reread.Load();
    Check("重新读取：旧标签与新标签都在", reread.Tags.Count == 2 && reread.Tags.Any(t => t.Id == "old-1") && reread.Tags.Any(t => t.Name == "新标签"));
}

Console.WriteLine("\n== TagStore：损坏唯一留档；留档失败禁写 ==");
{
    Activate("tag-corrupt");
    var path = AppPaths.TagsFile;
    var bad1 = "{broken-1"; var bad2 = "{broken-2";
    File.WriteAllText(path, bad1);
    var s = new LibraryTagStore(); s.Load(); var a1 = s.LastCorruptArchivePath;
    File.WriteAllText(path, bad2);
    var s2 = new LibraryTagStore(); s2.Load(); var a2 = s2.LastCorruptArchivePath;
    Check("两次同秒损坏留档路径互不相同", a1 is not null && a2 is not null && !string.Equals(a1, a2, StringComparison.OrdinalIgnoreCase), $"{a1} / {a2}");
    Check("两次损坏内容分别归档且未互盖", a1 is not null && a2 is not null && ReadShared(a1) == bad1 && ReadShared(a2) == bad2);
    var rebuildErr = "";
    Check("损坏已留档后允许以新状态继续", !s2.IsWriteBlocked && s2.TryCreate("重建", "#123456", out _, out rebuildErr), rebuildErr);
    var r = new LibraryTagStore(); r.Load();
    Check("损坏恢复后只包含新建标签，原始损坏仍在留档", r.Tags.Count == 1 && r.Tags[0].Name == "重建" && ReadShared(a2!) == bad2);

    Activate("tag-archive-fail");
    var d = AppPaths.DataDir;
    File.WriteAllText(AppPaths.TagsFile, "{archive-fail");
    var raw = ReadBytes(AppPaths.TagsFile);
    // 预先创建锁文件：目录拒绝新建/写入时，只读打开既有 .lock 仍可加锁，从而真正走到“损坏留档失败”分支。
    File.WriteAllText(AppPaths.TagsFile + ".lock", "");
    var denied = DenyWrite(d);
    try
    {
        var blocked = new LibraryTagStore(); blocked.Load();
        var made = blocked.TryCreate("不应写入", "#112233", out _, out var be);
        var archives = Directory.GetFiles(d, "tags.json.corrupt-*").Length;
        Check("归档目录不可写时：损坏留档失败→禁写且原坏文件不变", denied && blocked.IsWriteBlocked && !made && archiveCountSafe(d) == 0 && File.ReadAllBytes(AppPaths.TagsFile).SequenceEqual(Convert.FromHexString(raw)), (blocked.LastLoadError ?? "") + " / " + be);
        Console.WriteLine("  留档失败错误：" + blocked.LastLoadError);
    }
    finally { AllowWrite(d); }

    static int archiveCountSafe(string dir) { try { return Directory.GetFiles(dir, "tags.json.corrupt-*").Length; } catch { return -1; } }
}

// ───────── P0-2 SettingsStore ─────────
Console.WriteLine("\n== SettingsStore：双实例合并、损坏唯一留档、读/写失败不覆盖 ==");
{
    Activate("settings-merge");
    var s0 = SettingsStore.Load(); s0.SourceLang = "ja"; s0.TargetLang = "zh-CN"; s0.Concurrency = 4; SettingsStore.Save(s0);
    var a = SettingsStore.Load(); var b = SettingsStore.Load();
    a.SourceLang = "en"; a.Concurrency = 7;
    a.Providers.First(p => p.Id == "mymemory").BaseUrl = "https://a.example";
    SettingsStore.Save(a);
    b.TargetLang = "ko"; b.TimeoutSeconds = 77;
    b.Providers.First(p => p.Id == "mymemory").Extra = "from-b";
    SettingsStore.Save(b);
    var m = SettingsStore.Load();
    Check("双实例不同字段不丢更新", m.SourceLang == "en" && m.Concurrency == 7 && m.TargetLang == "ko" && m.TimeoutSeconds == 77, $"src={m.SourceLang},conc={m.Concurrency},tgt={m.TargetLang},timeout={m.TimeoutSeconds}");
    Check("Providers 按 Id 递归合并，两边修改都保留", m.Providers.First(p => p.Id == "mymemory").BaseUrl == "https://a.example" && m.Providers.First(p => p.Id == "mymemory").Extra == "from-b");

    Activate("settings-corrupt");
    var p = AppPaths.SettingsFile;
    File.WriteAllText(p, "{bad-settings-1");
    var def1 = SettingsStore.Load();
    var arch1 = Directory.GetFiles(AppPaths.DataDir, "settings.json.corrupt-*");
    Check("Settings 损坏：恢复默认并生成唯一留档（原坏内容在留档中）", arch1.Length == 1 && ReadShared(arch1[0]) == "{bad-settings-1" && def1.TargetLang == "zh-CN");
    var goodArchiveRaw = ReadShared(arch1[0]);
    File.WriteAllText(p, "{bad-settings-2");
    SettingsStore.Load();
    var arch2 = Directory.GetFiles(AppPaths.DataDir, "settings.json.corrupt-*");
    Check("Settings 同秒再次损坏不会覆盖上次留档", arch2.Length == 2 && arch2.All(x => File.Exists(x)) && arch2.Any(x => ReadShared(x) == "{bad-settings-2") && arch2.Any(x => ReadShared(x) == goodArchiveRaw));

    Activate("settings-readfail");
    var d = AppPaths.DataDir;
    // 先保存一个合法设置
    var init = SettingsStore.Load(); init.SourceLang = "ja"; init.Concurrency = 9; SettingsStore.Save(init);
    var raw = ReadShared(AppPaths.SettingsFile);
    var blocked = false; var saveThrew = false;
    using (var hold = new FileStream(AppPaths.SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        var s = SettingsStore.Load();
        blocked = s.SourceLang == "ja" && s.Concurrency != 9; // 返回的是默认实例
        try { SettingsStore.Save(s); } catch (StorageWriteException) { saveThrew = true; }
        Check("Settings 读失败：不归档、Save 抛异常", blocked && saveThrew && Directory.GetFiles(d, "settings.json.corrupt-*").Length == 0);
    }
    Check("Settings 读失败：不写默认覆盖原文件", ReadShared(AppPaths.SettingsFile) == raw);
    var retry = SettingsStore.Load();
    Check("Settings 读失败后重新 Load 成功恢复，可再次保存", retry.Concurrency == 9 && retry.SourceLang == "ja" && !retry.Providers.Any(p => p is null), $"conc={retry.Concurrency}");

    Activate("settings-writefail");
    var init2 = SettingsStore.Load(); init2.Concurrency = 5; SettingsStore.Save(init2);
    var before = ReadShared(AppPaths.SettingsFile);
    var s2 = SettingsStore.Load(); s2.Concurrency = 66;
    var writeFailed = false;
    using (var hold = new FileStream(AppPaths.SettingsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
    {
        try { SettingsStore.Save(s2); } catch (StorageWriteException) { writeFailed = true; }
    }
    Check("Settings 目标被占用：Save 抛出 StorageWriteException 且原文件不变", writeFailed && ReadShared(AppPaths.SettingsFile) == before);
    Check("Settings 失败后可重试，修改落盘", TrySave(s2) && SettingsStore.Load().Concurrency == 66);
    static bool TrySave(AppSettings x) { try { SettingsStore.Save(x); return true; } catch { return false; } }
}

// ───────── P0-2 LibraryStore ─────────
Console.WriteLine("\n== LibraryStore：并发合并、真实 Save/Remove 失败回滚 ==");
{
    Activate("library-merge");
    var seed = new LibraryStore();
    seed.AddOrUpdate(new GameEntry { Id = "A", ExePath = "C:\\fake\\a.exe", RootDir = "C:\\fake\\a", Title = "游戏A", Notes = "n0" });
    var l1 = new LibraryStore(); l1.Load(); var l2 = new LibraryStore(); l2.Load();
    l1.AddOrUpdate(new GameEntry { Id = "B", ExePath = "C:\\fake\\b.exe", RootDir = "C:\\fake\\b", Title = "游戏B" });
    l2.AddOrUpdate(new GameEntry { Id = "C", ExePath = "C:\\fake\\c.exe", RootDir = "C:\\fake\\c", Title = "游戏C" });
    var lr = new LibraryStore(); lr.Load();
    Check("两个 LibraryStore 实例各加一个游戏后两边都保留", lr.Games.Count == 3 && new[] { "A", "B", "C" }.All(id => lr.Get(id) is not null), string.Join(",", lr.Games.Select(g => g.Id)));

    var l3 = new LibraryStore(); l3.Load(); var l4 = new LibraryStore(); l4.Load();
    l3.Get("A")!.Favorite = true; l3.Save();
    l4.Get("A")!.Notes = "from-l4"; l4.Save();
    var lr2 = new LibraryStore(); lr2.Load();
    Check("同一游戏对象不同字段并发修改都保留（对象按 Id 递归合并）", lr2.Get("A")!.Favorite && lr2.Get("A")!.Notes == "from-l4");

    // 写失败：允许共享读但拒绝删除/替换 → Save 能读盘合并，最终原子替换失败。
    var beforeRaw = ReadShared(AppPaths.LibraryFile);
    var snapshotCount = lr2.Games.Count;
    using (var hold = new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
    {
        lr2.Get("A")!.Notes = "pending-note";
        var saveOk = lr2.TrySave(out var saveErr);
        Check("Library TrySave 真实写入失败返回 false 并给出原因", !saveOk && saveErr.Contains("保存游戏库失败"), saveErr);
        var removedOk = lr2.TryRemove("B", out var removeErr);
        Check("Library Remove 失败：返回 false、内存恢复被删条目、磁盘不变", !removedOk && lr2.Get("B") is not null && lr2.Games.Count == snapshotCount && ReadShared(AppPaths.LibraryFile) == beforeRaw, removeErr);
        var threw = false; try { lr2.Remove("C"); } catch (StorageWriteException) { threw = true; }
        Check("旧 API Remove 失败抛出 StorageWriteException（不再静默）且内存回滚", threw && lr2.Get("C") is not null && ReadShared(AppPaths.LibraryFile) == beforeRaw);
        var addThrew = false; try { lr2.AddOrUpdate(new GameEntry { Id = "D", ExePath = "C:\\fake\\d.exe", RootDir = "C:\\fake\\d", Title = "游戏D" }); } catch (StorageWriteException) { addThrew = true; }
        Check("AddOrUpdate 保存失败抛异常且回滚内存新增项", addThrew && lr2.Get("D") is null && ReadShared(AppPaths.LibraryFile) == beforeRaw);
    }
    var retried = lr2.TrySave(out var retryErr);
    var verifyAfterRetry = new LibraryStore(); verifyAfterRetry.Load();
    Check("解除占用后重试成功，之前 Remove/Add 失败没有留下半状态", retried && verifyAfterRetry.Get("B") is not null, retryErr);
}

Console.WriteLine("\n== LibraryStore：损坏/读失败不覆盖 ==");
{
    Activate("library-corrupt");
    var path = AppPaths.LibraryFile;
    File.WriteAllText(path, "[{\"Id\":\"broken\"");
    var s = new LibraryStore(); s.Load();
    var arch = s.LastCorruptArchivePath;
    Check("Library 损坏：唯一留档路径存在且内容保留，尚无写操作原文件不动", arch is not null && ReadShared(arch) == "[{\"Id\":\"broken\"" && ReadShared(path) == "[{\"Id\":\"broken\"");
    s.AddOrUpdate(new GameEntry { Id = "N1", ExePath = "C:\\fake\\n1.exe", RootDir = "C:\\fake\\n1", Title = "新库条目" });
    var r = new LibraryStore(); r.Load();
    Check("Library 损坏留档后以新库继续保存，原坏内容仍可从留档恢复", r.Games.Count == 1 && r.Get("N1") is not null && ReadShared(arch!) == "[{\"Id\":\"broken\"");

    Activate("library-readfail");
    var d = AppPaths.DataDir;
    var seed = new LibraryStore(); seed.AddOrUpdate(new GameEntry { Id = "OLD", ExePath = "C:\\fake\\old.exe", RootDir = "C:\\fake\\old", Title = "旧游戏" });
    var raw = ReadShared(AppPaths.LibraryFile);
    var blockedStore = new LibraryStore();
    using (var hold = new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        blockedStore.Load();
        var addThrew = false; try { blockedStore.AddOrUpdate(new GameEntry { Id = "X", ExePath = "C:\\fake\\x.exe", RootDir = "C:\\fake\\x", Title = "X" }); } catch (StorageWriteException) { addThrew = true; }
        Check("Library 读失败：禁写、AddOrUpdate 抛异常、无 .corrupt", blockedStore.IsWriteBlocked && addThrew && Directory.GetFiles(d, "library.json.corrupt-*").Length == 0);
    }
    Check("Library 读失败：原文件未被覆盖", ReadShared(AppPaths.LibraryFile) == raw);
    blockedStore.Load();
    Check("Library 解锁后重新 Load 恢复旧库并可写", !blockedStore.IsWriteBlocked && blockedStore.Get("OLD") is not null && blockedStore.TrySave(out _));
}

// ───────── P0-2 标签跨文件补偿 ─────────
Console.WriteLine("\n== LibraryTagCoordinator：标签删除/新建跨文件回滚 ==");
{
    Activate("tag-coord");
    var lib = new LibraryStore(); lib.AddOrUpdate(new GameEntry { Id = "G", ExePath = "C:\\fake\\g.exe", RootDir = "C:\\fake\\g", Title = "G" });
    var tags = new LibraryTagStore(); tags.Load();
    LibraryTag? t1 = null; var prepErr = "";
    var prepOk = tags.TryCreate("t1", "#112233", out t1, out prepErr);
    Check("准备：新建标签供游戏引用", prepOk && t1 is not null, prepErr);
    lib.Get("G")!.TagIds = new List<string> { t1!.Id }; lib.Save();

    var libRaw = ReadShared(AppPaths.LibraryFile);
    var libLocked = false;
    using (var hold = new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
    {
        libLocked = !LibraryTagCoordinator.TryDeleteTag(lib, tags, t1.Id, out var err);
        Check("删除标签时游戏库写入失败：返回 false、引用恢复、标签定义未删、磁盘不变", libLocked && lib.Get("G")!.TagIds!.Contains(t1.Id) && tags.FindById(t1.Id) is not null && ReadShared(AppPaths.LibraryFile) == libRaw, err);
    }
    var tagsRaw = ReadShared(AppPaths.TagsFile);
    using (var hold = new FileStream(AppPaths.TagsFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
    {
        var ok = LibraryTagCoordinator.TryDeleteTag(lib, tags, t1.Id, out var err);
        var libAfter = new LibraryStore(); libAfter.Load();
        var tagsAfter = new LibraryTagStore(); tagsAfter.Load();
        Check("标签定义写失败：补偿恢复游戏库引用，定义仍存在，两侧一致", !ok && libAfter.Get("G")!.TagIds!.Contains(t1.Id) && tagsAfter.FindById(t1.Id) is not null && ReadShared(AppPaths.TagsFile) == tagsRaw, err);
    }

    var libRaw2 = ReadShared(AppPaths.LibraryFile);
    var tagsRaw2 = ReadShared(AppPaths.TagsFile);
    using (var hold = new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
    {
        var ok = LibraryTagCoordinator.TryCreateTagForGame(lib, tags, "G", "新标签", "#445566", out var created, out var err);
        var tagsAfter = new LibraryTagStore(); tagsAfter.Load();
        Check("新建标签后游戏库保存失败：撤销新定义、引用回滚，两侧保持原样", !ok && created is null && lib.Get("G")!.TagIds!.Count == 1 && tagsAfter.Tags.All(t => t.Name != "新标签") && ReadShared(AppPaths.LibraryFile) == libRaw2 && ReadShared(AppPaths.TagsFile) == tagsRaw2, err);
    }
    var delOk = LibraryTagCoordinator.TryDeleteTag(lib, tags, t1.Id, out var delErr);
    var finalLib = new LibraryStore(); finalLib.Load(); var finalTags = new LibraryTagStore(); finalTags.Load();
    Check("正常删除标签：引用与定义同时移除", delOk && finalLib.Get("G")!.TagIds!.Count == 0 && finalTags.FindById(t1.Id) is null, delErr);
    var createOk = LibraryTagCoordinator.TryCreateTagForGame(lib, tags, "G", "成功标签", "#778899", out var made, out var cerr);
    var finalLib2 = new LibraryStore(); finalLib2.Load(); var finalTags2 = new LibraryTagStore(); finalTags2.Load();
    Check("正常新建并分配标签：定义与引用都保存", createOk && made is not null && finalLib2.Get("G")!.TagIds!.Contains(made.Id) && finalTags2.FindById(made.Id) is not null, cerr);
}

// ───────── P0-6 RestoreBackup：备份失败中止 =────────
Console.WriteLine("\n== ProjectStore.RestoreBackup：备份失败不得覆盖/假承诺 ==");
{
    Activate("project-restore");
    var gameId = "project-1";
    var currentPath = ProjectStore.PathFor(gameId);
    Directory.CreateDirectory(Path.GetDirectoryName(currentPath)!);
    File.WriteAllText(currentPath, "{\"GameId\":\"" + gameId + "\",\"GameTitle\":\"CURRENT\",\"Revision\":5,\"UpdatedAt\":5,\"Segments\":[]}");
    var backupDir = ProjectStore.BackupDirFor(gameId);
    Directory.CreateDirectory(backupDir);
    var backupFile = Path.Combine(backupDir, "20261219-000000-000.json");
    File.WriteAllText(backupFile, "{\"GameId\":\"" + gameId + "\",\"GameTitle\":\"OLD-BACKUP\",\"Revision\":2,\"UpdatedAt\":2,\"Segments\":[]}");
    var rawCurrent = ReadShared(currentPath);
    var denied = DenyWrite(backupDir);
    try
    {
        var (ok, msg, proj) = ProjectStore.RestoreBackup(gameId);
        Check("备份写入失败：RestoreBackup 返回 false、不修改当前项目、不谎称已备份", denied && !ok && proj is null && ReadShared(currentPath) == rawCurrent && !msg.Contains("也备份了"), msg);
        Console.WriteLine("  失败消息：" + msg);
    }
    finally { AllowWrite(backupDir); }
    var (ok2, msg2, proj2) = ProjectStore.RestoreBackup(gameId);
    Check("备份目录可写后恢复成功、内容为旧备份且确实新增覆盖前备份", ok2 && proj2 is not null && proj2.GameTitle == "OLD-BACKUP" && ReadShared(currentPath).Contains("OLD-BACKUP") && msg2.Contains("覆盖前的版本也备份了") && Directory.GetFiles(backupDir, "*.json").Length >= 2, msg2);
    Console.WriteLine("  成功消息：" + msg2);
}

// ───────── P0-6 存档备份批量恢复事务回滚 ─────────
Console.WriteLine("\n== BackupService.RestoreSaveBackup：部分失败整体回滚 ==");
{
    Activate("save-restore");
    var game = new GameEntry { Id = "game-save", Title = "SaveGame", RootDir = Path.Combine(root, "fake-game"), ExePath = Path.Combine(root, "fake-game", "game.exe") };
    Directory.CreateDirectory(game.RootDir);
    var source = Path.Combine(root, "save-source"); Directory.CreateDirectory(Path.Combine(source, "slot"));
    File.WriteAllText(Path.Combine(source, "save1.rpgsave"), "NEW-ONE");
    File.WriteAllText(Path.Combine(source, "slot", "save2.rpgsave"), "NEW-TWO");
    File.WriteAllText(Path.Combine(source, "save3.rpgsave"), "NEW-THREE");
    var svc = new BackupService();
    var made = svc.CreateSaveBackup(game, source, "事务测试备份");
    Check("准备存档备份成功", made is not null && Directory.Exists(made.Path), made?.Path ?? "null");
    var backupDir = made!.Path;
    var target = Path.Combine(root, "save-target"); Directory.CreateDirectory(Path.Combine(target, "slot"));
    File.WriteAllText(Path.Combine(target, "save1.rpgsave"), "OLD-ONE");
    File.WriteAllText(Path.Combine(target, "slot", "save2.rpgsave"), "OLD-TWO");
    File.WriteAllText(Path.Combine(target, "keep-me.txt"), "UNRELATED");
    // 把清单顺序固定为：先替换已有 save1/save2（再新增 save3），最后一项故意放在被独占锁定的目标上。
    var metaPath = Path.Combine(backupDir, "backup.json");
    var meta = JsonNode.Parse(ReadShared(metaPath))!;
    var entriesNode = meta["Entries"]!.AsArray();
    var list = entriesNode.Select(n => n!.DeepClone()).ToList();
    JsonArray ordered = new();
    foreach (var n in list.OrderBy(n => n!["Path"]!.GetValue<string>() == "save3.rpgsave" ? 1 : 0))
        ordered.Add(n);
    meta["Entries"] = ordered;
    File.WriteAllText(metaPath, meta.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    var lockRel = "save3.rpgsave"; // 最后一项（新增文件）：锁定它使提交中途失败，前两项已替换+新增需回滚
    var lockPath = Path.Combine(target, lockRel.Replace('/', Path.DirectorySeparatorChar));
    // 先新建被锁文件占位，让“新增”项变成覆盖锁定文件；save1/save2 已真实覆盖后再失败。
    File.WriteAllText(lockPath, "OLD-LOCKED");
    File.SetAttributes(lockPath, FileAttributes.Normal);
    var before = Snapshot(target);
    var info = svc.ListSaveBackups(game.Id).First(b => Path.GetFullPath(b.Path) == Path.GetFullPath(backupDir));
    (bool ok, string message) res;
    // 只读打开且允许其它读者：拒绝替换/删除，但 Snapshot 仍可读回校验回滚结果。
    using (var hold = new FileStream(lockPath, FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        res = svc.RestoreSaveBackup(game, info, target);
        var after = Snapshot(target);
        Check("批量恢复后续文件失败：返回 false 并说明已回滚", !res.ok && res.message.Contains("已回滚"), res.message);
        Check("回滚后目标目录所有文件字节与恢复前完全一致（前面已改的 save1/save2 也恢复）", before.Count == after.Count && before.All(kv => after.TryGetValue(kv.Key, out var v) && v == kv.Value), $"before={before.Count},after={after.Count}");
        Check("回滚后无 .gtbox-restore-* 临时/回滚目录残留", Directory.GetDirectories(root, ".gtbox-restore-*").Length == 0, string.Join(";", Directory.GetDirectories(root, ".gtbox-restore-*")));
        Console.WriteLine("  部分失败消息：" + res.message);
    }
    var res2 = svc.RestoreSaveBackup(game, info, target);
    var after2 = Snapshot(target);
    Check("解除占用后重试恢复成功，三个文件为新内容且无关文件保留", res2.ok && after2["save1.rpgsave"] == "NEW-ONE" && after2[Path.Combine("slot", "save2.rpgsave")] == "NEW-TWO" && after2["save3.rpgsave"] == "NEW-THREE" && after2["keep-me.txt"] == "UNRELATED", res2.message);
    Console.WriteLine("  成功消息：" + res2.message);

    // 旧格式（无 backup.json）走同一事务提交器：成功回归。
    var legacyDir = Path.Combine(AppPaths.SaveBackupsDir, game.Id, "legacy-manual");
    Directory.CreateDirectory(legacyDir);
    File.WriteAllText(Path.Combine(legacyDir, "legacy1.txt"), "LEGACY-NEW-1");
    File.WriteAllText(Path.Combine(legacyDir, "legacy2.txt"), "LEGACY-NEW-2");
    File.WriteAllText(Path.Combine(target, "legacy1.txt"), "LEGACY-OLD-1");
    var legacyInfo = new SaveBackupInfo { GameId = game.Id, Name = "legacy", Path = legacyDir, Entries = new List<SaveBackupFileEntry>() };
    var legacyRes = svc.RestoreSaveBackup(game, legacyInfo, target);
    Check("旧格式备份恢复成功回归（新增 legacy2、覆盖 legacy1）", legacyRes.ok && ReadShared(Path.Combine(target, "legacy1.txt")) == "LEGACY-NEW-1" && ReadShared(Path.Combine(target, "legacy2.txt")) == "LEGACY-NEW-2", legacyRes.message);
    Check("旧格式恢复也使用事务提交（无 .gtbox-restore-* 残留）", Directory.GetDirectories(root, ".gtbox-restore-*").Length == 0);
}

Console.WriteLine($"\n汇总：PASS={passed} FAIL={failed}；隔离根目录={root}");
try { AllowWrite(root); Directory.Delete(root, true); } catch (Exception ex) { Console.WriteLine("清理临时目录失败（可手动删）：" + ex.Message); }
return failed == 0 ? 0 : 1;

Dictionary<string, string> Snapshot(string dir)
{
    var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
        map[Path.GetRelativePath(dir, f)] = ReadShared(f);
    return map;
}
