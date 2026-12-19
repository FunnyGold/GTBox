using System.Diagnostics;
using System.IO;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Covers;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>一次后台补全的结果；供“补全缺失封面”按钮/测试展示，不表示手动截图结果。</summary>
public sealed record CoverBackfillSummary(int Total, int Succeeded, int NotFound, int Skipped, int Failed);

/// <summary>游戏库封面：自动补全只用素材/图标（不启动游戏不截图），单游戏手动操作仍可选择截图。</summary>
public partial class MainViewModel
{
    // 封面“生成 → 写游戏库 → 切换记录”作为一个整体串行化，避免自动/手动同时操作同一游戏时旧结果覆盖新结果。
    private readonly SemaphoreSlim _coverMutationGate = new(1, 1);
    private readonly object _coverQueueLock = new();
    private readonly object _coverBackfillStateLock = new();
    private Task? _coverBackfillTask;
    private Dictionary<string, string>? _coverBackfillMarks;
    private const string CoverBackfillStateFileName = "cover-backfill-state.json";
    private const string CoverBackfillMarkFailed = "failed";
    private const string CoverBackfillMarkCleared = "cleared";

    /// <summary>
    /// 当前排队的后台封面补全任务（启动/刷新补全、扫描补全、手动批量补全均串行排入同一队列）。
    /// 调用方可等待这个任务；正常界面无需等待（不阻塞启动、扫描返回与取消语义）。
    /// </summary>
    public Task AutoCoverBackfillTask => Volatile.Read(ref _coverBackfillTask) ?? Task.CompletedTask;

    /// <summary>
    /// 某个游戏的封面记录已成功变更（自动或手动）。可能在 UI 线程触发；订阅方应视需要自行 Dispatcher 切回，
    /// 并让对应卡片重新求值 CoverPath（Shell 可用 card.NotifyCoverChanged() 或重建卡片）。
    /// </summary>
    public event Action<GameEntry>? CoverChanged;

    private static async Task<T> RunOnUiAsync<T>(Func<T> action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
            return await dispatcher.InvokeAsync(action).Task.ConfigureAwait(false);
        return action();
    }

