using System.IO;
using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>术语表体检：各类问题都能识别；CSV 导出扩展列、旧 5 列仍可导入。</summary>
    private static void TestGlossaryAudit()
    {
        var entries = new List<GlossaryEntry>
        {
            new() { Source = "勇者", Target = "勇者", Enabled = true, Hits = 3 },                 // 原文=译文
            new() { Source = "勇者", Target = "勇者", Enabled = true },                          // 完全重复
            new() { Source = "魔王", Target = "魔王大人", Enabled = true },                       // 同原文不同译文
            new() { Source = "魔王", Target = "大魔王", Enabled = true },                           // → 和上一条冲突
            new() { Source = "魔王大人", Target = "魔王大人", Enabled = true, Hits = 1 },         // 包含短的 + 原文=译文
            new() { Source = "Cat", Target = "猫", Enabled = true, Hits = 2 },                   // 太短（拉丁 3，刚好不算）
            new() { Source = " ", Target = "空白", Enabled = true },                             // 原文空白 → 跳过
            new() { Source = "勇者様", Target = "翻译：勇者大人", Enabled = true },               // 疑似模型输出 + 太短? 否
            new() { Source = "LongTerm", Target = "这是一句非常长的解释，明显不是术语而是整句翻译，应该被标出来", Enabled = true },  // 太长
            new() { Source = "12345", Target = "数字", Enabled = true },                         // 纯数字
            new() { Source = "アイテム", Target = "", Enabled = true },                          // 没有译文
            new() { Source = "セーブ", Target = "保存\n存档", Enabled = true },                   // 控制符
        };

        var issues = GlossaryAudit.Run(entries);
        var kinds = issues.Select(i => i.Kind).Distinct().ToList();

        Check("体检：识别原文=译文", kinds.Contains(GlossaryIssueKind.SameAsSource), $"共 {issues.Count} 个问题");
        Check("体检：识别完全重复", kinds.Contains(GlossaryIssueKind.DuplicateSame), "");
        Check("体检：识别同原文多译文冲突", kinds.Contains(GlossaryIssueKind.DuplicateConflict),
            string.Join("，", kinds));
        Check("体检：识别没有译文", kinds.Contains(GlossaryIssueKind.EmptyTarget), "");
        Check("体检：识别太长", kinds.Contains(GlossaryIssueKind.TooLong), "");
        Check("体检：识别控制符", kinds.Contains(GlossaryIssueKind.ControlChars), "");
        Check("体检：识别疑似模型输出", kinds.Contains(GlossaryIssueKind.SuspiciousModelOutput), "");
        Check("体检：识别纯数字/符号", kinds.Contains(GlossaryIssueKind.NoLetters), "");
        Check("体检：识别被长术语覆盖", kinds.Contains(GlossaryIssueKind.ShadowedByLonger), "");
        Check("体检：空白原文被忽略",
            !issues.Any(i => i.Entry.Source.Trim().Length == 0), "不应该出现空原文的问题项");

        var summary = GlossaryAudit.Summarize(issues);
        Check("体检：汇总能读", summary.Contains("共发现") && summary.Contains("条"), summary.Split('\n')[0]);

        // CSV：新列导出 + 旧 5 列导入兼容
        var e1 = new GlossaryEntry
        {
            Source = "勇者", Target = "勇士", Category = "身份", Note = "主角自称",
            Locked = true, Origin = "手填", Hits = 7
        };
        var csv = GlossaryCsv.Export(new[] { e1 });
        var headerOk = csv.StartsWith("原文,译文,") && csv.Contains("分类") && csv.Contains("锁定") && csv.Contains("最近命中");
        var (back, errors1) = GlossaryCsv.Import(csv);
        Check("CSV：导出带新列并能读回", headerOk && back.Count == 1 && errors1.Count == 0 &&
              back[0].Category == "身份" && back[0].Note == "主角自称" && back[0].Locked && back[0].Hits == 7,
            $"{back.Count} 条，错误 {errors1.Count}");

        var legacy = "原文,译文,区分大小写,启用,作用范围\n勇者,勇士,否,是,全局\n";
        var (old, errors2) = GlossaryCsv.Import(legacy);
        Check("CSV：旧 5 列文件仍能导入", old.Count == 1 && errors2.Count == 0 && old[0].Target == "勇士",
            $"{old.Count} 条，错误 {errors2.Count}");

        // 界面绑定：命令属性必须存在（否则 XAML 会绑不上）
        var cmdProp = typeof(MainViewModel).GetProperty("AuditGlossaryCommand");
        Check("体检：界面命令已存在", cmdProp is not null, cmdProp?.Name ?? "缺失");

        // 报告 CSV 结构
        var report = GlossaryAudit.ReportCsv(issues);
        Check("体检：报告 CSV 有表头与行", report.StartsWith("原文,译文,问题,严重度") &&
              report.Split('\n').Length > 1, report.Split('\n')[0]);
    }
}
