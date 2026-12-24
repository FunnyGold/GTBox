using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTBox.Core.Models;

/// <summary>一条可翻译文本。Key 在同一游戏内稳定，用于回写与缓存。</summary>
public sealed class Segment : INotifyPropertyChanged
{
    private string _translated = "";
    private bool _excluded;
    private bool _failed;
    private string _error = "";

    public string Id { get; set; } = "";
    /// <summary>相对游戏根目录的文件路径</summary>
    public string File { get; set; } = "";
    /// <summary>JSON 引擎的定位路径；脚本引擎为行号或标记</summary>
    public string Locator { get; set; } = "";
    public string Original { get; set; } = "";
    public string Translated
    {
        get => _translated;
        set
        {
            if (_translated == value) return;
            _translated = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasTranslation));
            OnPropertyChanged(nameof(Status));
            OnPropertyChanged(nameof(StatusBrush));
        }
    }
    /// <summary>message / choice / name / description / other</summary>
    public string Kind { get; set; } = "other";
    /// <summary>说话人（脚本引擎可填）</summary>
    public string Speaker { get; set; } = "";
    public bool Excluded
    {
        get => _excluded;
        set { if (_excluded == value) return; _excluded = value; OnPropertyChanged(); OnPropertyChanged(nameof(Status)); }
    }
    public bool Failed
    {
        get => _failed;
        set { if (_failed == value) return; _failed = value; OnPropertyChanged(); OnPropertyChanged(nameof(Status)); OnPropertyChanged(nameof(StatusBrush)); }
    }
    public string Error
    {
        get => _error;
        set { if (_error == value) return; _error = value; OnPropertyChanged(); }
    }
    /// <summary>未知扩展字段原样保留（不参与已知业务逻辑，但保存/哈希不丢字段）。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    [JsonIgnore] public bool HasTranslation => !string.IsNullOrWhiteSpace(Translated);
    [JsonIgnore] public string Status => Failed ? "失败" : HasTranslation ? "已翻译" : Excluded ? "已跳过" : "待翻译";
    [JsonIgnore] public string StatusBrush => Failed ? "#FF6B6B" : HasTranslation ? "#5BD08A" : Excluded ? "#7A8290" : "#E6B450";
    [JsonIgnore] public string ShortFile => Path.GetFileName(File);

    /// <summary>供调试/自动化显示用。</summary>
    public override string ToString() => string.IsNullOrEmpty(Original) ? Id : Original;

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class GameEntry : INotifyPropertyChanged
{
    public string Id { get; set; } = "";
    public string ExePath { get; set; } = "";
    public string RootDir { get; set; } = "";
    /// <summary>mv / mz / xp / vx / vxace / wolf / renpy / tyrano / kirikiri / unity / godot / srpg / rm2k / generic</summary>
    public string EngineId { get; set; } = "";
    public string EngineName { get; set; } = "";
    public string Title { get; set; } = "";
    public string TitleTranslated { get; set; } = "";
    private string _coverPath = "";
    /// <summary>封面图片（data\covers 下的文件）。改它要通知界面，所以单独写。</summary>
    public string CoverPath
    {
        get => _coverPath;
        set
        {
            if (_coverPath == value) return;
            _coverPath = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasCover));
        }
    }

    [JsonIgnore] public bool HasCover => !string.IsNullOrEmpty(_coverPath) && File.Exists(_coverPath);
    public long AddedAt { get; set; }
    public long LastLaunchAt { get; set; }
    public string Notes { get; set; } = "";
    public bool Favorite { get; set; }
    /// <summary>是否在游戏库中隐藏（默认 false；旧 library.json 缺字段按 false）。隐藏只影响库列表可见性，不删除条目/游戏文件/翻译项目。</summary>
    public bool Hidden { get; set; }
    private bool _runInJapanese;
    /// <summary>通过 GTBox 自研的日区启动（GTBox.Locale：ja-JP/东京时区）启动本游戏。</summary>
    public bool RunInJapanese
    {
        get => _runInJapanese;
        set
        {
            if (_runInJapanese == value) return;
            _runInJapanese = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LaunchLocaleText));
        }
    }
    /// <summary>游戏库自定义标签 ID 列表（标签定义存 data\tags.json）。</summary>
    public List<string> TagIds { get; set; } = new();
    [JsonIgnore] public string LaunchLocaleText => RunInJapanese ? "日区启动" : "";

    [JsonIgnore] public string DisplayTitle => string.IsNullOrWhiteSpace(TitleTranslated) ? Title : TitleTranslated;
    [JsonIgnore] public bool Exists => Directory.Exists(RootDir);
    [JsonIgnore] public string LastLaunchText => LastLaunchAt <= 0 ? "尚未启动"
        : DateTimeOffset.FromUnixTimeMilliseconds(LastLaunchAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm");
    [JsonIgnore] public string AddedText => AddedAt <= 0 ? ""
        : DateTimeOffset.FromUnixTimeMilliseconds(AddedAt).LocalDateTime.ToString("yyyy-MM-dd");

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>游戏库自定义标签：Id 稳定，Name 为显示名，Color 为十六进制色（#RRGGBB）。</summary>
public sealed class LibraryTag
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#C8251C";
}