    private static Task RunOnUiAsync(Action action)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
            return dispatcher.InvokeAsync(action).Task;
        action();
        return Task.CompletedTask;
    }

    /// <summary>只生成并落新文件，不碰旧封面记录/旧文件；失败安静返回 null。</summary>
    private static (string path, string source)? TryGenerateAutoCover(GameEntry game)
    {
        try
        {
            return CoverService.FromAssets(game) ?? CoverService.FromExeIcon(game);
        }
        catch (Exception ex)
        {
            Log.Warn("自动生成封面失败（不影响入库）：" + ex.Message);
            return null;
        }
    }

    private void RaiseCoverChanged(GameEntry game)
    {
        var handlers = CoverChanged;
        if (handlers is null) return;
        foreach (Action<GameEntry> handler in handlers.GetInvocationList())
        {
            try { handler(game); }
            catch (Exception ex) { Log.Warn("封面变更通知订阅方失败：" + ex.Message); }
        }
    }

    /// <summary>封面记录已成功保存后：刷新详情字段并通知卡片订阅方。通知异常不影响成功状态。</summary>
    private void RefreshCoverPresentation(GameEntry game)
    {
        try
        {
            if (ReferenceEquals(game, SelectedGame))
            {
                OnPropertyChanged(nameof(CoverImagePath));
                OnPropertyChanged(nameof(CoverSourceText));
                OnPropertyChanged(nameof(CoverImageText));
            }
        }
        catch (Exception ex) { Log.Warn("刷新封面详情失败：" + ex.Message); }
        RaiseCoverChanged(game);
    }

    // ───────────────────────── 自动补全的轻量记忆（避免每次启动对同一失败/已清除条目反复读素材） ─────────────────────────
    // 状态只存在本机 data\cover-backfill-state.json：gameId → failed（启动补过一次没找到/没保存成功）/ cleared（用户明确清除）。
    // 不写入 library.json，不改 Core 的 GameEntry 结构；成功设置封面后会删除该条记忆，用户再次清除则重新记为 cleared。
    // 明确点击“补全缺失封面”时强制重试全部缺封面条目（忽略 failed/cleared 记忆），但提交前仍以当场记录为准，不覆盖刚设的新封面。

    private sealed class CoverBackfillStateFile
    {
        public int Version { get; set; } = 1;
        public Dictionary<string, string> Marks { get; set; } = new();
    }

    private static string CoverBackfillStatePath => Path.Combine(AppPaths.DataDir, CoverBackfillStateFileName);

    private void SaveCoverBackfillMarksLocked()
    {
        string? temp = null;
        try
        {
            var marks = _coverBackfillMarks ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var path = CoverBackfillStatePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
            File.WriteAllText(temp, JsonSerializer.Serialize(new CoverBackfillStateFile { Marks = marks }));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            Log.Warn("保存封面补全记忆失败（本次仍在内存里防止重复尝试）：" + ex.Message);
            if (temp is not null) { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
        }
    }

    private void EnsureCoverBackfillMarksLocked()
    {
        if (_coverBackfillMarks is not null) return;
        var marks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var path = CoverBackfillStatePath;
            if (File.Exists(path))
            {
                var parsed = JsonSerializer.Deserialize<CoverBackfillStateFile>(File.ReadAllText(path));
                if (parsed?.Marks is not null)
                {
                    foreach (var kv in parsed.Marks)
                    {
                        if (string.IsNullOrWhiteSpace(kv.Key) || string.IsNullOrWhiteSpace(kv.Value)) continue;
                        if (kv.Value is not (CoverBackfillMarkFailed or CoverBackfillMarkCleared)) continue;
                        // 只保留当前库里仍存在的条目，避免删除游戏后状态文件无限增长。
                        if (Library.Get(kv.Key) is not null) marks[kv.Key] = kv.Value;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            // 记忆文件损坏/不可读只当空记忆（最多多尝试一次），绝不影响启动或封面页面。
            Log.Warn("读取封面补全记忆失败，将按空记忆继续：" + ex.Message);
        }
        _coverBackfillMarks = marks;
    }

    private bool HasCoverBackfillMark(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        lock (_coverBackfillStateLock)
        {
            EnsureCoverBackfillMarksLocked();
            return _coverBackfillMarks!.ContainsKey(id);
        }
    }

    private string? GetCoverBackfillMark(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        lock (_coverBackfillStateLock)
        {
            EnsureCoverBackfillMarksLocked();
            return _coverBackfillMarks!.TryGetValue(id, out var mark) ? mark : null;
        }
    }

    private void RemoveCoverBackfillMark(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        lock (_coverBackfillStateLock)
        {
            EnsureCoverBackfillMarksLocked();
            if (_coverBackfillMarks!.Remove(id)) SaveCoverBackfillMarksLocked();
        }
    }

    /// <summary>记录一次自动尝试失败（没素材/没保存成功）。若用户刚好明确清除过，则保留 cleared 意愿不覆盖。</summary>
    private void MarkCoverBackfillFailed(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        lock (_coverBackfillStateLock)
        {
            EnsureCoverBackfillMarksLocked();
            if (_coverBackfillMarks!.TryGetValue(id, out var existing) && existing == CoverBackfillMarkCleared) return;
            _coverBackfillMarks[id] = CoverBackfillMarkFailed;
            SaveCoverBackfillMarksLocked();
        }
    }

    /// <summary>用户明确清除某游戏封面且记录已成功落盘：启动/刷新自动补全不再违背其意愿重补，直到用户点“补全缺失封面”或再手动设置。</summary>
    private void MarkCoverClearedByUser(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        lock (_coverBackfillStateLock)
        {
            EnsureCoverBackfillMarksLocked();
            _coverBackfillMarks![id] = CoverBackfillMarkCleared;
            SaveCoverBackfillMarksLocked();
        }
    }

    public bool AutoCoverOnLaunch
    {
        get => Settings.AutoCoverOnLaunch;
        set
        {
            if (Settings.AutoCoverOnLaunch == value) return;
            Settings.AutoCoverOnLaunch = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
            // 从关闭切到开启时立即为当前库里仍缺封面的条目安排一次后台补全（不弹窗、不阻塞）。
            if (value) ScheduleStartupCoverBackfill();
        }
    }

    private string _coverStatus = "";
    public string CoverStatus
    {
        get => _coverStatus;
        private set { _coverStatus = value; OnPropertyChanged(); }
    }

    public AsyncRelayCommand AssetCoverCommand { get; private set; } = null!;
    public AsyncRelayCommand CaptureCoverCommand { get; private set; } = null!;
    public RelayCommand PickCoverCommand { get; private set; } = null!;
    public RelayCommand ClearCoverCommand { get; private set; } = null!;
    public AsyncRelayCommand AutoCoverAllCommand { get; private set; } = null!;

    private void InitCoverCommands()
    {
        AssetCoverCommand = new AsyncRelayCommand(UseAssetCoverAsync, () => SelectedGame != null && !Busy);
        CaptureCoverCommand = new AsyncRelayCommand(CaptureCoverAsync, () => SelectedGame != null && !Busy);
        PickCoverCommand = new RelayCommand(PickCover, () => SelectedGame != null);
        ClearCoverCommand = new RelayCommand(ClearCover, () => SelectedGame != null);
        AutoCoverAllCommand = new AsyncRelayCommand(AutoCoverAllAsync, () => Games.Count > 0 && !Busy);
    }

    private void RefreshCoverCommands()
    {
        AssetCoverCommand?.RaiseCanExecuteChanged();
        CaptureCoverCommand?.RaiseCanExecuteChanged();
        PickCoverCommand?.RaiseCanExecuteChanged();
        ClearCoverCommand?.RaiseCanExecuteChanged();
        AutoCoverAllCommand?.RaiseCanExecuteChanged();
    }

    private void ApplyCover(GameEntry game, string path, string source)
    {
        if (!File.Exists(path))
        {
            CoverService.DeleteCoverFile(path);
            CoverStatus = "封面文件已丢失，请重试";
            return;
        }
        var oldCoverPath = game.CoverPath;
        game.CoverPath = path;
        if (!TrySaveLibrary("保存封面记录"))
        {
            game.CoverPath = oldCoverPath;
            // 新图已生成但记录未落盘：回滚保留旧记录后，只删除本次新建且未被记录引用的新图。
            CoverService.DeleteCoverFile(path);
            CoverStatus = "封面未能保存：游戏库原记录未被覆盖";
            if (ReferenceEquals(game, SelectedGame))
            {
                OnPropertyChanged(nameof(CoverImagePath));
                OnPropertyChanged(nameof(CoverSourceText));
                OnPropertyChanged(nameof(CoverImageText));
            }
            return;
        }
        // 其他方式（手动选图/素材/截图）成功设置封面后，清掉过去的失败/已清除记忆；以后用户再清除会重新记为 cleared。
        RemoveCoverBackfillMark(game.Id);
        // 只有记录成功保存后才删旧图；删除范围仅限 covers 内旧记录指向的文件。
        if (!string.Equals(oldCoverPath, path, StringComparison.OrdinalIgnoreCase))
            CoverService.DeleteCoverFile(oldCoverPath);
        RefreshCoverPresentation(game);
        CoverStatus = $"封面已更新（{source}）";
        StatusText = $"已为《{game.DisplayTitle}》设置封面：{source}";
    }

    public string CoverSourceText =>
        SelectedGame is null ? "" : (SelectedGame.HasCover ? "当前：已设置封面" : "当前：没有封面（显示引擎名）");

    // ───────────────────────── 手动命令 ─────────────────────────

    private async Task UseAssetCoverAsync()
    {
        var game = SelectedGame;
        if (game is null) return;
        using var assetCoverBusy = AcquireBusy("读取游戏素材");
        BusyText = "正在读取游戏素材…";
        try
        {
            var result = await Task.Run(() => CoverService.FromAssets(game));
            if (result is null)
            {
                // 素材里有图标级别的也行，没有就明确告诉用户走截图
                var icon = await Task.Run(() => CoverService.FromExeIcon(game));
                if (icon is not null) { ApplyCover(game, icon.Value.path, icon.Value.source); return; }
                CoverStatus = "这个游戏里没找到可用的标题图片";
                Ui.Info("没在游戏目录里找到标题画面或图标。\n可以试试「截图当封面」（先启动游戏）。");
                return;
            }
            ApplyCover(game, result.Value.path, result.Value.source);
        }
        catch (Exception ex)
        {
            CoverStatus = "读取素材失败：" + ex.Message;
            Ui.Error("读取素材失败：" + ex.Message);
        }
    }

    private async Task CaptureCoverAsync()
    {
        var game = SelectedGame;
        if (game is null) return;
        using var captureCoverBusy = AcquireBusy("截图封面");
        BusyText = "正在等游戏窗口，画面稳定后自动截图…";
        CoverStatus = "等待游戏窗口…";
        try
        {
            var path = await CaptureAsync(game, TimeSpan.FromSeconds(90), bringToFront: true, ct: CancellationToken.None);
            if (path is null)
            {
                CoverStatus = "截图失败：没抓到可用画面";
                Ui.Info("没抓到可用画面。\n\n可能原因：游戏没在运行、窗口最小化，或者画面一直全黑。\n先启动游戏，进到标题画面再点一次。");
                return;
            }
            ApplyCover(game, path, "截图");
        }
        catch (Exception ex)
        {
            CoverStatus = "截图失败：" + ex.Message;
        }
    }

    private void PickCover()
    {
        var game = SelectedGame;
        if (game is null) return;
        var file = Ui.PickFile("图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif|所有文件|*.*", "选择封面图片");
        if (string.IsNullOrEmpty(file)) return;
        var path = CoverService.FromFile(game, file);
        if (path is null)
        {
            CoverStatus = "图片读取失败";
            Ui.Error("这个图片读不出来（格式不支持或文件损坏）。");
            return;
        }
        ApplyCover(game, path, "手动选择");
    }

    private void ClearCover()
    {
        var game = SelectedGame;
        if (game is null) return;
        var oldCoverPath = game.CoverPath;
        game.CoverPath = "";
        if (!TrySaveLibrary("清除封面记录"))
        {
            game.CoverPath = oldCoverPath;
            CoverStatus = "清除封面失败：游戏库原记录未被覆盖";
            return;
        }
        // 确认记录已落盘后才清理旧封面文件，避免保存失败时既丢记录又丢图片。
        CoverService.RemoveOld(game.Id);
        MarkCoverClearedByUser(game.Id);
        RefreshCoverPresentation(game);
        CoverStatus = "已清除封面";
    }

    private async Task AutoCoverAllAsync()
    {
        // 这里统计包含“已自动试过没找到/用户清除过”的缺封面条目：手动点按钮是明确要求强制重试。
        var pending = CollectMissingCoverIds(includeRemembered: true);
        if (pending.Count == 0) { Ui.Info("所有游戏都已经有封面了。"); return; }
        if (!Ui.Confirm($"给 {pending.Count} 个还没有封面的游戏自动找封面？\n只用游戏素材和程序图标，不启动游戏也不截图。"))
            return;

        using var autoCoverBusy = AcquireBusy("补全缺失封面");
        BusyText = $"正在后台补全缺失封面（{pending.Count} 个）…";
        try
        {
            // 与启动/扫描/手动共用同一个串行队列与逐条“查记录→生成→提交”实现；强制重试并忽略失败/已清除记忆。
            var summary = await BackfillAllMissingCoversAsync();
            OnPropertyChanged(nameof(SelectedGame));
            OnPropertyChanged(nameof(CoverImageText));
            CoverStatus = $"封面补全：成功 {summary.Succeeded} 个，{summary.NotFound} 个没找到可用素材或图标";
            var failedPart = summary.Failed > 0 ? $"\n{summary.Failed} 个因保存失败未完成，可稍后重试。" : "";
            Ui.Info($"完成：{summary.Succeeded} 个已设置封面。\n{summary.NotFound} 个没找到素材或图标（这些可以启动后手动截图）。{failedPart}");
        }
        catch (Exception ex)
        {
            Ui.Error("补全缺失封面失败：" + ex.Message);
        }
    }

    public string CoverImageText => SelectedGame is null ? "" : CoverImagePath;

    // ───────────────────────── 添加/扫描自动封面 + 手动选图 API ─────────────────────────

    /// <summary>
    /// 手动给游戏设置封面（供“更多 → 添加封面…”菜单调用）。读取/缩放/编码在后台线程完成，不阻塞 UI；
    /// 新图先写入 covers 下的全新唯一文件，游戏库保存成功后才替换 CoverPath 并清理旧记录指向的旧图。
    /// 失败不会抛出到调用方，也不会改动原 CoverPath/旧图；返回 (false, 可展示的中文原因)。
    /// 调用约定：<c>var (ok, error) = await _vm.ApplyCoverFromFileAsync(card.Game, file);</c>
    /// 成功后本方法已触发 <see cref="CoverChanged"/>，Shell 可据此对匹配卡片调用 NotifyCoverChanged()/刷新；
    /// 若在 UI 线程 await，随后直接刷新该卡片即可。
    /// </summary>
    public async Task<(bool ok, string error)> ApplyCoverFromFileAsync(GameEntry game, string file)
    {
        if (game is null) return (false, "未指定要设置封面的游戏");
        if (string.IsNullOrWhiteSpace(file)) return (false, "未选择封面图片");

        string? newPath = null;
        var keepNewFile = false;
        try
        {
            await _coverMutationGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var live = Library.Get(game.Id ?? "");
                if (live is null) return (false, "该游戏不在当前游戏库中，无法设置封面");
                if (!File.Exists(file)) return (false, "找不到所选图片文件");

                newPath = await Task.Run(() => CoverService.FromFile(live, file)).ConfigureAwait(false);
                if (string.IsNullOrEmpty(newPath))
                    return (false, "图片读取失败：格式不支持、文件已损坏或封面写入失败");

                var outcome = await RunOnUiAsync(() =>
                {
                    var generated = newPath!;
                    var current = Library.Get(live.Id ?? "");
                    if (!ReferenceEquals(current, live))
                        return (ok: false, error: "游戏条目已变化，请刷新后重试", saved: false);
                    if (!File.Exists(generated))
                        return (ok: false, error: "新封面文件在处理期间丢失，请重试", saved: false);

                    var oldCoverPath = live.CoverPath;
                    live.CoverPath = generated;
                    if (!TrySaveLibrary("保存手动封面记录", showDialog: false))
                    {
                        var reason = string.IsNullOrWhiteSpace(Library.LastSaveError)
                            ? "游戏库未能写入"
                            : Library.LastSaveError!;
                        live.CoverPath = oldCoverPath;
                        return (ok: false, error: "保存封面记录失败：" + reason, saved: false);
                    }

                    // 从这里开始记录已成功落盘，后续通知即使异常也不能返回失败并删掉新图。
                    try
                    {
                        RemoveCoverBackfillMark(live.Id);
                        if (!string.Equals(oldCoverPath, generated, StringComparison.OrdinalIgnoreCase))
                            CoverService.DeleteCoverFile(oldCoverPath);
                        CoverStatus = "封面已更新（手动选择）";
                        StatusText = $"已为《{live.DisplayTitle}》设置封面：手动选择";
                        RefreshCoverPresentation(live);
                    }
                    catch (Exception ex) { Log.Warn("手动封面已保存，但刷新界面通知失败：" + ex.Message); }
                    return (ok: true, error: "", saved: true);
                }).ConfigureAwait(false);
                keepNewFile = outcome.saved;
                return (outcome.ok, outcome.error);
            }
            finally
            {
                _coverMutationGate.Release();
            }
        }
        catch (Exception ex)
        {
            Log.Warn("手动设置封面异常：" + ex.Message);
            return (false, "设置封面失败：" + ex.Message);
        }
        finally
        {
            // 只有新记录成功落盘才保留新图；解析/保存失败都删除本次新建文件，旧图和旧记录保持原样。
            if (!keepNewFile) CoverService.DeleteCoverFile(newPath);
        }
    }

    // ───────────────────────── 后台封面补全（启动/刷新、扫描、手动按钮共用） ─────────────────────────

    /// <summary>自动补全的候选：有可用的 Exe/RootDir（至少一个非空且实际存在）、CoverPath 为空。
    /// 不按 HasCover 判断，避免 CoverPath 非空但文件丢失的旧记录被重新生成覆盖；这类交给用户手动更换。</summary>
    private static bool HasBackfillSource(GameEntry game)
        => (!string.IsNullOrWhiteSpace(game.ExePath) && File.Exists(game.ExePath)) ||
           (!string.IsNullOrWhiteSpace(game.RootDir) && Directory.Exists(game.RootDir));

    private List<string> CollectMissingCoverIds(bool includeRemembered)
    {
        var ids = new List<string>();
        foreach (var g in Games.ToList())
        {
            if (string.IsNullOrWhiteSpace(g.Id) || !string.IsNullOrWhiteSpace(g.CoverPath) || !HasBackfillSource(g)) continue;
            if (!includeRemembered && HasCoverBackfillMark(g.Id)) continue;
            ids.Add(g.Id);
        }
        return ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>所有封面后台任务排成一条 FIFO 链：前一个完成（无论成败）才开始下一个；同链内不并发读素材/写库。</summary>
    private Task<T> EnqueueCoverWork<T>(Func<Task<T>> work)
    {
        lock (_coverQueueLock)
        {
            var previous = _coverBackfillTask ?? Task.CompletedTask;
            var next = Task.Run(async () =>
            {
                try { await previous.ConfigureAwait(false); } catch { }
                return await work().ConfigureAwait(false);
            });
            _coverBackfillTask = next;
            return next;
        }
    }

    /// <summary>启动/刷新后调用（UI 线程）：AutoBackfill 开启时，为 existing 且缺封面、未被记忆为失败/已清除的条目后台补素材封面。</summary>
    private void ScheduleStartupCoverBackfill()
    {
        if (!AutoCoverOnLaunch) return;
        var ids = CollectMissingCoverIds(includeRemembered: false);
        if (ids.Count == 0) return;
        _ = EnqueueCoverWork(() => BackfillMissingCoversAsync(ids, forceRetry: false, isStartupAuto: true));
    }

    /// <summary>
    /// 公开的“补全缺失封面”后台入口（供库页按钮/测试调用；不含确认框/弹窗/Info，不阻塞调用线程）。
    /// 强制重试所有仍缺封面的有效条目，包括此前自动没找到素材或用户清除过的；已有封面绝不覆盖，不启动游戏、不截图。
    /// 与启动/扫描补全共用同一 FIFO 队列；调用方 await 本任务即可拿结果，也可用 <see cref="AutoCoverBackfillTask"/> 等后台任务。
    /// 建议调用方在 UI 线程发起并自行显示 Busy/结果提示；Shell 现有 AutoCoverAllCommand 已改造成调用本方法（带确认/Busy/Info）。
    /// </summary>
    public Task<CoverBackfillSummary> BackfillAllMissingCoversAsync()
    {
        var ids = CollectMissingCoverIds(includeRemembered: true);
        return EnqueueCoverWork(() => BackfillMissingCoversAsync(ids, forceRetry: true, isStartupAuto: false));
    }

    /// <summary>
    /// 扫描合并后调用（UI 线程）：只在后台为“这次扫描合并过且仍没有封面记录”的条目补图。
    /// 不等待返回；与启动/按钮共用队列。只补本次指定 ID，不扫描整库。
    /// </summary>
    private void StartAutoCoverBackfill(IEnumerable<string> gameIds)
    {
        var ids = gameIds.Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return;
        _ = EnqueueCoverWork(() => BackfillMissingCoversAsync(ids, forceRetry: false, isStartupAuto: false));
    }

    private async Task<CoverBackfillSummary> BackfillMissingCoversAsync(List<string> ids, bool forceRetry, bool isStartupAuto)
    {
        int succeeded = 0, notFound = 0, skipped = 0, failed = 0;
        for (var index = 0; index < ids.Count; index++)
        {
            var id = ids[index];
            // 启动自动补全期间用户把开关关掉：立即停止后续条目（已处理的保持已保存结果）。
            if (isStartupAuto && !AutoCoverOnLaunch)
            {
                skipped += ids.Count - index;
                break;
            }

            string? newPath = null;
            var keepNewFile = false;
            await _coverMutationGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var live = Library.Get(id);
                // 等锁期间用户可能已手动设图/清除或移除条目：提交前以当场记录为准，已有封面绝不覆盖。
                if (live is null || !string.IsNullOrWhiteSpace(live.CoverPath) || !HasBackfillSource(live))
                {
                    skipped++;
                    continue;
                }
                // 启动/扫描尊重失败/已清除记忆；手动按钮 force 会忽略记忆并先清掉旧标记，
                // 这样若用户在本次生成期间又点了“清除封面”，新写下的 cleared 能被下面提交检查发现并放弃。
                if (!forceRetry && HasCoverBackfillMark(id))
                {
                    skipped++;
                    continue;
                }
                if (forceRetry) RemoveCoverBackfillMark(id);

                try
                {
                    var result = await Task.Run(() => TryGenerateAutoCover(live)).ConfigureAwait(false);
                    if (result is null)
                    {
                        notFound++;
                        MarkCoverBackfillFailed(id); // 若期间用户清除，此方法会保留 cleared
                        continue;
                    }
                    newPath = result.Value.path;
                }
                catch (Exception ex)
                {
                    failed++;
                    MarkCoverBackfillFailed(id);
                    Log.Warn($"自动封面生成失败（{id}），游戏已正常入库：" + ex.Message);
                    continue;
                }

                var generated = newPath!;
                // 提交结果：0=已提交；1=条目已变化/已有新封面（不覆盖）；2=文件缺失或用户刚清除；3=游戏库保存失败。
                var outcome = await RunOnUiAsync(() =>
                {
                    var current = Library.Get(id);
                    if (current is null || !ReferenceEquals(current, live) || !string.IsNullOrWhiteSpace(live.CoverPath))
                        return 1;
                    if (GetCoverBackfillMark(id) == CoverBackfillMarkCleared || !File.Exists(generated))
                        return 2;
                    var oldCoverPath = live.CoverPath; // 必为空；保留变量便于将来兼容非空脏记录。
                    live.CoverPath = generated;
                    if (!TrySaveLibrary("保存自动封面记录", showDialog: false))
                    {
                        live.CoverPath = oldCoverPath;
                        Log.Warn($"自动封面记录未能保存（{id}）：{Library.LastSaveError ?? "游戏库写入失败"}；原记录已恢复");
                        return 3;
                    }
                    // 先清记忆：若之后用户清除，会重新记为 cleared，不会被本次成功误删。
                    RemoveCoverBackfillMark(id);
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(oldCoverPath) &&
                            !string.Equals(oldCoverPath, generated, StringComparison.OrdinalIgnoreCase))
                            CoverService.DeleteCoverFile(oldCoverPath);
                        RefreshCoverPresentation(live);
                    }
                    catch (Exception ex) { Log.Warn("自动封面已保存，但刷新界面通知失败：" + ex.Message); }
                    return 0;
                }).ConfigureAwait(false);

                switch (outcome)
                {
                    case 0:
                        succeeded++;
                        keepNewFile = true;
                        break;
                    case 2:
                        skipped++;
                        // 生成的文件缺失可能是用户刚清除（已被 ClearCover 记为 cleared）；未清除的异常缺失才记失败。
                        MarkCoverBackfillFailed(id);
                        break;
                    case 3:
                        failed++;
                        MarkCoverBackfillFailed(id);
                        break;
                    default:
                        skipped++;
                        break;
                }
            }
            catch (Exception ex)
            {
                failed++;
                MarkCoverBackfillFailed(id);
                Log.Warn($"自动封面后台补全异常（{id}），不影响游戏入库：" + ex.Message);
            }
            finally
            {
                if (!keepNewFile) CoverService.DeleteCoverFile(newPath);
                _coverMutationGate.Release();
            }
        }
        return new CoverBackfillSummary(ids.Count, succeeded, notFound, skipped, failed);
    }

    /// <summary>等窗口出现 → 等画面稳定 → 存图。</summary>
    private async Task<string?> CaptureAsync(GameEntry game, TimeSpan waitWindow, bool bringToFront, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + waitWindow;
        IntPtr hwnd = IntPtr.Zero;
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            var found = await Task.Run(() => CoverService.FindRunningWindow(game), ct);
            if (found is not null)
            {
                hwnd = found.Value.hwnd;
                if (WindowCapture.IsCapturable(hwnd)) break;
            }
            await Task.Delay(500, ct).ContinueWith(_ => { });
        }
        if (hwnd == IntPtr.Zero) return null;

        if (bringToFront) WindowCapture.TryBringToForeground(hwnd);
        else if (!WindowCapture.IsForeground(hwnd))
        {
            // 自动模式下不抢焦点：不在前台就先等一会儿，实在不行放弃（PrintWindow 也常黑）
            for (int i = 0; i < 10 && !WindowCapture.IsForeground(hwnd); i++)
                await Task.Delay(500, ct).ContinueWith(_ => { });
        }

        var options = new CaptureReadiness
        {
            MinWait = TimeSpan.FromSeconds(bringToFront ? 2 : 4),
            MaxWait = TimeSpan.FromSeconds(bringToFront ? 20 : 18)
        };
        var (path, log) = await Task.Run(
            () => CoverService.CaptureFromWindow(game, hwnd, options, ct), ct);
        CoverStatus = "截图：" + log;
        Log.Info("封面截图：" + log);
        return path;
    }
}
