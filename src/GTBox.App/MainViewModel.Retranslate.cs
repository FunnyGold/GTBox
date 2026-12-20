using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>RunTranslationAsync 的运行结果报告（仅供重新翻译等调用方读取；不影响旧调用方）。</summary>
internal sealed class TranslationRunReport
{
    public bool Completed { get; set; }
    public bool Canceled { get; set; }
    public bool BudgetStopped { get; set; }
    public bool SaveFailed { get; set; }
    public bool Errored { get; set; }
    public string Message { get; set; } = "";
}

/// <summary>
/// 翻译中心「重新翻译」后端：只重译指定范围内已有译文的条目；跳过旧人工 TM 与旧机翻缓存强制走 Provider；
/// 先备份项目并快照旧译文/失败状态；新译保留，失败/取消/未尝试项恢复旧译文并保留本次失败原因。
/// </summary>
public partial class MainViewModel
{
    private sealed record RetranslateSnapshot(Segment Segment, string Translated, bool Failed, string Error);

    /// <summary>最近一次重新翻译的候选条数（去重后当前项目内、未排除、已有译文的条目数；诊断/测试用）。</summary>
    public int LastRetranslateEligibleCount { get; private set; }
    /// <summary>最近一次重新翻译被跳过的请求条目数（未译/已排除/不在当前项目/重复；诊断/测试用）。</summary>
    public int LastRetranslateSkippedCount { get; private set; }
    /// <summary>最近一次重新翻译生成的项目备份文件名（未生成则空串；诊断/测试用）。</summary>
    public string LastRetranslateBackupFileName { get; private set; } = "";
    /// <summary>最近一次重新翻译的结果类别（诊断/测试用）：completed / partial / canceled / budget / save-failed / error / clear-save-failed / no-eligible / empty / canceled-confirm / project-changed。</summary>
    public string LastRetranslateOutcome { get; private set; } = "";

