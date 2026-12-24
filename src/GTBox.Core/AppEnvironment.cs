using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Runtime.CompilerServices;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core;

/// <summary>运行目录与数据目录。默认 portable：数据放在程序目录下的 data\。</summary>
public static class AppPaths
{
    public static string AppDir { get; private set; } = AppContext.BaseDirectory;
    public static string DataDir { get; private set; } = Path.Combine(AppContext.BaseDirectory, "data");
    public static string BackupsDir => Path.Combine(DataDir, "backups");
    public static string ProjectsDir => Path.Combine(DataDir, "projects");
    public static string LogsDir => Path.Combine(DataDir, "logs");
    public static string LibraryFile => Path.Combine(DataDir, "library.json");
    public static string TagsFile => Path.Combine(DataDir, "tags.json");
    public static string SettingsFile => Path.Combine(DataDir, "settings.json");
    public static string GlossaryFile => Path.Combine(DataDir, "glossary.json");
    public static string CacheFile => Path.Combine(DataDir, "translation-cache.json");
    public static string SaveBackupsDir => Path.Combine(DataDir, "save-backups");
    public static string SaveEditsDir => Path.Combine(DataDir, "save-edits");

    /// <summary>启动时如果自动导入了旧数据，这里是来源目录（没有就是 null）。</summary>
    public static string? MigratedFrom { get; private set; }

    /// <summary>自动导入的文件数（0 = 没导入）。</summary>
    public static int MigratedFiles { get; private set; }

    /// <summary>数据目录初始化时的警告（可写性检测失败等）。</summary>
    public static string? InitializeWarning { get; private set; }

    /// <summary>
    /// 试着在目录里写一个探针文件。**带超时**：某些环境（受限沙箱、坏掉的重定向盘）
    /// 写入会一直挂住而不是抛异常，没有超时进程就静默卡死。
    /// </summary>
    private static (bool ok, string why) ProbeWritable(string dir, int timeoutMs = 3000)
    {
        try
        {
            var task = Task.Run(() =>
            {
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".write-probe");
                File.WriteAllText(probe, "ok");
                File.Delete(probe);
                return true;
            });
            if (!task.Wait(timeoutMs))
                return (false, $"写入 {timeoutMs / 1000} 秒无响应（目录可能被沙箱或磁盘重定向挡住）");
            return task.Result ? (true, "") : (false, "写入被拒绝");
        }
        catch (Exception ex)
        {
            var inner = ex is AggregateException ag && ag.InnerException is not null ? ag.InnerException : ex;
            return (false, inner.GetType().Name + "：" + inner.Message);
        }
    }

    public static void Initialize(string? overrideDir = null)
    {
        AppDir = AppContext.BaseDirectory;
        var envDir = Environment.GetEnvironmentVariable("GTBOX_DATA_DIR");
        // GTBOX_DATA_DIR 是测试/调试用的强制指定，不参与"自动导入旧数据"（避免污染测试）
        var isForced = overrideDir is not null || !string.IsNullOrWhiteSpace(envDir);
        var candidate = overrideDir ?? (string.IsNullOrWhiteSpace(envDir) ? Path.Combine(AppDir, "data") : envDir);
        var (ok, why) = ProbeWritable(candidate);
        if (ok)
        {
            DataDir = candidate;
        }
        else
        {
            DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GTBox");
            Directory.CreateDirectory(DataDir);
            InitializeWarning = $"数据目录不可用（{candidate}：{why}），已临时改用 {DataDir}";
        }

        foreach (var d in new[] { DataDir, BackupsDir, ProjectsDir, LogsDir, SaveBackupsDir, SaveEditsDir })
            Directory.CreateDirectory(d);

        // 空的 data（换了安装位置 / 首次用安装版）→ 试着把旧数据补进来，绝不动已有文件
        if (!isForced && Storage.DataMigration.IsEmpty(DataDir))
        {
            foreach (var old in Storage.DataMigration.FindCandidates(DataDir, AppDir))
            {
                try
                {
                    var n = Storage.DataMigration.Import(old, DataDir, out _);
                    if (n > 0)
                    {
                        MigratedFrom = old;
                        MigratedFiles = n;
                        Log.Info(Storage.DataMigration.Describe(n, 0, old));
                        break;
                    }
                }
                catch (Exception ex)
                {
                    Log.Warn($"导入旧数据失败（{old}）：{ex.Message}");
                }
            }
        }
    }
}

