using System.IO;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// 翻译记忆 + 术语资产包（.gtbpack）的 VM 入口。
/// 命令用懒加载属性暴露，因此无需修改 MainViewModel.cs 构造函数即可被 XAML/命令面板绑定。
/// 真实翻译命中 TM 走 TranslationService → TranslationMemoryStore.Shared.TryLookup（独立人工库，不碰机翻缓存）。
/// </summary>
public partial class MainViewModel
{
    private AsyncRelayCommand? _exportAssetPackCommand;
    private AsyncRelayCommand? _importAssetPackCommand;
    private string _lastAssetPackSummary = "";
    private AssetPackExportResult? _lastAssetPackExport;
    private AssetPackImportResult? _lastAssetPackImport;

    /// <summary>导出翻译记忆 + 术语资产包（交互式：选保存路径）。XAML 绑定用；纯 API 调 <see cref="ExportAssetPackAsync"/>。</summary>
    public AsyncRelayCommand ExportAssetPackCommand =>
        _exportAssetPackCommand ??= new AsyncRelayCommand(ExportAssetPackInteractiveAsync, () => Project is not null && !Busy);

    /// <summary>导入翻译记忆 + 术语资产包（交互式：选文件 → 预检 → 确认 → 导入）。</summary>
    public AsyncRelayCommand ImportAssetPackCommand =>
        _importAssetPackCommand ??= new AsyncRelayCommand(ImportAssetPackInteractiveAsync, () => !Busy);

    /// <summary>人工 TM 累计命中段数（进程内统计；独立于机翻缓存命中）。</summary>
    public long TmHitCount => TranslationMemoryStore.Shared.HitCount;

