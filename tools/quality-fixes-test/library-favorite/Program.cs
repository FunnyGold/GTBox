using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.LibraryFavoriteTest;

/// <summary>
/// 游戏库收藏 Release harness（隔离临时数据目录，不触碰真实用户数据）：
/// 覆盖旧库默认值、收藏/取消收藏持久化与重启、收藏优先排序、搜索兼容、同 LastLaunchAt 的 Title 次序、
/// 两种保存失败（读阻塞禁写 / 锁文件超时）下的回滚与 Ui.Error/日志/磁盘字节不变，以及 XAML/代码静态检查。
/// 不启动 Shell 窗口，不做真实 UI 点击（由主代理后续统一构建/UIA 验证）。
/// </summary>
internal static class Program
{
    private static int _pass, _fail;
    private static readonly StringBuilder Report = new();
    private static readonly List<string> Failures = new();
    private static string _root = "";
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private sealed class TestUi : IUiService
    {
        public List<string> Errors { get; } = new();
        public List<string> Infos { get; } = new();
        public string? PickFile(string filter, string title) => null;
        public string? PickFolder(string title) => null;
        public string? SaveFile(string filter, string defaultName, string title) => null;
        public bool Confirm(string message, string title = "确认") => false;
        public void Info(string message) => Infos.Add(message);
        public void Error(string message) => Errors.Add(message);
        public void OpenFolder(string path) { }
        public void OpenUrl(string url) { }
    }

    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        _root = Path.Combine(Path.GetTempPath(), "gtbox-library-favorite-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_root);
        Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", _root);
        AppPaths.Initialize(_root);
        // 隔离测试不跑启动补封面/自动更新，避免后台任务触碰隔离数据或网络。
        WriteUtf8(AppPaths.SettingsFile, "{\"AutoCoverOnLaunch\":false,\"UpdateAutoCheck\":false}");

        Report.AppendLine("游戏库收藏功能 Release harness  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        Report.AppendLine("隔离数据目录：" + AppPaths.DataDir);
        Report.AppendLine("（GTBOX_DATA_DIR 指向此次临时目录；不读写真实 GTBox 数据、不访问网络、不启动游戏。）");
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
            if (repo is not null) WriteUtf8(Path.Combine(repo, "tools", "quality-fixes-test", "library-favorite", "results.txt"), text);
        }
        catch { }
        return _fail == 0 ? 0 : 1;
    }