public sealed class ProviderSettings
{
    public string Id { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string ApiKey { get; set; } = "";
    public string BaseUrl { get; set; } = "";
    public string Model { get; set; } = "";
    public int MaxCharsPerRequest { get; set; }
    public double RequestsPerSecond { get; set; } = 2;
    public string Extra { get; set; } = "";
    /// <summary>关闭思考/推理（Qwen3 等：加 /no_think 并请求关掉 thinking）。</summary>
    public bool DisableThinking { get; set; }
    /// <summary>单次请求最大输出 token（0=不限制）。防止思考/循环模型无限生成。</summary>
    public int MaxTokens { get; set; } = 2048;
    /// <summary>P1-6：可选单价（每 1M prompt tokens，美元/自定义货币）；0=未配置则只显示 token 不算费用。</summary>
    public double PromptPricePerMillion { get; set; }
    public double CompletionPricePerMillion { get; set; }
}

/// <summary>内嵌窗口的人工校准（按游戏可单独存一份）。</summary>
public sealed class EmbedCalibration
{
    /// <summary>水平偏移（像素，正数往右）。</summary>
    public int OffsetX { get; set; }
    /// <summary>垂直偏移（像素，正数往下）。</summary>
    public int OffsetY { get; set; }
    /// <summary>缩放百分比（100=不缩放，50-200）。</summary>
    public int ScalePercent { get; set; } = 100;
}

public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public string SourceLang { get; set; } = "ja";
    public string TargetLang { get; set; } = "zh-CN";
    public string ProviderId { get; set; } = "mymemory";
    public int Concurrency { get; set; } = 8;
    /// <summary>每次请求最多送多少条（0 = 用引擎上限）。调小可让单个请求更快回来。</summary>
    public int BatchOverride { get; set; } = 1;
    public int TimeoutSeconds { get; set; } = 120;
    /// <summary>启动游戏后自动生成封面（素材优先，没有再截图）。</summary>
    public bool AutoCoverOnLaunch { get; set; } = true;
    /// <summary>游戏库仅显示收藏（默认 false；旧 settings 缺该字段时按 false，保持显示全部）。</summary>
    public bool LibraryFavoriteOnly { get; set; }
    /// <summary>游戏库排序方式：0=收藏优先→最近启动→标题（默认）；1=最近启动→标题；2=名称 A→Z；3=名称 Z→A。旧 settings 缺字段按 0。</summary>
    public int LibrarySortMode { get; set; }
    /// <summary>游戏库是否显示已隐藏的游戏（默认 false，默认排除 Hidden=true；旧 settings 缺该字段按 false）。</summary>
    public bool LibraryShowHidden { get; set; }
    /// <summary>送翻前保护控制码（\N[1]、%1、&lt;br&gt; 之类），翻完还原。</summary>
    public bool ProtectControlCodes { get; set; } = true;
    /// <summary>更新清单地址（默认 GitHub Release 的 latest/download）。</summary>
    public string UpdateFeedUrl { get; set; } = "";
    /// <summary>启动时自动检查更新。</summary>
    public bool UpdateAutoCheck { get; set; } = true;
    /// <summary>用户点过"稍后再说"的版本，自动检查时不再提示。</summary>
    public string UpdateSkippedVersion { get; set; } = "";
    /// <summary>上次检查时间（ISO 文本，仅展示）。</summary>
    public string UpdateLastCheck { get; set; } = "";
    /// <summary>术语强制覆盖：译文里出现术语原文就换成术语译文。</summary>
    public bool GlossaryEnforce { get; set; }

