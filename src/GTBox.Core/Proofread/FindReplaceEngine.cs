using System.Text;
using System.Text.RegularExpressions;
using GTBox.Core.Models;

namespace GTBox.Core.Proofread;

/// <summary>一次查找替换的选项。默认值即安全默认：区分大小写关闭、保护控制码开启、未翻译条目跳过。</summary>
public sealed record FindReplaceOptions
{
    public string Find { get; init; } = "";
    public string ReplaceWith { get; init; } = "";
    /// <summary>区分大小写（对普通查找与正则查找都生效）。</summary>
    public bool MatchCase { get; init; }
    /// <summary>全字匹配：匹配两端不能紧邻 Unicode 字母/数字/下划线（英文单词边界；连续汉字视作一个词）。</summary>
    public bool WholeWord { get; init; }
    /// <summary>把 Find 当 .NET 正则表达式（带超时保护）；ReplaceWith 支持 $1 等替换语法。</summary>
    public bool UseRegex { get; init; }
    /// <summary>控制码/占位符保护（默认开启；关闭后不再检查标记相交与结构签名，不推荐）。</summary>
    public bool ProtectControlCodes { get; init; } = true;
    /// <summary>正则超时（毫秒）；&lt;=0 用默认 500，范围夹在 10..10000。</summary>
    public int RegexTimeoutMs { get; init; } = 500;
}

/// <summary>预览里的一条命中记录：Before 是当前译文，After 是计划写入的新译文（不可应用时与 Before 相同）。</summary>
public sealed class FindReplaceEntry
{
    public int Order { get; init; }
    public Segment Segment { get; init; } = null!;
    public string SegmentId { get; init; } = "";
    public string File { get; init; } = "";
    public string Locator { get; init; } = "";
    public string Original { get; init; } = "";
    public string Before { get; init; } = "";
    public string After { get; init; } = "";
    /// <summary>译文里查找到的命中总数（含被保护跳过与替换后无变化的命中）。</summary>
    public int Matches { get; init; }
    /// <summary>实际计入 After 的有效替换次数（仅 CanApply 时大于 0）。</summary>
    public int ReplacedMatches { get; init; }
    /// <summary>因命中区间与受保护标记相交（或零长度）而没有执行的命中数。</summary>
    public int BlockedMatches { get; init; }
    /// <summary>整条被拒绝的原因（例如替换会改变控制码结构）；为空表示未整条拒绝。</summary>
    public string BlockReason { get; init; } = "";
    /// <summary>条目级的补充说明（部分命中被跳过、替换前后无变化等）。</summary>
    public List<string> Notes { get; init; } = new();
    /// <summary>该条译文里出现的受保护标记原文（用于界面提示）。</summary>
    public List<string> ProtectedMarks { get; init; } = new();
    public bool CanApply { get; init; }

    public bool HasProtected => BlockedMatches > 0 || BlockReason.Length > 0;
    public string Reason
    {
        get
        {
            if (BlockReason.Length > 0) return BlockReason;
            if (Notes.Count > 0) return string.Join("；", Notes);
            return "";
        }
    }
    public string WhyText => Reason;
    public string MarksText => ProtectedMarks.Count == 0 ? "" : string.Join(" ", ProtectedMarks);
    public string ChangeText => Short(Before) + "  →  " + Short(CanApply ? After : Before);

    internal static string Short(string? s)
    {
        s = (s ?? "").Replace("\r", "").Replace("\n", "⏎");
        return s.Length <= 56 ? s : s[..56] + "…";
    }
}

