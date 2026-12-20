// ⚠ 仅测试用等价性 oracle：以下匹配/规划/确认代码摘取自已发布的 HEAD 8054f3e src/GTBox.Core/Assets/GamePatch.cs（旧 O(rows×segments) 逐行扫描实现）。
// 只把 namespace/类名改为 GTBox.GamePatchHarness.LegacyGamePatch、ReadAndVerify 改调新版（读取校验逻辑未改）；逻辑一字未动，勿修复或优化本文件。
using System.Text;
using System.Text.RegularExpressions;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.GamePatchHarness;

public static class LegacyGamePatch
{
    private static string Lang(string? s) => (s ?? "").Trim().ToLowerInvariant();
    private const string PolicySkipExisting = "skipExisting";
    private const string PolicyOverwriteExisting = "overwriteExisting";

    private static GamePatchValidationException Fail(string code, string message) => new(code, message);

    // 与 ControlCodeGuard 相同的控制码识别式（MV/MZ \N[1] \C[2]、\% 等裸控制、%1、<br>、&#160;、&amp;）。
    private static readonly Regex CodePattern = new(
        @"(\\[A-Za-z]+\[\d*\])" +
        @"|(\\[A-Za-z\\{}|.!^<>%])" +
        @"|(%\d+)" +
        @"|(<br\s*/?>)" +
        @"|(&#\d+;)" +
        @"|(&[a-zA-Z]{2,8};)",
        RegexOptions.Compiled);

    /// <summary>控制码结构签名：按出现顺序列出全部控制码；只有原文与译文签名完全一致才允许携带/应用。</summary>
    public static string ControlCodeSignature(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var ms = CodePattern.Matches(text);
        if (ms.Count == 0) return "";
        var sb = new StringBuilder();
        for (var i = 0; i < ms.Count; i++)
        {
            if (i > 0) sb.Append('\u0001');
            sb.Append(ms[i].Value);
        }
        return sb.ToString();
    }

    public static bool ControlStructurePreserved(string? original, string? translated)
        => string.Equals(ControlCodeSignature(original), ControlCodeSignature(translated), StringComparison.Ordinal);

    /// <summary>规范化为 / 分隔并去掉前导 ./；不做大小写折叠（比较时用 OrdinalIgnoreCase）。</summary>
    private static string NormalizeFile(string? s)
    {
        var t = (s ?? "").Replace('\\', '/').Trim();
        while (t.StartsWith("./", StringComparison.Ordinal)) t = t[2..];
        return t;
    }

    // ═══════════════════════════ 预检 / 导入 ═══════════════════════════

    private sealed class Change
    {
        public Segment Segment = null!;
        public string OldTranslated = "";
        public bool OldFailed;
        public string OldError = "";
        public string NewTranslated = "";
    }

    private sealed class Plan
    {
        public GamePatchImportResult Result = new();
        public List<Change> Changes = new();
    }

    private static string NormalizePolicy(string? policy) => (policy ?? PolicySkipExisting).Trim().ToLowerInvariant() switch
    {
        "" or "skipexisting" or "skip" or "keep" or "preserve" => PolicySkipExisting,
        "overwriteexisting" or "overwrite" or "replace" => PolicyOverwriteExisting,
        var other => throw new ArgumentException("ExistingPolicy 只能是 skipExisting / overwriteExisting，收到：" + other)
    };

    private static string ShortPreview(string? s, int max = 24)
    {
        var t = (s ?? "").Replace("\r", " ").Replace("\n", " ");
        return t.Length <= max ? t : t[..max] + "…";
    }