    private static void RunAll()
    {
        var gamesDir = Path.Combine(_root, "games");
        GameEntry Seed(string id, string title, long launch)
        {
            var dir = Path.Combine(gamesDir, id);
            Directory.CreateDirectory(dir);
            return new GameEntry
            {
                Id = id, Title = title, EngineId = "generic", EngineName = "通用文本",
                RootDir = dir, ExePath = Path.Combine(dir, "game.exe"), AddedAt = launch, LastLaunchAt = launch
            };
        }

        var omega = Seed("favorite-omega", "Omega", 3000);
        var delta = Seed("favorite-delta", "Delta", 2000);
        var kilo = Seed("favorite-kilo", "Kilo", 1000);
        // 模拟 1.87.12 之前的旧库：JSON 中没有 Favorite 字段，加载后应默认 false。
        var seedJson = JsonSerializer.Serialize(new List<GameEntry> { omega, delta, kilo }, Json).Replace("\"Favorite\": false,", "");
        WriteUtf8(AppPaths.LibraryFile, seedJson);

        Section("0. 旧库默认 Favorite=false 与既有排序");
        Check("预置旧库 JSON 不含 Favorite 字段", !seedJson.Contains("\"Favorite\""), seedJson.Length + " chars");
        var ui1 = new TestUi();
        var vm1 = new MainViewModel(ui1);
        Check("加载后 3 个游戏、全部 Favorite=false（Games 与 Library 都是）",
            vm1.Library.Games.Count == 3 && vm1.Games.Count == 3 && vm1.Library.Games.All(g => !g.Favorite) && vm1.Games.All(g => !g.Favorite),
            OrderLabel(vm1.Games));
        Check("初始顺序保持 LastLaunchAt 降序 Omega>Delta>Kilo", OrderLabel(vm1.FilteredGames) == "Omega,Delta,Kilo", OrderLabel(vm1.FilteredGames));
        Check("FavoriteCount 初始为 0", vm1.FavoriteCount == 0, vm1.FavoriteCount.ToString());

        Section("1. 收藏切换与持久化 / 重启仍生效");
        var delta1 = vm1.Library.Games.Single(g => g.Id == "favorite-delta");
        var okOn = vm1.ToggleFavorite(delta1);
        Check("ToggleFavorite 收藏返回 true", okOn, vm1.StatusText);
        Check("Library.Games 中对象 Favorite=true", delta1.Favorite && vm1.Library.Games.Single(g => g.Id == delta1.Id).Favorite, delta1.Favorite.ToString());
        Check("Games/FilteredGames 持同一对象引用且 Favorite=true、FavoriteCount=1",
            ReferenceEquals(vm1.Games.Single(g => g.Id == delta1.Id), delta1) &&
            ReferenceEquals(vm1.FilteredGames.Single(g => g.Id == delta1.Id), delta1) &&
            vm1.Games.Single(g => g.Id == delta1.Id).Favorite && vm1.FilteredGames.Single(g => g.Id == delta1.Id).Favorite &&
            vm1.FavoriteCount == 1, "FavoriteCount=" + vm1.FavoriteCount);
        Check("收藏后 FilteredGames：收藏优先，未收藏 Omega(3000),Kilo(1000) 保持原顺序", OrderLabel(vm1.FilteredGames) == "Delta,Omega,Kilo", OrderLabel(vm1.FilteredGames));
        var disk1 = ReadDisk();
        Check("library.json 已写入 Favorite=true（仅 Delta，其余 false）",
            disk1.Single(g => g.Id == delta1.Id).Favorite && disk1.Count(g => g.Favorite) == 1,
            string.Join(",", disk1.Select(g => g.Title + "=" + g.Favorite)));
        var reload1 = new LibraryStore();
        reload1.Load();
        Check("新 LibraryStore.Load(library.json) 后仍 Favorite=true", reload1.Games.Single(g => g.Id == delta1.Id).Favorite, reload1.Games.Single(g => g.Id == delta1.Id).Favorite.ToString());
        var ui2 = new TestUi();
        var vm2 = new MainViewModel(ui2);
        Check("重启（新 VM）仍已收藏且 Delta 置顶", vm2.FilteredGames[0].Id == delta1.Id && vm2.FilteredGames[0].Favorite && OrderLabel(vm2.FilteredGames) == "Delta,Omega,Kilo", OrderLabel(vm2.FilteredGames));

        Section("2. 再次切换取消收藏与持久化");
        var delta2 = vm2.FilteredGames.Single(g => g.Id == delta1.Id);
        var okOff = vm2.ToggleFavorite(delta2);
        Check("再次 ToggleFavorite 取消收藏返回 true", okOff, vm2.StatusText);
        Check("Favorite 回到 false，排序恢复 Omega,Delta,Kilo",
            !delta2.Favorite && !vm2.Library.Games.Single(g => g.Id == delta1.Id).Favorite && OrderLabel(vm2.FilteredGames) == "Omega,Delta,Kilo",
            OrderLabel(vm2.FilteredGames));
        var disk2 = ReadDisk();
        Check("library.json 已持久化 Favorite=false", disk2.All(g => !g.Favorite), string.Join(",", disk2.Select(g => g.Title + "=" + g.Favorite)));
        var reload2 = new LibraryStore();
        reload2.Load();
        Check("新 LibraryStore.Load 后仍全部 Favorite=false", reload2.Games.All(g => !g.Favorite), OrderLabel(reload2.Games));
        var ui3 = new TestUi();
        var vm3 = new MainViewModel(ui3);
        Check("重启后 Favorite=false 且原排序 Omega,Delta,Kilo 恢复", vm3.FilteredGames.All(g => !g.Favorite) && OrderLabel(vm3.FilteredGames) == "Omega,Delta,Kilo", OrderLabel(vm3.FilteredGames));

        Section("3. 收藏优先排序与搜索兼容（vm3）");
        var delta3 = vm3.Library.Games.Single(g => g.Id == "favorite-delta");
        var kilo3 = vm3.Library.Games.Single(g => g.Id == "favorite-kilo");
        Check("收藏 Delta 成功 → Delta,Omega,Kilo", vm3.ToggleFavorite(delta3) && OrderLabel(vm3.FilteredGames) == "Delta,Omega,Kilo", OrderLabel(vm3.FilteredGames));
        vm3.SearchText = "l";
        Check("搜索 l：命中 Delta,Kilo，收藏 Delta 在前", OrderLabel(vm3.FilteredGames) == "Delta,Kilo" && vm3.FilteredGames.All(g => g.Title.Contains('l')), OrderLabel(vm3.FilteredGames));
        vm3.SearchText = "o";
        Check("搜索 o：命中 Omega,Kilo，未收藏保持 3000>1000", OrderLabel(vm3.FilteredGames) == "Omega,Kilo", OrderLabel(vm3.FilteredGames));
        vm3.SearchText = "ta";
        Check("搜索 ta：只命中收藏 Delta", OrderLabel(vm3.FilteredGames) == "Delta", OrderLabel(vm3.FilteredGames));
        vm3.SearchText = "不存在的游戏";
        Check("搜索无结果时 FilteredGames 为空", vm3.FilteredGames.Count == 0, vm3.FilteredGames.Count.ToString());
        vm3.SearchText = "";
        Check("清空搜索恢复收藏优先全序 Delta,Omega,Kilo", OrderLabel(vm3.FilteredGames) == "Delta,Omega,Kilo", OrderLabel(vm3.FilteredGames));
        vm3.SearchText = "o";
        Check("搜索状态下收藏 Kilo 成功", vm3.ToggleFavorite(kilo3), vm3.StatusText);
        Check("搜索 o 下收藏 Kilo 后排到命中集最前：Kilo,Omega", OrderLabel(vm3.FilteredGames) == "Kilo,Omega", OrderLabel(vm3.FilteredGames));
        vm3.SearchText = "";
        Check("收藏组内仍按 LastLaunchAt 降序（Delta 2000 > Kilo 1000）→ Delta,Kilo,Omega", OrderLabel(vm3.FilteredGames) == "Delta,Kilo,Omega", OrderLabel(vm3.FilteredGames));
        Check("取消收藏 Delta 成功", vm3.ToggleFavorite(delta3), vm3.StatusText);
        Check("仅 Kilo 收藏：Kilo 置顶，未收藏 Omega>Delta 保持 → Kilo,Omega,Delta", OrderLabel(vm3.FilteredGames) == "Kilo,Omega,Delta", OrderLabel(vm3.FilteredGames));
        Check("取消收藏 Kilo 成功回到原序 Omega,Delta,Kilo，全部未收藏",
            vm3.ToggleFavorite(kilo3) && OrderLabel(vm3.FilteredGames) == "Omega,Delta,Kilo" && vm3.FilteredGames.All(g => !g.Favorite),
            OrderLabel(vm3.FilteredGames));

        Section("4. 同 LastLaunchAt 时保持 Title 升序");
        var alpha = Seed("favorite-alpha", "Alpha", 1500);
        var bravo = Seed("favorite-bravo", "Bravo", 1500);
        vm3.Library.AddOrUpdate(alpha);
        vm3.Library.AddOrUpdate(bravo);
        vm3.Refresh();
        Check("全未收藏：Omega(3000),Delta(2000),Alpha/Bravo(1500 同毫秒按 Title 升序),Kilo(1000)",
            OrderLabel(vm3.FilteredGames) == "Omega,Delta,Alpha,Bravo,Kilo", OrderLabel(vm3.FilteredGames));
        var bravo3 = vm3.Library.Games.Single(g => g.Id == "favorite-bravo");
        Check("收藏 Bravo 成功", vm3.ToggleFavorite(bravo3), vm3.StatusText);
        Check("收藏 Bravo 置顶；未收藏仍 Omega,Delta,Alpha,Kilo（Alpha 仍在 Bravo 留下的原位之前）",
            OrderLabel(vm3.FilteredGames) == "Bravo,Omega,Delta,Alpha,Kilo", OrderLabel(vm3.FilteredGames));
        Check("取消 Bravo 收藏恢复原序 Omega,Delta,Alpha,Bravo,Kilo",
            vm3.ToggleFavorite(bravo3) && OrderLabel(vm3.FilteredGames) == "Omega,Delta,Alpha,Bravo,Kilo", OrderLabel(vm3.FilteredGames));

        Section("5. 保存失败回滚（一）：独占原库使 Refresh 后 Library 禁写，Toggle 走 StorageWriteException 分支");
        var deltaLive = vm3.Library.Games.Single(g => g.Id == "favorite-delta");
        var beforeOrder5 = OrderLabel(vm3.FilteredGames);
        var beforeBytes5 = File.ReadAllBytes(AppPaths.LibraryFile);
        int errBefore5 = ui3.Errors.Count;
        using (var hold = new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            vm3.Refresh();
            Check("独占打开 library.json 后 Refresh：Library.IsWriteBlocked=true", vm3.Library.IsWriteBlocked, vm3.Library.LastLoadError ?? "");
            Check("禁写状态仍保留内存中的 5 个游戏与原顺序", OrderLabel(vm3.FilteredGames) == beforeOrder5 && vm3.FilteredGames.Count == 5, OrderLabel(vm3.FilteredGames));
            var toggled = vm3.ToggleFavorite(deltaLive);
            Check("禁写时 ToggleFavorite 返回 false（不假成功）", !toggled, vm3.StatusText);
            Check("Favorite 已回滚为 false（Library/Games/FilteredGames 三处）",
                !deltaLive.Favorite && !vm3.Library.Games.Single(g => g.Id == deltaLive.Id).Favorite && !vm3.FilteredGames.Single(g => g.Id == deltaLive.Id).Favorite,
                deltaLive.Favorite.ToString());
            Check("失败后可见顺序不变", OrderLabel(vm3.FilteredGames) == beforeOrder5, OrderLabel(vm3.FilteredGames));
            Check("Ui.Error 收到一次“保存收藏状态失败”", ui3.Errors.Count == errBefore5 + 1 && ui3.Errors[^1].Contains("保存收藏状态失败"), ui3.Errors.Count > errBefore5 ? ui3.Errors[^1] : "无新错误");
            Check("StatusText 明确告知未保存/已恢复，不出现成功文案", vm3.StatusText.Contains("未保存") && vm3.StatusText.Contains("未改变") && !vm3.StatusText.Contains("已收藏《"), vm3.StatusText);
            var logText5 = ReadLogs();
            Check("日志记录 ERROR 保存收藏状态失败", logText5.Contains("ERROR") && logText5.Contains("保存收藏状态失败"), "logs=" + Directory.GetFiles(AppPaths.LogsDir).Length);
        }
        Check("失败后磁盘 library.json 字节与点击前完全一致", beforeBytes5.AsSpan().SequenceEqual(File.ReadAllBytes(AppPaths.LibraryFile)), "bytes=" + beforeBytes5.Length);
        var reload5 = new LibraryStore();
        reload5.Load();
        Check("重读磁盘仍全部未收藏", reload5.Games.All(g => !g.Favorite), string.Join(",", reload5.Games.Select(g => g.Title + "=" + g.Favorite)));
        vm3.Refresh();
        Check("释放文件后 Refresh 解除禁写", !vm3.Library.IsWriteBlocked, vm3.StatusText);

        Section("6. 保存失败回滚（二）：独占 library.json.lock → Library.Save 等待 8 秒超时（真实写锁失败）");
        var delta6 = vm3.Library.Games.Single(g => g.Id == "favorite-delta");
        var beforeOrder6 = OrderLabel(vm3.FilteredGames);
        var beforeBytes6 = File.ReadAllBytes(AppPaths.LibraryFile);
        int errBefore6 = ui3.Errors.Count;
        var lockPath = AppPaths.LibraryFile + ".lock";
        var sw = Stopwatch.StartNew();
        using (var holdLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.Read, FileShare.None))
        {
            var toggled = vm3.ToggleFavorite(delta6);
            sw.Stop();
            Check("锁文件被占用时 ToggleFavorite 返回 false", !toggled, $"elapsed={sw.ElapsedMilliseconds}ms");
            Check("Library.Save 实际等待跨进程锁超时并记录 LastSaveError",
                sw.ElapsedMilliseconds >= 7000 && vm3.Library.LastSaveError is not null && vm3.Library.LastSaveError.Contains("等待数据文件锁超时"),
                $"elapsed={sw.ElapsedMilliseconds}ms; err={vm3.Library.LastSaveError ?? ""}");
            Check("Favorite 回滚为 false（Library/Games/FilteredGames 三处）",
                !delta6.Favorite && vm3.Library.Games.All(g => !g.Favorite) && vm3.Games.All(g => !g.Favorite) && vm3.FilteredGames.All(g => !g.Favorite),
                delta6.Favorite.ToString());
            Check("失败后可见顺序不变", OrderLabel(vm3.FilteredGames) == beforeOrder6, OrderLabel(vm3.FilteredGames));
            Check("Ui.Error 再收到一次保存失败（含锁超时原因）",
                ui3.Errors.Count == errBefore6 + 1 && ui3.Errors[^1].Contains("保存收藏状态失败") && ui3.Errors[^1].Contains("等待数据文件锁超时"),
                ui3.Errors.Count > errBefore6 ? ui3.Errors[^1] : "无新错误");
            Check("StatusText 不假成功", vm3.StatusText.Contains("未保存") && vm3.StatusText.Contains("未改变") && !vm3.StatusText.Contains("已收藏《"), vm3.StatusText);
        }
        Check("失败后磁盘 library.json 字节仍与点击前一致", beforeBytes6.AsSpan().SequenceEqual(File.ReadAllBytes(AppPaths.LibraryFile)), "bytes=" + beforeBytes6.Length);
        Check("锁释放后可正常收藏（恢复路径）→ Delta 置顶",
            vm3.ToggleFavorite(delta6) && delta6.Favorite && OrderLabel(vm3.FilteredGames) == "Delta,Omega,Alpha,Bravo,Kilo",
            OrderLabel(vm3.FilteredGames));
        var disk6 = ReadDisk();
        Check("恢复后 library.json 中仅 Delta.Favorite=true", disk6.Single(g => g.Id == delta6.Id).Favorite && disk6.Count(g => g.Favorite) == 1, string.Join(",", disk6.Select(g => g.Title + "=" + g.Favorite)));
        var logText6 = ReadLogs();
        Check("日志含第二次失败的锁超时文案", logText6.Contains("保存收藏状态失败") && logText6.Contains("等待数据文件锁超时"), "logs=" + Directory.GetFiles(AppPaths.LogsDir).Length);

