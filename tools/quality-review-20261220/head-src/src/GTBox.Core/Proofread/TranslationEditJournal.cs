using GTBox.Core.Models;

namespace GTBox.Core.Proofread;

/// <summary>单条译文的一次编辑历史：改了之前的旧值、改了之后的新值、来源与时间。</summary>
public sealed class TranslationEditEntry
{
    public string OldValue { get; init; } = "";
    public string NewValue { get; init; } = "";
    public string Source { get; init; } = "manual";
    public long AtUtcMs { get; init; }

    public string SourceLabel => Source switch
    {
        "manual" or "edit" => "手工编辑",
        "inline" => "内联编辑",
        "find-replace" => "查找替换",
        "undo-find-replace" => "撤销查找替换",
        "commit" => "编辑译文",
        _ => Source
    };
}

/// <summary>单条撤销的结果。</summary>
public sealed record TranslationEditUndoResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = "";
    public bool HasError => Error.Length > 0;
    /// <summary>被恢复回去的值（历史条目的 OldValue）。</summary>
    public string RestoredValue { get; init; } = "";
    /// <summary>撤销前的当前值（历史条目的 NewValue）。</summary>
    public string PreviousValue { get; init; } = "";
    public string Source { get; init; } = "";
    public string Summary { get; init; } = "";

    public static TranslationEditUndoResult Fail(string message) => new()
    {
        Success = false, Error = message, Summary = message
    };
}

/// <summary>
/// 单条译文编辑历史（仅内存）：每条 Segment 各自保留最近 <see cref="MaxPerSegment"/> 次（默认 50）的旧值/新值。
/// 用 Segment 对象引用（而非 Id/File）做键，因为同一个文件里 Id 可能重复；不同项目副本的对象互不串历史。
///
/// 撤销顺序是严格的 LIFO：最后一次记录的最新值必须等于当前译文才能撤销，否则视为历史链断裂（VM 会拒绝并清空该条历史），
/// 绝不覆盖用户后来的修改。记录时如果新记录的 OldValue 与链尾 NewValue 不同，说明中间有未记录的外部改动，
/// 旧链会被丢弃后重新开始，避免“撤销一次跳回很早以前”。
/// </summary>
public sealed class TranslationEditJournal
{
    public const int DefaultMaxPerSegment = 50;

    private readonly int _maxPerSegment;
    private readonly Dictionary<Segment, List<TranslationEditEntry>> _bySegment = new(ReferenceEqualityComparer.Instance);

    public TranslationEditJournal(int maxPerSegment = DefaultMaxPerSegment)
    {
        _maxPerSegment = Math.Max(1, maxPerSegment);
    }

    public int MaxPerSegment => _maxPerSegment;
    public int SegmentCount => _bySegment.Count;
    public int TotalEntries => _bySegment.Values.Sum(l => l.Count);

    public int Count(Segment? segment)
        => segment is not null && _bySegment.TryGetValue(segment, out var list) ? list.Count : 0;

    /// <summary>按旧→新顺序返回某条历史的只读快照。</summary>
    public IReadOnlyList<TranslationEditEntry> Snapshot(Segment? segment)
        => segment is not null && _bySegment.TryGetValue(segment, out var list)
            ? list.ToArray()
            : Array.Empty<TranslationEditEntry>();

    /// <summary>最近一次编辑（下一次撤销会回退的那一条），没有则 null。</summary>
    public TranslationEditEntry? PeekLast(Segment? segment)
        => segment is not null && _bySegment.TryGetValue(segment, out var list) && list.Count > 0 ? list[^1] : null;

    /// <summary>
    /// 记录一次编辑。旧值==新值不记录（返回 false）。超过每条上限时丢弃最旧的一条。
    /// source：manual/edit/inline/find-replace/undo-find-replace。
    /// </summary>
    public bool Record(Segment? segment, string? oldValue, string? newValue, string source = "manual", long atUtcMs = 0)
    {
        if (segment is null) return false;
        var oldV = oldValue ?? "";
        var newV = newValue ?? "";
        if (string.Equals(oldV, newV, StringComparison.Ordinal)) return false;

        if (!_bySegment.TryGetValue(segment, out var list))
        {
            list = new List<TranslationEditEntry>();
            _bySegment[segment] = list;
        }
        else if (list.Count > 0 && !string.Equals(list[^1].NewValue, oldV, StringComparison.Ordinal))
        {
            // 链断裂：中间有未记录到历史的修改。丢弃旧链，从这次开始重新记录。
            list.Clear();
        }

        list.Add(new TranslationEditEntry
        {
            OldValue = oldV,
            NewValue = newV,
            Source = string.IsNullOrWhiteSpace(source) ? "manual" : source.Trim(),
            AtUtcMs = atUtcMs > 0 ? atUtcMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
        });
        while (list.Count > _maxPerSegment) list.RemoveAt(0);
        return true;
    }

    /// <summary>弹出并返回最近一次编辑（不碰译文本身，是否允许恢复由调用方校验）。</summary>
    public TranslationEditEntry? PopLast(Segment? segment)
    {
        if (segment is null || !_bySegment.TryGetValue(segment, out var list) || list.Count == 0) return null;
        var last = list[^1];
        list.RemoveAt(list.Count - 1);
        if (list.Count == 0) _bySegment.Remove(segment);
        return last;
    }

    public void ClearSegment(Segment? segment)
    {
        if (segment is not null) _bySegment.Remove(segment);
    }

    public void ClearAll() => _bySegment.Clear();
}