    private static Plan BuildPlan(GamePatchContents contents, TranslationProject project, string policy)
    {
        var plan = new Plan();
        var r = plan.Result;
        var m = contents.Manifest;
        r.Path = contents.Path;
        r.FormatVersion = m.FormatVersion;
        r.CreatedAt = m.CreatedAt;
        r.GameTitle = m.GameTitle ?? "";
        r.Engine = m.Engine ?? "";
        r.SourceLang = m.SourceLang;
        r.TargetLang = m.TargetLang;
        r.GameIdHint = m.GameId ?? "";
        r.ArchiveSha256 = contents.ArchiveSha256;
        r.DryRun = true;
        r.RowsTotal = contents.Rows.Count;

        if (!string.Equals(Lang(m.SourceLang), Lang(project.SourceLang), StringComparison.Ordinal) ||
            !string.Equals(Lang(m.TargetLang), Lang(project.TargetLang), StringComparison.Ordinal))
        {
            r.LanguageMismatch = true;
            r.Missing = contents.Rows.Count;
            r.Summary = BuildSummary(r, project, applied: false);
            return plan;
        }

        var segments = project.Segments.Where(s => s is not null).ToList();
        var planned = new Dictionary<Segment, string>();
        var filled = new HashSet<Segment>();
        var updated = new HashSet<Segment>();
        var kept = new HashSet<Segment>();
        var same = new HashSet<Segment>();
        string Current(Segment seg) => planned.TryGetValue(seg, out var v) ? v : (seg.Translated ?? "");

        void ApplyRow(GamePatchRow row, List<Segment> candidates)
        {
            foreach (var seg in candidates)
            {
                var cur = Current(seg);
                if (string.IsNullOrWhiteSpace(cur))
                {
                    planned[seg] = row.Translated;
                    filled.Add(seg);
                    updated.Remove(seg);
                    kept.Remove(seg);
                }
                else if (string.Equals(cur, row.Translated, StringComparison.Ordinal))
                {
                    same.Add(seg);
                }
                else if (policy == PolicyOverwriteExisting)
                {
                    planned[seg] = row.Translated;
                    updated.Add(seg);
                    filled.Remove(seg);
                    kept.Remove(seg);
                }
                else
                {
                    kept.Add(seg);
                }
            }
        }

        var rows = contents.Rows;
        var handled = new bool[rows.Count];
        int matched = 0;

        // 第一遍：优先 File + Locator + Original 精确匹配（只填这些精确定位条目）。
        for (var i = 0; i < rows.Count; i++)
        {
            var row = rows[i];
            if (!ControlStructurePreserved(row.Original, row.Translated))
            {
                r.ControlCodeSkipped++;
                if (r.ControlCodeSamples.Count < 5)
                    r.ControlCodeSamples.Add($"{row.File}:{row.Locator} 「{ShortPreview(row.Original)}」→「{ShortPreview(row.Translated)}」（控制码结构不一致）");
                handled[i] = true;
                continue;
            }
            var exact = segments.Where(s => !s.Excluded
                && string.Equals(NormalizeFile(s.File), row.File, StringComparison.OrdinalIgnoreCase)
                && string.Equals(s.Locator ?? "", row.Locator, StringComparison.Ordinal)
                && string.Equals(s.Original ?? "", row.Original, StringComparison.Ordinal)).ToList();
            if (exact.Count > 0)
            {
                ApplyRow(row, exact);
                matched++;
                handled[i] = true;
            }
        }
        // 第二遍：没有 File+Locator 精确命中的行，按相同 Original（+语言对已在上面校验）填充当前项目里所有同原文出现处。
        for (var i = 0; i < rows.Count; i++)
        {
            if (handled[i]) continue;
            var row = rows[i];
            var fallback = segments.Where(s => !s.Excluded && string.Equals(s.Original ?? "", row.Original, StringComparison.Ordinal)).ToList();
            if (fallback.Count > 0)
            {
                ApplyRow(row, fallback);
                matched++;
                handled[i] = true;
            }
        }
        for (var i = 0; i < rows.Count; i++)
        {
            if (handled[i]) continue;
            var row = rows[i];
            r.Missing++;
            if (r.MissingSamples.Count < 5)
                r.MissingSamples.Add($"{row.File}:{row.Locator} 「{ShortPreview(row.Original)}」");
        }

        foreach (var kv in planned)
        {
            var seg = kv.Key;
            var old = seg.Translated ?? "";
            if (string.Equals(old, kv.Value, StringComparison.Ordinal)) continue;
            plan.Changes.Add(new Change
            {
                Segment = seg, OldTranslated = old, OldFailed = seg.Failed, OldError = seg.Error ?? "", NewTranslated = kv.Value
            });
        }
        r.Matched = matched;
        r.Filled = filled.Count;
        r.Updated = updated.Count;
        r.ExistingKept = kept.Count;
        r.AlreadySame = same.Count;
        r.ExistingChanged = r.Updated + r.ExistingKept;
        r.ChangedSegments = plan.Changes.Count;
        r.Summary = BuildSummary(r, project, applied: false);
        return plan;
    }

