using System.IO;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>导出/导入交换文件：只导当前筛选结果（可以只导某一种源语言）。</summary>
public partial class MainViewModel
{
    /// <summary>Round103：导出/选择输出目录的默认起始目录=当前所选游戏 RootDir（非空且真实存在），否则 null 交给系统默认。纯解析，不改筛选/文件名/用户路径。</summary>
    internal static string? ResolveExportDefaultDirectory(GameEntry? game)
    {
        try
        {
            var root = game?.RootDir;
            return !string.IsNullOrWhiteSpace(root) && Directory.Exists(root) ? root : null;
        }
        catch { return null; }
    }

    public string? ExportDefaultDirectory => ResolveExportDefaultDirectory(SelectedGame);

    public bool ExportOnlyUntranslated
    {
        get => Settings.ExportOnlyUntranslated;
        set
        {
            if (Settings.ExportOnlyUntranslated == value) return;
            Settings.ExportOnlyUntranslated = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public bool ExportProtectControlCodes
    {
        get => Settings.ExportProtectControlCodes;
        set
        {
            if (Settings.ExportProtectControlCodes == value) return;
            Settings.ExportProtectControlCodes = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public bool ExportWithGlossary
    {
        get => Settings.ExportWithGlossary;
        set
        {
            if (Settings.ExportWithGlossary == value) return;
            Settings.ExportWithGlossary = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    /// <summary>导出用的完整筛选结果（不受列表 3000 条上限影响）。</summary>
    public List<Segment> FilteredSegmentsForExport()
    {
        if (Project is null) return new List<Segment>();
        IEnumerable<Segment> q = Project.Segments;

        q = FilterIndex switch
        {
            1 => q.Where(s => !s.Excluded && !s.HasTranslation),
            2 => q.Where(s => s.HasTranslation),
            3 => q.Where(s => s.Failed),
            4 => q.Where(s => s.Excluded),
            _ => q
        };
        if (LangFilterIndex != 0) q = q.Where(PassLanguage);
        if (!string.IsNullOrWhiteSpace(SearchText))
            q = q.Where(s => s.Original.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                             s.Translated.Contains(SearchText, StringComparison.OrdinalIgnoreCase));
        if (ExportOnlyUntranslated) q = q.Where(s => !s.HasTranslation);
        return q.Where(s => !s.Excluded).ToList();
    }

    public string ExportScopeText
    {
        get
        {
            if (Project is null) return "";
            var list = FilteredSegmentsForExport();
            var lang = LangFilterIndex == 0 ? "全部语言" : LangFilterOptions[LangFilterIndex];
            var status = FilterOptions[Math.Clamp(FilterIndex, 0, FilterOptions.Length - 1)];
            var extra = ExportOnlyUntranslated ? " · 只未翻译" : "";
            return $"{list.Count} 条（{lang} · {status}{extra}）";
        }
    }

    private ExportOptions BuildExportOptions() => new()
    {
        ProtectControlCodes = ExportProtectControlCodes,
        WithGlossary = ExportWithGlossary,
        Glossary = Glossary.Entries,
        GameId = Project?.GameId,
        Language = Settings.SourceLang
    };

    private async Task ExportAsync(string ext, string filter, string title)
    {
        if (Project is null) { Ui.Info("先选一个游戏并提取文本。"); return; }
        var segments = FilteredSegmentsForExport();
        if (segments.Count == 0)
        {
            Ui.Info("当前筛选下没有条目。\n\n检查一下顶部的「源语言」「状态」「搜索」筛选，或者点「全部」再导出。");
            return;
        }

        var name = SafeName(Project.GameTitle) + "_译文" + ext;
        var path = Ui.SaveFile(filter, name, title, ExportDefaultDirectory);
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            var opt = BuildExportOptions();
            var n = await Task.Run(() => PortableText.Export(Project, path, opt, segments));
            StatusText = $"已导出 {n} 条到 {path}";
            var note = "";
            if (opt.ProtectControlCodes)
            {
                note += ext == ".json"
                    ? "\n· JSON 不带 id，控制码保护对 JSON 不生效（已按原文导出）；要保护控制码请用 CSV 或 JSONL"
                    : "\n· 控制码已换成 ⟦G1⟧ 这类占位符，导入时会自动还原";
            }
            if (opt.WithGlossary)
                note += "\n· 同目录还写了一份 " + Path.GetFileNameWithoutExtension(path) + ".glossary.tsv（术语表）";
            Ui.Info($"已导出 {n} 条。" + note +
                    "\n\n填好译文后点「导入译文」回来。CSV 可以直接用 Excel 打开（UTF-8 BOM）。");
        }
        catch (Exception ex)
        {
            Ui.Error("导出失败：" + ex.Message);
        }
    }

    private async Task ExportJsonAsync() =>
        await ExportAsync(".json", "翻译交换文件|*.json", "导出 JSON（{原文: 译文}）");

    private async Task ExportCsvAsync() =>
        await ExportAsync(".csv", "CSV 表格|*.csv", "导出 CSV（Excel 编辑）");

    private async Task ExportJsonLinesAsync() =>
        await ExportAsync(".jsonl", "JSON Lines|*.jsonl", "导出 JSONL（每行一条，带 id）");

    /// <summary>按地图/数据文件分片导出到一个目录。</summary>
    private async Task ExportSplitAsync()
    {
        if (Project is null) { Ui.Info("先选一个游戏并提取文本。"); return; }
        var segments = FilteredSegmentsForExport();
        if (segments.Count == 0)
        {
            Ui.Info("当前筛选下没有条目。\n\n检查一下「源语言」「状态」「搜索」筛选。");
            return;
        }

        var dir = Ui.PickFolder("选择导出目录（每份数据文件会生成一个 CSV）", ExportDefaultDirectory);
        if (string.IsNullOrWhiteSpace(dir)) return;
        var target = Path.Combine(dir, SafeName(Project.GameTitle) + "_分片_" +
                                            DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        if (Directory.Exists(target) && !Ui.Confirm($"目录已存在，覆盖里面的同名文件？\n{target}")) return;

        try
        {
            var opt = BuildExportOptions();
            var result = await Task.Run(() => PortableText.ExportSplit(Project, target, opt, segments));
            StatusText = "已分片导出：" + result.Summary;
            var note = opt.WithGlossary ? "\n· 目录里有一份 .glossary.tsv（术语表）" : "";
            if (opt.ProtectControlCodes) note += "\n· 控制码已换成 ⟦G1⟧ 占位符，导入时自动还原";
            Ui.Info($"导出完成：{result.Files} 个文件、{result.Segments} 条。\n\n{target}\n\n" +
                    "整套分片请通过「导入译文」选择 _index.csv（一次导入全部）；只改了一张分片时直接选该 CSV，只导入该片、不会覆盖其它分片。" + note);
            Ui.OpenFolder(target);
        }
        catch (Exception ex)
        {
            Ui.Error("分片导出失败：" + ex.Message);
        }
    }
}