    /// <summary>导出交换文件时只包含还没翻译的条目。</summary>
    public bool ExportOnlyUntranslated { get; set; }
    /// <summary>导出时把控制码换成占位符（回填时自动还原）。</summary>
    public bool ExportProtectControlCodes { get; set; }
    /// <summary>导出时附带一份 glossary.tsv 给外部翻译参考。</summary>
    public bool ExportWithGlossary { get; set; } = true;
    /// <summary>本机翻译服务端口（只监听 127.0.0.1）。</summary>
    public int LocalServerPort { get; set; } = 8971;
    /// <summary>
    /// H2 实时补译（词典未命中的对话文本经本机翻译服务补译）总开关，默认 false。
    /// 旧 settings 缺该字段时反序列化同样为 false，行为与旧版一致：不生成/不注入 H2 脚本、不激活 H2 端点。
    /// 仅当本机翻译服务正在运行且 MV/MZ 运行时宿主注入成功后才实际生效；token 只存在内存，不落盘。
    /// 按游戏覆盖留待后续。
    /// </summary>
    public bool RealtimeFallbackEnabled { get; set; }
    public int RetryCount { get; set; } = 2;
    public ExtractionOptions Extraction { get; set; } = new();
    public bool AutoBackupBeforePatch { get; set; } = true;
    public int BackupKeepCount { get; set; } = 20;
    public string CheatHotkey { get; set; } = "F8";
    public bool CheatPanel { get; set; } = true;
    /// <summary>队列跑完后自动回写队列涉及的、已翻译的地图文件。</summary>
    public bool AutoApplyAfterQueue { get; set; }
    /// <summary>提取文本后自动扫描术语候选。</summary>
    public bool AutoScanGlossary { get; set; }

    /// <summary>扫描术语候选时，只列出现 ≥ 这个次数（默认 2；首次扫描/还没译文时用 1）。</summary>
    public int GlossaryScanMinCount { get; set; } = 2;
    /// <summary>CSV 导入只新增，不覆盖已有译文。</summary>
    public bool GlossaryImportAddOnly { get; set; }
    /// <summary>CSV 导入范围：all / global / game。</summary>
    public string GlossaryImportScope { get; set; } = "all";
    /// <summary>术语表范围筛选：all / global / game。</summary>
    public string GlossaryScopeFilter { get; set; } = "all";
    /// <summary>术语表状态筛选：all / enabled / disabled。</summary>
    public string GlossaryStatusFilter { get; set; } = "all";
    
    /// <summary>允许 xunity --install 自动下载安装 BepInEx 6（IL2CPP 构建需要）。默认关。</summary>
    public bool AllowIl2CppAutoInstall { get; set; }
    /// <summary>Unity 中文字体替换：给 XUnity 用的 TTF（解决方块字），留空=不替换。</summary>
    public string UnityCjkFontPath { get; set; } = "";
    /// <summary>TMP 字体 asset bundle（TextMeshPro 不认 ttf，只认 bundle）。留空=不替换。</summary>
    public string UnityTmpFontPath { get; set; } = "";

    /// <summary>内嵌运行的分辨率策略：follow=跟随宿主面板（默认）/ fixed=固定宽高。</summary>
    public string EmbedLaunchMode { get; set; } = "follow";
    /// <summary>fixed 策略下的宽度（物理像素）。</summary>
    public int EmbedFixedWidth { get; set; } = 1280;
    /// <summary>fixed 策略下的高度（物理像素）。</summary>
    public int EmbedFixedHeight { get; set; } = 720;
    /// <summary>
    /// 启动游戏时用的比例：auto=按游戏原生比例（默认，MV/MZ 读 package.json、Unity 读注册表，拿不到用 16:9）/
    /// panel=跟随面板（游戏会被面板的接近方形比例压扁）/ 16:9、4:3、16:10、21:9 等固定值。
    /// </summary>
    public string EmbedDesignAspect { get; set; } = "auto";

    /// <summary>设置结构版本：用于一次性迁移（0 = 老版本，还没迁移过）。</summary>
    public int SettingsSchema { get; set; }

