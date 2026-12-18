using System.Diagnostics;
using System.IO;
using GTBox.Core;
using GTBox.Core.Covers;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>游戏库封面：素材优先、截图兜底、图标最后。</summary>
public partial class MainViewModel
{
    // 封面“生成 → 写游戏库 → 切换记录”作为一个整体串行化，避免自动/手动同时操作同一游戏时旧结果覆盖新结果。
    private readonly SemaphoreSlim _coverMutationGate = new(1, 1);
    private Task? _coverBackfillTask;

    /// <summary>
    /// 扫描合并完成并成功保存后，在后台为缺封面的新/已有条目补封面。
    /// 调用方可等待这个任务；正常界面无需等待（不阻塞扫描返回与取消语义）。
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

    public bool AutoCoverOnLaunch
    {
        get => Settings.AutoCoverOnLaunch;
        set
        {
            if (Settings.AutoCoverOnLaunch == value) return;
            Settings.AutoCoverOnLaunch = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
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
        RefreshCoverPresentation(game);
        CoverStatus = "已清除封面";
    }

    private async Task AutoCoverAllAsync()
    {
        var pending = Games.Where(g => !g.HasCover && g.Exists).ToList();
        if (pending.Count == 0) { Ui.Info("所有游戏都已经有封面了。"); return; }
        if (!Ui.Confirm($"给 {pending.Count} 个还没有封面的游戏自动找封面？\n只用游戏素材和程序图标，不截图。"))
            return;

        using var autoCoverBusy = AcquireBusy("批量封面");
        int ok = 0, skip = 0;
        var changed = new List<(GameEntry Game, string OldCoverPath, string NewCoverPath)>();
        var saved = false;
        await _coverMutationGate.WaitAsync();
        try
        {
            for (int i = 0; i < pending.Count; i++)
            {
                var game = pending[i];
                BusyText = $"封面 {i + 1}/{pending.Count}：{game.DisplayTitle}";
                var result = await Task.Run(() => CoverService.FromAssets(game) ?? CoverService.FromExeIcon(game));
                if (result is null) { skip++; continue; }
                changed.Add((game, game.CoverPath, result.Value.path));
                game.CoverPath = result.Value.path;
                ok++;
            }
            if (changed.Count > 0 && !TrySaveLibrary("保存批量封面记录"))
            {
                foreach (var item in changed)
                {
                    item.Game.CoverPath = item.OldCoverPath;
                    CoverService.DeleteCoverFile(item.NewCoverPath);
                }
                CoverStatus = "批量封面未能保存：已恢复原封面记录";
                OnPropertyChanged(nameof(SelectedGame));
                OnPropertyChanged(nameof(CoverImageText));
                return;
            }
            saved = true;
            foreach (var item in changed)
            {
                if (!string.Equals(item.OldCoverPath, item.NewCoverPath, StringComparison.OrdinalIgnoreCase))
                    CoverService.DeleteCoverFile(item.OldCoverPath);
                RefreshCoverPresentation(item.Game);
            }
            OnPropertyChanged(nameof(SelectedGame));
            OnPropertyChanged(nameof(CoverImageText));
            CoverStatus = $"批量封面：成功 {ok} 个，{skip} 个没找到素材";
            Ui.Info($"完成：{ok} 个已设置封面。\n{skip} 个没找到素材（这些可以启动后截图）。");
        }
        catch (Exception ex)
        {
            if (!saved)
            {
                foreach (var item in changed)
                {
                    item.Game.CoverPath = item.OldCoverPath;
                    CoverService.DeleteCoverFile(item.NewCoverPath);
                }
            }
            Ui.Error("批量封面失败：" + ex.Message);
        }
        finally
        {
            _coverMutationGate.Release();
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

    /// <summary>
    /// 扫描合并后调用（UI 线程）：只在后台为“这次扫描合并过且仍没有封面记录”的条目补图。
    /// 不等待返回；每个条目的生成、记录保存、旧图清理都在后台/异步中完成。失败只写日志，不影响已入库游戏。
    /// </summary>
    private void StartAutoCoverBackfill(IEnumerable<string> gameIds)
    {
        var ids = gameIds.Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return;
        var previous = Volatile.Read(ref _coverBackfillTask) ?? Task.CompletedTask;
        var next = Task.Run(async () =>
        {
            try { await previous.ConfigureAwait(false); } catch { }
            await BackfillMissingCoversAsync(ids).ConfigureAwait(false);
        });
        Volatile.Write(ref _coverBackfillTask, next);
    }

    private async Task BackfillMissingCoversAsync(List<string> ids)
    {
        foreach (var id in ids)
        {
            string? newPath = null;
            var keepNewFile = false;
            await _coverMutationGate.WaitAsync().ConfigureAwait(false);
            try
            {
                var live = Library.Get(id);
                // 等锁期间用户可能已手动设图/清除或移除条目：提交前以当场记录为准，已有封面绝不覆盖。
                if (live is null || !string.IsNullOrWhiteSpace(live.CoverPath)) continue;

                try
                {
                    var result = await Task.Run(() => TryGenerateAutoCover(live)).ConfigureAwait(false);
                    if (result is null) continue;
                    newPath = result.Value.path;
                }
                catch (Exception ex)
                {
                    Log.Warn($"自动封面生成失败（{id}），游戏已正常入库：" + ex.Message);
                    continue;
                }

                var generated = newPath!;
                var committed = await RunOnUiAsync(() =>
                {
                    var current = Library.Get(id);
                    if (current is null || !ReferenceEquals(current, live) ||
                        !string.IsNullOrWhiteSpace(live.CoverPath) || !File.Exists(generated))
                        return false;
                    var oldCoverPath = live.CoverPath; // 必为空；保留变量便于将来兼容非空脏记录。
                    live.CoverPath = generated;
                    if (!TrySaveLibrary("保存自动封面记录", showDialog: false))
                    {
                        live.CoverPath = oldCoverPath;
                        Log.Warn($"自动封面记录未能保存（{id}）：{Library.LastSaveError ?? "游戏库写入失败"}；原记录已恢复");
                        return false;
                    }
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(oldCoverPath) &&
                            !string.Equals(oldCoverPath, generated, StringComparison.OrdinalIgnoreCase))
                            CoverService.DeleteCoverFile(oldCoverPath);
                        RefreshCoverPresentation(live);
                    }
                    catch (Exception ex) { Log.Warn("自动封面已保存，但刷新界面通知失败：" + ex.Message); }
                    return true;
                }).ConfigureAwait(false);
                keepNewFile = committed;
            }
            catch (Exception ex)
            {
                Log.Warn($"自动封面后台补全异常（{id}），不影响游戏入库：" + ex.Message);
            }
            finally
            {
                if (!keepNewFile) CoverService.DeleteCoverFile(newPath);
                _coverMutationGate.Release();
            }
        }
    }

    // ───────────────────────── 启动后自动 ─────────────────────────

    /// <summary>启动游戏后调用：没封面就按「素材 → 截图 → 图标」找一张。</summary>
    private async Task AutoCoverAsync(GameEntry game)
    {
        if (!AutoCoverOnLaunch || game.HasCover) return;
        try
        {
            CoverStatus = $"正在为《{game.DisplayTitle}》找封面…";

            var asset = await Task.Run(() => CoverService.FromAssets(game));
            if (asset is not null)
            {
                ApplyCover(game, asset.Value.path, asset.Value.source);
                return;
            }

            var shot = await CaptureAsync(game, TimeSpan.FromSeconds(25), bringToFront: false, ct: CancellationToken.None);
            if (shot is not null)
            {
                ApplyCover(game, shot, "启动后截图");
                return;
            }

            var icon = await Task.Run(() => CoverService.FromExeIcon(game));
            if (icon is not null) ApplyCover(game, icon.Value.path, icon.Value.source);
            else CoverStatus = "";
        }
        catch (Exception ex)
        {
            Log.Warn("自动封面失败：" + ex.Message);
            CoverStatus = "自动封面失败：" + ex.Message;
        }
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