/// <summary>只读的查找替换预览。生成它不会改动任何 Segment；应用时以它作为“用户已经看过的那一版”。</summary>
public sealed record FindReplacePreview
{
    public string PreviewId { get; init; } = Guid.NewGuid().ToString("N");
    public string ProjectGameId { get; init; } = "";
    public FindReplaceOptions Options { get; init; } = new();
    public string Error { get; init; } = "";
    public bool HasError => Error.Length > 0;
    public int ScannedSegments { get; init; }
    public int SkippedUntranslated { get; init; }
    /// <summary>所有命中条目的 Matches 之和（含受保护跳过、结构拒绝与无变化命中）。</summary>
    public int TotalMatches { get; init; }
    /// <summary>因命中在受保护标记内（或零长度）而跳过的命中数。</summary>
    public int BlockedMatches { get; init; }
    /// <summary>有受保护跳过或整条被结构校验拒绝的条目数。</summary>
    public int ProtectedSegments { get; init; }
    /// <summary>可应用的条目数。</summary>
    public int AffectedSegments { get; init; }
    /// <summary>可应用条目里实际会写入的替换次数。</summary>
    public int ReplaceableMatches { get; init; }
    /// <summary>有命中的条目（含不能应用的受保护条目）；按范围顺序排列。</summary>
    public List<FindReplaceEntry> Entries { get; init; } = new();
    public List<string> Warnings { get; init; } = new();
    public string Summary { get; init; } = "";
    public long CreatedAtUtcMs { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public IReadOnlyList<FindReplaceEntry> Changes => Entries.Where(e => e.CanApply).ToList();
    public IReadOnlyList<FindReplaceEntry> ProtectedEntries => Entries.Where(e => e.HasProtected).ToList();
    public bool HasChanges => !HasError && AffectedSegments > 0;
    public bool HasProtected => ProtectedSegments > 0;
}

/// <summary>撤销批次里的单条前后值。</summary>
public sealed class FindReplaceUndoItem
{
    public Segment Segment { get; init; } = null!;
    public string SegmentId { get; init; } = "";
    public string Before { get; init; } = "";
    public string After { get; init; } = "";
    public int ReplacedMatches { get; init; }
}

/// <summary>一次成功应用的查找替换批次（供撤销使用）。</summary>
public sealed class FindReplaceUndoBatch
{
    public string BatchId { get; init; } = Guid.NewGuid().ToString("N");
    public string ProjectGameId { get; init; } = "";
    public string Find { get; init; } = "";
    public string ReplaceWith { get; init; } = "";
    public string Summary { get; init; } = "";
    public long AppliedAtUtcMs { get; init; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public List<FindReplaceUndoItem> Items { get; init; } = new();
}

public sealed record FindReplaceApplyResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = "";
    public bool HasError => Error.Length > 0;
    public string ProjectGameId { get; init; } = "";
    public int AppliedSegments { get; init; }
    public int AppliedMatches { get; init; }
    public int SkippedStale { get; init; }
    public int RejectedTemplates { get; init; }
    public FindReplaceUndoBatch? Batch { get; init; }
    public string Summary { get; init; } = "";
}

public sealed record FindReplaceUndoResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = "";
    public bool HasError => Error.Length > 0;
    public int RestoredSegments { get; init; }
    public int SkippedStale { get; init; }
    public FindReplaceUndoBatch? Batch { get; init; }
    public List<FindReplaceUndoItem> RestoredItems { get; init; } = new();
    public string Summary { get; init; } = "";
}

/// <summary>
/// 查找替换的唯一实现（预览 / 内存应用 / 内存撤销）。它不写盘、不弹窗：
/// 预览是纯函数；应用必须拿着之前生成的 <see cref="FindReplacePreview"/>，并且只改
/// “预览时的译文仍然没变”的条目（防止预览后用户又手改过而被覆盖）。
/// 写盘与批次历史由调用方（MainViewModel.FindReplace.cs）通过 ProjectSaveQueue 负责。
/// </summary>
public static class FindReplaceEngine
{
    /// <summary>撤销批次保留上限（后进先出）。</summary>
    public const int MaxUndoBatches = 10;
    public const int DefaultRegexTimeoutMs = 500;