    /// <summary>
    /// 嵌入后的缩放方式：stretch=铺满面板（可能变形）/ fit=等比+居中黑边。
    /// 默认从 fit 改成 stretch 的原因：启动时就是按面板尺寸给的，引擎会自己适配；
    /// 用"当前窗口宽高比"算等比，很容易被启动器窗口/接近方形的比例骗到，留下大片黑边。
    /// </summary>
    public string EmbedAspect { get; set; } = "fit";
    /// <summary>嵌入成功后自动做一次尺寸重排（逼引擎按面板尺寸重建渲染目标）。默认开。</summary>
    public bool EmbedAutoRelayout { get; set; } = true;
    /// <summary>悬浮面板全局快捷键；与游戏内作弊热键（CheatHotkey）分开。空/「无」= 不注册。</summary>
    public string HostOverlayHotkey { get; set; } = "Alt+G";
    /// <summary>悬浮按钮常态不透明度（0.2–1.0；悬停时固定 100%）。</summary>
    public double HostOverlayButtonOpacity { get; set; } = 0.75;
    /// <summary>悬浮按钮大小：small / medium / large。</summary>
    public string HostOverlayButtonSize { get; set; } = "medium";
    /// <summary>无操作 1.5 秒后按钮淡到 45%（悬停恢复 100%）。</summary>
    public bool HostOverlayAutoFade { get; set; } = true;
    /// <summary>松手后吸附最近屏幕边缘。</summary>
    public bool HostOverlaySnapEdge { get; set; } = true;
    /// <summary>只隐藏红色按钮，保留全局快捷键开合面板。</summary>
    public bool HostOverlayHideButtonKeepHotkey { get; set; }
    /// <summary>P2-1 / 04K：用户点过“不再显示”后，不再自动弹首用引导。</summary>
    public bool HostOverlayGuideNeverShow { get; set; }
    /// <summary>每个游戏各记一次按钮位置（相对宿主游戏区左上角的 DIP，格式 "x,y"）。</summary>
    public Dictionary<string, string> HostOverlayButtonPositions { get; set; } = new();
    /// <summary>每个游戏各记一次悬浮面板 UI 偏好（上次 tab、地图缩放、跟随、不可通行、隐藏路径开关）。</summary>
    public Dictionary<string, HostOverlayPrefs> HostOverlayPrefsByGame { get; set; } = new();
    /// <summary>P1-6：累计 token 用量（仅在接口返回 usage 时累计；用于“本轮/累计”显示）。</summary>
    public long UsagePromptTokensTotal { get; set; }
    public long UsageCompletionTokensTotal { get; set; }
    public long UsageRequestsTotal { get; set; }
    /// <summary>P1-6：累计 token 预算提醒阈值；0=不提醒。</summary>
    public long UsageBudgetTokens { get; set; }
    /// <summary>
    /// H4：自动回退链——主引擎（ProviderId）失败时按此顺序尝试的备用引擎 Id（来自 TranslationProviders.Catalog）。
    /// 默认空 = 不自动回退，行为与旧版一致；旧设置文件缺该字段时反序列化为空列表。
    /// </summary>
    public List<string> FallbackProviderIds { get; set; } = new();
    /// <summary>
    /// H4：是否允许回退到可能产生额外费用的引擎（OpenAI 兼容 / DeepL，或配置了单价的引擎）。
    /// 默认 false：未显式授权时这些引擎不会进入回退链，避免静默产生预期外费用。
    /// </summary>
    public bool FallbackAllowPaidProviders { get; set; }
    /// <summary>
    /// 鼠标进游戏面板时是否藏掉 GTBox 这侧的系统箭头。
    /// 默认藏（避免"系统箭头 + 游戏自绘光标"重影）；个别游戏自己不画光标时关掉。
    /// </summary>
    public bool EmbedHideSystemCursor { get; set; } = true;
    /// <summary>嵌入时若游戏不是 DPI 感知进程，按逻辑像素设置窗口（修正点击偏移/画面裁切）。默认开。</summary>
    public bool EmbedFixDpiScaling { get; set; } = true;
    /// <summary>人工校准：窗口水平偏移（像素，正数往右）。</summary>
    public int EmbedCalibrationOffsetX { get; set; }
    /// <summary>人工校准：窗口垂直偏移（像素，正数往下）。</summary>
    public int EmbedCalibrationOffsetY { get; set; }
    /// <summary>人工校准：窗口缩放百分比（100=不缩放，范围 50-200）。</summary>
    public int EmbedCalibrationScalePercent { get; set; } = 100;
    /// <summary>
    /// 按游戏存的人工校准（key = gameId）。有就用它，没有就用上面三个全局默认值。
    /// 这样给某个游戏调过偏移不会影响别的游戏。
    /// </summary>
    public Dictionary<string, EmbedCalibration> EmbedCalibrationPerGame { get; set; } = new();
    /// <summary>
    /// 按游戏记忆内嵌分辨率模式：match=启动嵌入/窗口重建后自动对齐游戏分辨率；follow（缺省/清除/损坏值）=跟随宿主面板。
    /// 旧 settings 缺该字段或值为 null 时按 follow 处理。
    /// </summary>
    public Dictionary<string, string> EmbedResolutionModePerGame { get; set; } = new();
    public const string EmbedResolutionModeFollow = "follow";
    public const string EmbedResolutionModeMatch = "match";