        Section("7. XAML / 代码静态检查（XAML 已随 Release 编译；不替代真实 UI 点击）");
        var root = FindRepoRoot();
        if (root is null) Check("找到仓库根做静态检查", false, "未找到 src/GTBox.App/Views/ConstructivistShellWindow.xaml");
        else
        {
            var xaml = File.ReadAllText(Path.Combine(root, "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml"));
            var code = File.ReadAllText(Path.Combine(root, "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml.cs"));
            var vmCode = File.ReadAllText(Path.Combine(root, "src", "GTBox.App", "MainViewModel.cs"));
            Check("XAML：卡片收藏按钮存在且绑定 OnCardFavoriteClick",
                xaml.Contains("Click=\"OnCardFavoriteClick\"") && xaml.Contains("AutomationProperties.AutomationId=\"CardFavoriteButton\""), "CardFavoriteButton");
            Check("XAML：UIA 名称/提示绑定中文收藏态（收藏 / 取消收藏）",
                xaml.Contains("AutomationProperties.Name=\"{Binding FavoriteAutomationName}\"") && xaml.Contains("ToolTip=\"{Binding FavoriteToolTip}\"") &&
                code.Contains("FavoriteAutomationName => IsFavorite ? \"取消收藏\" : \"收藏\"") && code.Contains("FavoriteLabel => IsFavorite ? \"已收藏\" : \"收藏\""),
                "AutomationProperties.Name + ToolTip");
            Check("XAML：已收藏 DataTrigger 使用红底白字，星标为实心 ★/空心 ☆",
                xaml.Contains("<DataTrigger Binding=\"{Binding IsFavorite}\" Value=\"True\">") && xaml.Contains("Text=\"{Binding FavoriteGlyph}\"") &&
                xaml.Contains("Value=\"#C8251C\"") && xaml.Contains("Value=\"#FFFFFF\"") &&
                code.Contains("FavoriteGlyph => IsFavorite ? \"★\" : \"☆\""), "IsFavorite");
            Check("XAML：排序说明已改为绑定 LibrarySortDescription", xaml.Contains("Text=\"{Binding LibrarySortDescription}\"") && vmCode.Contains("排序：收藏优先 · 最近启动 ↓"), "LibrarySortDescription");
            Check("XAML：既有「更多」按钮 AutomationId 保留", xaml.Contains("AutomationProperties.AutomationId=\"CardMoreButton\""), "CardMoreButton");
            Check("Shell：OnCardFavoriteClick 调 VM.ToggleFavorite + 通知卡片刷新",
                code.Contains("_vm.ToggleFavorite(card.Game);") && code.Contains("card.NotifyFavoriteChanged();") && code.Contains("private void OnCardFavoriteClick"), "OnCardFavoriteClick");
            Check("Shell：卡片缓存条件包含 Favorite", code.Contains("old.Game.Favorite == g.Favorite"), "cache key");
            Check("VM：ToggleFavoriteCommand 初始化并公开", vmCode.Contains("ToggleFavoriteCommand = new RelayCommand(p => ToggleFavorite(p as GameEntry));") && vmCode.Contains("public RelayCommand ToggleFavoriteCommand { get; }"), "ToggleFavoriteCommand");
            Check("VM：构造/Refresh 通过统一排序器（默认收藏优先→LastLaunchAt 降序→Title 升序）",
                vmCode.Contains("OrderLibraryGames(Library.Games, LibrarySortMode)") &&
                vmCode.Contains("_ => source.OrderByDescending(g => g.Favorite).ThenByDescending(g => g.LastLaunchAt).ThenBy(g => g.Title)"), "OrderLibraryGames");
            Check("VM：收藏保存失败走 TrySaveLibrary(\"保存收藏状态\") 并回滚/给失败状态",
                vmCode.Contains("TrySaveLibrary(\"保存收藏状态\")") && vmCode.Contains("live.Favorite = oldValue;") && vmCode.Contains("收藏未保存，收藏状态未改变"), "rollback");
        }

