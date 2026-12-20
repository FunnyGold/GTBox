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
        // 模拟 1.87.12 之前的旧库：JSON 中没有 Favorite/Hidden 字段，加载后均应默认 false。
        var seedJson = JsonSerializer.Serialize(new List<GameEntry> { omega, delta, kilo }, Json)
            .Replace("\"Favorite\": false,", "")
            .Replace("\"Hidden\": false,", "");
        WriteUtf8(AppPaths.LibraryFile, seedJson);

        Section("0. 旧库默认 Favorite=false / Hidden=false 与既有排序");
        Check("预置旧库 JSON 不含 Favorite / Hidden 字段", !seedJson.Contains("\"Favorite\"") && !seedJson.Contains("\"Hidden\""), seedJson.Length + " chars");
        var ui1 = new TestUi();
        var vm1 = new MainViewModel(ui1);
        Check("加载后 3 个游戏、全部 Favorite=false、Hidden=false（Games 与 Library 都是）",
            vm1.Library.Games.Count == 3 && vm1.Games.Count == 3 && vm1.Library.Games.All(g => !g.Favorite && !g.Hidden) && vm1.Games.All(g => !g.Favorite && !g.Hidden),
            OrderLabel(vm1.Games));
        Check("初始顺序保持 LastLaunchAt 降序 Omega>Delta>Kilo", OrderLabel(vm1.FilteredGames) == "Omega,Delta,Kilo", OrderLabel(vm1.FilteredGames));
        Check("FavoriteCount / HiddenCount 初始为 0、LibraryShowHidden 默认 false", vm1.FavoriteCount == 0 && vm1.HiddenCount == 0 && !vm1.LibraryShowHidden, $"favorite={vm1.FavoriteCount}; hidden={vm1.HiddenCount}");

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
        Check("旧 settings.json 不含 LibraryFavoriteOnly/LibrarySortMode/LibraryShowHidden 新字段",
            !oldSettingsText.Contains("LibraryFavoriteOnly") && !oldSettingsText.Contains("LibrarySortMode") && !oldSettingsText.Contains("LibraryShowHidden"), oldSettingsText);
        Check("旧 settings 加载默认 LibraryFavoriteOnly=false、LibrarySortMode=0、LibraryShowHidden=false、4 个排序选项",
            !vm3.LibraryFavoriteOnly && vm3.LibrarySortMode == 0 && !vm3.LibraryShowHidden && vm3.LibrarySortOptions.Count == 4,
            $"favoriteOnly={vm3.LibraryFavoriteOnly}; sortMode={vm3.LibrarySortMode}; showHidden={vm3.LibraryShowHidden}; options={string.Join("/", vm3.LibrarySortOptions)}");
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

        Section("10. 隐藏游戏：GameEntry.Hidden 持久化 + 默认排除/显示已隐藏 + 组合筛选/排序 + 空态 + 失败回滚");
        var ui5 = new TestUi();
        var vm5 = new MainViewModel(ui5);
        Check("vm5 初始：全库 5 个游戏均 Hidden=false、HiddenCount=0、LibraryShowHidden=false",
            vm5.Library.Games.Count == 5 && vm5.Games.Count == 5 && vm5.Library.Games.All(g => !g.Hidden) && vm5.Games.All(g => !g.Hidden) &&
            vm5.HiddenCount == 0 && !vm5.LibraryShowHidden && vm5.FilteredGames.Count == 5,
            $"hidden={vm5.HiddenCount}; showHidden={vm5.LibraryShowHidden}; list={OrderLabel(vm5.FilteredGames)}");
        Check("vm5 初始顺序继承收藏（Delta,Kilo 收藏在前）+ 排序 0/仅收藏关闭 + 旧 settings 缺 LibraryShowHidden 默认 false",
            OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo" && vm5.LibrarySortMode == 0 && !vm5.LibraryFavoriteOnly && !vm5.LibraryShowHidden &&
            !File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8).Contains("LibraryShowHidden"),
            OrderLabel(vm5.FilteredGames));

        var vm5Changed = new List<string>();
        void OnVm5Changed(object? s, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is not null) vm5Changed.Add(e.PropertyName); }
        vm5.PropertyChanged += OnVm5Changed;

        // 10.1 隐藏非收藏 Omega（默认 ShowHidden=false）
        var omega10 = vm5.Library.Games.Single(g => g.Id == "favorite-omega");
        vm5Changed.Clear();
        var hideOmega = vm5.ToggleHidden(omega10);
        Check("ToggleHidden 隐藏 Omega 返回 true", hideOmega, vm5.StatusText);
        Check("Hidden=true、HiddenCount=1；Games/Library.Games 仍保留全部 5 个条目且为同一对象（未删除任何条目）",
            omega10.Hidden && vm5.HiddenCount == 1 && vm5.Games.Count == 5 && vm5.Library.Games.Count == 5 &&
            ReferenceEquals(vm5.Games.Single(g => g.Id == omega10.Id), omega10) && ReferenceEquals(vm5.Library.Games.Single(g => g.Id == omega10.Id), omega10),
            $"hidden={omega10.Hidden}; HiddenCount={vm5.HiddenCount}; Games={vm5.Games.Count}; Library={vm5.Library.Games.Count}");
        Check("默认 ShowHidden=false：FilteredGames 排除隐藏的 Omega，其余顺序保持 Delta,Kilo,Alpha,Bravo",
            !vm5.LibraryShowHidden && OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Alpha,Bravo" && !vm5.FilteredGames.Any(g => g.Hidden),
            OrderLabel(vm5.FilteredGames));
        Check("隐藏触发 HiddenCount / LibraryEmptyHint 属性通知",
            vm5Changed.Contains(nameof(MainViewModel.HiddenCount)) && vm5Changed.Contains(nameof(MainViewModel.LibraryEmptyHint)),
            string.Join(",", vm5Changed.Where(n => n.StartsWith("Hidden", StringComparison.Ordinal) || n == nameof(MainViewModel.LibraryEmptyHint)).Distinct()));
        var diskHidden = ReadDisk();
        Check("library.json 持久化 Omega.Hidden=true，其余 Hidden=false",
            diskHidden.Single(g => g.Id == omega10.Id).Hidden && diskHidden.Count(g => g.Hidden) == 1,
            string.Join(",", diskHidden.Select(g => g.Title + "=" + g.Hidden)));
        var reloadHidden = new LibraryStore();
        reloadHidden.Load();
        Check("新 LibraryStore.Load(library.json) 后 Omega.Hidden 仍 true、全部 5 个条目仍在",
            reloadHidden.Games.Count == 5 && reloadHidden.Games.Single(g => g.Id == omega10.Id).Hidden, "count=" + reloadHidden.Games.Count);
        var ui6 = new TestUi();
        var vm6 = new MainViewModel(ui6);
        Check("重启（新 VM）默认排除已隐藏：HiddenCount=1、FilteredGames 无 Omega、全库仍 5 条",
            vm6.HiddenCount == 1 && vm6.FilteredGames.Count == 4 && vm6.FilteredGames.All(g => !g.Hidden) &&
            OrderLabel(vm6.FilteredGames) == "Delta,Kilo,Alpha,Bravo" && vm6.Games.Count == 5,
            OrderLabel(vm6.FilteredGames));

        // 10.2 取消隐藏并持久化 false
        vm5Changed.Clear();
        var unhideOmega = vm5.ToggleHidden(omega10);
        Check("再次 ToggleHidden 取消隐藏 Omega 返回 true：Hidden=false、HiddenCount=0、恢复全量原序",
            unhideOmega && !omega10.Hidden && vm5.HiddenCount == 0 && OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo",
            OrderLabel(vm5.FilteredGames));
        Check("取消隐藏触发 HiddenCount 通知并持久化 false",
            vm5Changed.Contains(nameof(MainViewModel.HiddenCount)) && ReadDisk().Single(g => g.Id == omega10.Id).Hidden == false && ReadDisk().Count(g => g.Hidden) == 0,
            string.Join(",", ReadDisk().Select(g => g.Title + "=" + g.Hidden)));
        var reloadUnhide = new LibraryStore();
        reloadUnhide.Load();
        Check("新 LibraryStore.Load 后 Omega.Hidden=false（全部 Hidden=false）", reloadUnhide.Games.All(g => !g.Hidden), OrderLabel(reloadUnhide.Games));

        // 10.3 显示已隐藏：隐藏项保持排序位置
        vm5.ToggleHidden(omega10); // 再次隐藏 Omega
        vm5Changed.Clear();
        vm5.LibraryShowHidden = true;
        Check("开启显示已隐藏：ShowHidden=true，Omega 重新显示并保持排序位置 → Delta,Kilo,Omega,Alpha,Bravo",
            vm5.LibraryShowHidden && vm5.FilteredGames.Count == 5 && vm5.FilteredGames.Single(g => g.Id == omega10.Id).Hidden &&
            OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo",
            OrderLabel(vm5.FilteredGames));
        Check("开启显示已隐藏触发 LibraryShowHidden / LibraryEmptyHint 通知并持久化 settings.json=true",
            vm5Changed.Contains(nameof(MainViewModel.LibraryShowHidden)) && vm5Changed.Contains(nameof(MainViewModel.LibraryEmptyHint)) &&
            ReadSettings().GetProperty("LibraryShowHidden").ValueKind == JsonValueKind.True,
            "LibraryShowHidden=" + ReadSettings().GetProperty("LibraryShowHidden").GetRawText());
        var bravo10 = vm5.Library.Games.Single(g => g.Id == "favorite-bravo");
        Check("显示已隐藏下再隐藏 Bravo：两条隐藏、列表仍 5 个且顺序不变（隐藏项保持位置）",
            vm5.ToggleHidden(bravo10) && vm5.HiddenCount == 2 && OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo" &&
            vm5.FilteredGames.Single(g => g.Id == bravo10.Id).Hidden,
            OrderLabel(vm5.FilteredGames));
        Check("显示已隐藏下取消隐藏 Bravo：HiddenCount=1，顺序仍不变",
            vm5.ToggleHidden(bravo10) && !bravo10.Hidden && vm5.HiddenCount == 1 && OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo",
            OrderLabel(vm5.FilteredGames));

        // 10.4 隐藏 + 仅收藏 + 搜索 + 排序组合
        vm5.LibraryShowHidden = false;
        Check("关闭显示已隐藏后：隐藏的 Omega 再次被排除 → Delta,Kilo,Alpha,Bravo（HiddenCount 仍 1）",
            !vm5.LibraryShowHidden && OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Alpha,Bravo" && vm5.HiddenCount == 1, OrderLabel(vm5.FilteredGames));
        vm5.LibraryFavoriteOnly = true;
        Check("隐藏+仅收藏（ShowHidden=false）：只显示未隐藏的收藏 Delta,Kilo；隐藏的未收藏 Omega 不出现",
            OrderLabel(vm5.FilteredGames) == "Delta,Kilo" && vm5.FilteredGames.All(g => g.Favorite && !g.Hidden), OrderLabel(vm5.FilteredGames));
        var kilo10 = vm5.Library.Games.Single(g => g.Id == "favorite-kilo");
        Check("仅收藏开启时隐藏收藏项 Kilo：成功且 FilteredGames 只剩 Delta；FavoriteCount 仍 2、Kilo 条目仍在库",
            vm5.ToggleHidden(kilo10) && kilo10.Hidden && vm5.HiddenCount == 2 && OrderLabel(vm5.FilteredGames) == "Delta" &&
            vm5.FavoriteCount == 2 && vm5.Library.Games.Count == 5,
            $"list={OrderLabel(vm5.FilteredGames)}; favorite={vm5.FavoriteCount}; hidden={vm5.HiddenCount}");
        vm5.SearchText = "Ki";
        Check("隐藏+仅收藏+搜索 Ki（仅匹配已隐藏的收藏 Kilo）：结果为空且不崩，收藏空态提示保留",
            vm5.FilteredGames.Count == 0 && vm5.LibraryEmptyHint.Contains("没有收藏的游戏"), vm5.LibraryEmptyHint);
        vm5.SearchText = "Om";
        Check("隐藏+仅收藏+搜索 Om（仅匹配隐藏的未收藏 Omega）：结果为空", vm5.FilteredGames.Count == 0, OrderLabel(vm5.FilteredGames));
        vm5.SearchText = "De";
        Check("隐藏+仅收藏+搜索 De：命中未隐藏的收藏 Delta", OrderLabel(vm5.FilteredGames) == "Delta", OrderLabel(vm5.FilteredGames));
        vm5.LibraryShowHidden = true;
        Check("隐藏+仅收藏+搜索 De + 开启显示已隐藏：仍只显示 Delta（显示已隐藏不取消仅收藏）", OrderLabel(vm5.FilteredGames) == "Delta", OrderLabel(vm5.FilteredGames));
        vm5.SearchText = "Ki";
        Check("显示已隐藏+仅收藏+搜索 Ki：命中已隐藏的收藏 Kilo（Delta 不含 Ki）", OrderLabel(vm5.FilteredGames) == "Kilo", OrderLabel(vm5.FilteredGames));
        vm5.SearchText = "";
        Check("显示已隐藏+仅收藏+空搜索+排序 0：收藏集 Delta,Kilo（含隐藏），收藏优先→最近启动 → Delta,Kilo",
            OrderLabel(vm5.FilteredGames) == "Delta,Kilo" && vm5.FilteredGames.All(g => g.Favorite) && vm5.FilteredGames.Any(g => g.Hidden), OrderLabel(vm5.FilteredGames));
        vm5.LibraryFavoriteOnly = false;
        Check("显示已隐藏+全量+排序 0：隐藏项按原排序位置 → Delta,Kilo,Omega,Alpha,Bravo",
            OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo", OrderLabel(vm5.FilteredGames));
        vm5.LibrarySortMode = 1;
        Check("显示已隐藏+排序 1=最近启动：隐藏项照常参与排序 → Omega,Delta,Alpha,Bravo,Kilo",
            OrderLabel(vm5.FilteredGames) == "Omega,Delta,Alpha,Bravo,Kilo", OrderLabel(vm5.FilteredGames));
        vm5.LibrarySortMode = 2;
        Check("显示已隐藏+排序 2=名称 A→Z（含隐藏 Omega/Kilo）→ Alpha,Bravo,Delta,Kilo,Omega",
            OrderLabel(vm5.FilteredGames) == "Alpha,Bravo,Delta,Kilo,Omega", OrderLabel(vm5.FilteredGames));
        vm5.LibrarySortMode = 3;
        Check("显示已隐藏+排序 3=名称 Z→A（含隐藏 Omega/Kilo）→ Omega,Kilo,Delta,Bravo,Alpha",
            OrderLabel(vm5.FilteredGames) == "Omega,Kilo,Delta,Bravo,Alpha", OrderLabel(vm5.FilteredGames));
        vm5.LibrarySortMode = 0;
        Check("回到排序 0 全量含隐藏：Delta,Kilo,Omega,Alpha,Bravo",
            OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo", OrderLabel(vm5.FilteredGames));

        // 10.5 全部隐藏空态 + ShowHidden 开启/关闭 + 重启持久化
        var delta10 = vm5.Library.Games.Single(g => g.Id == "favorite-delta");
        var alpha10 = vm5.Library.Games.Single(g => g.Id == "favorite-alpha");
        Check("隐藏剩余三条 Delta/Alpha/Bravo 成功 → HiddenCount=5，全库 5 条仍在 Games/Library",
            vm5.ToggleHidden(delta10) && vm5.ToggleHidden(alpha10) && vm5.ToggleHidden(bravo10) && vm5.HiddenCount == 5 &&
            vm5.Games.Count == 5 && vm5.Library.Games.Count == 5 && vm5.Games.All(g => g.Hidden),
            $"hidden={vm5.HiddenCount}; list={OrderLabel(vm5.FilteredGames)}");
        vm5.LibraryShowHidden = false;
        Check("全部隐藏且 ShowHidden=false：FilteredGames 为空，LibraryEmptyHint 给出全隐藏引导",
            vm5.FilteredGames.Count == 0 && vm5.LibraryEmptyHint == "当前有 5 个已隐藏的游戏，开启「显示已隐藏」可查看。",
            vm5.LibraryEmptyHint);
        vm5.LibraryFavoriteOnly = true;
        Check("全隐藏空态优先于仅收藏空态（即使 FavoriteOnly=true 仍显示全隐藏引导）",
            vm5.FilteredGames.Count == 0 && vm5.LibraryEmptyHint == "当前有 5 个已隐藏的游戏，开启「显示已隐藏」可查看。", vm5.LibraryEmptyHint);
        vm5.LibraryFavoriteOnly = false;
        vm5.LibraryShowHidden = true;
        Check("全隐藏时开启显示已隐藏：全部 5 个重新可见，顺序 Delta,Kilo,Omega,Alpha,Bravo，HiddenCount=5，LibraryEmptyHint 不再返回全隐藏句",
            vm5.FilteredGames.Count == 5 && OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo" && vm5.HiddenCount == 5 &&
            vm5.LibraryEmptyHint == "当前搜索或筛选条件下没有游戏，可清除条件后查看全部。", OrderLabel(vm5.FilteredGames));
        var ui7 = new TestUi();
        var vm7 = new MainViewModel(ui7);
        Check("重启（vm7）恢复 LibraryShowHidden=true：5 条全部 Hidden=true 且全部可见、Delta/Kilo 仍收藏、排序 0",
            vm7.LibraryShowHidden && vm7.HiddenCount == 5 && vm7.Games.Count == 5 && vm7.FilteredGames.Count == 5 &&
            vm7.FilteredGames.All(g => g.Hidden) && vm7.FavoriteCount == 2 && OrderLabel(vm7.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo",
            $"showHidden={vm7.LibraryShowHidden}; hidden={vm7.HiddenCount}; list={OrderLabel(vm7.FilteredGames)}");
        vm7.LibraryShowHidden = false;
        Check("vm7 关闭显示已隐藏：FilteredGames 为空，HiddenCount=5，空态为全隐藏引导并持久化 false",
            !vm7.LibraryShowHidden && vm7.FilteredGames.Count == 0 && vm7.HiddenCount == 5 &&
            vm7.LibraryEmptyHint == "当前有 5 个已隐藏的游戏，开启「显示已隐藏」可查看。" &&
            ReadSettings().GetProperty("LibraryShowHidden").ValueKind == JsonValueKind.False, vm7.LibraryEmptyHint);
        var ui8 = new TestUi();
        var vm8 = new MainViewModel(ui8);
        Check("重启（vm8）恢复 LibraryShowHidden=false：全部隐藏被默认排除、HiddenCount=5、空态全隐藏句",
            !vm8.LibraryShowHidden && vm8.FilteredGames.Count == 0 && vm8.HiddenCount == 5 && vm8.Games.Count == 5 &&
            vm8.LibraryEmptyHint == "当前有 5 个已隐藏的游戏，开启「显示已隐藏」可查看。", vm8.LibraryEmptyHint);

        // 10.6 隐藏保存失败回滚：独占 library.json 使 Library.Load 失败 → IsWriteBlocked → TrySaveLibrary 抛 StorageWriteException
        foreach (var g in vm5.Library.Games.ToList()) if (g.Hidden) vm5.ToggleHidden(g);
        vm5.LibraryShowHidden = false;
        vm5.LibrarySortMode = 0;
        vm5.LibraryFavoriteOnly = false;
        vm5.SearchText = "";
        Check("准备隐藏回滚测试：vm5 全员取消隐藏、ShowHidden=false → HiddenCount=0、全量原序",
            vm5.HiddenCount == 0 && !vm5.LibraryShowHidden && OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo",
            OrderLabel(vm5.FilteredGames));
        var alphaBefore = vm5.Library.Games.Single(g => g.Id == "favorite-alpha");
        var orderBeforeHideFail = OrderLabel(vm5.FilteredGames);
        var bytesBeforeHideFail = File.ReadAllBytes(AppPaths.LibraryFile);
        int errBeforeHide = ui5.Errors.Count;
        var logBeforeHide = ReadLogs();
        using (var holdLib = new FileStream(AppPaths.LibraryFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            vm5.Refresh();
            Check("独占 library.json 后 Refresh：Library.IsWriteBlocked=true 且 5 条/原顺序仍在内存",
                vm5.Library.IsWriteBlocked && vm5.Games.Count == 5 && OrderLabel(vm5.FilteredGames) == orderBeforeHideFail, vm5.Library.LastLoadError ?? "");
            var hiddenWhenBlocked = vm5.ToggleHidden(alphaBefore);
            Check("禁写时 ToggleHidden 返回 false（不假成功）", !hiddenWhenBlocked, vm5.StatusText);
            Check("Hidden 已回滚为 false（Library/Games/FilteredGames 三处）、HiddenCount 仍 0",
                !alphaBefore.Hidden && vm5.Library.Games.All(g => !g.Hidden) && vm5.FilteredGames.All(g => !g.Hidden) && vm5.HiddenCount == 0,
                alphaBefore.Hidden.ToString());
            Check("隐藏失败后可见顺序不变", OrderLabel(vm5.FilteredGames) == orderBeforeHideFail, OrderLabel(vm5.FilteredGames));
            Check("Ui.Error 收到一次「保存隐藏状态失败」", ui5.Errors.Count == errBeforeHide + 1 && ui5.Errors[^1].Contains("保存隐藏状态失败"), ui5.Errors.Count > errBeforeHide ? ui5.Errors[^1] : "无新错误");
            Check("StatusText 明确未保存/隐藏状态未改变且无成功文案",
                vm5.StatusText.Contains("隐藏未保存") && vm5.StatusText.Contains("隐藏状态未改变") && !vm5.StatusText.Contains("已隐藏《"), vm5.StatusText);
            Check("日志记录 ERROR 保存隐藏状态失败", ReadLogs().Length > logBeforeHide.Length && ReadLogs().Contains("保存隐藏状态失败"), "logs=" + Directory.GetFiles(AppPaths.LogsDir).Length);
        }
        Check("隐藏失败后磁盘 library.json 字节与点击前完全一致", bytesBeforeHideFail.AsSpan().SequenceEqual(File.ReadAllBytes(AppPaths.LibraryFile)), "bytes=" + bytesBeforeHideFail.Length);
        var reloadHideFail = new LibraryStore();
        reloadHideFail.Load();
        Check("重读磁盘仍全部 Hidden=false", reloadHideFail.Games.All(g => !g.Hidden), string.Join(",", reloadHideFail.Games.Select(g => g.Title + "=" + g.Hidden)));
        vm5.Refresh();
        Check("释放文件后 Refresh 解除禁写", !vm5.Library.IsWriteBlocked, vm5.StatusText);

        // 10.7 显示已隐藏设置保存失败回滚：写坏 settings.json → SettingsStore.Save 抛 StorageWriteException
        var showHiddenAlpha = vm5.Library.Games.Single(g => g.Id == "favorite-alpha");
        var goodSettings10 = File.ReadAllBytes(AppPaths.SettingsFile);
        var corruptSettings10 = "{ \"LibraryShowHidden\": 这不是合法 JSON";
        WriteUtf8(AppPaths.SettingsFile, corruptSettings10);
        int errBeforeShowHidden = ui5.Errors.Count;
        vm5Changed.Clear();
        vm5.LibraryShowHidden = true;
        Check("settings 损坏时开启显示已隐藏失败并回滚：LibraryShowHidden 仍 false、顺序不变",
            !vm5.LibraryShowHidden && OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo",
            vm5.LibraryShowHidden + " | " + OrderLabel(vm5.FilteredGames));
        Check("显示已隐藏保存失败：属性通知回弹 + StatusText 明确未保存 + 日志记录",
            vm5Changed.Contains(nameof(MainViewModel.LibraryShowHidden)) && vm5.StatusText.Contains("「显示已隐藏」未保存") && vm5.StatusText.Contains("显示范围") &&
            ReadLogs().Contains("保存显示已隐藏失败"), vm5.StatusText);
        Check("显示已隐藏设置保存失败不调用 Ui.Error/不弹模态框", ui5.Errors.Count == errBeforeShowHidden, "Ui.Error 增量=" + (ui5.Errors.Count - errBeforeShowHidden));
        Check("显示已隐藏保存失败后损坏 settings 文本未被覆盖", File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8) == corruptSettings10, "len=" + File.ReadAllText(AppPaths.SettingsFile, Encoding.UTF8).Length);
        File.WriteAllBytes(AppPaths.SettingsFile, goodSettings10);
        vm5.LibraryShowHidden = true;
        Check("恢复有效 settings 后开启显示已隐藏保存成功并落盘 true", vm5.LibraryShowHidden && ReadSettings().GetProperty("LibraryShowHidden").ValueKind == JsonValueKind.True,
            "LibraryShowHidden=" + ReadSettings().GetProperty("LibraryShowHidden").GetRawText());
        vm5.ToggleHiddenCommand.Execute(showHiddenAlpha);
        Check("命令入口 ToggleHiddenCommand 可执行并切换隐藏（隐藏 Alpha）",
            vm5.ToggleHiddenCommand.CanExecute(showHiddenAlpha) && showHiddenAlpha.Hidden && vm5.HiddenCount == 1, "HiddenCount=" + vm5.HiddenCount);
        Check("ToggleHidden(null) / 不存在的 Id 返回 false 且不改 HiddenCount",
            !vm5.ToggleHidden(null) && !vm5.ToggleHidden(new GameEntry { Id = "not-in-library" }) && vm5.HiddenCount == 1, "HiddenCount=" + vm5.HiddenCount);

        // 清理式收尾：取消 Alpha 隐藏、恢复默认显示设置，确认可正常往返
        vm5.ToggleHidden(showHiddenAlpha);
        vm5.LibraryShowHidden = false;
        Check("收尾：取消隐藏 Alpha、关闭显示已隐藏 → HiddenCount=0、ShowHidden=false、全量恢复 Delta,Kilo,Omega,Alpha,Bravo",
            vm5.HiddenCount == 0 && !vm5.LibraryShowHidden && OrderLabel(vm5.FilteredGames) == "Delta,Kilo,Omega,Alpha,Bravo" &&
            ReadSettings().GetProperty("LibraryShowHidden").ValueKind == JsonValueKind.False, OrderLabel(vm5.FilteredGames));
        vm5.PropertyChanged -= OnVm5Changed;

        Section("11. XAML/代码静态检查（隐藏游戏控件/按钮/标记/绑定）");
        var root3 = FindRepoRoot();
        if (root3 is null) Check("找到仓库根做隐藏功能静态检查", false, "未找到仓库");
        else
        {
            var xaml = File.ReadAllText(Path.Combine(root3, "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml"));
            var shellCode = File.ReadAllText(Path.Combine(root3, "src", "GTBox.App", "Views", "ConstructivistShellWindow.xaml.cs"));
            var vmCode = File.ReadAllText(Path.Combine(root3, "src", "GTBox.App", "MainViewModel.cs"));
            var coreCode = File.ReadAllText(Path.Combine(root3, "src", "GTBox.Core", "AppEnvironment.cs"));
            var modelsCode = File.ReadAllText(Path.Combine(root3, "src", "GTBox.Core", "Models.cs"));
            Check("Models：GameEntry 新增 public bool Hidden（自然 JSON 持久化，旧库缺字段默认 false）",
                modelsCode.Contains("public bool Hidden { get; set; }") && !modelsCode.Contains("[JsonIgnore] public bool Hidden"), "GameEntry.Hidden");
            Check("AppSettings：新增 LibraryShowHidden 字段",
                coreCode.Contains("public bool LibraryShowHidden { get; set; }"), "AppSettings.LibraryShowHidden");
            Check("XAML：显示已隐藏 CheckBox 使用 CCheck、绑定 LibraryShowHidden TwoWay、中文 Name/Aid",
                xaml.Contains("Style=\"{StaticResource CCheck}\" IsChecked=\"{Binding LibraryShowHidden, Mode=TwoWay}\"") &&
                xaml.Contains("Content=\"显示已隐藏\"") && xaml.Contains("AutomationProperties.AutomationId=\"LibraryShowHiddenCheck\"") &&
                xaml.Contains("AutomationProperties.Name=\"显示已隐藏\""), "LibraryShowHiddenCheck");
            Check("XAML：卡片隐藏按钮 CardHideButton 绑定 OnCardHideClick / HideAutomationName / HideToolTip / HideLabel",
                xaml.Contains("Click=\"OnCardHideClick\"") && xaml.Contains("AutomationProperties.AutomationId=\"CardHideButton\"") &&
                xaml.Contains("AutomationProperties.Name=\"{Binding HideAutomationName}\"") && xaml.Contains("ToolTip=\"{Binding HideToolTip}\"") &&
                xaml.Contains("Text=\"{Binding HideLabel}\""), "CardHideButton");
            Check("XAML：已隐藏红色标记条 CardHiddenBadge + Visibility 绑定 + IsHidden 标题灰化 DataTrigger",
                xaml.Contains("AutomationProperties.AutomationId=\"CardHiddenBadge\"") && xaml.Contains("Visibility=\"{Binding HiddenBadgeVisibility}\"") &&
                xaml.Contains("Text=\"已隐藏\"") && xaml.Contains("<DataTrigger Binding=\"{Binding IsHidden}\" Value=\"True\">") &&
                xaml.Contains("<Setter Property=\"Foreground\" Value=\"#8A8170\"/>"), "CardHiddenBadge");
            Check("Shell：LibraryCard 隐藏派生属性/通知 + 缓存条件含 Hidden + OnCardHideClick 调 VM.ToggleHidden",
                shellCode.Contains("public bool IsHidden => Game.Hidden;") && shellCode.Contains("HideLabel => IsHidden ? \"取消隐藏\" : \"隐藏\"") &&
                shellCode.Contains("HideAutomationName => IsHidden ? \"取消隐藏\" : \"隐藏\"") && shellCode.Contains("public void NotifyHiddenChanged()") &&
                shellCode.Contains("old.Game.Hidden == g.Hidden") && shellCode.Contains("_vm.ToggleHidden(card.Game);") &&
                shellCode.Contains("card.NotifyHiddenChanged();") && shellCode.Contains("private void OnCardHideClick"), "Shell hidden");
            Check("VM：ToggleHidden 按 Id 定位 live 对象、TrySaveLibrary(\"保存隐藏状态\")、失败回滚 + 未保存文案",
                vmCode.Contains("public bool ToggleHidden(GameEntry? game)") && vmCode.Contains("TrySaveLibrary(\"保存隐藏状态\")") &&
                vmCode.Contains("live.Hidden = oldValue;") && vmCode.Contains("隐藏未保存，隐藏状态未改变"), "ToggleHidden");
            Check("VM：ToggleHiddenCommand / HiddenCount 构造注册并公开",
                vmCode.Contains("ToggleHiddenCommand = new RelayCommand(p => ToggleHidden(p as GameEntry));") &&
                vmCode.Contains("public RelayCommand ToggleHiddenCommand { get; }") && vmCode.Contains("public int HiddenCount => Games.Count(g => g.Hidden);"), "ToggleHiddenCommand/HiddenCount");
            Check("VM：LibraryShowHidden 用 TrySaveSettings(\"保存显示已隐藏\")，失败回滚并提示",
                vmCode.Contains("public bool LibraryShowHidden") && vmCode.Contains("TrySaveSettings(\"保存显示已隐藏\", showDialog: false)") &&
                vmCode.Contains("Settings.LibraryShowHidden = !value;") && vmCode.Contains("「显示已隐藏」未保存，已恢复为原来的显示范围"), "LibraryShowHidden");
            Check("VM：RebuildFilteredGames 默认排除 Hidden；全隐藏空态文案含 N 与引导",
                vmCode.Contains("if (!LibraryShowHidden) q = q.Where(g => !g.Hidden);") &&
                vmCode.Contains("当前有 {HiddenCount} 个已隐藏的游戏，开启「显示已隐藏」可查看。"), "hidden filter/empty hint");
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
