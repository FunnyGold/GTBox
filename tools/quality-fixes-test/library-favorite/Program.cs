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
            Check("XAML：单行排序说明更新为收藏优先·最近启动", xaml.Contains("排序：收藏优先 · 最近启动 ↓"), "排序说明");
            Check("XAML：既有「更多」按钮 AutomationId 保留", xaml.Contains("AutomationProperties.AutomationId=\"CardMoreButton\""), "CardMoreButton");
            Check("Shell：OnCardFavoriteClick 调 VM.ToggleFavorite + 通知卡片刷新",
                code.Contains("_vm.ToggleFavorite(card.Game);") && code.Contains("card.NotifyFavoriteChanged();") && code.Contains("private void OnCardFavoriteClick"), "OnCardFavoriteClick");
            Check("Shell：卡片缓存条件包含 Favorite", code.Contains("old.Game.Favorite == g.Favorite"), "cache key");
            Check("VM：ToggleFavoriteCommand 初始化并公开", vmCode.Contains("ToggleFavoriteCommand = new RelayCommand(p => ToggleFavorite(p as GameEntry));") && vmCode.Contains("public RelayCommand ToggleFavoriteCommand { get; }"), "ToggleFavoriteCommand");
            Check("VM：构造/Refresh 的 Games 排序为收藏优先→LastLaunchAt 降序→Title 升序",
                vmCode.Contains("OrderByDescending(x => x.Favorite).ThenByDescending(x => x.LastLaunchAt).ThenBy(x => x.Title)"), "OrderByDescending(Favorite)");
            Check("VM：收藏保存失败走 TrySaveLibrary(\"保存收藏状态\") 并回滚/给失败状态",
                vmCode.Contains("TrySaveLibrary(\"保存收藏状态\")") && vmCode.Contains("live.Favorite = oldValue;") && vmCode.Contains("收藏未保存，收藏状态未改变"), "rollback");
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
