using System.Collections.ObjectModel;
using System.IO;
using System.Runtime.CompilerServices;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>翻译中心：源语言筛选 + 重复原文扫描。</summary>
public partial class MainViewModel
{
    public string[] LangFilterOptions { get; } =
        { "全部语言", "日语", "中文", "英语", "俄语", "韩语", "泰语", "阿拉伯语", "其它", "未知" };

    private int _langFilterIndex;
    public int LangFilterIndex
    {
        get => _langFilterIndex;
        set
        {
            if (_langFilterIndex == value) return;
            _langFilterIndex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LangFilterHint));
            ApplyFilter();
        }
    }

    private bool _langAffectsTranslate = true;
    public bool LangAffectsTranslate
    {
        get => _langAffectsTranslate;
        set
        {
            if (_langAffectsTranslate == value) return;
            _langAffectsTranslate = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LangFilterHint));
        }
    }

    private LangKind SelectedLang => _langFilterIndex switch
    {
        1 => LangKind.Japanese,
        2 => LangKind.Chinese,
        3 => LangKind.English,
        4 => LangKind.Russian,
        5 => LangKind.Korean,
        6 => LangKind.Thai,
        7 => LangKind.Arabic,
        8 => LangKind.Other,
        9 => LangKind.Unknown,
        _ => LangKind.Unknown
    };

    public string LangFilterHint
    {
        get
        {
            if (_langFilterIndex == 0) return "不限语言";
            var name = LangFilterOptions[_langFilterIndex];
            return _langAffectsTranslate ? $"只翻 / 只看：{name}" : $"只看：{name}（批量翻译不受限）";
        }
    }

    // 语言识别结果按条目缓存：筛选、统计、翻译选择器会反复问同一个条目，
    // 每次都重新扫字符会让 2 万条的项目明显变卡（实测省掉一半开销）。
    private readonly ConditionalWeakTable<Segment, LangKindHolder> _langCache = new();

    private sealed class LangKindHolder
    {
        public LangKind Kind;
    }

    private LangKind KindOf(Segment s)
    {
        if (_langCache.TryGetValue(s, out var holder)) return holder.Kind;
        var kind = LangDetect.Detect(s.Original);
        _langCache.Add(s, new LangKindHolder { Kind = kind });
        return kind;
    }

    /// <summary>该条目是否通过源语言筛选（未选语言时永远通过）。</summary>
    public bool PassLanguage(Segment s)
    {
        if (_langFilterIndex == 0) return true;
        return KindOf(s) == SelectedLang;
    }

    private bool LangGateForTranslate => LangFilterIndex != 0 && _langAffectsTranslate;

    /// <summary>批量翻译时是否放行该条目（未勾「批量翻译也限该语言」时一律放行）。</summary>
    public bool PassLanguageForTranslate(Segment s) => !LangGateForTranslate || PassLanguage(s);

    /// <summary>重新统计语言分布（提取后调用）。</summary>
    public void RefreshLanguageHistogram()
    {
        if (Project is null) return;
        var hist = new Dictionary<LangKind, int>();
        foreach (var s in Project.Segments)
        {
            if (s.Excluded) continue;
            var k = KindOf(s);
            hist[k] = hist.GetValueOrDefault(k) + 1;
        }
        LangHistogramText = LangDetect.Describe(hist);
        OnPropertyChanged(nameof(LangHistogramText));
    }

    private string _langHistogramText = "";
    public string LangHistogramText
    {
        get => _langHistogramText;
        private set { _langHistogramText = value; OnPropertyChanged(); }
    }

    // ───────────── 重复原文 ─────────────

    private string _duplicateStatus = "还没扫描";
    public string DuplicateStatus
    {
        get => _duplicateStatus;
        private set { _duplicateStatus = value; OnPropertyChanged(); }
    }

    public ObservableCollection<DuplicateGroup> DuplicateGroups { get; } = new();

    public RelayCommand ScanDuplicatesCommand { get; private set; } = null!;
    public RelayCommand FillDuplicatesCommand { get; private set; } = null!;

    private void InitDuplicateCommands()
    {
        ScanDuplicatesCommand = new RelayCommand(ScanDuplicates, () => Project is not null);
        FillDuplicatesCommand = new RelayCommand(FillDuplicates, () => Project is not null);
    }

    private void ScanDuplicates()
    {
        if (Project is null) { DuplicateStatus = "还没有翻译项目"; return; }
        var groups = DuplicateScan.Find(Project.Segments);
        DuplicateGroups.Clear();
        foreach (var g in groups.Take(200)) DuplicateGroups.Add(g);

        var (count, extra, fillable) = DuplicateScan.Summary(Project.Segments);
        DuplicateStatus = count == 0
            ? "没有重复原文"
            : $"{count} 组重复 · 多出 {extra} 条 · 可补齐 {fillable} 条（列表按重复次数排序，最多显示 200 组）";
        StatusText = "重复原文：" + DuplicateStatus;
    }

    private void FillDuplicates()
    {
        if (Project is null) return;
        var (filled, groups, stillEmpty) = DuplicateScan.FillFromExisting(Project.Segments);
        _ = GTBox.Core.Storage.ProjectSaveQueue.Enqueue(Project, "duplicates");
        ApplyFilter();
        RefreshLanguageHistogram();
        DuplicateStatus = filled == 0
            ? (stillEmpty > 0 ? $"没有可补的（{stillEmpty} 组里一条译文都没有）" : "没有可补的")
            : $"补了 {filled} 条，涉及 {groups} 组" + (stillEmpty > 0 ? $"；还有 {stillEmpty} 组完全没译文" : "");
        StatusText = "重复原文：" + DuplicateStatus;
        if (filled > 0) Ui.Info($"已把重复原文的译文补齐：{filled} 条。\n\n记得点「回写」才会写进游戏文件。");
        if (DuplicateGroups.Count > 0) ScanDuplicates();
    }
}