    /// <summary>取某游戏的对齐模式；未设置/null 字典/非法值一律返回 follow。</summary>
    public string GetEmbedResolutionMode(string? gameId)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return EmbedResolutionModeFollow;
        try
        {
            if (EmbedResolutionModePerGame is null) EmbedResolutionModePerGame = new();
            if (EmbedResolutionModePerGame.TryGetValue(gameId, out var mode) &&
                string.Equals(mode?.Trim(), EmbedResolutionModeMatch, StringComparison.OrdinalIgnoreCase))
                return EmbedResolutionModeMatch;
        }
        catch { }
        return EmbedResolutionModeFollow;
    }

    public bool IsEmbedResolutionMatch(string? gameId)
        => string.Equals(GetEmbedResolutionMode(gameId), EmbedResolutionModeMatch, StringComparison.OrdinalIgnoreCase);

    /// <summary>设置某游戏的模式；follow 清除该键（缺省即 follow）；null 字典可安全重建。</summary>
    public void SetEmbedResolutionMode(string gameId, string? mode)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return;
        if (EmbedResolutionModePerGame is null) EmbedResolutionModePerGame = new();
        if (string.Equals(mode?.Trim(), EmbedResolutionModeMatch, StringComparison.OrdinalIgnoreCase))
            EmbedResolutionModePerGame[gameId] = EmbedResolutionModeMatch;
        else
            EmbedResolutionModePerGame.Remove(gameId);
    }

    /// <summary>取某个游戏生效的校准：优先按游戏，其次全局默认。</summary>
    public EmbedCalibration GetEmbedCalibration(string? gameId)
    {
        if (!string.IsNullOrWhiteSpace(gameId) &&
            EmbedCalibrationPerGame.TryGetValue(gameId, out var perGame))
            return perGame;
        return new EmbedCalibration
        {
            OffsetX = EmbedCalibrationOffsetX,
            OffsetY = EmbedCalibrationOffsetY,
            ScalePercent = EmbedCalibrationScalePercent
        };
    }

    /// <summary>给某个游戏钉一份校准（传 null 表示清除）。</summary>
    public void SetEmbedCalibration(string gameId, EmbedCalibration? value)
    {
        if (string.IsNullOrWhiteSpace(gameId)) return;
        if (value is null) EmbedCalibrationPerGame.Remove(gameId);
        else EmbedCalibrationPerGame[gameId] = value;
    }
    public string LastGameId { get; set; } = "";

    /// <summary>上次在「运行」页签/窗口里跑过的游戏（用于「继续上次」）。</summary>
    public string LastHostGameId { get; set; } = "";
    public bool UseGlossary { get; set; } = true;
    /// <summary>上下文范围：off / event（同一事件）/ map（整张地图）。</summary>
    public string ContextScope { get; set; } = "event";
    public bool CacheEnabled { get; set; } = true;
    /// <summary>
    /// R106：机翻缓存存储位置。game=随游戏根（默认，&lt;GameRoot&gt;\.gtbox\cache\）；appdata=旧 GTBox 数据目录；off=不读写磁盘。
    /// 旧 settings 缺字段时反序列化为 "game"；非法值按 "game" 处理（GameStorage.NormalizeMode）。
    /// </summary>
    public string CacheStorageMode { get; set; } = GameStorage.ModeGame;
    /// <summary>R106：人工翻译记忆存储位置。game=随游戏根（默认，.gtbox\tm\）；appdata=旧数据目录；off=关闭 TM（不读写磁盘）。</summary>
    public string TmStorageMode { get; set; } = GameStorage.ModeGame;
    /// <summary>R106：回写历史备份存储位置。game=随游戏根（默认，.gtbox\patch-backups\）；appdata=旧 backups 目录；off=不创建历史备份（游戏文件冲突副本保护不在此开关内）。</summary>
    public string BackupStorageMode { get; set; } = GameStorage.ModeGame;
    public List<ProviderSettings> Providers { get; set; } = new();

    public ProviderSettings GetProvider(string id)
    {
        var p = Providers.FirstOrDefault(x => x.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (p != null) return p;
        p = new ProviderSettings { Id = id };
        Providers.Add(p);
        return p;
    }

    public static AppSettings CreateDefault()
    {
        var s = new AppSettings();
        s.Providers.Add(new ProviderSettings { Id = "mymemory", Enabled = true, BaseUrl = "https://api.mymemory.translated.net", MaxCharsPerRequest = 450, RequestsPerSecond = 1 });
        s.Providers.Add(new ProviderSettings
        {
            Id = "openai", Enabled = true, BaseUrl = "https://api.deepseek.com/v1", Model = "deepseek-chat",
            MaxCharsPerRequest = 12000, RequestsPerSecond = 8, MaxTokens = 1024
        });
        s.Providers.Add(new ProviderSettings { Id = "deepl", Enabled = false, BaseUrl = "https://api-free.deepl.com", MaxCharsPerRequest = 4000, RequestsPerSecond = 2 });
        s.Providers.Add(new ProviderSettings { Id = "libretranslate", Enabled = false, BaseUrl = "https://libretranslate.com", MaxCharsPerRequest = 2000, RequestsPerSecond = 1 });
        s.Providers.Add(new ProviderSettings { Id = "google", Enabled = false, BaseUrl = "https://translate.googleapis.com", MaxCharsPerRequest = 1800, RequestsPerSecond = 1 });
        s.Providers.Add(new ProviderSettings { Id = "echo", Enabled = true, MaxCharsPerRequest = 5000, RequestsPerSecond = 100 });
        return s;
    }
}