    /// <summary>
    /// 重新翻译给定范围内「当前项目内、未排除、已有译文」的去重条目。
    /// 只弹一次确认；先备份项目并快照旧译文/失败状态；临时清空目标后调用现有翻译流程
    /// （强制走 Provider，跳过旧人工 TM 与旧机翻缓存）；返回后新译保留，未产出新译的恢复旧译文并保留本次失败原因。
    /// </summary>
    public async Task RetranslateSegmentsAsync(IReadOnlyCollection<Segment> requested, string scopeLabel = "当前筛选范围")
    {
        var scope = string.IsNullOrWhiteSpace(scopeLabel) ? "当前筛选范围" : scopeLabel.Trim();
        LastRetranslateEligibleCount = 0;
        LastRetranslateSkippedCount = 0;
        LastRetranslateBackupFileName = "";
        LastRetranslateOutcome = "";

        var projectAtStart = Project;
        if (projectAtStart is null)
        {
            Ui.Info("请先选择游戏并提取文本，再进行重新翻译。");
            return;
        }
        if (Busy)
        {
            Ui.Info("当前有任务正在进行，请等它结束或先停止后再重新翻译。");
            return;
        }
        if (!PrepareTranslation()) return;

        var requestedList = requested is null ? new List<Segment>() : requested.Where(s => s is not null).ToList();
        if (requestedList.Count == 0)
        {
            LastRetranslateOutcome = "empty";
            Ui.Info($"「{scope}」没有可重新翻译的已译条目。");
            return;
        }

        // 只认当前项目里的 live 条目：优先同一引用，其次按 Id 在当前项目内解析；按引用与 Id 去重。
        var liveRefs = new HashSet<Segment>(projectAtStart.Segments);
        var liveById = new Dictionary<string, Segment>(StringComparer.Ordinal);
        foreach (var s in projectAtStart.Segments) liveById.TryAdd(s.Id, s);
        var seenRefs = new HashSet<Segment>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var targets = new List<Segment>();
        int skippedExcluded = 0, skippedUntranslated = 0, skippedUnrelatedOrDuplicate = 0;
        foreach (var item in requestedList)
        {
            Segment? live = null;
            if (liveRefs.Contains(item)) live = item;
            else if (!string.IsNullOrEmpty(item.Id)) liveById.TryGetValue(item.Id, out live);
            if (live is null) { skippedUnrelatedOrDuplicate++; continue; }
            if (!seenRefs.Add(live) || !seenIds.Add(live.Id)) { skippedUnrelatedOrDuplicate++; continue; }
            if (live.Excluded) { skippedExcluded++; continue; }
            if (!live.HasTranslation) { skippedUntranslated++; continue; }
            targets.Add(live);
        }
        LastRetranslateEligibleCount = targets.Count;
        LastRetranslateSkippedCount = requestedList.Count - targets.Count;

        if (targets.Count == 0)
        {
            LastRetranslateOutcome = "no-eligible";
            var skippedDetail = $"排除 {skippedExcluded} 条、未译 {skippedUntranslated} 条、不在当前项目或重复 {skippedUnrelatedOrDuplicate} 条";
            Ui.Info($"「{scope}」没有可重新翻译的已译条目（已跳过：{skippedDetail}）。\n\n只重译当前项目内、未排除且已有译文的条目。");
            return;
        }

        var provider = TranslationProviders.Create(Settings.ProviderId);
        var chars = targets.Sum(s => s.Original.Length);
        var skippedTotal = requestedList.Count - targets.Count;
        var skipNote = skippedTotal > 0
            ? $"（另有 {skippedTotal} 条未译/已排除/不在当前项目或重复，已跳过）"
            : "";
        if (!Ui.Confirm(
                $"即将重新翻译「{scope}」中的 {targets.Count} 条已译文本（原文约 {chars:N0} 字符）{skipNote}。\n\n" +
                $"· 先备份当前项目文件（.bak-retranslate-yyyyMMdd-HHmmss），并保存旧译文/失败状态快照\n" +
                $"· 只改这 {targets.Count} 条，其他条目不动；成功后新译文覆盖旧译文\n" +
                $"· 强制走当前 Provider「{provider.Name}」，跳过旧翻译记忆（TM）与旧机翻缓存（不修改人工 TM）\n" +
                $"· 翻译失败或被停止时：已完成的新译保留，未完成的恢复旧译文并保留本次失败原因\n" +
                $"· 会消耗翻译额度\n\n继续？",
                "重新翻译"))
        {
            LastRetranslateOutcome = "canceled-confirm";
            return;
        }

        if (!ReferenceEquals(Project, projectAtStart))
        {
            LastRetranslateOutcome = "project-changed";
            Ui.Info("项目已切换，已取消重新翻译。");
            return;
        }
        if (Busy)
        {
            Ui.Info("当前有任务正在进行，请等它结束或先停止后再重新翻译。");
            return;
        }

        // 确认之后立即持有忙碌租约，直到恢复/汇总完成；RunTranslationAsync 内部租约可重入。
        using var retranslateBusy = AcquireBusy("重新翻译");
        BusyText = "重新翻译准备中…";

        // 1) 尝试备份项目文件；失败只记日志，不阻断（内存快照才是恢复保底）。
        string? backupPath = null;
        try
        {
            var src = ProjectStore.PathFor(projectAtStart.GameId);
            if (File.Exists(src))
            {
                backupPath = src + ".bak-retranslate-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(src, backupPath, true);
                LastRetranslateBackupFileName = Path.GetFileName(backupPath);
            }
            else
            {
                Log.Warn("重新翻译：项目文件尚不存在，跳过磁盘备份（使用内存快照兜底）。");
            }
        }
        catch (Exception ex)
        {
            backupPath = null;
            Log.Warn("重新翻译：备份项目文件失败（继续执行，内存快照仍可恢复）：" + ex.Message);
        }

        // 2) 快照旧译文/失败状态，再临时清空目标，使现有翻译流程把目标视为待译。
        var snapshots = targets.Select(s => new RetranslateSnapshot(s, s.Translated, s.Failed, s.Error)).ToList();
        foreach (var s in targets)
        {
            s.Translated = "";
            s.Failed = false;
            s.Error = "";
        }
        var clearedSaved = await TryEnqueueProjectSaveAsync(projectAtStart, "retranslate-clear");
        if (!clearedSaved)
        {
            Log.Warn("重新翻译：清空旧译文后的保存失败，已恢复内存旧值并停止（未调用 Provider）。");
            RestoreRetranslateSnapshots(snapshots);
            var restoreSaved = await TryEnqueueProjectSaveAsync(projectAtStart, "retranslate-restore");
            RefreshAfterRetranslate();
            LastRetranslateOutcome = "clear-save-failed";
            var stopMsg = "重新翻译已停止：清空旧译文后的保存失败或被外部版本冲突拒绝，未调用翻译引擎；旧译文已恢复。" +
                          (restoreSaved ? "恢复结果已保存。" : "恢复结果保存失败，请检查磁盘/版本冲突。");
            StatusText = stopMsg;
            Ui.Error(stopMsg);
            return;
        }
        ApplyFilter();

        // 3) 调用现有翻译运行流程：skipConfirm 避免二次确认；ForceProviderSegmentIds 只绕过旧 TM/旧缓存读取。
        var targetRefs = new HashSet<Segment>(targets);
        var forceIds = new HashSet<string>(targets.Select(s => s.Id), StringComparer.Ordinal);
        var runReport = new TranslationRunReport();
        try
        {
            await RunTranslationAsync(seg => targetRefs.Contains(seg), $"重新翻译 {targets.Count} 条",
                skipConfirm: true, forceProviderSegmentIds: forceIds, report: runReport);
        }
        catch (Exception ex)
        {
            // RunTranslationAsync 内部已捕获取消/失败/保存失败；这里只兜底意外异常，仍走下面的恢复逻辑。
            Log.Error("重新翻译流程意外异常：" + ex);
            runReport.Errored = true;
            if (string.IsNullOrEmpty(runReport.Message)) runReport.Message = ex.Message;
        }

        // 4) 逐条判定：有新译 → 保留；否则恢复旧译文。
        //    若本次确实产生了 Failed/Error（例如 Provider 失败），保留该失败信息让用户看见；取消/未尝试则恢复旧失败状态。
        int newCount = 0, restoredCount = 0, failedAttempts = 0;
        var failureDetails = new List<string>();
        foreach (var snap in snapshots)
        {
            var seg = snap.Segment;
            if (seg.HasTranslation)
            {
                newCount++;
                continue;
            }
            var curFailed = seg.Failed;
            var curError = seg.Error;
            var hasNewFailure = curFailed || !string.IsNullOrWhiteSpace(curError);
            seg.Translated = snap.Translated;
            if (hasNewFailure)
            {
                seg.Failed = curFailed;
                seg.Error = curError;
                failedAttempts++;
                var reasonText = string.IsNullOrWhiteSpace(curError) ? "未知错误" : curError;
                if (!failureDetails.Contains(reasonText)) failureDetails.Add(reasonText);
            }
            else
            {
                seg.Failed = snap.Failed;
                seg.Error = snap.Error;
            }
            restoredCount++;
        }

        // 5) 如有恢复，等待恢复结果真正落盘；失败必须明确提示，不能假称已保存。
        var restorePersisted = true;
        if (restoredCount > 0)
        {
            restorePersisted = await TryEnqueueProjectSaveAsync(projectAtStart, "retranslate-restore");
            if (!restorePersisted) Log.Warn("重新翻译：恢复旧译文后的保存失败（内存已恢复，磁盘可能未写入）。");
        }
        RefreshAfterRetranslate();

        // 6) 汇总：完成/保留/失败或取消原因/恢复是否落盘/备份名。
        var reportParts = new List<string> { $"新译 {newCount} 条", $"保留旧译文 {restoredCount} 条" };
        if (failedAttempts > 0) reportParts.Add($"本次失败 {failedAttempts} 条");
        var reasons = new List<string>();
        if (runReport.BudgetStopped) reasons.Add("已达 token 预算上限，翻译被停止");
        else if (runReport.Canceled) reasons.Add("已取消/停止翻译");
        if (runReport.SaveFailed)
            reasons.Add("翻译保存失败或被外部版本冲突拒绝" +
                        (string.IsNullOrWhiteSpace(runReport.Message) ? "" : "：" + OneLine(runReport.Message)));
        if (runReport.Errored)
            reasons.Add("运行异常" + (string.IsNullOrWhiteSpace(runReport.Message) ? "" : "：" + OneLine(runReport.Message)));
        if (failureDetails.Count > 0)
            reasons.Add("条目失败（" + string.Join(" / ", failureDetails.Take(3).Select(OneLine)) +
                        (failureDetails.Count > 3 ? " 等" : "") + "）");
        if (reasons.Count == 0 && restoredCount > 0)
            reasons.Add(runReport.Completed ? "未产出新译文" : "未执行或未完成");

        string headline;
        if (runReport.BudgetStopped)
            headline = newCount == 0 ? "重新翻译已停止（已达 token 预算上限）" : "重新翻译已停止（已达 token 预算上限，已完成部分保留）";
        else if (runReport.Canceled)
            headline = newCount == 0 ? "重新翻译已停止（已取消）" : "重新翻译已停止（已取消，已完成部分保留）";
        else if (runReport.SaveFailed)
            headline = newCount == 0 ? "重新翻译失败：保存失败或被外部版本冲突拒绝" : "重新翻译完成但保存失败或被外部版本冲突拒绝";
        else if (runReport.Errored)
            headline = newCount == 0 ? "重新翻译失败" : "重新翻译异常结束（已完成部分保留）";
        else if (restoredCount > 0)
            headline = newCount == 0 ? "重新翻译未完成（已全部恢复旧译文）" : "重新翻译完成（部分未完成项已恢复旧译文）";
        else if (newCount == 0)
            headline = "重新翻译未完成";
        else
            headline = "重新翻译完成";

        var summary = $"{headline}：{string.Join("，", reportParts)}";
        if (reasons.Count > 0) summary += "；原因：" + string.Join("；", reasons);
        if (restoredCount > 0)
            summary += restorePersisted ? "；旧译文已恢复并保存" : "；恢复结果保存失败（旧译文已恢复到内存，磁盘可能未写入）";
        else if (runReport.Completed && !runReport.SaveFailed)
            summary += "；新译已保存";
        if (runReport.SaveFailed && !string.IsNullOrWhiteSpace(runReport.Message))
            summary += "；保存失败详情：" + OneLine(runReport.Message);
        summary += $"；范围「{scope}」";
        summary += backupPath is null ? "；未生成项目备份文件" : "；备份：" + Path.GetFileName(backupPath);

        LastRetranslateOutcome = runReport.BudgetStopped ? "budget"
            : runReport.Canceled ? "canceled"
            : runReport.SaveFailed ? "save-failed"
            : runReport.Errored ? "error"
            : restoredCount > 0 ? "partial"
            : "completed";
        StatusText = summary;
        Ui.Info(summary);
        if (restoredCount > 0 && !restorePersisted)
            Ui.Error("重新翻译恢复结果保存失败：旧译文已恢复到内存，但未能写入磁盘。请检查磁盘或版本冲突。");
    }

    private static async Task<bool> TryEnqueueProjectSaveAsync(TranslationProject project, string reason)
    {
        try { return await ProjectSaveQueue.Enqueue(project, reason); }
        catch (Exception ex)
        {
            Log.Warn($"重新翻译：项目保存（{reason}）入队异常：{ex.Message}");
            return false;
        }
    }

    private static void RestoreRetranslateSnapshots(IEnumerable<RetranslateSnapshot> snapshots)
    {
        foreach (var snap in snapshots)
        {
            snap.Segment.Translated = snap.Translated;
            snap.Segment.Failed = snap.Failed;
            snap.Segment.Error = snap.Error;
        }
    }

    private void RefreshAfterRetranslate()
    {
        ApplyFilter();
        RefreshStats();
        RefreshProjectProgress();
        RefreshLanguageHistogram();
    }

    private static string OneLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var line = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return line.Length > 80 ? line[..80] + "…" : line;
    }
}