    public static FindReplacePreview Preview(TranslationProject? project, IEnumerable<Segment>? scope, FindReplaceOptions options)
    {
        options ??= new FindReplaceOptions();
        var gameId = project?.GameId ?? "";
        if (project is null) return ErrorPreview(options, gameId, "没有翻译项目。");
        if (string.IsNullOrEmpty(options.Find)) return ErrorPreview(options, gameId, "请输入要查找的内容。");

        var timeoutMs = Math.Clamp(options.RegexTimeoutMs <= 0 ? DefaultRegexTimeoutMs : options.RegexTimeoutMs, 10, 10000);
        Regex regex;
        try
        {
            regex = BuildRegex(options, timeoutMs);
        }
        catch (ArgumentException ex)   // 包含 RegexParseException（正则语法错误）
        {
            return ErrorPreview(options, gameId, "查找正则表达式无效：" + ex.Message);
        }

        var inProject = new HashSet<Segment>(project.Segments, ReferenceEqualityComparer.Instance);
        var candidates = scope ?? project.Segments;
        var seen = new HashSet<Segment>(ReferenceEqualityComparer.Instance);
        var warnings = new List<string>();
        var entries = new List<FindReplaceEntry>();
        int scanned = 0, skippedUntranslated = 0, ignoredOutside = 0, order = 0;

        foreach (var seg in candidates)
        {
            if (seg is null) continue;
            if (!seen.Add(seg)) continue;               // 调用方传了重复项：只处理一次
            if (!inProject.Contains(seg)) { ignoredOutside++; continue; }
            scanned++;

            var text = seg.Translated ?? "";
            if (string.IsNullOrWhiteSpace(text)) { skippedUntranslated++; continue; }

            // MatchCollection 是惰性求值的：Count/枚举阶段仍可能触发回溯超时，必须整段包住。
            var matchList = new List<Match>();
            try
            {
                foreach (Match m in regex.Matches(text)) matchList.Add(m);
            }
            catch (RegexMatchTimeoutException)
            {
                return ErrorPreview(options, gameId, $"正则匹配超时（超过 {timeoutMs} 毫秒），已停止，未做任何修改。请简化正则或缩小范围。");
            }

            if (matchList.Count == 0) continue;

            var spans = options.ProtectControlCodes
                ? ProtectedTextScanner.Scan(text)
                : Array.Empty<ProtectedSpan>();
            var accepted = new List<(Match match, string replacement)>();
            int blocked = 0, zeroLength = 0;
            var hitMarks = new HashSet<string>(StringComparer.Ordinal);
            var sb = new StringBuilder(text.Length + 16);

            foreach (var m in matchList)
            {
                if (m.Length == 0) { blocked++; zeroLength++; continue; }
                if (options.ProtectControlCodes && ProtectedTextScanner.Intersects(spans, m.Index, m.Length))
                {
                    blocked++;
                    foreach (var s in spans)
                        if (m.Index < s.End && m.Index + m.Length > s.Start) hitMarks.Add(s.Describe());
                    continue;
                }

                string replacement;
                if (options.UseRegex)
                {
                    try
                    {
                        replacement = m.Result(options.ReplaceWith ?? "");
                    }
                    catch (ArgumentException ex)
                    {
                        return ErrorPreview(options, gameId, "替换表达式无效：" + ex.Message);
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        return ErrorPreview(options, gameId, $"替换表达式求值超时（超过 {timeoutMs} 毫秒），已停止，未做任何修改。");
                    }
                }
                else
                {
                    replacement = options.ReplaceWith ?? "";
                }
                accepted.Add((m, replacement));
            }

            string candidate = text;
            if (accepted.Count > 0)
            {
                var pos = 0;
                foreach (var (m, replacement) in accepted)
                {
                    sb.Append(text, pos, m.Index - pos);
                    sb.Append(replacement);
                    pos = m.Index + m.Length;
                }
                sb.Append(text, pos, text.Length - pos);
                candidate = sb.ToString();
            }

            var notes = new List<string>();
            if (blocked > 0)
            {
                var parts = new List<string>();
                if (zeroLength > 0) parts.Add($"零长度匹配 {zeroLength} 处");
                if (hitMarks.Count > 0) parts.Add("命中位于受保护标记内：" + string.Join("、", hitMarks.Take(4)));
                notes.Add($"已跳过 {blocked} 处（{string.Join("；", parts)}）");
            }

            string after = text, blockReason = "";
            int replaced = 0;
            bool canApply;
            if (accepted.Count == 0)
            {
                canApply = false;
            }
            else if (string.Equals(candidate, text, StringComparison.Ordinal))
            {
                notes.Add("替换前后相同，无需改动");
                canApply = false;
            }
            else if (options.ProtectControlCodes &&
                     !ProtectedTextScanner.TryPreserveStructure(text, candidate, out var structureReason))
            {
                blockReason = structureReason ?? "替换会改变受保护标记结构，已跳过整条";
                canApply = false;
            }
            else
            {
                after = candidate;
                replaced = accepted.Count;
                canApply = true;
            }

            entries.Add(new FindReplaceEntry
            {
                Order = order++,
                Segment = seg,
                SegmentId = seg.Id ?? "",
                File = seg.File ?? "",
                Locator = seg.Locator ?? "",
                Original = seg.Original ?? "",
                Before = text,
                After = after,
                Matches = matchList.Count,
                ReplacedMatches = replaced,
                BlockedMatches = blocked,
                BlockReason = blockReason,
                Notes = notes,
                ProtectedMarks = ProtectedTextScanner.Marks(text),
                CanApply = canApply
            });
        }

        if (ignoredOutside > 0)
            warnings.Add($"传入范围里有 {ignoredOutside} 条不属于当前项目，已忽略。");

        var affected = entries.Count(e => e.CanApply);
        var replaceable = entries.Where(e => e.CanApply).Sum(e => e.ReplacedMatches);
        var totalMatches = entries.Sum(e => e.Matches);
        var blockedTotal = entries.Sum(e => e.BlockedMatches);
        var protectedSegments = entries.Count(e => e.HasProtected);
        var summary = BuildPreviewSummary(entries.Count == 0, scanned, skippedUntranslated, totalMatches,
            replaceable, affected, blockedTotal, protectedSegments);

        return new FindReplacePreview
        {
            ProjectGameId = gameId,
            Options = options,
            ScannedSegments = scanned,
            SkippedUntranslated = skippedUntranslated,
            TotalMatches = totalMatches,
            BlockedMatches = blockedTotal,
            ProtectedSegments = protectedSegments,
            AffectedSegments = affected,
            ReplaceableMatches = replaceable,
            Entries = entries,
            Warnings = warnings,
            Summary = summary
        };
    }