    /// <summary>人工翻译记忆总开关（默认开启，持久化到 translation-memory.json）；关闭时翻译流程零 TM 命中、照常走 provider。</summary>
    public bool TmEnabled
    {
        get => TranslationMemoryStore.Shared.Enabled;
        set
        {
            if (TranslationMemoryStore.Shared.Enabled == value) return;
            try
            {
                TranslationMemoryStore.Shared.Enabled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(TmStatusText));
                StatusText = value ? "翻译记忆已开启" : "翻译记忆已关闭（新翻译不再复用人工 TM）";
            }
            catch (Exception ex)
            {
                OnPropertyChanged();
                Ui.Error("保存翻译记忆开关失败：" + ex.Message);
            }
        }
    }

    public string TmStatusText => TmEnabled
        ? $"翻译记忆：开 · 已存 {TranslationMemoryStore.Shared.Count} 条 · 命中 {TmHitCount} 次"
        : "翻译记忆：关";

    /// <summary>最近一次导入/导出的中文摘要（供状态栏/自测读取）。</summary>
    public string LastAssetPackSummary
    {
        get => _lastAssetPackSummary;
        private set
        {
            if (_lastAssetPackSummary == value) return;
            _lastAssetPackSummary = value;
            OnPropertyChanged();
        }
    }

    public AssetPackExportResult? LastAssetPackExport
    {
        get => _lastAssetPackExport;
        private set { _lastAssetPackExport = value; OnPropertyChanged(); }
    }

    public AssetPackImportResult? LastAssetPackImport
    {
        get => _lastAssetPackImport;
        private set { _lastAssetPackImport = value; OnPropertyChanged(); }
    }

    /// <summary>
    /// VM 默认导入策略（F-29）：资产包导入同样遵循术语表页的“导入仅新增/导入范围”设置——
    /// GlossaryImportAddOnly=true → 术语冲突 skip（仅新增），false → overwrite（覆盖未锁定条目；锁定条目始终保护）；
    /// Settings.GlossaryImportScope：all→all、global→global、game（或 project）→project（映射到当前选中游戏）。
    /// TM 仍绑定到当前选中游戏，不写入机翻缓存。
    /// </summary>
    public AssetPackImportStrategy DefaultAssetPackImportStrategy(bool dryRun = false)
    {
        var scope = (Settings.GlossaryImportScope ?? "all").Trim().ToLowerInvariant() switch
        {
            "global" => "global",
            "game" or "project" => "project",
            _ => "all"
        };
        return new AssetPackImportStrategy
        {
            GlossaryConflict = Settings.GlossaryImportAddOnly ? "skip" : "overwrite",
            GlossaryScope = scope,
            TmScope = "project",
            CurrentGameId = SelectedGame?.Id,
            CurrentGameTitle = SelectedGame?.DisplayTitle,
            DryRun = dryRun
        };
    }

    /// <summary>
    /// 纯方法导出：生成 .gtbpack（临时文件 → 原子落盘）。只读当前项目已译段落 + 术语表 + 独立人工 TM；不读取机翻缓存/设置/密钥。
    /// options 为空时交互默认：包含游戏名（仅游戏标题，不含任何磁盘路径）。
    /// </summary>
    public async Task<AssetPackExportResult> ExportAssetPackAsync(string path, AssetPackOptions? options = null)
    {
        var project = Project ?? throw new InvalidOperationException("没有已加载的翻译项目，无法导出翻译记忆");
        var title = SelectedGame?.DisplayTitle ?? project.GameTitle;
        options ??= new AssetPackOptions { IncludeGameTitle = true, GameTitle = title };
        // 在调用线程做浅拷贝，避免后台导出时 UI 线程增删 Segments 造成集合修改异常。
        var snapshot = new TranslationProject
        {
            GameId = project.GameId,
            GameTitle = project.GameTitle,
            EngineId = project.EngineId,
            SourceLang = project.SourceLang,
            TargetLang = project.TargetLang,
            UpdatedAt = project.UpdatedAt,
            Segments = project.Segments.ToList()
        };
        var result = await Task.Run(() => AssetPack.Export(path, snapshot, Glossary, TranslationMemoryStore.Shared, options));
        LastAssetPackExport = result;
        LastAssetPackSummary = result.Summary;
        StatusText = result.Summary;
        OnPropertyChanged(nameof(TmStatusText));
        Log.Info(result.Summary + " → " + result.Path);
        return result;
    }

    /// <summary>
    /// 纯方法导入：完整校验后两阶段合并。术语进 Glossary（并保存，锁定保护/冲突策略见 strategy）；
    /// 翻译记忆进独立人工 TM 库（不写机翻缓存、不调 provider）。校验失败不改动任何现有数据。
    /// </summary>
    public async Task<AssetPackImportResult> ImportAssetPackAsync(string path, AssetPackImportStrategy? strategy = null)
    {
        strategy ??= DefaultAssetPackImportStrategy();
        var result = await Task.Run(() => AssetPack.Import(path, Glossary, TranslationMemoryStore.Shared, strategy));
        LastAssetPackImport = result;
        LastAssetPackSummary = result.Summary;
        StatusText = result.Summary;
        if (!result.DryRun)
        {
            ReloadGlossary();
            OnPropertyChanged(nameof(TmStatusText));
            Log.Info(result.Summary + " ← " + result.Path);
        }
        return result;
    }

    private async Task ExportAssetPackInteractiveAsync()
    {
        var project = Project;
        if (project is null) return;
        var title = SelectedGame?.DisplayTitle ?? project.GameTitle;
        var safeTitle = string.Join("_", (string.IsNullOrWhiteSpace(title) ? "GTBox" : title).Split(Path.GetInvalidFileNameChars()));
        var path = Ui.SaveFile("GTBox 资产包 (*.gtbpack)|*.gtbpack", safeTitle + ".gtbpack", "导出翻译记忆+术语资产包");
        if (string.IsNullOrWhiteSpace(path)) return;

        using var busy = AcquireBusy("导出资产包");
        BusyText = "正在导出资产包…";
        try
        {
            var r = await ExportAssetPackAsync(path, new AssetPackOptions { IncludeGameTitle = true, GameTitle = title });
            Ui.Info($"已导出翻译记忆+术语资产包：\n{path}\n\n" +
                    $"术语 {r.GlossaryCount} 条；翻译记忆 {r.TmCount} 条（已译句子，未译/空译文不导出）\n" +
                    $"大小 {r.Bytes:N0} 字节 · 格式版本 v{r.FormatVersion}\n" +
                    (r.DuplicatesRemoved > 0 ? $"去重 {r.DuplicatesRemoved} 条\n" : "") +
                    "\n包内只含术语和已译句子，不包含 API Key、翻译缓存、项目路径或设置。\n" +
                    "导入到另一个项目后，同语言对、原文逐字相同的句子会直接复用译文，不再调用翻译引擎。");
        }
        catch (Exception ex)
        {
            Ui.Error("导出资产包失败：" + ex.Message);
        }
    }

    private async Task ImportAssetPackInteractiveAsync()
    {
        var path = Ui.PickFile("GTBox 资产包 (*.gtbpack;*.zip)|*.gtbpack;*.zip", "导入翻译记忆+术语资产包");
        if (string.IsNullOrWhiteSpace(path)) return;

        AssetPackContents info;
        try { info = await Task.Run(() => AssetPack.ReadAndVerify(path)); }
        catch (Exception ex) { Ui.Error("读取资产包失败（未修改任何数据）：" + ex.Message); return; }
        var titleLine = string.IsNullOrWhiteSpace(info.Manifest.GameTitle) ? "" : $"来源游戏：{info.Manifest.GameTitle}\n";
        var strategy = DefaultAssetPackImportStrategy();
        AssetPackImportResult preview;
        try
        {
            // F-29：确认前按“即将生效的同一策略”只读预检，在文案中展示预计新增/更新/跳过，避免误解。
            preview = await Task.Run(() => AssetPack.Import(path, Glossary, TranslationMemoryStore.Shared,
                DefaultAssetPackImportStrategy(dryRun: true)));
        }
        catch (Exception ex)
        {
            Ui.Error("预检资产包失败（未修改任何数据）：" + ex.Message);
            return;
        }
        var scopeText = strategy.GlossaryScope switch
        {
            "global" => "只导入全局术语（包内项目级术语跳过）",
            "project" => SelectedGame is null
                ? "只导入项目级术语（当前未选中游戏：项目级术语将因无当前项目而跳过）"
                : $"只导入项目级术语（映射到当前选中游戏《{SelectedGame.DisplayTitle}》；包内全局术语跳过）",
            _ => "全部（全局术语保持全局 + 项目级术语映射到当前选中游戏）"
        };
        var conflictText = strategy.GlossaryConflict == "overwrite"
            ? "覆盖未锁定条目（已有且不同的非锁定条目会被更新；已锁定条目始终保护）"
            : "仅新增（已有同原文同作用域条目保持不变；已锁定条目始终保护）";
        var msg = $"资产包格式 v{info.Manifest.FormatVersion}，已通过完整性校验。\n{titleLine}" +
                  $"包内术语 {info.Glossary.Count} 条；翻译记忆 {info.Tm.Count} 条。\n\n" +
                  "导入方式（遵循术语表页当前的“导入仅新增 / 导入范围”设置）：\n" +
                  $"· 术语范围：{scopeText}；\n" +
                  $"· 术语冲突：{conflictText}；\n" +
                  $"· 按当前策略预计：{preview.Summary}\n" +
                  "· 翻译记忆：存入独立人工记忆库（不写入机翻缓存），绑定到当前选中游戏；\n" +
                  "· 不会调用翻译服务、不消耗额度、不改动已有机翻缓存。\n\n确认导入吗？";
        if (!Ui.Confirm(msg, "导入资产包")) return;

        using var busy = AcquireBusy("导入资产包");
        BusyText = "正在导入资产包…";
        try
        {
            // 使用确认时预检并展示的同一策略（不在确认后因设置/选中游戏变化而改变行为）。
            var r = await ImportAssetPackAsync(path, strategy);
            Ui.Info(r.Summary + "\n\n已导入的翻译记忆只在「翻译记忆」开启时生效（默认开启）；" +
                    "翻译时按当前项目 + 源/目标语言对 + 原文精确匹配，命中后不再请求翻译引擎。");
        }
        catch (Exception ex)
        {
            Ui.Error("导入资产包失败（现有数据未改动）：" + ex.Message);
        }
    }
}
