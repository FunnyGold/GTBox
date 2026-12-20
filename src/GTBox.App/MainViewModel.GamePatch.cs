using System.IO;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// 可分享汉化补丁包（.gtboxpatch）的 VM 入口。
/// 命令用懒加载属性暴露，无需修改 MainViewModel.cs 构造函数即可被 XAML/命令面板绑定。
/// 导入只改当前项目并 await ProjectSaveQueue 保存（失败回滚），绝不修改游戏文件；写回游戏仍由用户另行触发「写回游戏文件…」。
/// </summary>
public partial class MainViewModel
{
    private AsyncRelayCommand? _exportGamePatchCommand;
    private AsyncRelayCommand? _importGamePatchCommand;
    private string _lastGamePatchSummary = "";
    private GamePatchExportResult? _lastGamePatchExport;
    private GamePatchImportResult? _lastGamePatchImport;
    private GamePatchImportResult? _lastGamePatchPreview;
    private bool _gamePatchExactOnly;

    /// <summary>
    /// F-28 可选“仅精确匹配（File+Locator）”开关：默认 false = 现有行为（精确优先，精确未命中才按原文回填）；
    /// true = 补丁预检/导入只接受 File+Locator+Original 精确命中，未精确命中的行保持未匹配、不回退按原文回填且不写任何段。
    /// 仅会话级选项（不写入 AppSettings，不新增设置 key，旧 settings 完全兼容；每次启动默认关闭即保持现有安全策略）。
    /// </summary>
    public bool GamePatchExactOnly
    {
        get => _gamePatchExactOnly;
        set
        {
            if (_gamePatchExactOnly == value) return;
            _gamePatchExactOnly = value;
            OnPropertyChanged();
        }
    }

    /// <summary>导出可分享汉化补丁包（交互式：选保存路径）。CanExecute: Project != null && !Busy。</summary>
    public AsyncRelayCommand ExportGamePatchCommand =>
        _exportGamePatchCommand ??= new AsyncRelayCommand(ExportGamePatchInteractiveAsync, () => Project is not null && !Busy);

    /// <summary>导入可分享汉化补丁包（交互式：选文件 → 预检 → 确认 → 合并保存）。CanExecute: Project != null && !Busy。</summary>
    public AsyncRelayCommand ImportGamePatchCommand =>
        _importGamePatchCommand ??= new AsyncRelayCommand(ImportGamePatchInteractiveAsync, () => Project is not null && !Busy);

    public string LastGamePatchSummary
    {
        get => _lastGamePatchSummary;
        private set { if (_lastGamePatchSummary == value) return; _lastGamePatchSummary = value; OnPropertyChanged(); }
    }

    public GamePatchExportResult? LastGamePatchExport
    {
        get => _lastGamePatchExport;
        private set { _lastGamePatchExport = value; OnPropertyChanged(); }
    }

    public GamePatchImportResult? LastGamePatchImport
    {
        get => _lastGamePatchImport;
        private set { _lastGamePatchImport = value; OnPropertyChanged(); }
    }

    /// <summary>最近一次预检结果（供确认弹窗/界面显示，不修改项目）。</summary>
    public GamePatchImportResult? LastGamePatchPreview
    {
        get => _lastGamePatchPreview;
        private set { _lastGamePatchPreview = value; OnPropertyChanged(); }
    }

    /// <summary>
    /// 纯方法导出：生成 .gtboxpatch（临时文件 → 原子落盘）。只导出当前项目已译且原文/译文非空、未排除、控制码结构一致的段落；
    /// options 为空 = 全项目、包含 GameId 提示（仅提示）、默认安全上限。绝不导出路径/Key/游戏资源。
    /// </summary>
    public async Task<GamePatchExportResult> ExportGamePatchAsync(string path, GamePatchOptions? options = null)
    {
        var project = Project ?? throw new InvalidOperationException("没有已加载的翻译项目，无法导出补丁包");
        options ??= new GamePatchOptions();
        // 在调用线程做浅拷贝，避免后台导出时 UI 线程增删 Segments 造成集合修改异常。
        var snapshot = new TranslationProject
        {
            GameId = project.GameId,
            GameTitle = SelectedGame?.DisplayTitle ?? project.GameTitle,
            EngineId = project.EngineId,
            SourceLang = project.SourceLang,
            TargetLang = project.TargetLang,
            UpdatedAt = project.UpdatedAt,
            Segments = project.Segments.ToList()
        };
        var result = await Task.Run(() => GamePatch.Export(path, snapshot, options));
        LastGamePatchExport = result;
        LastGamePatchSummary = result.Summary;
        StatusText = result.Summary;
        Log.Info(result.Summary + " → " + result.Path);
        return result;
    }

    /// <summary>只读预检补丁包（同步读文件+校验+按当前项目计算匹配；不修改项目）。交互命令在后台线程调用它。未显式传 strategy 时沿用当前 <see cref="GamePatchExactOnly"/>。</summary>
    public GamePatchImportResult PreviewGamePatchImport(string path, GamePatchImportStrategy? strategy = null)
    {
        var project = Project ?? throw new InvalidOperationException("没有已加载的翻译项目，无法预检补丁包");
        var preview = GamePatch.Preview(path, project, strategy ?? new GamePatchImportStrategy { ExactOnly = GamePatchExactOnly });
        LastGamePatchPreview = preview;
        LastGamePatchSummary = preview.Summary;
        return preview;
    }