public sealed class TranslationProject
{
    /// <summary>Round106：.gtbproj 格式签名（gtbox-translation）；旧 .project.json 缺省为 null，仍可读。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Format { get; set; }
    /// <summary>.gtbproj 格式版本（当前 1）；仅 .gtbproj 强制签名，旧工程保存为 legacy 时不写 null 字段。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? FormatVersion { get; set; }
    public string? LastPatchBackupId { get; set; }
    public string GameId { get; set; } = "";
    public string GameTitle { get; set; } = "";
    public string EngineId { get; set; } = "";
    public string SourceLang { get; set; } = "ja";
    public string TargetLang { get; set; } = "zh-CN";
    public string ProviderId { get; set; } = "";
    public long CreatedAt { get; set; }
    public long UpdatedAt { get; set; }
    /// <summary>每次真实覆盖写入递增的修订号（旧文件缺省为0）；用于识别恢复/ABA 与并发写入先后。</summary>
    public long Revision { get; set; }
    public List<Segment> Segments { get; set; } = new();
    /// <summary>加载/上次成功保存时的规范内容哈希（忽略 UpdatedAt），用于检测其他进程是否已修改磁盘项目；不写入 JSON。</summary>
    [JsonIgnore] public string? BaselineHash { get; set; }
    [JsonIgnore] public long BaselineRevision { get; set; }
    /// <summary>仅供明确的兼容/测试路径：无基线的新对象允许覆盖已有磁盘文件；正常新建项目默认 false（冲突）。</summary>
    [JsonIgnore] internal bool AllowLegacyOverwrite { get; set; }
    /// <summary>仅内存：这个项目副本对应的写入租约（每次 Load/新建对象不同）；不写入 JSON。</summary>
    [JsonIgnore] public string? WriteOwnerId { get; set; }
    /// <summary>仅内存：本对象最近一次形成写意图（Capture/Save/Enqueue）时分配的递增序号；不写入 JSON。</summary>
    [JsonIgnore] public long OwnerSeq { get; set; }
    /// <summary>未知扩展字段原样保留，避免旧/未来版本字段被静默丢弃。</summary>
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    [JsonIgnore] public int Total => Segments.Count;
    [JsonIgnore] public int DoneCount => Segments.Count(s => s.HasTranslation);
    [JsonIgnore] public int PendingCount => Segments.Count(s => !s.HasTranslation && !s.Excluded);
    [JsonIgnore] public int FailedCount => Segments.Count(s => s.Failed);
}

public sealed class ExtractionOptions
{
    public bool IncludeNotes { get; set; }
    public bool IncludeSystemTerms { get; set; } = true;
    public bool IncludeMenuNames { get; set; } = true;
    public bool IncludePluginCommands { get; set; }
    /// <summary>只有包含这些字符类别才认为需要翻译（默认：假名/汉字/谚文/拉丁）</summary>
    public bool SkipNonLinguistic { get; set; } = true;
    /// <summary>
    /// Unity：是否把 IL2CPP <c>global-metadata.dat</c> 里的字符串字面量也算进来。
    /// 默认关闭——字面量里混着大量引擎/.NET 框架的内部报错串，真正的剧情在 assets 的
    /// MonoBehaviour 字段里，字面量只能捞到一部分 UI 文案，开之前请知情。
    /// </summary>
    public bool IncludeUnityLiterals { get; set; }
    /// <summary>源语言（默认 en）。Electron 用它判断 game/i18n/&lt;语言&gt;/ 是原文还是译文表。</summary>
    public string SourceLang { get; set; } = "en";
}

public sealed class ExtractionResult
{
    public List<Segment> Segments { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public int FilesScanned { get; set; }
    public string Summary { get; set; } = "";
}

public sealed class PatchOptions
{
    public HashSet<string>? ApprovedPaths { get; set; }
    public bool Allows(string relativePath) => ApprovedPaths is null || ApprovedPaths.Contains(relativePath);
    public string? PreparedBackupId { get; set; }
    public bool PreviewOnly { get; set; }
    /// <summary>保留原文件备份（默认 true）</summary>
    public bool CreateBackup { get; set; } = true;
    /// <summary>写入前把游戏文件设成可写</summary>
    public bool ClearReadOnly { get; set; } = true;
}

public sealed class PatchResult
{
    public HashSet<string> ChangedPaths { get; } = new(StringComparer.OrdinalIgnoreCase);
    public int FilesChanged { get; set; }
    public int ValuesChanged { get; set; }
    public List<string> Warnings { get; set; } = new();
    public string? BackupId { get; set; }
    public string Summary => $"已更新 {FilesChanged} 个文件、{ValuesChanged} 处文本" +
                             (BackupId is null ? "" : $"（备份：{BackupId}）");
}

public sealed class BackupManifest
{
    public string Id { get; set; } = "";
    public string GameId { get; set; } = "";
    public string GameTitle { get; set; } = "";
    public long CreatedAt { get; set; }
    public string Kind { get; set; } = "patch"; // patch / save / manual
    public List<string> Files { get; set; } = new();