    /// <summary>
    /// 把预览里“译文仍与预览时相同”的修改写进内存中的项目。只改可应用条目；
    /// 预览后又被改过的条目跳过并计入 SkippedStale（绝不覆盖新内容）。本方法不保存。
    /// </summary>
    public static FindReplaceApplyResult Apply(TranslationProject? project, FindReplacePreview? preview)
    {
        if (project is null) return ApplyFail("没有翻译项目。", preview?.ProjectGameId ?? "");
        if (preview is null) return ApplyFail("请先预览查找替换，再确认应用。", project.GameId);
        if (preview.HasError) return ApplyFail("预览有错误，不能应用：" + preview.Error, project.GameId);
        if (!string.Equals(preview.ProjectGameId, project.GameId, StringComparison.Ordinal))
            return ApplyFail("预览不属于当前项目，请重新预览。", project.GameId);

        var inProject = new HashSet<Segment>(project.Segments, ReferenceEqualityComparer.Instance);
        var candidates = preview.Entries.Where(e => e.CanApply).ToList();
        if (candidates.Count == 0) return ApplyFail("预览里没有可应用的修改。", project.GameId);

        var targets = new List<FindReplaceEntry>();
        foreach (var e in candidates)
        {
            if (e.After == e.Before) continue;
            if (!inProject.Contains(e.Segment)) continue;
            if (!string.Equals(e.Segment.Translated ?? "", e.Before, StringComparison.Ordinal)) continue;
            targets.Add(e);
        }
        var stale = candidates.Count - targets.Count;
        if (targets.Count == 0)
            return ApplyFail("预览已过期：原定修改的译文在预览之后已变化，请重新预览。", project.GameId, stale);

        // M1/R116：批量替换前先守卫 runtime-template 占位符；任一条非法则整批不应用（全部旧值/普通段均不动）。
        var rejectedTemplates = targets.Count(e =>
            !GTBox.Core.Translation.TemplatePlaceholderGuard.IsAcceptableSegment(e.Segment.Kind, e.Segment.Original, e.After));
        if (rejectedTemplates > 0)
        {
            return ApplyFail($"查找替换被拒绝：{rejectedTemplates} 条动态模板译文占位符非法（须保留相同 ⟦n⟧ 编号集合且每个恰好一次），已保留全部原译文、未应用本次替换。", project.GameId, stale) with
            {
                RejectedTemplates = rejectedTemplates
            };
        }

        foreach (var e in targets) e.Segment.Translated = e.After;

        var items = targets.Select(e => new FindReplaceUndoItem
        {
            Segment = e.Segment,
            SegmentId = e.SegmentId,
            Before = e.Before,
            After = e.After,
            ReplacedMatches = e.ReplacedMatches
        }).ToList();
        var matches = targets.Sum(e => e.ReplacedMatches);
        var summary = $"已替换 {matches} 处，涉及 {targets.Count} 条" + (stale > 0 ? $"；跳过 {stale} 条在预览后被修改的条目" : "") + "。";
        var batch = new FindReplaceUndoBatch
        {
            ProjectGameId = project.GameId,
            Find = preview.Options.Find,
            ReplaceWith = preview.Options.ReplaceWith,
            Summary = $"查找替换：{preview.Options.Find} → {preview.Options.ReplaceWith}",
            Items = items
        };
        return new FindReplaceApplyResult
        {
            Success = true,
            ProjectGameId = project.GameId,
            AppliedSegments = targets.Count,
            AppliedMatches = matches,
            SkippedStale = stale,
            Batch = batch,
            Summary = summary
        };
    }