    /// <summary>
    /// 纯方法导入：先完整校验补丁包（若传了 preview 还校验归档 SHA-256 未在预检后被替换），再合并到当前项目，
    /// await ProjectSaveQueue 落盘后刷新界面。已有译文默认保留（skipExisting）；strategy.ExistingPolicy="overwriteExisting" 可覆盖。
    /// 保存失败/冲突时 Core 已回滚内存并抛 GamePatchSaveException（绝不假成功）；本方法不修改游戏文件。
    /// F-05：解压/SHA-256/匹配由 Core 在后台线程基于轻量快照计算，await 默认回到 UI 线程后才应用段落、入队保存并在下面刷新界面，
    /// 因此确认导入后不会在 UI 线程同步卡住；await 之后（本方法内）的 VM 属性/集合刷新仍在 UI 线程。
    /// </summary>
    public async Task<GamePatchImportResult> ImportGamePatchAsync(string path, GamePatchImportResult? preview = null, GamePatchImportStrategy? strategy = null)
    {
        var project = Project ?? throw new InvalidOperationException("没有已加载的翻译项目，无法导入补丁包");
        var result = await GamePatch.ImportAsync(path, project, strategy ?? new GamePatchImportStrategy { ExactOnly = GamePatchExactOnly },
            persist: p => ProjectSaveQueue.Enqueue(p, "import-game-patch"),
            expectedArchiveSha256: preview?.ArchiveSha256);
        LastGamePatchImport = result;
        LastGamePatchSummary = result.Summary;
        StatusText = result.Summary;
        if (result.ChangedSegments > 0 && result.Saved)
        {
            // 刷新翻译列表/统计/校对视图（与查找替换/术语替换采用相同刷新路径）。
            ApplyFilter();
            MarkTranslationsEdited();
            RefreshStats();
            ProofreadDataChanged?.Invoke();
        }
        OnPropertyChanged(nameof(StatsText));
        Log.Info(result.Summary + " ← " + result.Path);
        return result;
    }

    private async Task ExportGamePatchInteractiveAsync()
    {
        var project = Project;
        if (project is null) return;
        var title = SelectedGame?.DisplayTitle ?? project.GameTitle;
        var safeTitle = string.Join("_", (string.IsNullOrWhiteSpace(title) ? "GTBox" : title).Split(Path.GetInvalidFileNameChars()));
        var path = Ui.SaveFile("GTBox 汉化补丁包 (*.gtboxpatch)|*.gtboxpatch", safeTitle + ".gtboxpatch", "导出可分享汉化补丁包");
        if (string.IsNullOrWhiteSpace(path)) return;

        using var busy = AcquireBusy("导出汉化补丁包");
        BusyText = "正在导出汉化补丁包…";
        try
        {
            var r = await ExportGamePatchAsync(path);
            Ui.Info($"已导出可分享汉化补丁包：\n{path}\n\n" +
                    $"含 {r.RowCount} 条已译文本（只导出原文/译文与定位元数据，{r.Bytes:N0} 字节）。\n" +
                    $"语言对：{r.SourceLang} → {r.TargetLang}；引擎：{r.Engine}\n" +
                    (r.SkippedControlCodeMismatch > 0 ? $"跳过控制码结构不一致的译文 {r.SkippedControlCodeMismatch} 条\n" : "") +
                    (r.SkippedUnsafePath > 0 ? $"跳过不安全路径 {r.SkippedUnsafePath} 条\n" : "") +
                    (r.DuplicatesRemoved > 0 ? $"去重 {r.DuplicatesRemoved} 条\n" : "") +
                    "\n包内不包含游戏资源、可执行文件、存档、API Key、翻译缓存或任何绝对路径。\n" +
                    "导出不会修改游戏文件；接收方导入补丁后也需自行点「写回游戏文件…」。");
        }
        catch (Exception ex)
        {
            Ui.Error("导出汉化补丁包失败：" + ex.Message);
        }
    }