    /// <summary>内容寻址条目（v1.70 起）：路径 + SHA-256 + 大小；旧的 Files 字段继续保留做兼容。</summary>
    public List<BackupFileEntry> Entries { get; set; } = new();

    public string Note { get; set; } = "";

    [JsonIgnore] public string CreatedText => DateTimeOffset.FromUnixTimeMilliseconds(CreatedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss");
    [JsonIgnore] public string KindText => Kind switch { "save" => "存档备份", "manual" => "手动备份", _ => "翻译回写" };
    [JsonIgnore] public string Display => $"{CreatedText}  {KindText}  ({Files.Count} 个文件)";

    /// <summary>这条备份是不是"内容没变、复用了旧备份"（不写盘，只用于提示）。</summary>
    [JsonIgnore] public bool Deduplicated { get; set; }

    /// <summary>去重后这组文件占用的字节数（按不重复的 SHA 算）。</summary>
    [JsonIgnore]
    public long UniqueBytes => Entries.Count == 0
        ? 0
        : Entries.Select(e => e.Sha256).Distinct(StringComparer.OrdinalIgnoreCase)
                 .Sum(sha => Entries.First(e => string.Equals(e.Sha256, sha, StringComparison.OrdinalIgnoreCase)).Size);
}

public sealed class BackupFileEntry
{
    public string Path { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public long Size { get; set; }
}


public sealed class GlossaryEntry
{
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public bool CaseSensitive { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>空 = 全局；否则只对该游戏生效。</summary>
    public string GameId { get; set; } = "";

    /// <summary>译文改过的历史（最近 5 条），用来把已有译文里的旧译法批量换掉。</summary>
    public List<GlossaryHistoryItem> History { get; set; } = new();

    /// <summary>翻译时命中过多少次。</summary>
    private int _hits;
    public int Hits
    {
        get => _hits;
        set => _hits = value;
    }
    public long LastHitAt { get; set; }

    /// <summary>命中一次（翻译是并发的，用 Interlocked）。</summary>
    public void RecordHit()
    {
        Interlocked.Increment(ref _hits);
        LastHitAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
    }

    /// <summary>额外的原文写法，用 | 分隔（例如「勇者様|ゆうしゃ」）。</summary>
    public string Aliases { get; set; } = "";

    /// <summary>分类：人名/地名/组织/技能/道具/UI/其它（空 = 未分类）。</summary>
    public string Category { get; set; } = "";

    /// <summary>备注（给自己看，不参与翻译）。</summary>
    public string Note { get; set; } = "";

    /// <summary>已校对锁定：不会被「翻译术语」覆盖，也不会被导入更新。</summary>
    public bool Locked { get; set; }

    /// <summary>来源：手填 / 导入 / 候选 / 模型（空 = 旧数据）。</summary>
    public string Origin { get; set; } = "";

    [System.Text.Json.Serialization.JsonIgnore]
    public string ScopeText => string.IsNullOrEmpty(GameId) ? "全局" : "本游戏";
    /// <summary>只填了原文、没有译文：不生效，界面上要提示。</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Incomplete => string.IsNullOrWhiteSpace(Target);
    [System.Text.Json.Serialization.JsonIgnore]
    public string HitsText => Hits <= 0 ? "—" : Hits.ToString("N0");
    [System.Text.Json.Serialization.JsonIgnore]
    public string LatestOldTarget => History.Count > 0 ? History[^1].OldTarget : "";
}

public sealed class GlossaryHistoryItem
{
    public string OldTarget { get; set; } = "";
    public long ChangedAt { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public string ChangedText => ChangedAt <= 0 ? ""
        : DateTimeOffset.FromUnixTimeMilliseconds(ChangedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm");
}

  /// <summary>存档备份里的单个文件（相对路径 + 哈希 + 大小），用于还原前校验。</summary>
  public sealed class SaveBackupFileEntry
  {
      public string Path { get; set; } = "";
      public string Sha256 { get; set; } = "";
      public long Size { get; set; }
  }

public sealed class SaveBackupInfo
{
    public string GameId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public long CreatedAt { get; set; }
    public long SizeBytes { get; set; }
      /// <summary>逐文件清单（v1.84.22 起）；旧备份没有这个字段，回退到只校验大小。</summary>
      public List<SaveBackupFileEntry> Entries { get; set; } = new();
    [JsonIgnore] public string SizeText => SizeBytes < 1024 ? $"{SizeBytes} B"
        : SizeBytes < 1024 * 1024 ? $"{SizeBytes / 1024.0:F1} KB" : $"{SizeBytes / 1024.0 / 1024.0:F1} MB";
    [JsonIgnore] public string CreatedText => DateTimeOffset.FromUnixTimeMilliseconds(CreatedAt).LocalDateTime.ToString("yyyy-MM-dd HH:mm");
}