        Section("8. 收藏增强：仅显示收藏 + 排序方式 + 旧/新 settings 持久化与失败回滚");
        var oldSettingsText = File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8);
        Check("旧 settings.json 不含 LibraryFavoriteOnly/LibrarySortMode 新字段",
            !oldSettingsText.Contains("LibraryFavoriteOnly") && !oldSettingsText.Contains("LibrarySortMode"), oldSettingsText);
        Check("旧 settings 加载默认 LibraryFavoriteOnly=false、LibrarySortMode=0、4 个排序选项",
            !vm3.LibraryFavoriteOnly && vm3.LibrarySortMode == 0 && vm3.LibrarySortOptions.Count == 4,
            $"favoriteOnly={vm3.LibraryFavoriteOnly}; sortMode={vm3.LibrarySortMode}; options={string.Join("/", vm3.LibrarySortOptions)}");
        Check("默认排序说明与顺序保持（Delta 收藏置顶）",
            vm3.LibrarySortDescription == "排序：收藏优先 · 最近启动 ↓" && OrderLabel(vm3.FilteredGames) == "Delta,Omega,Alpha,Bravo,Kilo",
            vm3.LibrarySortDescription + " | " + OrderLabel(vm3.FilteredGames));
        Check("LibraryEmptyHint 默认沿用通用提示",
            vm3.LibraryEmptyHint == "当前搜索或筛选条件下没有游戏，可清除条件后查看全部。", vm3.LibraryEmptyHint);

        var changed = new List<string>();
        void OnVmChanged(object? s, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is not null) changed.Add(e.PropertyName); }
        vm3.PropertyChanged += OnVmChanged;

        // 8.1 仅显示收藏：开启
        changed.Clear();
        vm3.LibraryFavoriteOnly = true;
        Check("开启仅显示收藏：只保留已收藏的 Delta",
            vm3.LibraryFavoriteOnly && OrderLabel(vm3.FilteredGames) == "Delta" && vm3.FilteredGames.All(g => g.Favorite),
            OrderLabel(vm3.FilteredGames));
        Check("开启仅显示收藏触发 LibraryFavoriteOnly / LibraryEmptyHint 属性通知",
            changed.Contains(nameof(MainViewModel.LibraryFavoriteOnly)) && changed.Contains(nameof(MainViewModel.LibraryEmptyHint)),
            string.Join(",", changed.Where(n => n.StartsWith("Library", StringComparison.Ordinal)).Distinct()));
        var settingsOn = ReadSettings();
        Check("settings.json 持久化 LibraryFavoriteOnly=true（并保留 AutoCoverOnLaunch=false）",
            settingsOn.TryGetProperty("LibraryFavoriteOnly", out var foOn) && foOn.ValueKind == JsonValueKind.True &&
            settingsOn.TryGetProperty("AutoCoverOnLaunch", out var autoOn) && autoOn.ValueKind == JsonValueKind.False,
            "LibraryFavoriteOnly=" + (settingsOn.TryGetProperty("LibraryFavoriteOnly", out var foOn2) ? foOn2.GetRawText() : "缺失"));

        // 8.2 仅收藏 + 搜索
        vm3.SearchText = "l";
        Check("仅收藏 + 搜索 l：只命中收藏 Delta（未收藏 Kilo 被排除）", OrderLabel(vm3.FilteredGames) == "Delta", OrderLabel(vm3.FilteredGames));
        vm3.SearchText = "o";
        Check("仅收藏 + 搜索 o：无命中为空（不崩），空态提示指向收藏",
            vm3.FilteredGames.Count == 0 && vm3.LibraryEmptyHint.Contains("没有收藏的游戏"), vm3.LibraryEmptyHint);
        vm3.SearchText = "";
        Check("清空搜索恢复仅收藏结果 Delta", OrderLabel(vm3.FilteredGames) == "Delta", OrderLabel(vm3.FilteredGames));

        // 8.3 关闭仅显示收藏
        changed.Clear();
        vm3.LibraryFavoriteOnly = false;
        Check("关闭仅显示收藏：恢复全量并按默认收藏优先排序",
            !vm3.LibraryFavoriteOnly && OrderLabel(vm3.FilteredGames) == "Delta,Omega,Alpha,Bravo,Kilo", OrderLabel(vm3.FilteredGames));
        Check("关闭仅显示收藏触发属性通知并持久化 false",
            changed.Contains(nameof(MainViewModel.LibraryFavoriteOnly)) && ReadSettings().GetProperty("LibraryFavoriteOnly").ValueKind == JsonValueKind.False,
            "LibraryFavoriteOnly=" + ReadSettings().GetProperty("LibraryFavoriteOnly").GetRawText());

        // 8.4 四档排序全量测试：Delta 已收藏、Omega=3000、Delta=2000、Alpha/Bravo=1500（同毫秒）、Kilo=1000
        changed.Clear();
        vm3.LibrarySortMode = 1;
        Check("排序 1=最近启动：收藏不优先 → Omega,Delta,Alpha,Bravo,Kilo（同毫秒 Alpha<Bravo）",
            vm3.LibrarySortMode == 1 && vm3.LibrarySortDescription == "排序：最近启动 ↓" && OrderLabel(vm3.FilteredGames) == "Omega,Delta,Alpha,Bravo,Kilo",
            vm3.LibrarySortDescription + " | " + OrderLabel(vm3.FilteredGames));
        Check("排序切换触发 LibrarySortMode / LibrarySortDescription 通知并持久化 mode=1",
            changed.Contains(nameof(MainViewModel.LibrarySortMode)) && changed.Contains(nameof(MainViewModel.LibrarySortDescription)) &&
            ReadSettings().GetProperty("LibrarySortMode").GetInt32() == 1, "LibrarySortMode=" + ReadSettings().GetProperty("LibrarySortMode").GetRawText());
        vm3.LibrarySortMode = 2;
        Check("排序 2=名称 A→Z → Alpha,Bravo,Delta,Kilo,Omega",
            vm3.LibrarySortMode == 2 && vm3.LibrarySortDescription == "排序：名称 A→Z" && OrderLabel(vm3.FilteredGames) == "Alpha,Bravo,Delta,Kilo,Omega",
            vm3.LibrarySortDescription + " | " + OrderLabel(vm3.FilteredGames));
        Check("settings.json 持久化 LibrarySortMode=2", ReadSettings().GetProperty("LibrarySortMode").GetInt32() == 2, "LibrarySortMode=" + ReadSettings().GetProperty("LibrarySortMode").GetRawText());
        vm3.LibrarySortMode = 3;
        Check("排序 3=名称 Z→A → Omega,Kilo,Delta,Bravo,Alpha",
            vm3.LibrarySortMode == 3 && vm3.LibrarySortDescription == "排序：名称 Z→A" && OrderLabel(vm3.FilteredGames) == "Omega,Kilo,Delta,Bravo,Alpha",
            vm3.LibrarySortDescription + " | " + OrderLabel(vm3.FilteredGames));
        Check("settings.json 持久化 LibrarySortMode=3", ReadSettings().GetProperty("LibrarySortMode").GetInt32() == 3, "LibrarySortMode=" + ReadSettings().GetProperty("LibrarySortMode").GetRawText());
        vm3.LibrarySortMode = 0;
        Check("排序 0=收藏优先：回到 Delta,Omega,Alpha,Bravo,Kilo 且说明恢复",
            vm3.LibrarySortMode == 0 && vm3.LibrarySortDescription == "排序：收藏优先 · 最近启动 ↓" && OrderLabel(vm3.FilteredGames) == "Delta,Omega,Alpha,Bravo,Kilo",
            vm3.LibrarySortDescription + " | " + OrderLabel(vm3.FilteredGames));

        // 8.5 仅收藏 + 排序组合：额外收藏 Kilo；收藏子集 {Delta(2000), Kilo(1000)}
        var kilo8 = vm3.Library.Games.Single(g => g.Id == "favorite-kilo");
        Check("额外收藏 Kilo 成功（排序 0 全量 → Delta,Kilo,Omega,Alpha,Bravo）",
            vm3.ToggleFavorite(kilo8) && vm3.FavoriteCount == 2 && OrderLabel(vm3.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo", OrderLabel(vm3.FilteredGames));
        vm3.LibraryFavoriteOnly = true;
        Check("仅收藏 + 排序 0：收藏子集按最近启动降序 → Delta,Kilo",
            OrderLabel(vm3.FilteredGames) == "Delta,Kilo" && vm3.FilteredGames.All(g => g.Favorite), OrderLabel(vm3.FilteredGames));
        vm3.LibrarySortMode = 3;
        Check("仅收藏 + 排序 3=名称 Z→A：收藏子集内倒序 → Kilo,Delta",
            OrderLabel(vm3.FilteredGames) == "Kilo,Delta", OrderLabel(vm3.FilteredGames));
        vm3.LibrarySortMode = 2;
        Check("仅收藏 + 排序 2=名称 A→Z：收藏子集内正序 → Delta,Kilo",
            OrderLabel(vm3.FilteredGames) == "Delta,Kilo", OrderLabel(vm3.FilteredGames));
        vm3.LibrarySortMode = 1;
        Check("仅收藏 + 排序 1=最近启动：收藏子集内仍为 Delta,Kilo（仅显示 Favorite=true）",
            OrderLabel(vm3.FilteredGames) == "Delta,Kilo" && vm3.FilteredGames.All(g => g.Favorite), OrderLabel(vm3.FilteredGames));

        // 8.6 settings 保存失败回滚：临时写坏 settings.json，使 SettingsStore.Save 抛 StorageWriteException
        vm3.LibraryFavoriteOnly = false;
        vm3.LibrarySortMode = 0;
        Check("准备失败回滚测试：恢复 FavoriteOnly=false、sortMode=0 并落盘",
            OrderLabel(vm3.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo" && !vm3.LibraryFavoriteOnly && vm3.LibrarySortMode == 0,
            OrderLabel(vm3.FilteredGames));
        var goodSettingsBytes = File.ReadAllBytes(AppPaths.SettingsFile);
        var corruptSettings = "{ \"LibrarySortMode\": 这不是合法 JSON";
        WriteUtf8(AppPaths.SettingsFile, corruptSettings);
        int errBefore8 = ui3.Errors.Count;
        changed.Clear();
        var logBefore8 = ReadLogs();
        vm3.LibrarySortMode = 2;
        Check("settings 损坏时设置排序失败并回滚：LibrarySortMode 仍 0、顺序不变",
            vm3.LibrarySortMode == 0 && OrderLabel(vm3.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo", vm3.LibrarySortMode + " | " + OrderLabel(vm3.FilteredGames));
        Check("排序保存失败：属性通知回弹 + StatusText 明确未保存 + 日志记录",
            changed.Contains(nameof(MainViewModel.LibrarySortMode)) && vm3.StatusText.Contains("排序方式未保存") && vm3.StatusText.Contains("已恢复为原来的排序") &&
            ReadLogs().Length > logBefore8.Length && ReadLogs().Contains("保存排序方式失败"),
            vm3.StatusText);
        changed.Clear();
        vm3.LibraryFavoriteOnly = true;
        Check("settings 损坏时设置仅收藏失败并回滚：LibraryFavoriteOnly 仍 false、仍为全量",
            !vm3.LibraryFavoriteOnly && OrderLabel(vm3.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo" && vm3.FilteredGames.Count == 5,
            vm3.LibraryFavoriteOnly + " | " + OrderLabel(vm3.FilteredGames));
        Check("收藏筛选保存失败：属性通知回弹 + StatusText 明确未保存 + 日志记录",
            changed.Contains(nameof(MainViewModel.LibraryFavoriteOnly)) && vm3.StatusText.Contains("未保存") && vm3.StatusText.Contains("显示范围") &&
            ReadLogs().Contains("保存收藏筛选失败"),
            vm3.StatusText);
        Check("设置保存失败不弹模态框（设置类按既有模式仅日志/状态栏，不调用 Ui.Error）", ui3.Errors.Count == errBefore8, "Ui.Error 增量=" + (ui3.Errors.Count - errBefore8));
        Check("settings 保存失败后磁盘仍为损坏文本（未被覆盖）", File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8) == corruptSettings, "len=" + File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8).Length);
        File.WriteAllBytes(AppPaths.SettingsFile, goodSettingsBytes);

        // 8.7 恢复后可保存；非法排序值归一化；重启持久化
        vm3.LibrarySortMode = 2;
        Check("恢复有效 settings 后排序保存成功：mode=2、名称 A→Z",
            vm3.LibrarySortMode == 2 && OrderLabel(vm3.FilteredGames) == "Alpha,Bravo,Delta,Kilo,Omega" && ReadSettings().GetProperty("LibrarySortMode").GetInt32() == 2,
            OrderLabel(vm3.FilteredGames));
        vm3.LibrarySortMode = 99;
        Check("非法排序值 99 归一化为 0（收藏优先）并落盘，不外泄越界设置",
            vm3.LibrarySortMode == 0 && OrderLabel(vm3.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo" && ReadSettings().GetProperty("LibrarySortMode").GetInt32() == 0,
            OrderLabel(vm3.FilteredGames));
        vm3.LibrarySortMode = 2;
        vm3.LibraryFavoriteOnly = true;
        Check("持久化前状态：mode=2 + FavoriteOnly=true → 仅收藏集按名称排序 Delta,Kilo",
            vm3.LibrarySortMode == 2 && vm3.LibraryFavoriteOnly && OrderLabel(vm3.FilteredGames) == "Delta,Kilo", OrderLabel(vm3.FilteredGames));
        var ui4 = new TestUi();
        var vm4 = new MainViewModel(ui4);
        Check("重启（新 VM）恢复 LibrarySortMode=2 + LibraryFavoriteOnly=true，仅显示收藏 Delta,Kilo",
            vm4.LibrarySortMode == 2 && vm4.LibraryFavoriteOnly && vm4.FilteredGames.All(g => g.Favorite) && OrderLabel(vm4.FilteredGames) == "Delta,Kilo",
            $"mode={vm4.LibrarySortMode}; favoriteOnly={vm4.LibraryFavoriteOnly}; list={OrderLabel(vm4.FilteredGames)}; desc={vm4.LibrarySortDescription}");
        vm4.LibraryFavoriteOnly = false;
        Check("新 VM 关闭仅收藏后按名称 A→Z 显示全量",
            OrderLabel(vm4.FilteredGames) == "Alpha,Bravo,Delta,Kilo,Omega", OrderLabel(vm4.FilteredGames));
        vm4.LibrarySortMode = 0;
        Check("新 VM 切回排序 0：收藏项 Delta,Kilo 在前，其余保持最近启动降序",
            OrderLabel(vm4.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo", OrderLabel(vm4.FilteredGames));
        vm3.PropertyChanged -= OnVmChanged;

        Section("9. XAML/代码静态检查（收藏筛选/排序控件）");
        var root2 = FindRepoRoot();
        if (root2 is null) Check("找到仓库根做收藏增强静态检查", false, "未找到仓库");
        else
        {
            var xaml = File.ReadAllText(Path.Combine(root2, "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml"));
            var shellCode = File.ReadAllText(Path.Combine(root2, "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml.cs"));
            var vmCode = File.ReadAllText(Path.Combine(root2, "src", "GTBox.App", "MainViewModel.cs"));
            var coreCode = File.ReadAllText(Path.Combine(root2, "src", "GTBox.Core", "AppEnvironment.cs"));
            Check("AppSettings：新增 LibraryFavoriteOnly 与 LibrarySortMode 两字段（旧 JSON 缺字段走默认）",
                coreCode.Contains("public bool LibraryFavoriteOnly { get; set; }") && coreCode.Contains("public int LibrarySortMode { get; set; }"), "AppSettings");
            Check("XAML：仅显示收藏 CheckBox 绑定 LibraryFavoriteOnly 且有中文 Name/Aid",
                xaml.Contains("IsChecked=\"{Binding LibraryFavoriteOnly, Mode=TwoWay}\"") && xaml.Contains("Content=\"仅显示收藏\"") &&
                xaml.Contains("AutomationProperties.AutomationId=\"LibraryFavoriteOnlyCheck\"") && xaml.Contains("AutomationProperties.Name=\"仅显示收藏\""), "LibraryFavoriteOnlyCheck");
            Check("XAML：排序 ComboBox 宽 170、CCombo 样式、绑定 LibrarySortOptions/LibrarySortMode 且有 Aid",
                xaml.Contains("Style=\"{StaticResource CCombo}\" Width=\"170\"") && xaml.Contains("ItemsSource=\"{Binding LibrarySortOptions}\"") &&
                xaml.Contains("SelectedIndex=\"{Binding LibrarySortMode, Mode=TwoWay}\"") && xaml.Contains("AutomationProperties.AutomationId=\"LibrarySortCombo\"") &&
                xaml.Contains("AutomationProperties.Name=\"排序方式\""), "LibrarySortCombo");
            Check("XAML：排序说明文本绑定 LibrarySortDescription（不再写死默认排序文案）",
                xaml.Contains("Text=\"{Binding LibrarySortDescription}\"") && !xaml.Contains("Text=\"排序：收藏优先 · 最近启动 ↓\""), "LibrarySortDescription");
            Check("XAML：筛选/排序控件使用 CCheck/CCombo 并放在 WrapPanel（窄窗口换行）",
                xaml.Contains("Style=\"{StaticResource CCheck}\" IsChecked=\"{Binding LibraryFavoriteOnly, Mode=TwoWay}\"") &&
                xaml.Contains("<WrapPanel Grid.Row=\"3\" Margin=\"0,16,0,0\""), "WrapPanel");
            Check("XAML：空态提示绑定 LibraryEmptyHint",
                xaml.Contains("Text=\"{Binding LibraryEmptyHint}\"") && vmCode.Contains("还没有收藏的游戏：点击卡片上的「☆ 收藏」加入收藏"), "LibraryEmptyHint");
            Check("Shell：清除搜索与筛选时一并复位 LibraryFavoriteOnly",
                shellCode.Contains("if (_vm.LibraryFavoriteOnly) _vm.LibraryFavoriteOnly = false;"), "OnClearLibraryFiltersClick");
            Check("VM：LibraryFavoriteOnly 用 g.Favorite 过滤并触发 RebuildFilteredGames",
                vmCode.Contains("public bool LibraryFavoriteOnly") && vmCode.Contains("if (LibraryFavoriteOnly) q = q.Where(g => g.Favorite);"), "FavoriteOnly");
            Check("VM：LibrarySortMode 归一化、四档排序与 LibrarySortOptions / LibrarySortDescription",
                vmCode.Contains("public IReadOnlyList<string> LibrarySortOptions") && vmCode.Contains("public static int NormalizeLibrarySortMode") &&
                vmCode.Contains("LibrarySortRecentlyLaunched => source.OrderByDescending(g => g.LastLaunchAt).ThenBy(g => g.Title)") &&
                vmCode.Contains("LibrarySortTitleAsc => source.OrderBy(g => g.Title).ThenByDescending(g => g.LastLaunchAt)") &&
                vmCode.Contains("LibrarySortTitleDesc => source.OrderByDescending(g => g.Title).ThenByDescending(g => g.LastLaunchAt)"), "OrderLibraryGames");
            Check("VM：两个显示设置切换都走 TrySaveSettings 且失败回滚/提示未保存",
                vmCode.Contains("TrySaveSettings(\"保存排序方式\", showDialog: false)") && vmCode.Contains("TrySaveSettings(\"保存收藏筛选\", showDialog: false)") &&
                vmCode.Contains("Settings.LibrarySortMode = old;") && vmCode.Contains("Settings.LibraryFavoriteOnly = !value;") &&
                vmCode.Contains("排序方式未保存，已恢复为原来的排序") && vmCode.Contains("「仅显示收藏」未保存，已恢复为原来的显示范围"), "settings rollback");
        }
    }

    private static void Section(string name)
    {
        if (Report.Length > 0) Report.AppendLine();
        Report.AppendLine("— " + name + " —");
    }

    private static void Check(string name, bool ok, string detail = "")
    {
        detail = (detail ?? "").Replace("\r", " ").Replace("\n", " ");
        if (detail.Length > 360) detail = detail[..360] + "…";
        if (ok) _pass++;
        else { _fail++; Failures.Add(name + (detail.Length > 0 ? " :: " + detail : "")); }
        Report.AppendLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? "  [" + detail + "]" : ""));
    }

    private static string OrderLabel(IEnumerable<GameEntry> games) => string.Join(",", games.Select(g => g.Title));

    private static List<GameEntry> ReadDisk()
    {
        var raw = File.ReadAllText(AppPaths.LibraryFile, Encoding.UTF8);
        return JsonSerializer.Deserialize<List<GameEntry>>(raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<GameEntry>();
    }

    private static JsonElement ReadSettings()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8));
        return doc.RootElement.Clone();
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

    private static void WriteUtf8(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, new UTF8Encoding(false));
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