    /// <summary>
    /// 撤销一个批次（把当前值仍等于 After 的条目恢复为 Before）。不保存。
    /// 当前值已被后续修改的条目跳过；全部条目都过期时返回失败且不改任何数据。
    /// </summary>
    public static FindReplaceUndoResult Undo(TranslationProject? project, FindReplaceUndoBatch? batch)
    {
        if (project is null) return UndoFail("没有翻译项目。", batch);
        if (batch is null) return UndoFail("没有可撤销的查找替换批次。", null);
        if (!string.Equals(batch.ProjectGameId, project.GameId, StringComparison.Ordinal))
            return UndoFail("该撤销批次不属于当前项目。", batch);

        var inProject = new HashSet<Segment>(project.Segments, ReferenceEqualityComparer.Instance);
        var restorable = batch.Items
            .Where(i => inProject.Contains(i.Segment) &&
                        string.Equals(i.Segment.Translated ?? "", i.After, StringComparison.Ordinal))
            .ToList();
        var stale = batch.Items.Count - restorable.Count;
        if (restorable.Count == 0)
            return UndoFail("无法撤销：相关译文已被后续修改，与替换后的值不一致。", batch, stale);

        foreach (var i in restorable) i.Segment.Translated = i.Before;

        return new FindReplaceUndoResult
        {
            Success = true,
            RestoredSegments = restorable.Count,
            SkippedStale = stale,
            Batch = batch,
            RestoredItems = restorable,
            Summary = $"已撤销查找替换，恢复 {restorable.Count} 条" + (stale > 0 ? $"；跳过 {stale} 条已被后续修改的条目" : "") + "。"
        };
    }