    private static string BuildSummary(GamePatchImportResult r, TranslationProject project, bool applied)
    {
        if (r.LanguageMismatch)
            return $"语言对不匹配：补丁为 {r.SourceLang}→{r.TargetLang}，当前项目为 {project.SourceLang}→{project.TargetLang}，不会导入任何译文（项目未改动）。";
        var sb = new StringBuilder();
        sb.Append(applied ? "已导入汉化补丁：" : "预检汉化补丁：");
        sb.Append($"补丁匹配 {r.Matched}/{r.RowsTotal} 行，未匹配忽略 {r.Missing} 行；");
        sb.Append(applied
            ? $"新填充 {r.Filled} 条、覆盖 {r.Updated} 条"
            : $"{r.Filled} 条未译将被填充、{r.ExistingKept} 条已有译文将被保留（不同）");
        if (applied) sb.Append($"、保留已有 {r.ExistingKept} 条");
        sb.Append($"、已相同 {r.AlreadySame} 条");
        if (r.ExistingChanged > 0) sb.Append($"（已有译文不同共 {r.ExistingChanged} 条）");
        if (r.ControlCodeSkipped > 0) sb.Append($"；控制码结构不一致跳过 {r.ControlCodeSkipped} 行");
        if (r.MissingSamples.Count > 0) sb.Append("；未匹配示例：" + string.Join("；", r.MissingSamples));
        if (r.ControlCodeSamples.Count > 0) sb.Append("；控制码跳过示例：" + string.Join("；", r.ControlCodeSamples));
        if (applied && r.ChangedSegments > 0 && r.Saved) sb.Append("；已保存到项目文件（未修改游戏文件）");
        if (applied && r.ChangedSegments == 0) sb.Append("；没有需要应用的变更");
        return sb.ToString();
    }

    /// <summary>
    /// 只读预检：读取校验补丁包并按当前项目计算匹配与冲突统计，绝不修改项目/磁盘。
    /// 返回结果的 DryRun=true，Saved=false；Filled/Updated/ExistingKept/AlreadySame/Missing/ControlCodeSkipped/LanguageMismatch 等可供确认弹窗显示。
    /// </summary>
    public static GamePatchImportResult Preview(string path, TranslationProject project, GamePatchImportStrategy? strategy = null, GamePatchLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        var policy = NormalizePolicy(strategy?.ExistingPolicy);
        var contents = GamePatch.ReadAndVerify(path, limits ?? new GamePatchLimits());
        var plan = BuildPlan(contents, project, policy);
        plan.Result.DryRun = true;
        plan.Result.Saved = false;
        return plan.Result;
    }

    /// <summary>
    /// 导入补丁到当前项目：先在内存填充/覆盖，再 await 保存（默认 ProjectSaveQueue.Enqueue）；失败/冲突回滚内存并抛 GamePatchSaveException。
    /// 不会修改游戏文件、不调用翻译服务、不动机翻缓存/人工 TM。expectedArchiveSha256 用于发现“预检后补丁包被替换”。
    /// </summary>
    public static async Task<GamePatchImportResult> ImportAsync(
        string path, TranslationProject project, GamePatchImportStrategy? strategy = null, GamePatchLimits? limits = null,
        Func<TranslationProject, Task<bool>>? persist = null, string? expectedArchiveSha256 = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        var policy = NormalizePolicy(strategy?.ExistingPolicy);
        var contents = GamePatch.ReadAndVerify(path, limits ?? new GamePatchLimits());
        if (!string.IsNullOrWhiteSpace(expectedArchiveSha256) &&
            !string.Equals(expectedArchiveSha256.Trim(), contents.ArchiveSha256, StringComparison.OrdinalIgnoreCase))
            throw Fail("patch_changed", "补丁包在预检后已发生变化（SHA-256 不一致），请重新预检");

        var plan = BuildPlan(contents, project, policy);
        var r = plan.Result;
        r.DryRun = false;
        if (r.LanguageMismatch) { r.Saved = false; return r; }
        if (plan.Changes.Count == 0)
        {
            r.Saved = false;
            r.Summary = BuildSummary(r, project, applied: true);
            return r;
        }

        foreach (var c in plan.Changes)
        {
            c.Segment.Translated = c.NewTranslated;
            c.Segment.Failed = false;
            c.Segment.Error = "";
        }
        bool ok;
        try
        {
            var save = persist ?? (p => ProjectSaveQueue.Enqueue(p, "import-game-patch"));
            ok = await save(project);
        }
        catch (Exception ex)
        {
            Rollback(plan);
            throw new GamePatchSaveException("保存导入的汉化补丁失败，已回滚内存，项目文件未被覆盖：" + ex.Message, ex);
        }
        if (!ok)
        {
            Rollback(plan);
            throw new GamePatchSaveException("保存导入的汉化补丁失败或遇到项目版本冲突，已回滚内存，项目文件未被覆盖。请重新加载项目后再试。");
        }
        r.Saved = true;
        r.DryRun = false;
        r.Summary = BuildSummary(r, project, applied: true);
        return r;
    }

    private static void Rollback(Plan plan)
    {
        foreach (var c in plan.Changes)
        {
            c.Segment.Translated = c.OldTranslated;
            c.Segment.Failed = c.OldFailed;
            c.Segment.Error = c.OldError;
        }
    }
}