    private async Task ImportGamePatchInteractiveAsync()
    {
        var project = Project;
        if (project is null) return;
        var path = Ui.PickFile("GTBox 汉化补丁包 (*.gtboxpatch;*.zip)|*.gtboxpatch;*.zip", "导入可分享汉化补丁包");
        if (string.IsNullOrWhiteSpace(path)) return;
        // F-28：在交互开始处捕获一次模式，预检/确认文案/真正导入共用同一策略，避免中途切换导致预检与落盘不一致。
        var exactOnly = GamePatchExactOnly;
        var strategy = new GamePatchImportStrategy { ExactOnly = exactOnly };

        GamePatchImportResult preview;
        try
        {
            using var previewBusy = AcquireBusy("预检汉化补丁包");
            BusyText = "正在预检汉化补丁包…";
            // F-05：较重的读取/校验/匹配在后台线程；预检结果在 await 回到 UI 线程后再写入 VM 属性（不在后台线程触发 PropertyChanged）。
            preview = await Task.Run(() => GamePatch.Preview(path, project, strategy));
            LastGamePatchPreview = preview;
            LastGamePatchSummary = preview.Summary;
        }
        catch (Exception ex)
        {
            Ui.Error("读取补丁包失败（未修改任何数据）：" + ex.Message);
            return;
        }
        if (preview.LanguageMismatch)
        {
            Ui.Error(preview.Summary);
            return;
        }
        if (preview.ChangedSegments == 0)
        {
            Ui.Info("没有需要应用的变更。\n\n" + preview.Summary);
            return;
        }
        var hintLine = !string.IsNullOrWhiteSpace(preview.GameIdHint) && !string.IsNullOrWhiteSpace(project.GameId) &&
                       !string.Equals(preview.GameIdHint, project.GameId, StringComparison.OrdinalIgnoreCase)
            ? "提示：补丁来自另一个项目（GameId 仅作提示，不作为信任/匹配依据）。\n"
            : "";
        // F-28：明确区分精确匹配与按原文回填（泛匹配），并提示跨文件/多候选/多译文风险；默认匹配策略不变。
        var fallbackRisk = "";
        if (preview.ExactOnly)
        {
            fallbackRisk = "· 匹配模式：仅精确匹配（File+Locator），只接受 File+Locator+原文 精确命中的行；未精确命中的行保持未匹配、不回退按原文回填，也不会写入任何段\n" +
                           $"· 行匹配分项：精确匹配（File+Locator）{preview.MatchedExact} 行 / 按原文回填 {preview.MatchedByOriginalFallback} 行\n";
        }
        else if (preview.MatchedByOriginalFallback > 0)
        {
            var risks = new List<string>();
            if (preview.FallbackCrossFileRows > 0) risks.Add($"跨文件 {preview.FallbackCrossFileRows} 行");
            if (preview.FallbackCrossLocatorRows > 0) risks.Add($"位置(Locator)不同 {preview.FallbackCrossLocatorRows} 行");
            if (preview.FallbackMultiCandidateRows > 0) risks.Add($"一行命中多段 {preview.FallbackMultiCandidateRows} 行");
            if (preview.FallbackAmbiguousRows > 0) risks.Add($"同原文已有多种译文 {preview.FallbackAmbiguousRows} 行");
            fallbackRisk = $"· 行匹配分项：精确匹配（File+Locator）{preview.MatchedExact} 行 / 按原文回填 {preview.MatchedByOriginalFallback} 行\n" +
                           $"  – 精确匹配命中 {preview.ExactMatchedSegments} 段；按原文回填命中 {preview.FallbackMatchedSegments} 段，其中预计写入 {preview.FallbackChangedSegments} 段\n" +
                           "  – 风险提示：按原文回填只按相同原文匹配、忽略文件/位置/上下文，可能串到不同角色/上下文的同原文段；" +
                           (risks.Count > 0 ? "本次涉及：" + string.Join("、", risks) + "。请仔细核对。" : "请仔细核对。") + "\n";
        }
        else
        {
            fallbackRisk = $"· 行匹配分项：精确匹配（File+Locator）{preview.MatchedExact} 行 / 按原文回填 {preview.MatchedByOriginalFallback} 行\n";
        }
        var msg = $"补丁包已通过完整性校验（来源：{(string.IsNullOrWhiteSpace(preview.GameTitle) ? "未命名" : preview.GameTitle)}，{preview.SourceLang} → {preview.TargetLang}）。\n{hintLine}\n" +
                  $"预检结果：\n" +
                  $"· 补丁共 {preview.RowsTotal} 行，匹配当前项目 {preview.Matched} 行；未匹配忽略 {preview.Missing} 行\n" +
                  fallbackRisk +
                  $"· 未译将被填充：{preview.Filled} 条\n" +
                  $"· 已有译文不同、将被保留（默认 skipExisting）：{preview.ExistingKept} 条\n" +
                  $"· 已有译文与补丁相同（无需改动）：{preview.AlreadySame} 条\n" +
                  (preview.ControlCodeSkipped > 0 ? $"· 控制码结构不一致而跳过：{preview.ControlCodeSkipped} 行\n" : "") +
                  "\n导入只合并到当前项目并保存项目文件（失败会自动回滚）；不会修改游戏文件、不会调用翻译服务或消耗额度。\n" +
                  "确认导入吗？（如需覆盖已有译文，请使用 overwriteExisting 策略）";
        if (!Ui.Confirm(msg, "导入汉化补丁包")) return;

        using var busy = AcquireBusy("导入汉化补丁包");
        BusyText = "正在导入汉化补丁包…";
        try
        {
            var r = await ImportGamePatchAsync(path, preview, strategy);
            Ui.Info(r.Summary + "\n\n已保存到当前项目；需要时请点「写回游戏文件…」将译文应用到游戏。");
        }
        catch (Exception ex)
        {
            Ui.Error("导入汉化补丁包失败（已回滚，项目未改动）：" + ex.Message);
        }
    }
}