public static class SettingsStore
{
    private sealed class LoadState
    {
        public string? BaselineJson;
        public bool HasBaseline;
        public bool Blocked;
    }

    private static readonly object Gate = new();
    private static readonly ConditionalWeakTable<AppSettings, LoadState> States = new();

    /// <summary>最近一次 Load 是否因读失败/损坏留档失败而返回了不可保存的默认实例；成功后为 null。</summary>
    public static string? LastLoadError { get; private set; }

    /// <summary>UI 可在启动后查询：该实例是否处于“读失败禁写、需重新 Load”的状态。</summary>
    public static bool IsWriteBlocked(AppSettings settings)
    {
        lock (Gate) return States.TryGetValue(settings, out var state) && state.Blocked;
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// P0-2：读取设置。文件被锁/共享冲突等“读失败”绝不当作损坏、不写默认值覆盖；仅确认为 JSON 损坏且唯一留档成功后才恢复默认。
    /// 读失败/留档失败返回的默认实例会被标记为禁写，后续 Save 抛出 StorageWriteException，重新 Load 成功后才恢复可写。
    /// </summary>
    public static AppSettings Load()
    {
        lock (Gate)
        {
            var file = AppPaths.SettingsFile;
            LastLoadError = null;
            string? raw;
            try
            {
                using var gate = StorageFiles.AcquireLock(file);
                raw = StorageFiles.ReadAllTextOrNull(file);
            }
            catch (Exception ex)
            {
                LastLoadError = "读取设置失败（未视为损坏、未归档、未写入）：" + ex.Message;
                Log.Warn(LastLoadError);
                var blocked = AppSettings.CreateDefault();
                States.AddOrUpdate(blocked, new LoadState { HasBaseline = false, Blocked = true });
                return blocked;
            }

            if (raw is null)
            {
                var created = AppSettings.CreateDefault();
                GameStorage.ApplySettings(created);
                States.AddOrUpdate(created, new LoadState { HasBaseline = false, Blocked = false });
                return created;
            }

            try
            {
                var s = JsonSerializer.Deserialize<AppSettings>(raw, Options);
                if (s is null) throw new JsonException("设置顶层为 null");
                // 一次性迁移（v1.84.68）：以前默认"铺满面板"，会把游戏按面板的近方形比例压扁；
                // 现在改成"按原生比例启动 + 等比黑边"，所以把老的 stretch 迁到 fit。
                if (s.SettingsSchema < 1)
                {
                    if (string.Equals(s.EmbedAspect, "stretch", StringComparison.OrdinalIgnoreCase))
                        s.EmbedAspect = "fit";
                    s.SettingsSchema = 1;
                    Log.Info("设置已迁移到 schema 1：内嵌改为按游戏原生比例 + 等比黑边");
                }
                if (s.Providers is null || s.Providers.Count == 0)
                    s.Providers = AppSettings.CreateDefault().Providers;
                // H4：旧设置缺字段或显式写了 null 都归一为空列表，保证回退默认关闭、后续保存不丢其它字段。
                if (s.FallbackProviderIds is null) s.FallbackProviderIds = new();
                // R106：旧 settings 缺字段（默认 game）或写了非法值，统一规范化后再交给存储路径解析。
                s.CacheStorageMode = GameStorage.NormalizeMode(s.CacheStorageMode);
                s.TmStorageMode = GameStorage.NormalizeMode(s.TmStorageMode);
                s.BackupStorageMode = GameStorage.NormalizeMode(s.BackupStorageMode);
                GameStorage.ApplySettings(s);
                States.AddOrUpdate(s, new LoadState
                {
                    HasBaseline = true,
                    BaselineJson = JsonSerializer.Serialize(s, Options),
                    Blocked = false
                });
                return s;
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException or ArgumentException)
            {
                Log.Warn("读取设置发现 JSON 损坏：" + ex.Message);
                var def = AppSettings.CreateDefault();
                try
                {
                    using var gate = StorageFiles.AcquireLock(file);
                    // 留档前后再次确认磁盘仍是刚才那份损坏内容，避免把别的实例刚写好的有效设置当损坏覆盖。
                    var again = StorageFiles.ReadAllTextOrNull(file);
                    if (!string.Equals(again, raw, StringComparison.Ordinal))
                        throw new IOException("设置文件在读取后已被其它实例修改，本次不覆盖");
                    if (!StorageFiles.TryArchiveCorrupt(file, out var archived, out var archiveError))
                        throw new IOException("损坏设置留档失败：" + archiveError);
                    Log.Warn("损坏的设置已唯一留档：" + archived);
                    // Load 的历史行为会在恢复默认后落盘默认值；必须在留档成功之后。
                    StorageFiles.WriteTextAtomic(file, JsonSerializer.Serialize(def, Options));
                    GameStorage.ApplySettings(def);
                    States.AddOrUpdate(def, new LoadState
                    {
                        HasBaseline = true,
                        BaselineJson = JsonSerializer.Serialize(def, Options),
                        Blocked = false
                    });
                    return def;
                }
                catch (Exception recoveryEx)
                {
                    LastLoadError = "设置损坏后的恢复被中止（原文件保留且禁写）：" + recoveryEx.Message;
                    Log.Warn(LastLoadError);
                    States.AddOrUpdate(def, new LoadState { HasBaseline = false, Blocked = true });
                    return def;
                }
            }
        }
    }

    /// <summary>
    /// P0-2：保存设置。失败抛出 <see cref="StorageWriteException"/>（不再吞异常）；成功时基于 Load 基线做三方合并，
    /// 保留其它实例对其它字段/提供商的并发修改，并把合并结果回填到传入实例。
    /// </summary>
    public static void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (Gate)
        {
            var file = AppPaths.SettingsFile;
            States.TryGetValue(settings, out var state);
            if (state is { Blocked: true })
                throw new StorageWriteException("设置尚未成功读取（原文件被占用或损坏留档失败），为避免覆盖已有设置已取消保存。请稍后重试。");

            IDisposable gate;
            try { gate = StorageFiles.AcquireLock(file); }
            catch (Exception ex) { throw new StorageWriteException("保存设置失败：无法获得数据锁，原设置未被覆盖。" + ex.Message, ex); }
            using (gate)
            {
                string localJson = JsonSerializer.Serialize(settings, Options);
                string finalJson;
                try
                {
                    var diskRaw = StorageFiles.ReadAllTextOrNull(file);
                    if (diskRaw is null || state is null || !state.HasBaseline)
                    {
                        finalJson = localJson; // 新文件，或直接构造且未经过 Load 的旧调用方式
                    }
                    else
                    {
                        try { using var _ = JsonDocument.Parse(diskRaw); }
                        catch (JsonException ex)
                        {
                            throw new StorageWriteException("当前设置文件无法解析（可能被其它程序改坏）；已取消保存，原文件未被覆盖。为保护数据，请先检查该文件或重新加载。", ex);
                        }
                        finalJson = StorageJsonMerge.Merge(state.BaselineJson, diskRaw, localJson);
                    }
                }
                catch (StorageWriteException) { throw; }
                catch (Exception ex)
                {
                    throw new StorageWriteException("保存设置失败：无法读取当前设置以合并并发修改，原设置未被覆盖。" + ex.Message, ex);
                }

                try { StorageFiles.WriteTextAtomic(file, finalJson); }
                catch (Exception ex)
                {
                    throw new StorageWriteException("保存设置失败：" + ex.Message + "。原设置未被覆盖，请检查 data 目录写入权限或磁盘空间。", ex);
                }

                var merged = JsonSerializer.Deserialize<AppSettings>(finalJson, Options) ?? settings;
                StorageJsonMerge.CopyObjectValues(settings, merged);
                if (state is null)
                {
                    state = new LoadState();
                    States.AddOrUpdate(settings, state);
                }
                state.HasBaseline = true;
                state.Blocked = false;
                state.BaselineJson = JsonSerializer.Serialize(settings, Options);
                // R106：保存成功后让 Core 的路径解析立即反映新的存储位置设置。
                GameStorage.ApplySettings(settings);
            }
        }
    }
}

public static class Log
{
    private static readonly object Gate = new();
    public static event Action<string>? Message;

    public static void Info(string msg) => Write("INFO", msg);
    public static void Warn(string msg) => Write("WARN", msg);
    public static void Error(string msg) => Write("ERROR", msg);

    private static void Write(string level, string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {level,-5} {msg}";
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(AppPaths.LogsDir);
                var file = Path.Combine(AppPaths.LogsDir, $"gtbox-{DateTime.Now:yyyyMMdd}.log");
                File.AppendAllText(file, line + Environment.NewLine, new UTF8Encoding(false));
            }
            catch { /* 日志失败不影响主流程 */ }
        }
        try { Message?.Invoke(line); } catch { }
    }
}
