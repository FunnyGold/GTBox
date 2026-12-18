using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>术语表体检（只读）：列出问题、生成报告 CSV，不改任何数据。</summary>
public partial class MainViewModel
{
    public RelayCommand AuditGlossaryCommand { get; private set; } = null!;

    private void InitGlossaryAudit()
    {
        AuditGlossaryCommand = new RelayCommand(RunGlossaryAudit);
    }

    private void RunGlossaryAudit()
    {
        var entries = Glossary.Entries;
        if (entries.Count == 0) { Ui.Info("术语表是空的，先加几条再体检。"); return; }

        var issues = GlossaryAudit.Run(entries);
        var summary = GlossaryAudit.Summarize(issues);
        if (issues.Count == 0)
        {
            Ui.Info($"已检查 {entries.Count} 条术语：{summary}");
            StatusText = $"术语表体检：{entries.Count} 条，全部正常";
            return;
        }

        // 报告落到 data 下，方便用 Excel 打开筛选
        string? reportPath = null;
        try
        {
            reportPath = Path.Combine(AppPaths.DataDir,
                "glossary-audit-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
            File.WriteAllText(reportPath, GlossaryAudit.ReportCsv(issues), new UTF8Encoding(true));
        }
        catch (Exception ex)
        {
            Log.Warn("写体检报告失败：" + ex.Message);
            reportPath = null;
        }

        var top = issues
            .Where(i => i.Severity != "Info")
            .Take(10)
            .Select(i => $"· 「{Trim(i.Entry.Source)}」→「{Trim(i.Entry.Target)}」：{i.Message}")
            .ToList();

        var msg = $"已检查 {entries.Count} 条术语。\n\n{summary}";
        if (top.Count > 0) msg += "\n最需要处理的：\n" + string.Join("\n", top);
        msg += reportPath is null
            ? "\n\n（体检报告写入失败，可以先把术语表导出成 CSV 自己筛。）"
            : $"\n\n完整报告已保存：\n{reportPath}";
        msg += "\n\n这一步只检查、不改数据。";

        Log.Info($"术语表体检：{entries.Count} 条，{issues.Count} 个问题" +
                 (reportPath is null ? "" : $"，报告 {reportPath}"));
        Ui.Info(msg);
        StatusText = $"术语表体检：{issues.Count} 个问题";
        if (reportPath is not null) Ui.OpenFolder(AppPaths.DataDir);
    }

    private static string Trim(string s, int max = 18)
        => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s[..max] + "…";
}