    /// <summary>把已应用批次在内存里倒回去（仅用于后台保存失败时的回滚；不保存）。</summary>
    public static int RollbackApplied(TranslationProject? project, FindReplaceUndoBatch? batch)
    {
        if (project is null || batch is null) return 0;
        var inProject = new HashSet<Segment>(project.Segments, ReferenceEqualityComparer.Instance);
        var reverted = 0;
        foreach (var i in batch.Items)
        {
            if (!inProject.Contains(i.Segment)) continue;
            if (!string.Equals(i.Segment.Translated ?? "", i.After, StringComparison.Ordinal)) continue;
            i.Segment.Translated = i.Before;
            reverted++;
        }
        return reverted;
    }

    private static Regex BuildRegex(FindReplaceOptions options, int timeoutMs)
    {
        var ropts = RegexOptions.Compiled | RegexOptions.CultureInvariant;
        if (!options.MatchCase) ropts |= RegexOptions.IgnoreCase;

        string pattern;
        if (!options.UseRegex)
        {
            pattern = Regex.Escape(options.Find);
            if (options.WholeWord)
            {
                // 与 Unicode 字母/数字/下划线相邻不算全字（对英文是单词边界；对连续汉字视为同一个词）。
                if (IsWordChar(options.Find[0])) pattern = @"(?<![\p{L}\p{N}_])" + pattern;
                if (IsWordChar(options.Find[^1])) pattern += @"(?![\p{L}\p{N}_])";
            }
        }
        else
        {
            pattern = options.WholeWord
                ? @"(?<![\p{L}\p{N}_])(?:" + options.Find + @")(?![\p{L}\p{N}_])"
                : options.Find;
        }
        return new Regex(pattern, ropts, TimeSpan.FromMilliseconds(timeoutMs));
    }

    private static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_';

    private static string BuildPreviewSummary(bool noEntries, int scanned, int skippedUntranslated, int totalMatches,
        int replaceableMatches, int affectedSegments, int blockedMatches, int protectedSegments)
    {
        var tail = skippedUntranslated > 0 ? $"；未翻译跳过 {skippedUntranslated} 条" : "";
        if (noEntries) return $"没有找到匹配项（扫描 {scanned} 条{tail}）。";
        if (affectedSegments == 0)
        {
            var why = protectedSegments > 0
                ? $"；其中 {protectedSegments} 条含受保护标记，已跳过（匹配级跳过 {blockedMatches} 处）"
                : "；替换前后没有变化";
            return $"命中 {totalMatches} 处，但没有可应用的修改（扫描 {scanned} 条{tail}{why}）。";
        }
        var protect = protectedSegments > 0
            ? $"；另有 {protectedSegments} 条含受保护标记的命中被跳过/拒绝（匹配级跳过 {blockedMatches} 处）"
            : "";
        return $"命中 {totalMatches} 处，可替换 {replaceableMatches} 处，涉及 {affectedSegments} 条（扫描 {scanned} 条{tail}{protect}）。";
    }

    private static FindReplacePreview ErrorPreview(FindReplaceOptions options, string gameId, string message) => new()
    {
        ProjectGameId = gameId,
        Options = options,
        Error = message,
        Summary = message
    };

    private static FindReplaceApplyResult ApplyFail(string message, string gameId, int stale = 0) => new()
    {
        Success = false,
        Error = message,
        ProjectGameId = gameId,
        SkippedStale = stale,
        Summary = message
    };

    private static FindReplaceUndoResult UndoFail(string message, FindReplaceUndoBatch? batch, int stale = 0) => new()
    {
        Success = false,
        Error = message,
        Batch = batch,
        SkippedStale = stale,
        Summary = message
    };
}
