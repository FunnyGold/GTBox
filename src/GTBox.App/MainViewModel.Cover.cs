using System.Diagnostics;
using System.IO;
using GTBox.Core;
using GTBox.Core.Covers;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>游戏库封面：素材优先、截图兜底、图标最后。</summary>
public partial class MainViewModel
{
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
        var oldCoverPath = game.CoverPath;
        game.CoverPath = path;
        if (!TrySaveLibrary("保存封面记录"))
        {
            game.CoverPath = oldCoverPath;
            CoverStatus = "封面未能保存：游戏库原记录未被覆盖";
            if (ReferenceEquals(game, SelectedGame))
            {
                OnPropertyChanged(nameof(CoverImagePath));
                OnPropertyChanged(nameof(CoverSourceText));
            }
            return;
        }
        if (ReferenceEquals(game, SelectedGame))
        {
            OnPropertyChanged(nameof(CoverImagePath));
            OnPropertyChanged(nameof(CoverSourceText));
        }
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
        OnPropertyChanged(nameof(CoverImagePath));
        OnPropertyChanged(nameof(CoverSourceText));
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
        var changed = new List<(GameEntry Game, string OldCoverPath)>();
        try
        {
            for (int i = 0; i < pending.Count; i++)
            {
                var game = pending[i];
                BusyText = $"封面 {i + 1}/{pending.Count}：{game.DisplayTitle}";
                var result = await Task.Run(() => CoverService.FromAssets(game) ?? CoverService.FromExeIcon(game));
                if (result is null) { skip++; continue; }
                changed.Add((game, game.CoverPath));
                game.CoverPath = result.Value.path;
                ok++;
            }
            if (changed.Count > 0 && !TrySaveLibrary("保存批量封面记录"))
            {
                foreach (var item in changed) item.Game.CoverPath = item.OldCoverPath;
                CoverStatus = "批量封面未能保存：已恢复原封面记录";
                OnPropertyChanged(nameof(SelectedGame));
                OnPropertyChanged(nameof(CoverImageText));
                return;
            }
            OnPropertyChanged(nameof(SelectedGame));
            OnPropertyChanged(nameof(CoverImageText));
            CoverStatus = $"批量封面：成功 {ok} 个，{skip} 个没找到素材";
            Ui.Info($"完成：{ok} 个已设置封面。\n{skip} 个没找到素材（这些可以启动后截图）。");
        }
        catch (Exception ex)
        {
            Ui.Error("批量封面失败：" + ex.Message);
        }
    }

    public string CoverImageText => SelectedGame is null ? "" : CoverImagePath;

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
