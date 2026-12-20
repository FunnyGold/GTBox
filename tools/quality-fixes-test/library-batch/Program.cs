using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.LibraryBatchTest;

/// <summary>
/// P0-3 游戏库多选批量后端 Release harness（隔离临时 GTBOX_DATA_DIR，不启动 GUI、不读写真实 GTBox 数据、不访问网络）：
/// 覆盖选择模式/点选/全选仅可见/Shell 卡片级可见集合接入、搜索/收藏/隐藏/刷新后的选择清理、
/// 批量加/删标签、批量隐藏/取消隐藏、批量从库移除（一次保存/持久化/新 Load/新 VM/不动游戏文件/项目/备份/标签定义）、
/// 独占 library.json 禁写时的整体回滚 + Ui.Error/日志/StatusText + 磁盘字节不变 + 释放后的恢复重试，以及空参数/空选择安全。
/// 入队批量仅做只读可行性评估（写报告），本 harness 不测试入队。
/// </summary>
internal static class Program
{
    private static int _pass, _fail;
    private static readonly StringBuilder Report = new();
    private static readonly List<string> Failures = new();
    private static string _root = "";
    private static int _confirmCalls;
    private static int _infoCalls;
    private static readonly List<string> TrackedFiles = new();
    private static readonly Dictionary<string, byte[]> TrackedBytes = new(StringComparer.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    private sealed class TestUi : IUiService
    {
        public List<string> Errors { get; } = new();
        public List<string> Infos { get; } = new();
        public string? PickFile(string filter, string title) => null;
        public string? PickFolder(string title) => null;
        public string? SaveFile(string filter, string defaultName, string title) => null;
        public bool Confirm(string message, string title = "确认")
        {
            _confirmCalls++;
            return false; // 后端批量方法不应弹确认框；若被调用，计数会增长并在这里直接暴露。
        }
        public void Info(string message) { _infoCalls++; Infos.Add(message); }
        public void Error(string message) => Errors.Add(message);
        public void OpenFolder(string path) { }
        public void OpenUrl(string url) { }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        _root = Path.Combine(Path.GetTempPath(), "gtbox-library-batch-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", _root);
        AppPaths.Initialize(_root);

        Report.AppendLine("P0-3 游戏库多选批量后端 Release harness  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        Report.AppendLine("隔离数据目录：" + AppPaths.DataDir);
        Report.AppendLine("（GTBOX_DATA_DIR 指向临时目录；不启动 GUI、不读写真实 GTBox 数据、不访问网络、不启动游戏、不弹确认框。）");
        Report.AppendLine();
        try { RunAll(); }
        catch (Exception ex) { Check("harness 未发生未预期异常", false, ex.ToString()); }
        try { Directory.Delete(_root, true); } catch (Exception ex) { Report.AppendLine("清理临时目录提示：" + ex.Message); }

        Report.AppendLine();
        Report.AppendLine($"汇总：PASS {_pass} / FAIL {_fail}（共 {_pass + _fail} 项）");
        if (_fail > 0)
        {
            Report.AppendLine("失败项：");
            foreach (var f in Failures) Report.AppendLine("  - " + f);
        }
        var text = Report.ToString();
        Console.Write(text);
        try
        {
            var repo = FindRepoRoot();
            if (repo is not null) WriteUtf8(Path.Combine(repo, "tools", "quality-fixes-test", "library-batch", "results.txt"), text);
        }
        catch { }
        return _fail == 0 ? 0 : 1;
    }

    private static void RunAll()
    {
        // ───────────────────────── 夹具 ─────────────────────────
        var gamesDir = Path.Combine(_root, "games");
        GameEntry Seed(string id, string title, long launch, bool favorite, bool hidden, List<string>? tagIds, bool nullTagIds = false)
        {
            var dir = Path.Combine(gamesDir, id);
            Directory.CreateDirectory(Path.Combine(dir, "data"));
            var exe = Path.Combine(dir, "game.exe");
            var story = Path.Combine(dir, "data", "story.txt");
            File.WriteAllBytes(exe, Encoding.UTF8.GetBytes("MZ-FAKE-EXE:" + id + ":" + new string('x', 64)));
            File.WriteAllBytes(story, Encoding.UTF8.GetBytes("原文-" + id + "-" + title + "\n二行目\n"));
            TrackFile(exe);
            TrackFile(story);
            return new GameEntry
            {
                Id = id, Title = title, EngineId = "generic", EngineName = "通用文本",
                RootDir = dir, ExePath = exe, AddedAt = launch, LastLaunchAt = launch,
                Favorite = favorite, Hidden = hidden,
                TagIds = nullTagIds ? null! : (tagIds ?? new List<string>())
            };
        }

        var a = Seed("game-a", "Alpha Adventure", 3000, false, false, new List<string> { "tag-rpg", "tag-old" });
        var b = Seed("game-b", "Bravo Quest", 2000, true, false, new List<string> { "tag-rpg" });
        var c = Seed("game-c", "Charlie Puzzle", 1000, false, false, new List<string>());
        var d = Seed("game-d", "Delta Hidden", 500, false, true, new List<string> { "tag-old" });
        var e = Seed("game-e", "Echo Notes", 1500, false, false, null, nullTagIds: true);

        var tags = new List<LibraryTag>
        {
            new() { Id = "tag-rpg", Name = "RPG", Color = "#C8251C" },
            new() { Id = "tag-puzzle", Name = "解谜", Color = "#2563EB" },
            new() { Id = "tag-old", Name = "待整理", Color = "#6B7280" }
        };
        WriteUtf8(AppPaths.SettingsFile, "{\"AutoCoverOnLaunch\":false,\"UpdateAutoCheck\":false}");
        WriteUtf8(AppPaths.TagsFile, JsonSerializer.Serialize(tags, Json));
        TrackFile(AppPaths.TagsFile);

        // 每个游戏都有翻译项目与回写备份夹具：批量移除只准动库条目，这些文件的字节必须始终不变。
        Directory.CreateDirectory(AppPaths.ProjectsDir);
        Directory.CreateDirectory(AppPaths.BackupsDir);
        foreach (var g in new[] { a, b, c, d, e })
        {
            var projectPath = Path.Combine(AppPaths.ProjectsDir, g.Id + ".project.json");
            WriteUtf8(projectPath, JsonSerializer.Serialize(new
            {
                GameId = g.Id, GameTitle = g.Title, EngineId = "generic", SourceLang = "ja", TargetLang = "zh-CN",
                Segments = new[] { new { Id = g.Id + "-s1", File = "data/story.txt", Locator = "1", Original = "原文-" + g.Id, Translated = "译文-" + g.Id } }
            }, Json));
            TrackFile(projectPath);
            var backupDir = Path.Combine(AppPaths.BackupsDir, g.Id);
            Directory.CreateDirectory(backupDir);
            var backupManifest = Path.Combine(backupDir, "manifest.json");
            WriteUtf8(backupManifest, JsonSerializer.Serialize(new { Id = g.Id + "-backup-1", GameId = g.Id, CreatedText = "2026-12-21 00:00:00", Files = new[] { "game.exe" } }, Json));
            TrackFile(backupManifest);
            var backupBlob = Path.Combine(backupDir, "file-0.bin");
            File.WriteAllBytes(backupBlob, Encoding.UTF8.GetBytes("BACKUP-BYTES:" + g.Id + ":" + new string('b', 48)));
            TrackFile(backupBlob);
        }

        var seedJson = JsonSerializer.Serialize(new List<GameEntry> { a, b, c, d, e }, Json);
        WriteUtf8(AppPaths.LibraryFile, seedJson);

        var tagStore = new LibraryTagStore();
        tagStore.Load();
        var tagRpg = tagStore.Tags.Single(t => t.Id == "tag-rpg");
        var tagPuzzle = tagStore.Tags.Single(t => t.Id == "tag-puzzle");
        var tagOld = tagStore.Tags.Single(t => t.Id == "tag-old");
        var tagFail = new LibraryTag { Id = "tag-fail", Name = "故障标签", Color = "#C8251C" };
        var tagRecover = new LibraryTag { Id = "tag-recover", Name = "恢复测试", Color = "#2563EB" };

        // ───────────────────────── 0. 隔离/初始状态 ─────────────────────────
        Section("0. 隔离环境与旧库初始状态");
        Check("GTBOX_DATA_DIR 隔离生效：AppPaths.DataDir 指向本次临时目录", PathsEqual(AppPaths.DataDir, _root), AppPaths.DataDir);
        Check("夹具：5 个库条目（D 已隐藏、B 已收藏、E.TagIds=null），tags.json 3 个定义，游戏/项目/备份夹具已追踪",
            seedJson.Contains("\"TagIds\": null") && TrackedFiles.Count >= 25 && tagStore.Tags.Count == 3,
            $"seedLen={seedJson.Length}; tracked={TrackedFiles.Count}; tags={tagStore.Tags.Count}");

        var ui = new TestUi();
        var vm = new MainViewModel(ui);
        // VM 从磁盘反序列化出自己的 live GameEntry；后续夹具变量必须指向这些 live 对象（与 Shell 卡片/选择操作同一引用）。
        a = vm.Library.Games.Single(g => g.Id == "game-a");
        b = vm.Library.Games.Single(g => g.Id == "game-b");
        c = vm.Library.Games.Single(g => g.Id == "game-c");
        d = vm.Library.Games.Single(g => g.Id == "game-d");
        e = vm.Library.Games.Single(g => g.Id == "game-e");
        var changes = new List<string>();
        vm.PropertyChanged += (_, ev) =>
        {
            if (ev.PropertyName is not null) changes.Add(ev.PropertyName);
        };
        Check("加载后 Library.Games=5、Games=5、默认 FilteredGames 排除隐藏 D → B,A,E,C（收藏优先）",
            vm.Library.Games.Count == 5 && vm.Games.Count == 5 && FilteredIds(vm) == "game-b,game-a,game-e,game-c",
            "filtered=" + FilteredIds(vm));
        Check("初始：LibraryMultiSelectMode=false、选中 0、无选择、集合空、LastLibraryBatchFailed=false",
            !vm.LibraryMultiSelectMode && vm.SelectedLibraryCount == 0 && !vm.HasLibrarySelection &&
            vm.SelectedLibraryGames.Count == 0 && !vm.LastLibraryBatchFailed, "default state");
        Check("初始：E.TagIds 为 null（模拟旧库/手改库）且 D.Hidden=true、B.Favorite=true",
            e.TagIds is null && d.Hidden && b.Favorite && vm.HiddenCount == 1 && vm.FavoriteCount == 1,
            $"E.TagIds={(e.TagIds is null ? "null" : e.TagIds.Count.ToString())}; HiddenCount={vm.HiddenCount}");
        var tr0 = "";
        Check("初始：Ui.Error=0、Ui.Info=0、Confirm 从未调用、所有追踪的磁盘文件字节未变",
            ui.Errors.Count == 0 && ui.Infos.Count == 0 && _confirmCalls == 0 && TrackedAllUnchanged(out tr0), tr0);

        // ───────────────────────── 1. 选择模型 ─────────────────────────
        Section("1. 选择模型：默认非多选、开关/点选/全选仅可见/选择清理/通知");
        Check("IsLibrarySelected(null)=false、ToggleLibrarySelection(null)=false 且不产生选择",
            !vm.IsLibrarySelected(null) && !vm.ToggleLibrarySelection(null) && vm.SelectedLibraryCount == 0, "null safe");
        changes.Clear();
        vm.SetLibraryMultiSelectMode(true);
        Check("SetLibraryMultiSelectMode(true)：模式=true 并通知 LibraryMultiSelectMode，不会自动选中任何项",
            vm.LibraryMultiSelectMode && changes.Contains(nameof(MainViewModel.LibraryMultiSelectMode)) && vm.SelectedLibraryCount == 0,
            "changes=" + string.Join(",", changes.Distinct()));
        Check("ToggleLibrarySelection(隐藏的 D) / 不存在 Id 的游离对象：返回 false 且不选中",
            !vm.ToggleLibrarySelection(d) && !vm.ToggleLibrarySelection(new GameEntry { Id = "game-not-exist", Title = "Ghost" }) &&
            vm.SelectedLibraryCount == 0 && !vm.IsLibrarySelected(d), "invisible rejected");

        changes.Clear();
        var selA = vm.ToggleLibrarySelection(a);
        Check("点选 A：返回 true、选中 1、HasLibrarySelection=true、对象是 live A；按 Id 忽略大小写可查询，null 仍 false",
            selA && vm.SelectedLibraryCount == 1 && vm.HasLibrarySelection && ReferenceEquals(vm.SelectedLibraryGames[0], a) &&
            vm.IsLibrarySelected(a) && vm.IsLibrarySelected(new GameEntry { Id = "GAME-A" }) && !vm.IsLibrarySelected(null) &&
            changes.Contains(nameof(MainViewModel.SelectedLibraryCount)) && changes.Contains(nameof(MainViewModel.HasLibrarySelection)),
            "selected=" + SelectedIds(vm) + "; changes=" + string.Join(",", changes.Distinct()));
        var selB = vm.ToggleLibrarySelection(b);
        Check("再点选 B：顺序 A,B 共 2 个", selB && SelectedIds(vm) == "game-a,game-b" && vm.SelectedLibraryCount == 2, SelectedIds(vm));
        changes.Clear();
        var afterToggleOff = vm.ToggleLibrarySelection(a);
        Check("再点 A 取消：返回 false、选中 B 共 1、通知 SelectedLibraryCount/HasLibrarySelection",
            !afterToggleOff && SelectedIds(vm) == "game-b" && !vm.IsLibrarySelected(a) && vm.IsLibrarySelected(b) &&
            changes.Contains(nameof(MainViewModel.SelectedLibraryCount)) && changes.Contains(nameof(MainViewModel.HasLibrarySelection)),
            "selected=" + SelectedIds(vm));
        Check("按 Id 传入游离副本（同 Id）也能取消当前选中的 live 条目（取消后返回 false、选中 0）", !vm.ToggleLibrarySelection(new GameEntry { Id = "GAME-B" }) && vm.SelectedLibraryCount == 0,
            "selected=" + SelectedIds(vm));

        changes.Clear();
        var allCount = vm.SelectAllFilteredLibrary();
        Check("SelectAllFilteredLibrary：只选当前 FilteredGames 的 4 个可见项（D 隐藏不选），顺序同 FilteredGames",
            allCount == 4 && SelectedIds(vm) == "game-b,game-a,game-e,game-c" && FilteredIds(vm) == "game-b,game-a,game-e,game-c" &&
            !vm.IsLibrarySelected(d) && vm.SelectedLibraryCount == 4 && vm.HasLibrarySelection && changes.Contains(nameof(MainViewModel.SelectedLibraryCount)),
            "selected=" + SelectedIds(vm) + "; filtered=" + FilteredIds(vm));
        Check("重复 SelectAllFilteredLibrary 幂等：仍 4 个、不产生重复选择", vm.SelectAllFilteredLibrary() == 4 && vm.SelectedLibraryGames.Count == 4 && vm.SelectedLibraryGames.Distinct().Count() == 4,
            SelectedIds(vm));

        var visibleSubset = vm.SelectAllVisibleLibrary(new[] { a, c, d }); // Shell 级可见集合与 FilteredGames 取交集，D 仍不可见
        Check("SelectAllVisibleLibrary(Shell 可见 A,C,D)：只在 FilteredGames 交集中选 A,C，原不可见的选择被清理",
            visibleSubset == 2 && SelectedIds(vm) == "game-a,game-c" && !vm.IsLibrarySelected(b) && !vm.IsLibrarySelected(d),
            "selected=" + SelectedIds(vm));
        vm.RefreshLibrarySelectionVisibility(new[] { c, d }); // 仅 C 仍可见
        Check("RefreshLibrarySelectionVisibility(仅 C 可见)：不可见 A 被移出，D 不在 FilteredGames 不会进入，仅剩 C",
            SelectedIds(vm) == "game-c" && vm.SelectedLibraryCount == 1 && vm.HasLibrarySelection, SelectedIds(vm));
        vm.RefreshLibrarySelectionVisibility(new[] { d }); // 全部不可见
        Check("RefreshLibrarySelectionVisibility(可见集合与 FilteredGames 无交集)：选择清空并 Has=false",
            vm.SelectedLibraryCount == 0 && !vm.HasLibrarySelection && vm.LibraryMultiSelectMode, "cleared by visibility");

        vm.SelectAllFilteredLibrary();
        changes.Clear();
        vm.SetLibraryMultiSelectMode(false);
        Check("退出多选：模式=false，自动清空 4 个选择，并通知 LibraryMultiSelectMode/SelectedLibraryCount/HasLibrarySelection",
            !vm.LibraryMultiSelectMode && vm.SelectedLibraryCount == 0 && !vm.HasLibrarySelection && vm.SelectedLibraryGames.Count == 0 &&
            changes.Contains(nameof(MainViewModel.LibraryMultiSelectMode)) && changes.Contains(nameof(MainViewModel.SelectedLibraryCount)) &&
            changes.Contains(nameof(MainViewModel.HasLibrarySelection)), "changes=" + string.Join(",", changes.Distinct()));
        changes.Clear();
        vm.SetLibraryMultiSelectMode(false);
        Check("重复退出多选幂等：不重复通知 LibraryMultiSelectMode", !changes.Contains(nameof(MainViewModel.LibraryMultiSelectMode)), "changes=" + string.Join(",", changes.Distinct()));
        vm.SelectAllFilteredLibrary();
        changes.Clear();
        vm.LibraryMultiSelectMode = false; // 属性 setter 供 XAML TwoWay 绑定
        Check("LibraryMultiSelectMode 属性 setter：=false 清空 4 个选择并通知 SelectedLibraryCount/HasLibrarySelection",
            !vm.LibraryMultiSelectMode && vm.SelectedLibraryCount == 0 && !vm.HasLibrarySelection &&
            changes.Contains(nameof(MainViewModel.SelectedLibraryCount)) && changes.Contains(nameof(MainViewModel.HasLibrarySelection)),
            "changes=" + string.Join(",", changes.Distinct()));
        changes.Clear();
        vm.LibraryMultiSelectMode = true;
        Check("LibraryMultiSelectMode 属性 setter：=true 切换模式并通知 LibraryMultiSelectMode", vm.LibraryMultiSelectMode && changes.Contains(nameof(MainViewModel.LibraryMultiSelectMode)),
            "changes=" + string.Join(",", changes.Distinct()));

        // ───────────────────────── 2. 过滤变化后清理选择 ─────────────────────────
        Section("2. 搜索/仅收藏/收藏切换/显示已隐藏/刷新变化后选择清理");
        vm.SelectAllFilteredLibrary();
        vm.SearchText = "a"; // 命中 Alpha Adventure / Bravo Quest / Charlie Puzzle；Echo Notes 不含 a
        Check("搜索 \"a\"：FilteredGames 收窄到 A,B,C，选择中的 E 被清理（保留 A,B,C）",
            FilteredIds(vm) == "game-b,game-a,game-c" && SelectedIds(vm) == "game-b,game-a,game-c" && vm.SelectedLibraryCount == 3 && !vm.IsLibrarySelected(e),
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        vm.SearchText = "bravo";
        Check("搜索 \"bravo\"：只剩 B，选择清到仅 B", FilteredIds(vm) == "game-b" && SelectedIds(vm) == "game-b" && vm.SelectedLibraryCount == 1,
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        vm.SearchText = "zzz-不存在";
        Check("搜索无结果：FilteredGames 为空，选择清空且 Has=false", vm.FilteredGames.Count == 0 && vm.SelectedLibraryCount == 0 && !vm.HasLibrarySelection && vm.LibraryMultiSelectMode,
            "no match");
        vm.SearchText = "";
        Check("清空搜索恢复 4 个可见项且不会自动重新选中", FilteredIds(vm) == "game-b,game-a,game-e,game-c" && vm.SelectedLibraryCount == 0, FilteredIds(vm));

        vm.SelectAllFilteredLibrary();
        vm.LibraryFavoriteOnly = true;
        Check("开启仅显示收藏：FilteredGames 只有收藏 B，选择自动清到仅 B", FilteredIds(vm) == "game-b" && SelectedIds(vm) == "game-b" && vm.SelectedLibraryCount == 1,
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        vm.LibraryFavoriteOnly = false;
        vm.SelectAllFilteredLibrary();
        var favE = vm.ToggleFavorite(e);
        Check("普通视图收藏 E 触发重排重建：E 置顶但 4 个仍可见，选择保留 4 个（不被误清）",
            favE && e.Favorite && FilteredIds(vm) == "game-b,game-e,game-a,game-c" && vm.SelectedLibraryCount == 4 && vm.IsLibrarySelected(e) && vm.IsLibrarySelected(b),
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        vm.LibraryFavoriteOnly = true;
        Check("再次仅显示收藏：可见 B,E，选择清理为 B,E", FilteredIds(vm) == "game-b,game-e" && SelectedIds(vm) == "game-b,game-e" && vm.SelectedLibraryCount == 2,
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        var unfavE = vm.ToggleFavorite(e); // E 在仅收藏视图中取消收藏 → 离开 FilteredGames → 选择也应清掉 E
        Check("仅收藏视图中取消收藏 E：E 离开列表，选择清到仅 B", unfavE && !e.Favorite && FilteredIds(vm) == "game-b" && SelectedIds(vm) == "game-b" && vm.SelectedLibraryCount == 1,
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        vm.LibraryFavoriteOnly = false;
        Check("关闭仅收藏恢复 4 个可见项（原选择 B 保留）", FilteredIds(vm) == "game-b,game-a,game-e,game-c" && SelectedIds(vm) == "game-b",
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");

        vm.SelectAllFilteredLibrary();
        vm.LibraryShowHidden = true;
        Check("开启显示已隐藏：D 回到 FilteredGames 末尾（B,A,E,C,D），原选择仍为 4 个，不自动选中 D",
            FilteredIds(vm) == "game-b,game-a,game-e,game-c,game-d" && vm.SelectedLibraryCount == 4 && !vm.IsLibrarySelected(d),
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        Check("显示已隐藏时全选：选中全部 5 个（含 D）", vm.SelectAllFilteredLibrary() == 5 && vm.IsLibrarySelected(d) && SelectedIds(vm) == "game-b,game-a,game-e,game-c,game-d",
            SelectedIds(vm));
        vm.LibraryShowHidden = false;
        Check("关闭显示已隐藏：D 不可见并被自动移出选择，保留 4 个", FilteredIds(vm) == "game-b,game-a,game-e,game-c" && vm.SelectedLibraryCount == 4 && !vm.IsLibrarySelected(d),
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        vm.SetLibraryMultiSelectMode(true);

        // ───────────────────────── 3. 批量标签 ─────────────────────────
        Section("3. 批量标签：加/删、去重/保持原 TagIds 顺序与大小写、一次保存、持久化 + 新 Load/新 VM");
        var errs3 = ui.Errors.Count;
        var bytes3 = File.ReadAllBytes(AppPaths.LibraryFile);
        vm.ClearLibrarySelection();
        Check("空选择：BatchAddTagToSelected/BatchRemoveTagFromSelected 安全返回 0，不写盘、不报错",
            vm.BatchAddTagToSelected(tagRpg) == 0 && vm.BatchRemoveTagFromSelected(tagRpg) == 0 && ui.Errors.Count == errs3 && BytesEqual(bytes3) && !vm.LastLibraryBatchFailed,
            vm.StatusText);
        Check("空标签：null / 空 Id / 空白 Id 安全返回 0，不写盘、不报错",
            vm.BatchAddTagToSelected(null) == 0 && vm.BatchAddTagToSelected(new LibraryTag { Id = "", Name = "x" }) == 0 &&
            vm.BatchAddTagToSelected(new LibraryTag { Id = "   ", Name = "x" }) == 0 && vm.BatchRemoveTagFromSelected(null) == 0 &&
            vm.BatchRemoveTagFromSelected(new LibraryTag { Id = "", Name = "x" }) == 0 && ui.Errors.Count == errs3 && BytesEqual(bytes3) && !vm.LastLibraryBatchFailed,
            "blank tag safe");

        Select(vm, a, b, c, e);
        Check("选中 A,B,C,E 共 4 个（A/B 已有 rpg、C 为空列表、E 为 null）", vm.SelectedLibraryCount == 4, SelectedIds(vm));
        var addRpg = vm.BatchAddTagToSelected(tagRpg);
        Check("批量加 rpg：已有该标签的 A,B 跳过，只改 C,E 返回 2；原顺序保持、E 由 null 建列表并追加",
            addRpg == 2 && JoinIds(a) == "tag-rpg,tag-old" && JoinIds(b) == "tag-rpg" && JoinIds(c) == "tag-rpg" && JoinIds(e) == "tag-rpg" &&
            e.TagIds is not null && vm.LastLibraryBatchFailed == false && ui.Errors.Count == errs3,
            $"changed={addRpg}; A={JoinIds(a)}; B={JoinIds(b)}; C={JoinIds(c)}; E={JoinIds(e)}");
        Check("加标签成功：选中 4 个与多选模式保持不变，成功文案含数量与标签名",
            vm.LibraryMultiSelectMode && vm.SelectedLibraryCount == 4 && vm.StatusText.Contains("已为 2 个游戏添加标签「RPG」"), vm.StatusText);
        var disk3 = ReadDisk();
        Check("加标签落盘：disk 中 C,E 含 tag-rpg，A/B 顺序不变，D 仍只有 tag-old，隐藏/收藏/其余字段不变",
            JoinIds(disk3.Single(x => x.Id == "game-a")) == "tag-rpg,tag-old" && JoinIds(disk3.Single(x => x.Id == "game-b")) == "tag-rpg" &&
            JoinIds(disk3.Single(x => x.Id == "game-c")) == "tag-rpg" && JoinIds(disk3.Single(x => x.Id == "game-e")) == "tag-rpg" &&
            JoinIds(disk3.Single(x => x.Id == "game-d")) == "tag-old" && disk3.Single(x => x.Id == "game-d").Hidden && disk3.Single(x => x.Id == "game-b").Favorite,
            string.Join("|", disk3.Select(x => x.Id + "=" + JoinIds(x))));
        var reload3 = new LibraryStore();
        reload3.Load();
        Check("新 LibraryStore.Load：C,E 的 tag-rpg 持久化，E 为空列表非 null、无重复引用",
            JoinIds(reload3.Games.Single(x => x.Id == "game-c")) == "tag-rpg" && reload3.Games.Single(x => x.Id == "game-e").TagIds is { } eIds &&
            eIds.Count == 1 && eIds[0] == "tag-rpg" && reload3.Games.Single(x => x.Id == "game-e").TagIds.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1,
            "reload ok");
        var uiReload3 = new TestUi();
        var vmReload3 = new MainViewModel(uiReload3);
        Check("新 VM（模拟重启）：选择默认非多选、0 选择、集合空",
            vmReload3.LibraryMultiSelectMode == false && vmReload3.SelectedLibraryCount == 0 && vmReload3.SelectedLibraryGames.Count == 0 && !vmReload3.HasLibrarySelection,
            "new vm default selection");
        var vmReload3TagOk = vmReload3.Library.Games.Single(x => x.Id == "game-c").TagIds.SequenceEqual(new[] { "tag-rpg" }) &&
                             vmReload3.Library.Games.Single(x => x.Id == "game-e").TagIds.SequenceEqual(new[] { "tag-rpg" });
        Check("新 VM 加载后 C/E 的 TagIds 均为 [tag-rpg]", vmReload3TagOk,
            $"C={JoinIds(vmReload3.Library.Games.Single(x => x.Id == "game-c"))}; E={JoinIds(vmReload3.Library.Games.Single(x => x.Id == "game-e"))}");

        Select(vm, c);
        var bytesNoop = File.ReadAllBytes(AppPaths.LibraryFile);
        var noopDup = vm.BatchAddTagToSelected(new LibraryTag { Id = "TAG-RPG", Name = "重复大小写" });
        Check("大小写不敏感跳过：C 已有 tag-rpg，传 TAG-RPG 返回 0、不新增重复引用、不写盘、不报错",
            noopDup == 0 && JoinIds(c) == "tag-rpg" && BytesEqual(bytesNoop) && ui.Errors.Count == errs3 && !vm.LastLibraryBatchFailed &&
            vm.StatusText.Contains("均已带有标签"), vm.StatusText);
        Select(vm, a, c, e);
        var addPuzzle = vm.BatchAddTagToSelected(tagPuzzle);
        Check("追加第二个标签 puzzle：A,C,E 均追加到末尾（不改原顺序）返回 3；B,D 不受影响",
            addPuzzle == 3 && JoinIds(a) == "tag-rpg,tag-old,tag-puzzle" && JoinIds(c) == "tag-rpg,tag-puzzle" &&
            JoinIds(e) == "tag-rpg,tag-puzzle" && JoinIds(b) == "tag-rpg" && JoinIds(d) == "tag-old", $"A={JoinIds(a)}; C={JoinIds(c)}; E={JoinIds(e)}");
        Select(vm, b);
        var addUpperPuzzle = vm.BatchAddTagToSelected(new LibraryTag { Id = "TAG-PUZZLE", Name = "puzzle 大写 ID" });
        Check("追加时保留调用方给定 Id 大小写：B 追加 TAG-PUZZLE，与已有小写 tag-puzzle 视为同一标签去重",
            addUpperPuzzle == 1 && JoinIds(b) == "tag-rpg,TAG-PUZZLE" && JoinIds(a) == "tag-rpg,tag-old,tag-puzzle", $"B={JoinIds(b)}");
        reload3 = new LibraryStore();
        reload3.Load();
        Check("追加后新 Load：B 含 TAG-PUZZLE，A/C/E 各含 tag-puzzle 一次",
            JoinIds(reload3.Games.Single(x => x.Id == "game-b")) == "tag-rpg,TAG-PUZZLE" &&
            reload3.Games.Single(x => x.Id == "game-a").TagIds.Count(id => string.Equals(id, "tag-puzzle", StringComparison.OrdinalIgnoreCase)) == 1,
            "reload second tag ok");

        Select(vm, a, b, c, e);
        var removePuzzle = vm.BatchRemoveTagFromSelected(tagPuzzle);
        Check("批量移除 puzzle（大小写不敏感，移除全部匹配）：A,B,C,E 4 个都有改动，返回 4；其余顺序保持",
            removePuzzle == 4 && JoinIds(a) == "tag-rpg,tag-old" && JoinIds(b) == "tag-rpg" &&
            JoinIds(c) == "tag-rpg" && JoinIds(e) == "tag-rpg" && vm.LastLibraryBatchFailed == false && ui.Errors.Count == errs3,
            $"changed={removePuzzle}; A={JoinIds(a)}; B={JoinIds(b)}; C={JoinIds(c)}; E={JoinIds(e)}");
        Check("移除标签成功：选中 4 个保持，成功文案含「已从 4 个游戏移除标签「解谜」」",
            vm.SelectedLibraryCount == 4 && vm.StatusText.Contains("已从 4 个游戏移除标签「解谜」"), vm.StatusText);
        disk3 = ReadDisk();
        Check("移除 puzzle 落盘：disk A=tag-rpg,tag-old / B=tag-rpg / C=tag-rpg / E=tag-rpg / D=tag-old",
            JoinIds(disk3.Single(x => x.Id == "game-a")) == "tag-rpg,tag-old" && JoinIds(disk3.Single(x => x.Id == "game-b")) == "tag-rpg" &&
            JoinIds(disk3.Single(x => x.Id == "game-c")) == "tag-rpg" && JoinIds(disk3.Single(x => x.Id == "game-e")) == "tag-rpg" &&
            JoinIds(disk3.Single(x => x.Id == "game-d")) == "tag-old", string.Join("|", disk3.Select(x => x.Id + "=" + JoinIds(x))));
        reload3 = new LibraryStore();
        reload3.Load();
        Check("移除 puzzle 后新 Load：B 不再含 TAG-PUZZLE，A/C/E 不再含 tag-puzzle",
            reload3.Games.All(x => x.TagIds is null || !x.TagIds.Any(id => string.Equals(id, "tag-puzzle", StringComparison.OrdinalIgnoreCase) || string.Equals(id, "TAG-PUZZLE", StringComparison.OrdinalIgnoreCase))),
            string.Join("|", reload3.Games.Select(x => x.Id + "=" + JoinIds(x))));

        Select(vm, a, b, c, e);
        var removeRpg = vm.BatchRemoveTagFromSelected(tagRpg);
        Check("批量移除 rpg：A → [tag-old]、B/C/E → 空列表 []（E 不再是 null），返回 4；D 仍 [tag-old]",
            removeRpg == 4 && JoinIds(a) == "tag-old" && b.TagIds is { Count: 0 } && c.TagIds is { Count: 0 } && e.TagIds is { Count: 0 } &&
            JoinIds(d) == "tag-old" && vm.SelectedLibraryCount == 4, $"A={JoinIds(a)}; B={JoinIds(b)}; C={JoinIds(c)}; E={JoinIds(e)}");
        disk3 = ReadDisk();
        reload3 = new LibraryStore();
        reload3.Load();
        Check("移除 rpg 落盘并新 Load：A=[tag-old]、B/C/E=[]、D=[tag-old]，隐藏/收藏未变化",
            JoinIds(disk3.Single(x => x.Id == "game-a")) == "tag-old" && JoinIds(disk3.Single(x => x.Id == "game-b")) == "" &&
            JoinIds(disk3.Single(x => x.Id == "game-c")) == "" && JoinIds(disk3.Single(x => x.Id == "game-e")) == "" &&
            JoinIds(disk3.Single(x => x.Id == "game-d")) == "tag-old" && disk3.Single(x => x.Id == "game-d").Hidden && disk3.Single(x => x.Id == "game-b").Favorite &&
            JoinIds(reload3.Games.Single(x => x.Id == "game-e")) == "" && reload3.Games.Single(x => x.Id == "game-e").TagIds is { Count: 0 },
            "disk/reload rpg removed");
        var bytesNoopRemove = File.ReadAllBytes(AppPaths.LibraryFile);
        var noopRemove = vm.BatchRemoveTagFromSelected(tagRpg);
        Check("再次移除 rpg：全部未带，返回 0、不写盘、不报错，状态提示未做更改",
            noopRemove == 0 && BytesEqual(bytesNoopRemove) && ui.Errors.Count == errs3 && !vm.LastLibraryBatchFailed &&
            vm.StatusText.Contains("均未带有标签"), vm.StatusText);
        var noopMissing = vm.BatchRemoveTagFromSelected(new LibraryTag { Id = "tag-not-exist", Name = "无此标签" });
        Check("移除不存在的标签：无匹配返回 0、不写盘、不报错", noopMissing == 0 && BytesEqual(bytesNoopRemove) && ui.Errors.Count == errs3, vm.StatusText);
        Check("标签阶段结束：所有游戏文件/项目/备份/tags.json 字节未变、Confirm 仍未调用",
            TrackedAllUnchanged(out var tr3) && _confirmCalls == 0, tr3);

        // ───────────────────────── 4. 批量隐藏/取消隐藏 ─────────────────────────
        Section("4. 批量隐藏/取消隐藏：持久化、FilteredGames、HiddenCount、空态、选择保留/清理");
        vm.LibraryShowHidden = false;
        vm.LibraryFavoriteOnly = false;
        vm.SearchText = "";
        vm.SetLibraryMultiSelectMode(true);
        Select(vm, a, c);
        changes.Clear();
        var errs4 = ui.Errors.Count;
        var hideA = vm.BatchSetHiddenForSelected(true);
        Check("隐藏选中 A,C：返回 2，A/C.Hidden=true，HiddenCount 1→3；成功文案含数量与显示已隐藏引导",
            hideA == 2 && a.Hidden && c.Hidden && vm.HiddenCount == 3 && !vm.LastLibraryBatchFailed && ui.Errors.Count == errs4 &&
            vm.StatusText.Contains("已隐藏选中的 2 个游戏") && vm.StatusText.Contains("显示已隐藏"), $"changed={hideA}; status={vm.StatusText}");
        Check("默认 ShowHidden=false：隐藏项离开 FilteredGames（仅 B,E 可见），选择自动清空并通知",
            FilteredIds(vm) == "game-b,game-e" && vm.SelectedLibraryCount == 0 && !vm.HasLibrarySelection && vm.SelectedLibraryGames.Count == 0 &&
            changes.Contains(nameof(MainViewModel.HiddenCount)) && changes.Contains(nameof(MainViewModel.LibraryEmptyHint)) &&
            changes.Contains(nameof(MainViewModel.SelectedLibraryCount)) && changes.Contains(nameof(MainViewModel.HasLibrarySelection)),
            $"filtered={FilteredIds(vm)}; changes={string.Join(",", changes.Distinct())}");
        var disk4 = ReadDisk();
        var reload4 = new LibraryStore();
        reload4.Load();
        Check("隐藏落盘并新 Load：A,C,D Hidden=true；B,E=false；收藏 B=true 与各 TagIds 保持不变",
            disk4.Single(x => x.Id == "game-a").Hidden && disk4.Single(x => x.Id == "game-c").Hidden && disk4.Single(x => x.Id == "game-d").Hidden &&
            !disk4.Single(x => x.Id == "game-b").Hidden && !disk4.Single(x => x.Id == "game-e").Hidden &&
            reload4.Games.Single(x => x.Id == "game-a").Hidden && !reload4.Games.Single(x => x.Id == "game-e").Hidden &&
            disk4.Single(x => x.Id == "game-b").Favorite && JoinIds(disk4.Single(x => x.Id == "game-a")) == "tag-old" && b.TagIds.Count == 0,
            string.Join(",", disk4.Select(x => x.Id + ":" + x.Hidden)));
        var uiReload4 = new TestUi();
        var vmReload4 = new MainViewModel(uiReload4);
        Check("新 VM（重启）：HiddenCount=3、默认列表仅 B,E，仍非多选、0 选择",
            vmReload4.HiddenCount == 3 && FilteredIds(vmReload4) == "game-b,game-e" && !vmReload4.LibraryMultiSelectMode && vmReload4.SelectedLibraryCount == 0,
            $"hidden={vmReload4.HiddenCount}; filtered={FilteredIds(vmReload4)}");

        var bytesEmptyHide = File.ReadAllBytes(AppPaths.LibraryFile);
        vm.ClearLibrarySelection();
        Check("空选择：隐藏/取消隐藏安全返回 0，不写盘、不报错、不弹确认",
            vm.BatchSetHiddenForSelected(true) == 0 && vm.BatchSetHiddenForSelected(false) == 0 &&
            ui.Errors.Count == errs4 && BytesEqual(bytesEmptyHide) && _confirmCalls == 0, vm.StatusText);

        vm.LibraryShowHidden = true;
        Check("开启显示已隐藏：5 个全部可见（B,A,E,C,D），当前选择仍为空", FilteredIds(vm) == "game-b,game-a,game-e,game-c,game-d" && vm.SelectedLibraryCount == 0,
            FilteredIds(vm));
        vm.SelectAllFilteredLibrary();
        changes.Clear();
        var unhideAll = vm.BatchSetHiddenForSelected(false);
        Check("显示已隐藏下全选 5 个批量取消隐藏：A,C,D 3 个有改动（B,E 跳过）返回 3；HiddenCount=0",
            unhideAll == 3 && !a.Hidden && !c.Hidden && !d.Hidden && vm.HiddenCount == 0 && vm.LastLibraryBatchFailed == false &&
            changes.Contains(nameof(MainViewModel.HiddenCount)) && changes.Contains(nameof(MainViewModel.LibraryEmptyHint)) &&
            vm.StatusText.Contains("已取消隐藏选中的 3 个游戏"), $"changed={unhideAll}; hidden={vm.HiddenCount}; status={vm.StatusText}");
        Check("ShowHidden=true 取消隐藏后 5 个仍可见，原 5 个选择保留（不误清）", FilteredIds(vm) == "game-b,game-a,game-e,game-c,game-d" && vm.SelectedLibraryCount == 5,
            $"filtered={FilteredIds(vm)}; selected={vm.SelectedLibraryCount}");
        disk4 = ReadDisk();
        reload4 = new LibraryStore();
        reload4.Load();
        Check("取消隐藏落盘并新 Load：全部 Hidden=false",
            disk4.All(x => !x.Hidden) && reload4.Games.All(x => !x.Hidden) && reload4.Games.Count == 5,
            string.Join(",", disk4.Select(x => x.Id + ":" + x.Hidden)));

        Select(vm, a, d);
        var hideStillShown = vm.BatchSetHiddenForSelected(true);
        Check("ShowHidden=true 下隐藏 A,D：返回 2、HiddenCount=2、两者仍可见且选择保留 2 个",
            hideStillShown == 2 && a.Hidden && d.Hidden && vm.HiddenCount == 2 && FilteredIds(vm) == "game-b,game-a,game-e,game-c,game-d" &&
            SelectedIds(vm) == "game-a,game-d" && vm.SelectedLibraryCount == 2, $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        var bytesHideNoop = File.ReadAllBytes(AppPaths.LibraryFile);
        var hideAgain = vm.BatchSetHiddenForSelected(true);
        Check("对已隐藏的 A,D 再次隐藏：返回 0、不写盘、不报错，状态提示均已隐藏",
            hideAgain == 0 && BytesEqual(bytesHideNoop) && ui.Errors.Count == errs4 && !vm.LastLibraryBatchFailed && vm.StatusText.Contains("均已处于隐藏状态"),
            vm.StatusText);
        var unhideShown = vm.BatchSetHiddenForSelected(false);
        Check("ShowHidden=true 下取消隐藏 A,D：返回 2、HiddenCount=0、选择仍保留 A,D",
            unhideShown == 2 && !a.Hidden && !d.Hidden && vm.HiddenCount == 0 && SelectedIds(vm) == "game-a,game-d" && vm.SelectedLibraryCount == 2 &&
            vm.FilteredGames.Count == 5, $"selected={SelectedIds(vm)}");

        vm.LibraryShowHidden = false;
        Select(vm, a, b, c);
        var hideDefaultAgain = vm.BatchSetHiddenForSelected(true);
        Check("ShowHidden=false 隐藏 A,B,C：返回 3、HiddenCount=3；可见仅 E,D，选择清空",
            hideDefaultAgain == 3 && a.Hidden && b.Hidden && c.Hidden && vm.HiddenCount == 3 && FilteredIds(vm) == "game-e,game-d" && vm.SelectedLibraryCount == 0,
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        vm.LibraryShowHidden = true;
        Select(vm, a, b, c);
        var unhideHidden = vm.BatchSetHiddenForSelected(false);
        Check("ShowHidden=true 选隐藏的 A,B,C 取消隐藏：返回 3、HiddenCount=0、仍全 5 可见且选择保留 3 个",
            unhideHidden == 3 && !a.Hidden && !b.Hidden && !c.Hidden && vm.HiddenCount == 0 && vm.FilteredGames.Count == 5 && vm.SelectedLibraryCount == 3 &&
            SelectedIds(vm) == "game-a,game-b,game-c", $"selected={SelectedIds(vm)}");
        vm.LibraryShowHidden = false;
        Check("回到 ShowHidden=false：5 个全部可见，选择 A,B,C 仍有效",
            FilteredIds(vm) == "game-b,game-a,game-e,game-c,game-d" && vm.SelectedLibraryCount == 3 && vm.FilteredGames.Count == 5, FilteredIds(vm));
        var tr4 = "";
        Check("隐藏/取消隐藏结束：Favorite B=true、TagIds 均未被改写、所有追踪文件字节未变",
            b.Favorite && JoinIds(a) == "tag-old" && b.TagIds.Count == 0 && c.TagIds.Count == 0 && e.TagIds is { Count: 0 } && JoinIds(d) == "tag-old" &&
            TrackedAllUnchanged(out tr4), tr4);
        vm.ClearLibrarySelection();

        // ───────────────────────── 5. 批量从库移除（成功） ─────────────────────────
        Section("5. 批量从游戏库移除：只去库条目、一次保存、清空选择、不删游戏/项目/备份、标签定义不变");
        var tagsBytesBeforeRemove = File.ReadAllBytes(AppPaths.TagsFile);
        var errs5 = ui.Errors.Count;
        var bytesEmptyRemove = File.ReadAllBytes(AppPaths.LibraryFile);
        Check("空选择：BatchRemoveSelectedFromLibrary 安全返回 0，不写盘、不报错、不弹确认",
            vm.BatchRemoveSelectedFromLibrary() == 0 && ui.Errors.Count == errs5 && BytesEqual(bytesEmptyRemove) && _confirmCalls == 0 && !vm.LastLibraryBatchFailed,
            vm.StatusText);

        Select(vm, a, c, e);
        vm.SelectedGame = e;
        Check("移除前：已选 A,C,E，SelectedGame=E，可见 5 个", vm.SelectedLibraryCount == 3 && vm.SelectedGame?.Id == "game-e" && vm.FilteredGames.Count == 5,
            $"selected={SelectedIds(vm)}; current={vm.SelectedGame?.Id}");
        changes.Clear();
        var removed1 = vm.BatchRemoveSelectedFromLibrary();
        Check("批量移除 A,C,E：返回 3、Library.Games 只剩 B,D（保持原相对顺序）",
            removed1 == 3 && LibIds(vm) == "game-b,game-d" && vm.Library.Games.Count == 2 && vm.Library.Games.All(g => g.Id is "game-b" or "game-d"),
            $"removed={removed1}; library={LibIds(vm)}");
        Check("VM 同步：Games/FilteredGames 只剩 B,D；原 SelectedGame(E) 被清为 null；选择清空；多选模式仍为会话 true",
            Ids(vm.Games) == "game-b,game-d" && FilteredIds(vm) == "game-b,game-d" && vm.SelectedGame is null &&
            vm.SelectedLibraryCount == 0 && !vm.HasLibrarySelection && vm.SelectedLibraryGames.Count == 0 && vm.LibraryMultiSelectMode,
            $"games={Ids(vm.Games)}; filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        Check("移除成功通知计数：GameCountText/FavoriteCount/HiddenCount 已刷新，不含被移除项；LastFailed=false",
            vm.GameCountText == "共 2 个游戏" && vm.FavoriteCount == 1 && vm.HiddenCount == 0 && !vm.LastLibraryBatchFailed &&
            vm.StatusText.Contains("已从游戏库移除选中的 3 个游戏") && vm.StatusText.Contains("均保留") && vm.StatusText.Contains("只移除库内记录"),
            $"{vm.GameCountText}; fav={vm.FavoriteCount}; status={vm.StatusText}");
        Check("移除成功：无 Ui.Error、后端从未调用 Ui.Confirm、Ui.Info 未增长",
            ui.Errors.Count == errs5 && _confirmCalls == 0 && _infoCalls == 0, $"errors={ui.Errors.Count}; confirm={_confirmCalls}; info={_infoCalls}");

        var disk5 = ReadDisk();
        Check("移除后磁盘 library.json 只含 B,D；新 LibraryStore.Load 同样只含 B,D，被移除条目的 TagIds 随条目消失",
            DiskIds(disk5) == "game-b,game-d" && disk5.Single(x => x.Id == "game-b").TagIds.Count == 0 && JoinIds(disk5.Single(x => x.Id == "game-d")) == "tag-old",
            DiskIds(disk5));
        var reload5 = new LibraryStore();
        reload5.Load();
        Check("新 LibraryStore.Load 独立核对：2 条 B,D，无 A/C/E", Ids(reload5.Games) == "game-b,game-d", Ids(reload5.Games));
        var uiReload5 = new TestUi();
        var vmReload5 = new MainViewModel(uiReload5);
        Check("新 VM（重启）：只显示 B,D，默认非多选、0 选择；GameCountText=共 2 个游戏",
            FilteredIds(vmReload5) == "game-b,game-d" && vmReload5.Games.Count == 2 && !vmReload5.LibraryMultiSelectMode &&
            vmReload5.SelectedLibraryCount == 0 && vmReload5.GameCountText == "共 2 个游戏", FilteredIds(vmReload5));
        Check("未移除条目 B,D 的收藏/隐藏/标签保持：B Favorite=true、D.TagIds=[tag-old]、均未隐藏",
            b.Favorite && d.Favorite == false && JoinIds(b) == "" && JoinIds(d) == "tag-old" && !b.Hidden && !d.Hidden && !disk5.Single(x => x.Id == "game-b").Hidden,
            "untouched fields ok");
        Check("tags.json 定义字节完全未变（3 个标签定义仍在，A/C/E 上的旧 tag-old 引用未改 tags 文件）",
            BytesEqualFile(AppPaths.TagsFile, tagsBytesBeforeRemove) && ReadTags().Count == 3, "tags.json unchanged");
        Check("★ 关键：被移除的 A,C,E 的游戏 exe/data、翻译项目、备份文件全部仍存在且字节未变（所有追踪文件未变）",
            TrackedAllUnchanged(out var tr5) && File.Exists(a.ExePath) && File.Exists(c.ExePath) && File.Exists(e.ExePath) &&
            File.Exists(Path.Combine(AppPaths.ProjectsDir, "game-e.project.json")) && Directory.Exists(Path.Combine(AppPaths.BackupsDir, "game-e")),
            tr5);

        // ───────────────────────── 6. 独占 library.json 禁写：各批量方法回滚 + Ui.Error/日志/状态 + 磁盘字节不变 ─────────────────────────
        Section("6. 保存失败整体回滚：独占 library.json → Refresh 禁写 → 加/删标签、隐藏/取消隐藏、移除均不假成功且磁盘字节不变");
        var beforeFailBytes = File.ReadAllBytes(AppPaths.LibraryFile);
        var beforeFailLibOrder = LibIds(vm);
        vm.SetLibraryMultiSelectMode(true);
        Select(vm, b, d);
        Check("失败注入前：B,D 可选 2 个，B=[], D=[tag-old]，均未隐藏，库顺序 B,D",
            vm.SelectedLibraryCount == 2 && SelectedIds(vm) == "game-b,game-d" && b.TagIds.Count == 0 && JoinIds(d) == "tag-old" && !b.Hidden && !d.Hidden && beforeFailLibOrder == "game-b,game-d",
            $"selected={SelectedIds(vm)}; lib={beforeFailLibOrder}");
        using (var hold = new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            vm.Refresh();
            Check("独占 library.json 后 Refresh：Library.IsWriteBlocked=true，仍保留 B,D 在原顺序（没有清空内存/磁盘）",
                vm.Library.IsWriteBlocked && LibIds(vm) == "game-b,game-d" && Ids(vm.Games) == "game-b,game-d" && FilteredIds(vm) == "game-b,game-d",
                vm.Library.LastLoadError ?? "");
            Select(vm, b, d);

            // 6.1 批量加标签失败回滚
            var errAdd = ui.Errors.Count;
            var addFail = vm.BatchAddTagToSelected(tagFail);
            Check("禁写：BatchAddTagToSelected 返回 0、不假成功、LastLibraryBatchFailed=true",
                addFail == 0 && vm.LastLibraryBatchFailed && !vm.StatusText.Contains("已为 2 个游戏添加标签") && vm.StatusText.Contains("批量添加标签失败"),
                vm.StatusText);
            Check("加标签失败整体回滚：B.TagIds 仍 []、D 仍 [tag-old]；Library/Games/FilteredGames 原顺序与原引用不变；选择保留 B,D",
                b.TagIds is { Count: 0 } && JoinIds(d) == "tag-old" && LibIds(vm) == "game-b,game-d" && Ids(vm.Games) == "game-b,game-d" &&
                FilteredIds(vm) == "game-b,game-d" && ReferenceEquals(vm.Library.Games[0], b) && ReferenceEquals(vm.Library.Games[1], d) &&
                ReferenceEquals(vm.Games[0], b) && SelectedIds(vm) == "game-b,game-d" && vm.SelectedLibraryCount == 2,
                $"B=[{JoinIds(b)}]; D=[{JoinIds(d)}]; lib={LibIds(vm)}; selected={SelectedIds(vm)}");
            Check("加标签失败报错：Ui.Error+1 含“批量添加标签失败”，日志 ERROR 含同文，StatusText 明确失败已恢复/未被覆盖",
                ui.Errors.Count == errAdd + 1 && ui.Errors[^1].Contains("批量添加标签失败") && ReadLogs().Contains("批量添加标签失败") &&
                vm.StatusText.Contains("批量添加标签失败") && vm.StatusText.Contains("已恢复") && vm.StatusText.Contains("原有标签") && vm.StatusText.Contains("未被覆盖") &&
                !vm.StatusText.Contains("已为"), ui.Errors.Count > errAdd ? ui.Errors[^1] : "无新 Ui.Error");
            Check("加标签失败后磁盘 library.json 字节与抢占前完全一致（经持锁只读流核对）", BytesEqualFromStream(hold, beforeFailBytes), "bytes=" + beforeFailBytes.Length);

            // 6.2 批量移除标签失败回滚（D 原有 tag-old 应完整保留）
            var errRemoveTag = ui.Errors.Count;
            var removeTagFail = vm.BatchRemoveTagFromSelected(tagOld);
            Check("禁写：BatchRemoveTagFromSelected 返回 0、LastLibraryBatchFailed=true，D 的 tag-old 回滚保留（B 仍空）",
                removeTagFail == 0 && vm.LastLibraryBatchFailed && b.TagIds.Count == 0 && d.TagIds is { Count: 1 } && d.TagIds[0] == "tag-old" &&
                LibIds(vm) == "game-b,game-d" && SelectedIds(vm) == "game-b,game-d" && vm.StatusText.Contains("批量移除标签失败"),
                $"D=[{JoinIds(d)}]; status={vm.StatusText}");
            Check("移除标签失败报错：Ui.Error+1 含“批量移除标签失败”，日志含同文，StatusText 明确失败已恢复/未被覆盖且不假成功",
                ui.Errors.Count == errRemoveTag + 1 && ui.Errors[^1].Contains("批量移除标签失败") && ReadLogs().Contains("批量移除标签失败") &&
                vm.StatusText.Contains("批量移除标签失败") && vm.StatusText.Contains("已恢复") && vm.StatusText.Contains("原有标签") &&
                vm.StatusText.Contains("未被覆盖") && !vm.StatusText.Contains("已从 1 个游戏移除标签"),
                ui.Errors.Count > errRemoveTag ? ui.Errors[^1] : "无新 Ui.Error");
            Check("移除标签失败后磁盘 library.json 字节仍完全一致（经持锁只读流核对）", BytesEqualFromStream(hold, beforeFailBytes), "bytes=" + beforeFailBytes.Length);

            // 6.3 批量隐藏失败回滚
            var errHide = ui.Errors.Count;
            changes.Clear();
            var hideFail = vm.BatchSetHiddenForSelected(true);
            Check("禁写：BatchSetHiddenForSelected(true) 返回 0、LastLibraryBatchFailed=true，B/D.Hidden 回滚为 false、HiddenCount 仍 0",
                hideFail == 0 && vm.LastLibraryBatchFailed && !b.Hidden && !d.Hidden && vm.Library.Games.All(g => !g.Hidden) && vm.HiddenCount == 0 &&
                vm.StatusText.Contains("批量隐藏游戏失败"), $"hidden={b.Hidden},{d.Hidden}; count={vm.HiddenCount}; status={vm.StatusText}");
            Check("隐藏失败回滚：FilteredGames 仍 B,D、未误删任何条目、选择保留 B,D，通知 HiddenCount",
                FilteredIds(vm) == "game-b,game-d" && LibIds(vm) == "game-b,game-d" && SelectedIds(vm) == "game-b,game-d" && vm.SelectedLibraryCount == 2 &&
                changes.Contains(nameof(MainViewModel.HiddenCount)),
                $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
            Check("隐藏失败报错：Ui.Error+1 含“批量隐藏游戏失败”，日志含同文，StatusText 明确未隐藏/已恢复/未被覆盖且无成功文案",
                ui.Errors.Count == errHide + 1 && ui.Errors[^1].Contains("批量隐藏游戏失败") && ReadLogs().Contains("批量隐藏游戏失败") &&
                vm.StatusText.Contains("批量隐藏游戏失败") && vm.StatusText.Contains("已恢复") && vm.StatusText.Contains("未隐藏") &&
                vm.StatusText.Contains("未被覆盖") && !vm.StatusText.Contains("已隐藏选中的"),
                ui.Errors.Count > errHide ? ui.Errors[^1] : "无新 Ui.Error");
            Check("隐藏失败后磁盘 library.json 字节仍完全一致（经持锁只读流核对）", BytesEqualFromStream(hold, beforeFailBytes), "bytes=" + beforeFailBytes.Length);
        }
        Check("第一次独占释放后核对：磁盘 library.json 字节与抢占前完全一致，重读 B,D 均未隐藏、标签未改",
            BytesEqual(beforeFailBytes) && ReadDisk().All(g => !g.Hidden) && JoinIds(ReadDisk().Single(g => g.Id == "game-d")) == "tag-old" &&
            ReadDisk().Single(g => g.Id == "game-b").TagIds.Count == 0, "bytes=" + beforeFailBytes.Length);

        // 6.4 释放独占：解除禁写，先成功隐藏 B,D 建立“已隐藏”前置，再独占测试批量取消隐藏失败回滚
        vm.Refresh();
        Check("释放 library.json 后 Refresh：解除禁写（IsWriteBlocked=false），B,D 仍为库条目；Load 重建 live 对象后旧选择被自动清理",
            !vm.Library.IsWriteBlocked && LibIds(vm) == "game-b,game-d" && FilteredIds(vm) == "game-b,game-d" && vm.SelectedLibraryCount == 0,
            $"filtered={FilteredIds(vm)}; selected={vm.SelectedLibraryCount}; status={vm.StatusText}");
        b = vm.Library.Games.Single(g => g.Id == "game-b");
        d = vm.Library.Games.Single(g => g.Id == "game-d");
        vm.LibraryShowHidden = false;
        Select(vm, b, d);
        var hideForUnhideFail = vm.BatchSetHiddenForSelected(true);
        Check("（恢复写入）先成功隐藏 B,D：返回 2、HiddenCount=2、默认视图消失",
            hideForUnhideFail == 2 && b.Hidden && d.Hidden && vm.HiddenCount == 2 && vm.FilteredGames.Count == 0 && vm.SelectedLibraryCount == 0,
            $"changed={hideForUnhideFail}; filtered={FilteredIds(vm)}");
        var hiddenBytes = File.ReadAllBytes(AppPaths.LibraryFile);
        using (var hold2 = new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            vm.LibraryShowHidden = true;
            vm.Refresh();
            Check("再次独占 + 显示已隐藏：IsWriteBlocked=true，B,D 均可选且都是 Hidden=true（HiddenCount=2）",
                vm.Library.IsWriteBlocked && vm.LibraryShowHidden && FilteredIds(vm) == "game-b,game-d" && b.Hidden && d.Hidden && vm.HiddenCount == 2,
                vm.Library.LastLoadError ?? "");
            Select(vm, b, d);
            var errUnhide = ui.Errors.Count;
            var unhideFail = vm.BatchSetHiddenForSelected(false);
            Check("禁写：BatchSetHiddenForSelected(false) 返回 0、LastLibraryBatchFailed=true，B/D.Hidden 回滚为 true、HiddenCount 仍 2；列表/选择不变",
                unhideFail == 0 && vm.LastLibraryBatchFailed && b.Hidden && d.Hidden && vm.Library.Games.All(g => g.Hidden) && vm.HiddenCount == 2 &&
                FilteredIds(vm) == "game-b,game-d" && SelectedIds(vm) == "game-b,game-d" && vm.SelectedLibraryCount == 2,
                $"hidden={b.Hidden},{d.Hidden}; count={vm.HiddenCount}; status={vm.StatusText}");
            Check("取消隐藏失败报错：Ui.Error+1 含“批量取消隐藏游戏失败”，日志含同文，StatusText 明确恢复为已隐藏/未被覆盖且无成功文案",
                ui.Errors.Count == errUnhide + 1 && ui.Errors[^1].Contains("批量取消隐藏游戏失败") && ReadLogs().Contains("批量取消隐藏游戏失败") &&
                vm.StatusText.Contains("批量取消隐藏游戏失败") && vm.StatusText.Contains("已恢复") && vm.StatusText.Contains("已隐藏") &&
                vm.StatusText.Contains("未被覆盖") && !vm.StatusText.Contains("已取消隐藏选中的"),
                ui.Errors.Count > errUnhide ? ui.Errors[^1] : "无新 Ui.Error");
            Check("取消隐藏失败后磁盘 library.json 字节仍与失败前完全一致（经持锁只读流核对）",
                BytesEqualFromStream(hold2, hiddenBytes), "bytes=" + hiddenBytes.Length);
        }
        Check("取消隐藏失败独占释放后核对：磁盘字节仍与隐藏成功后的基线一致，重读两项仍 Hidden=true",
            BytesEqual(hiddenBytes) && ReadDisk().All(g => g.Hidden), "bytes=" + hiddenBytes.Length);

        vm.Refresh();
        Check("取消隐藏失败独占释放后 Refresh：解除禁写，仍显示 B,D；Load 重建 live 对象后旧选择被自动清理（不保留旧对象引用）",
            !vm.Library.IsWriteBlocked && FilteredIds(vm) == "game-b,game-d" && vm.SelectedLibraryCount == 0,
            $"filtered={FilteredIds(vm)}; selected={SelectedIds(vm)}");
        b = vm.Library.Games.Single(g => g.Id == "game-b");
        d = vm.Library.Games.Single(g => g.Id == "game-d");
        Select(vm, b, d);
        var unhideAfterRelease = vm.BatchSetHiddenForSelected(false);
        Check("恢复写入后重试取消隐藏 B,D：成功返回 2、HiddenCount=0、选择保留（ShowHidden=true）",
            unhideAfterRelease == 2 && !b.Hidden && !d.Hidden && vm.HiddenCount == 0 && vm.FilteredGames.Count == 2 && vm.SelectedLibraryCount == 2,
            $"changed={unhideAfterRelease}; hidden={vm.HiddenCount}; selected={vm.SelectedLibraryCount}");
        vm.LibraryShowHidden = false;
        Check("关闭显示已隐藏：B,D 仍可见（均已取消隐藏），选择保留", FilteredIds(vm) == "game-b,game-d" && vm.SelectedLibraryCount == 2, FilteredIds(vm));

        // 6.5 批量移除失败回滚
        vm.SelectedGame = d;
        var bytesBeforeRemoveFail = File.ReadAllBytes(AppPaths.LibraryFile);
        using (var hold3 = new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            vm.Refresh();
            Select(vm, b, d);
            Check("第三次独占 + Refresh：禁写、SelectedGame=D、选择 B,D 共 2 个", vm.Library.IsWriteBlocked && vm.SelectedGame?.Id == "game-d" && SelectedIds(vm) == "game-b,game-d",
                vm.Library.LastLoadError ?? "");
            var errRemove = ui.Errors.Count;
            var removeFail = vm.BatchRemoveSelectedFromLibrary();
            Check("禁写：BatchRemoveSelectedFromLibrary 返回 0、LastLibraryBatchFailed=true；Library.Games/Games/FilteredGames 恢复 B,D 原顺序与原对象引用",
                removeFail == 0 && vm.LastLibraryBatchFailed && LibIds(vm) == "game-b,game-d" && Ids(vm.Games) == "game-b,game-d" && FilteredIds(vm) == "game-b,game-d" &&
                vm.Library.Games.Count == 2 && ReferenceEquals(vm.Library.Games[0], b) && ReferenceEquals(vm.Library.Games[1], d) &&
                ReferenceEquals(vm.Games[0], b) && ReferenceEquals(vm.Games[1], d) && vm.SelectedLibraryCount == 2 && SelectedIds(vm) == "game-b,game-d" &&
                vm.SelectedGame?.Id == "game-d" && vm.StatusText.Contains("批量从游戏库移除失败"),
                $"lib={LibIds(vm)}; games={Ids(vm.Games)}; selected={SelectedIds(vm)}; current={vm.SelectedGame?.Id}; status={vm.StatusText}");
            Check("移除失败报错：Ui.Error+1 含“批量从游戏库移除失败”，日志含同文，StatusText 明确已恢复/未被覆盖/文件项目备份未改动且无成功文案",
                ui.Errors.Count == errRemove + 1 && ui.Errors[^1].Contains("批量从游戏库移除失败") && ReadLogs().Contains("批量从游戏库移除失败") &&
                vm.StatusText.Contains("批量从游戏库移除失败") && vm.StatusText.Contains("已恢复") && vm.StatusText.Contains("未被覆盖") &&
                vm.StatusText.Contains("游戏文件、翻译项目与备份未改动") && !vm.StatusText.Contains("已从游戏库移除选中的"),
                ui.Errors.Count > errRemove ? ui.Errors[^1] : "无新 Ui.Error");
            Check("移除失败后：选中/当前游戏/计数/Favorite/Hidden/TagIds 均保持原样（B []、D [tag-old]），GameCountText 仍共 2 个游戏",
                vm.SelectedLibraryCount == 2 && vm.SelectedGame?.Id == "game-d" && vm.GameCountText == "共 2 个游戏" &&
                vm.FavoriteCount == 1 && vm.HiddenCount == 0 && JoinIds(b) == "" && JoinIds(d) == "tag-old" && b.Favorite && !d.Hidden,
                $"count={vm.SelectedLibraryCount}; current={vm.SelectedGame?.Id}; B=[{JoinIds(b)}]; D=[{JoinIds(d)}]");
            Check("移除失败后磁盘 library.json 字节与失败前完全一致（经持锁只读流核对）",
                BytesEqualFromStream(hold3, bytesBeforeRemoveFail), "bytes=" + bytesBeforeRemoveFail.Length);
            Check("移除失败后所有游戏文件/翻译项目/备份/tags.json 原样存在且字节未变，Confirm 仍为 0",
                TrackedAllUnchanged(out var tr6) && _confirmCalls == 0, tr6);
        }
        Check("移除失败独占释放后核对：磁盘 library.json 字节仍与失败前一致，重读仍含 B,D",
            BytesEqual(bytesBeforeRemoveFail) && DiskIds(ReadDisk()) == "game-b,game-d", "bytes=" + bytesBeforeRemoveFail.Length);

        // 6.6 恢复写入后重试成功，证明失败未污染后续操作
        vm.Refresh();
        Check("移除失败独占释放后 Refresh：解除禁写，B,D 可见；Load 重建 live 对象后旧选择被自动清理",
            !vm.Library.IsWriteBlocked && FilteredIds(vm) == "game-b,game-d" && vm.SelectedLibraryCount == 0,
            $"filtered={FilteredIds(vm)}; selected={vm.SelectedLibraryCount}");
        b = vm.Library.Games.Single(g => g.Id == "game-b");
        d = vm.Library.Games.Single(g => g.Id == "game-d");
        Select(vm, b, d);
        var errsRecovery = ui.Errors.Count;
        var recoverAdd = vm.BatchAddTagToSelected(tagRecover);
        Check("恢复后重试批量加标签成功：返回 2、LastLibraryBatchFailed=false、无新 Ui.Error、状态为成功文案",
            recoverAdd == 2 && !vm.LastLibraryBatchFailed && ui.Errors.Count == errsRecovery &&
            b.TagIds.SequenceEqual(new[] { "tag-recover" }) && d.TagIds.SequenceEqual(new[] { "tag-old", "tag-recover" }) &&
            vm.StatusText.Contains("已为 2 个游戏添加标签「恢复测试」"), $"status={vm.StatusText}; B=[{JoinIds(b)}]; D=[{JoinIds(d)}]");
        var diskRecover = ReadDisk();
        Check("恢复后的标签已落盘：disk B=[tag-recover]、D=[tag-old,tag-recover]",
            JoinIds(diskRecover.Single(x => x.Id == "game-b")) == "tag-recover" && JoinIds(diskRecover.Single(x => x.Id == "game-d")) == "tag-old,tag-recover",
            DiskIds(diskRecover));
        var recoverRemove = vm.BatchRemoveTagFromSelected(tagRecover);
        Check("恢复后重试批量移除恢复标签成功：返回 2、B=[]、D=[tag-old]，无新错误并落盘",
            recoverRemove == 2 && b.TagIds.Count == 0 && d.TagIds.SequenceEqual(new[] { "tag-old" }) && ui.Errors.Count == errsRecovery &&
            JoinIds(ReadDisk().Single(x => x.Id == "game-d")) == "tag-old", $"B=[{JoinIds(b)}]; D=[{JoinIds(d)}]");
        var recoverHide = vm.BatchSetHiddenForSelected(true);
        Check("恢复后重试批量隐藏成功：返回 2、HiddenCount=2、默认视图清空、选择自动清空",
            recoverHide == 2 && b.Hidden && d.Hidden && vm.HiddenCount == 2 && FilteredIds(vm) == "" && vm.SelectedLibraryCount == 0 && ui.Errors.Count == errsRecovery,
            $"hidden={vm.HiddenCount}; filtered={FilteredIds(vm)}; selected={vm.SelectedLibraryCount}");
        vm.LibraryShowHidden = true;
        Select(vm, b, d);
        var recoverUnhide = vm.BatchSetHiddenForSelected(false);
        Check("恢复后重试取消隐藏成功：返回 2、HiddenCount=0、B,D 可见且仍选中",
            recoverUnhide == 2 && !b.Hidden && !d.Hidden && vm.HiddenCount == 0 && vm.FilteredGames.Count == 2 && vm.SelectedLibraryCount == 2 && ui.Errors.Count == errsRecovery,
            $"hidden={vm.HiddenCount}; selected={vm.SelectedLibraryCount}");
        vm.LibraryShowHidden = false;

        // ───────────────────────── 7. 移除剩余条目 + 空库安全 + 最终持久化/文件保全 ─────────────────────────
        Section("7. 恢复后移除剩余 B,D → 空库安全；最终持久化与全部追踪文件保全");
        vm.SelectedGame = d;
        var finalRemove = vm.BatchRemoveSelectedFromLibrary();
        Check("恢复后批量移除剩余 B,D：返回 2、SelectedGame 清空、Library/Games/FilteredGames 全空、选择清空",
            finalRemove == 2 && vm.Library.Games.Count == 0 && vm.Games.Count == 0 && vm.FilteredGames.Count == 0 && vm.SelectedGame is null &&
            vm.SelectedLibraryCount == 0 && !vm.HasLibrarySelection && vm.HiddenCount == 0 && vm.FavoriteCount == 0 && vm.GameCountText == "共 0 个游戏",
            $"removed={finalRemove}; lib={LibIds(vm)}; games={Ids(vm.Games)}; filtered={FilteredIds(vm)}");
        Check("空库状态安全：LibraryEmptyHint 非空、无新的 Ui.Error/Info、Confirm 仍 0、成功文案含保留项目/文件语义",
            vm.LibraryEmptyHint.Length > 0 && ui.Errors.Count == errsRecovery && _infoCalls == 0 && _confirmCalls == 0 &&
            vm.StatusText.Contains("已从游戏库移除选中的 2 个游戏") && vm.StatusText.Contains("均保留"), vm.StatusText);
        var bytesEmptyLib = File.ReadAllBytes(AppPaths.LibraryFile);
        Check("空库：批量标签/隐藏/移除/全选全部安全返回 0/空，不写盘、不报错",
            vm.BatchAddTagToSelected(tagRpg) == 0 && vm.BatchRemoveTagFromSelected(tagRpg) == 0 && vm.BatchSetHiddenForSelected(true) == 0 &&
            vm.BatchSetHiddenForSelected(false) == 0 && vm.BatchRemoveSelectedFromLibrary() == 0 && vm.SelectAllFilteredLibrary() == 0 &&
            vm.FilteredGames.Count == 0 && vm.SelectedLibraryCount == 0 && ui.Errors.Count == errsRecovery && BytesEqual(bytesEmptyLib),
            $"status={vm.StatusText}; errors={ui.Errors.Count - errsRecovery}");
        Check("空库：ToggleLibrarySelection 旧对象/游离对象返回 false，不产生选择", !vm.ToggleLibrarySelection(b) && !vm.ToggleLibrarySelection(new GameEntry { Id = "game-ghost" }) && vm.SelectedLibraryCount == 0,
            SelectedIds(vm));
        var diskFinal = ReadDisk();
        var reloadFinal = new LibraryStore();
        reloadFinal.Load();
        var uiFinal = new TestUi();
        var vmFinal = new MainViewModel(uiFinal);
        Check("最终落盘 library.json = [] 且新 LibraryStore.Load / 新 VM 为空库；新 VM 默认非多选、0 选择、无错误",
            diskFinal.Count == 0 && reloadFinal.Games.Count == 0 && vmFinal.Games.Count == 0 && vmFinal.FilteredGames.Count == 0 &&
            !vmFinal.LibraryMultiSelectMode && vmFinal.SelectedLibraryCount == 0 && vmFinal.SelectedLibraryGames.Count == 0 && uiFinal.Errors.Count == 0,
            $"disk={diskFinal.Count}; newVmGames={vmFinal.Games.Count}; errors={uiFinal.Errors.Count}");
        Check("★ 最终：全部 5 个游戏的 exe/data、翻译项目、备份（字节+存在）、tags.json 定义均与初始完全一致（只删了库条目）",
            TrackedAllUnchanged(out var trFinal) && _confirmCalls == 0 && ReadTags().Count == 3, trFinal);
        Check("全程 Ui.Error 总数=5（6.1 加标签、6.2 删标签、6.3 隐藏、6.4 取消隐藏、6.5 移除各 1 次），无多余弹错",
            ui.Errors.Count == 5, $"errors={ui.Errors.Count}: " + string.Join(" || ", ui.Errors.Select(x => x.Length > 70 ? x[..70] : x)));

        // ───────────────────────── 8. 静态源码边界检查 ─────────────────────────
        Section("8. 静态检查：partial 后端仅通过 TrySaveLibrary 保存、无删除/确认框调用；MainViewModel.cs 仅 1 行钩子");
        var repo = FindRepoRoot();
        if (repo is null) Check("找到仓库根做静态检查", false, "未找到 src/GTBox.App/Views/ConstructivistShellWindow.xaml");
        else
        {
            var batchSource = File.ReadAllText(Path.Combine(repo, "src", "GTBox.App", "MainViewModel.LibraryBatch.cs"));
            var mainSource = File.ReadAllText(Path.Combine(repo, "src", "GTBox.App", "MainViewModel.cs"));
            var hookCount = CountOccurrences(mainSource, "RefreshLibrarySelectionVisibility(); // P0-3");
            Check("新 partial 存在且声明为 public sealed partial class MainViewModel", batchSource.Contains("public sealed partial class MainViewModel"), "partial");
            Check("公开 API 签名齐全（LibraryTag 适配实际模型）",
                batchSource.Contains("public bool LibraryMultiSelectMode") && batchSource.Contains("public int SelectedLibraryCount") &&
                batchSource.Contains("public bool HasLibrarySelection") && batchSource.Contains("public ObservableCollection<GameEntry> SelectedLibraryGames") &&
                batchSource.Contains("public void SetLibraryMultiSelectMode(bool enabled)") && batchSource.Contains("public bool ToggleLibrarySelection(GameEntry? game)") &&
                batchSource.Contains("public int SelectAllFilteredLibrary()") && batchSource.Contains("public void ClearLibrarySelection()") &&
                batchSource.Contains("public bool IsLibrarySelected(GameEntry? game)") && batchSource.Contains("public int BatchAddTagToSelected(LibraryTag? tag)") &&
                batchSource.Contains("public int BatchRemoveTagFromSelected(LibraryTag? tag)") && batchSource.Contains("public int BatchSetHiddenForSelected(bool hidden)") &&
                batchSource.Contains("public int BatchRemoveSelectedFromLibrary()"), "signatures");
            Check("批量后端只调用 TrySaveLibrary（无 Library.Save / TryRemove 直接写盘）：4 个动作常量 + 每个批量方法恰一次 TrySaveLibrary",
                !batchSource.Contains("Library.Save(") && !batchSource.Contains("Library.TryRemove(") &&
                CountOccurrences(batchSource, "saved = TrySaveLibrary(") == 4 && CountOccurrences(batchSource, "TrySaveLibrary(") >= 4,
                "TrySaveLibrary save sites=" + CountOccurrences(batchSource, "saved = TrySaveLibrary("));
            Check("批量后端无任何文件/目录删除、无 File.Write/Delete、无直接 tags.json/项目/备份访问、无 Ui.Confirm 弹窗",
                !batchSource.Contains("File.") && !batchSource.Contains("Directory.") && !batchSource.Contains("Ui.Confirm(") && !batchSource.Contains("Ui.Error(") &&
                !batchSource.Contains("LibraryTagCoordinator") && !batchSource.Contains("QueueStore"), "no destructive IO");
            Check("MainViewModel.cs 只增加 1 行 P0-3 钩子（RefreshLibrarySelectionVisibility 调用恰 1 次）", hookCount == 1, "hookCount=" + hookCount);
        }
    }

    // ───────────────────────── 辅助 ─────────────────────────
    private static void TrackFile(string path)
    {
        TrackedFiles.Add(path);
        TrackedBytes[path] = File.ReadAllBytes(path);
    }

    private static bool TrackedAllUnchanged(out string detail)
    {
        foreach (var kv in TrackedBytes)
        {
            if (!File.Exists(kv.Key)) { detail = "缺失文件：" + kv.Key; return false; }
            var current = File.ReadAllBytes(kv.Key);
            if (!current.AsSpan().SequenceEqual(kv.Value))
            {
                detail = $"字节变化：{Path.GetFileName(kv.Key)} before={kv.Value.Length} after={current.Length}";
                return false;
            }
        }
        detail = $"{TrackedBytes.Count} 个游戏/项目/备份/tags 文件存在且字节一致（共 {TrackedBytes.Sum(kv => (long)kv.Value.Length)} 字节）";
        return true;
    }

    private static void Select(MainViewModel vm, params GameEntry[] games)
    {
        vm.ClearLibrarySelection();
        foreach (var g in games) vm.ToggleLibrarySelection(g);
    }

    private static string JoinIds(GameEntry g) => g.TagIds is null ? "<null>" : string.Join(",", g.TagIds);

    private static string LibIds(MainViewModel vm) => string.Join(",", vm.Library.Games.Select(g => g.Id));
    private static string Ids(IEnumerable<GameEntry> games) => string.Join(",", games.Select(g => g.Id));
    private static string FilteredIds(MainViewModel vm) => Ids(vm.FilteredGames);
    private static string SelectedIds(MainViewModel vm) => Ids(vm.SelectedLibraryGames);

    private static bool PathsEqual(string a, string b) => string.Equals(Path.GetFullPath(a).TrimEnd('\\', '/'), Path.GetFullPath(b).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);

    private static bool BytesEqual(byte[] expected)
        => File.Exists(AppPaths.LibraryFile) && File.ReadAllBytes(AppPaths.LibraryFile).AsSpan().SequenceEqual(expected);

    private static bool BytesEqualFromStream(FileStream stream, byte[] expected)
    {
        try
        {
            stream.Position = 0;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            stream.Position = 0;
            return ms.ToArray().AsSpan().SequenceEqual(expected);
        }
        catch { return false; }
    }

    private static bool BytesEqualFile(string path, byte[] expected)
        => File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(expected);

    private static List<GameEntry> ReadDisk()
    {
        var raw = File.ReadAllText(AppPaths.LibraryFile, Encoding.UTF8);
        return JsonSerializer.Deserialize<List<GameEntry>>(raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<GameEntry>();
    }

    private static string DiskIds(List<GameEntry> list) => string.Join(",", list.Select(g => g.Id));

    private static List<LibraryTag> ReadTags()
    {
        var raw = File.ReadAllText(AppPaths.TagsFile, Encoding.UTF8);
        return JsonSerializer.Deserialize<List<LibraryTag>>(raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<LibraryTag>();
    }

    private static string ReadLogs()
    {
        if (!Directory.Exists(AppPaths.LogsDir)) return "";
        var sb = new StringBuilder();
        foreach (var f in Directory.EnumerateFiles(AppPaths.LogsDir, "*.log"))
        {
            try { sb.AppendLine(File.ReadAllText(f, Encoding.UTF8)); } catch { }
        }
        return sb.ToString();
    }

    private static int CountOccurrences(string text, string needle)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(needle, index, StringComparison.Ordinal)) >= 0) { count++; index += needle.Length; }
        return count;
    }

    private static void Section(string name)
    {
        if (Report.Length > 0) Report.AppendLine();
        Report.AppendLine("— " + name + " —");
    }

    private static void Check(string name, bool ok, string detail = "")
    {
        detail = (detail ?? "").Replace("\r", " ").Replace("\n", " ");
        if (detail.Length > 420) detail = detail[..420] + "…";
        if (ok) _pass++;
        else { _fail++; Failures.Add(name + (detail.Length > 0 ? " :: " + detail : "")); }
        Report.AppendLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? "  [" + detail + "]" : ""));
    }

    private static void WriteUtf8(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, Utf8NoBom);
    }

    private static string? FindRepoRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml"))) return dir.FullName;
                dir = dir.Parent;
            }
        }
        return null;
    }
}
