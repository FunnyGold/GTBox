using System.IO;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>术语表：冲突检查、按术语表重译、旧译法批量替换、编辑自动保存。</summary>
public partial class MainViewModel
{
    private readonly DispatcherTimer _glossarySaveTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };

    public RelayCommand CheckGlossaryConflictsCommand { get; private set; } = null!;
    public AsyncRelayCommand RetranslateByGlossaryCommand { get; private set; } = null!;
    public AsyncRelayCommand ReplaceOldTermsCommand { get; private set; } = null!;
    public RelayCommand UndoReplaceOldTermsCommand { get; private set; } = null!;
    public RelayCommand InspectUnfulfilledCommand { get; private set; } = null!;
    public AsyncRelayCommand RetranslateUnfulfilledCommand { get; private set; } = null!;
    public RelayCommand FixConflictsCommand { get; private set; } = null!;

    // ───────── 未落实巡检 ─────────
    private List<UnfulfilledHit> _unfulfilled = new();

    private string _unfulfilledText = "";
    public string UnfulfilledText
    {
        get => _unfulfilledText;
        private set { _unfulfilledText = value; OnPropertyChanged(); }
    }

    // ───────── 生效预览 ─────────
    private string _previewInput = "";
    public string GlossaryPreviewInput
    {
        get => _previewInput;
        set
        {
            if (_previewInput == value) return;
            _previewInput = value;
            OnPropertyChanged();
            RefreshPreview();
        }
    }

    private string _previewProtected = "";
    public string GlossaryPreviewProtected
    {
        get => _previewProtected;
        private set { _previewProtected = value; OnPropertyChanged(); }
    }

    private string _previewRestored = "";
    public string GlossaryPreviewRestored
    {
        get => _previewRestored;
        private set { _previewRestored = value; OnPropertyChanged(); }
    }

    private string _previewHits = "";
    public string GlossaryPreviewHits
    {
        get => _previewHits;
        private set { _previewHits = value; OnPropertyChanged(); }
    }

    private void RefreshPreview()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_previewInput))
            {
                GlossaryPreviewProtected = "";
                GlossaryPreviewRestored = "";
                GlossaryPreviewHits = "";
                return;
            }
            var p = TextGuard.Preview(_previewInput, Glossary, SelectedGame?.Id,
                UseGlossary, ProtectControlCodes);
            GlossaryPreviewProtected = p.Protected;
            GlossaryPreviewRestored = p.Restored;
            var parts = new List<string>();
            if (p.Terms.Count > 0) parts.Add("术语 " + p.Terms.Count + " 条：" + string.Join("；", p.Terms.Take(6)));
            if (p.Codes.Count > 0) parts.Add("控制码 " + p.Codes.Count + " 个：" + string.Join(" ", p.Codes.Take(6)));
            GlossaryPreviewHits = parts.Count == 0 ? "没有命中任何术语或控制码" : string.Join("\n", parts);
        }
        catch (Exception ex)
        {
            GlossaryPreviewHits = "预览失败：" + ex.Message;
        }
    }

    /// <summary>上一次「替换旧译法」改过的段落，用于撤销。</summary>
    private List<(string id, string oldText)>? _replaceUndo;

    private void InitGlossaryExtra()
    {
        CheckGlossaryConflictsCommand = new RelayCommand(CheckGlossaryConflicts);
        RetranslateByGlossaryCommand = new AsyncRelayCommand(RetranslateByGlossaryAsync,
            () => Project is not null && !Busy);
        ReplaceOldTermsCommand = new AsyncRelayCommand(ReplaceOldTermsAsync,
            () => Project is not null && !Busy);
        UndoReplaceOldTermsCommand = new RelayCommand(UndoReplaceOldTerms,
            () => _replaceUndo is { Count: > 0 } && !Busy);
        InspectUnfulfilledCommand = new RelayCommand(InspectUnfulfilled,
            () => Project is not null && !Busy);
        RetranslateUnfulfilledCommand = new AsyncRelayCommand(RetranslateUnfulfilledAsync,
            () => Project is not null && _unfulfilled.Count > 0 && !Busy);
        FixConflictsCommand = new RelayCommand(FixConflicts, () => Glossary.Entries.Count > 0 && !Busy);

        _glossarySaveTimer.Tick += (_, _) =>
        {
            _glossarySaveTimer.Stop();
            Glossary.Save();
            OnPropertyChanged(nameof(GlossaryIncompleteText));
            OnPropertyChanged(nameof(GlossaryOldTargetHint));
            StatusText = "术语表已自动保存";
        };
    }

    /// <summary>表格里改完一个单元格就延迟保存，不用再手动点「保存」。</summary>
    public void SaveGlossaryDebounced()
    {
        _glossaryDirty = true;
        _glossarySaveTimer.Stop();
        _glossarySaveTimer.Start();
    }

    private bool _glossaryDirty;

    /// <summary>关窗/切页时把没落盘的术语改动立刻写下去（否则 800ms 内关掉就丢了）。</summary>
    public void FlushGlossary()
    {
        _glossarySaveTimer.Stop();
        if (!_glossaryDirty) return;
        Glossary.Save();
        _glossaryDirty = false;
        OnPropertyChanged(nameof(GlossaryIncompleteText));
    }

    // ───────────────────────── 旧译法 → 已有译文 ─────────────────────────

    /// <summary>旧译法 → 新译法的映射（同一旧译法以最后一次改动为准）。</summary>
    private List<(string oldText, string newText)> OldTargetMap()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var e in Glossary.Entries)
        {
            if (string.IsNullOrWhiteSpace(e.Target)) continue;
            foreach (var h in e.History)
            {
                var oldText = (h.OldTarget ?? "").Trim();
                if (oldText.Length == 0 || oldText == e.Target) continue;
                map[oldText] = e.Target;      // 后面的覆盖前面的 = 最新译法
            }
        }
        // 长词优先，避免「勇者」先吃掉「勇者王」
        return map.Select(kv => (kv.Key, kv.Value))
            .OrderByDescending(kv => kv.Key.Length)
            .ToList();
    }

    private int CountOldTargetHits(List<(string oldText, string newText)> map)
    {
        if (Project is null || map.Count == 0) return 0;
        var n = 0;
        foreach (var s in Project.Segments)
        {
            if (!s.HasTranslation || s.Translated == s.Original) continue;
            if (map.Any(m => s.Translated.Contains(m.oldText, StringComparison.Ordinal))) n++;
        }
        return n;
    }

    public string GlossaryOldTargetHint
    {
        get
        {
            try
            {
                var n = CountOldTargetHits(OldTargetMap());
                return n == 0 ? "" : $"有 {n} 条译文还在用旧译法，可以点「替换旧译法」一次性改掉（不花翻译额度）";
            }
            catch { return ""; }
        }
    }

    private async Task ReplaceOldTermsAsync()
    {
        if (Project is null) { Ui.Info("先选一个游戏并提取文本。"); return; }
        var map = OldTargetMap();
        if (map.Count == 0)
        {
            Ui.Info("还没有旧译法记录。\n\n改过某条术语的译文之后，旧写法会自动记下来（最多 5 条/术语），这里就能一键替换。");
            return;
        }

        var affected = CountOldTargetHits(map);
        if (affected == 0)
        {
            Ui.Info($"没有需要替换的（检查了 {map.Count} 个旧译法，已有译文里都没出现）。");
            return;
        }

        var sample = string.Join("\n", map.Take(5).Select(m => $"「{m.oldText}」→「{m.newText}」"));

        // 再挑几条会被改到的译文当预览
        var previews = new List<string>();
        foreach (var seg in Project.Segments)
        {
            if (!seg.HasTranslation || seg.Translated == seg.Original) continue;
            var match = map.FirstOrDefault(m => seg.Translated.Contains(m.oldText, StringComparison.Ordinal));
            if (string.IsNullOrEmpty(match.oldText)) continue;
            var text = seg.Translated;
            var after = text;
            foreach (var m in map)
                after = after.Replace(m.oldText, m.newText, StringComparison.Ordinal);
            previews.Add($"· {(text.Length > 24 ? text[..24] + "…" : text)}  →  " +
                         $"{(after.Length > 24 ? after[..24] + "…" : after)}");
            if (previews.Count >= 3) break;
        }

        var message = $"已有 {affected} 条译文用到旧译法，要替换成现在的译法吗？\n\n{sample}"
                      + (map.Count > 5 ? $"\n…（共 {map.Count} 个旧译法）" : "")
                      + (previews.Count > 0 ? "\n\n改完长这样：\n" + string.Join("\n", previews) : "")
                      + "\n\n· 纯文本替换，不调用模型、不花额度\n· 替换前备份项目文件\n· 替换后可以点「撤销替换」";
        if (!Ui.Confirm(message)) return;

        string? backup = null;
        try
        {
            var src = ProjectStore.PathFor(Project.GameId);
            if (File.Exists(src))
            {
                backup = src + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(src, backup, true);
            }
        }
        catch (Exception ex) { Log.Warn("备份项目失败：" + ex.Message); }

        using var replaceGlossaryBusy = AcquireBusy("替换旧译法");
        BusyText = "正在替换旧译法…";
        var undo = new List<(string, string)>();
        int changed = 0, touched = 0;
        try
        {
            await Task.Run(() =>
            {
                foreach (var seg in Project.Segments)
                {
                    if (!seg.HasTranslation || seg.Translated == seg.Original) continue;
                    var text = seg.Translated;
                    foreach (var m in map)
                    {
                        if (text.Contains(m.oldText, StringComparison.Ordinal))
                            text = text.Replace(m.oldText, m.newText, StringComparison.Ordinal);
                    }
                    if (text == seg.Translated) continue;
                    undo.Add((seg.Id, seg.Translated));
                    seg.Translated = text;
                    seg.Failed = false;
                    seg.Error = "";
                    changed++;
                }
                touched = map.Count;
                _ = ProjectSaveQueue.Enqueue(Project, "glossary-replace");
            });
        }
        catch (Exception ex)
        {
            Ui.Error("替换失败：" + ex.Message);
            return;
        }

        _replaceUndo = undo;
        UndoReplaceOldTermsCommand.RaiseCanExecuteChanged();
        ApplyFilter();
        OnPropertyChanged(nameof(GlossaryOldTargetHint));
        StatusText = $"已替换 {changed} 条译文里的旧译法" + (backup is null ? "" : "（备份：" + Path.GetFileName(backup) + "）");
        Ui.Info($"完成：改了 {changed} 条译文，涉及 {touched} 个旧译法。\n\n不满意可以点「撤销替换」。");
    }

    private void UndoReplaceOldTerms()
    {
        if (Project is null || _replaceUndo is not { Count: > 0 }) return;
        if (!Ui.Confirm($"撤销上一次替换？会把这 {_replaceUndo.Count} 条译文恢复原样。")) return;

        var map = _replaceUndo.ToDictionary(x => x.id, x => x.oldText, StringComparer.Ordinal);
        int n = 0;
        foreach (var seg in Project.Segments)
        {
            if (!map.TryGetValue(seg.Id, out var oldText)) continue;
            seg.Translated = oldText;
            n++;
        }
        _ = ProjectSaveQueue.Enqueue(Project, "glossary-undo");
        _replaceUndo = null;
        UndoReplaceOldTermsCommand.RaiseCanExecuteChanged();
        ApplyFilter();
        OnPropertyChanged(nameof(GlossaryOldTargetHint));
        StatusText = $"已撤销替换（恢复 {n} 条）";
    }

    // ───────────────────────── 冲突检查 ─────────────────────────

    private void CheckGlossaryConflicts()
    {
        var conflicts = Glossary.FindConflicts();
        if (conflicts.Count == 0)
        {
            StatusText = "术语表：没有冲突";
            Ui.Info("没有冲突。\n\n（同一原文配了不同译文才算冲突；本游戏的条目优先于全局）");
            return;
        }

        var lines = conflicts.Take(8).Select(c => $"「{c.source}」→ {string.Join(" / ", c.targets)}");
        var text = $"发现 {conflicts.Count} 组冲突：\n\n" + string.Join("\n", lines);
        if (conflicts.Count > 8) text += $"\n…（还有 {conflicts.Count - 8} 组）";
        text += "\n\n生效规则：本游戏的条目优先；同范围按表格顺序取第一条。\n建议把不用的那条停用或删掉。";
        StatusText = $"术语表冲突 {conflicts.Count} 组";
        Ui.Info(text);
    }

    // ───────────────────────── 按术语表重译 ─────────────────────────

    private async Task RetranslateByGlossaryAsync()
    {
        if (Project is null) { Ui.Info("先选一个游戏并提取文本。"); return; }
        var projectAtStart = Project;
        if (!PrepareTranslation()) return;

        var affected = Project.Segments
            .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated &&
                        Glossary.HitsAny(s.Original, Project.GameId))
            .ToList();

        if (affected.Count == 0)
        {
            Ui.Info("没有需要重译的条目。\n\n（只挑「已翻译、且原文命中术语」的条目；如果术语表是空的或没填译文，也会是 0）");
            return;
        }

        var sample = string.Join("\n", affected.Take(5).Select(s =>
            "· " + (s.Original.Length > 28 ? s.Original[..28] + "…" : s.Original)));
        if (!Ui.Confirm($"将要重新翻译 {affected.Count} 条「原文命中术语」的已翻译条目。\n\n" +
                        $"{sample}{(affected.Count > 5 ? "\n…" : "")}\n\n" +
                        "· 重译前会把当前项目备份成 .bak\n" +
                        "· 只重译这一批，其他条目不动\n" +
                        "· 会消耗翻译额度\n\n继续？"))
            return;

        // 备份项目文件，重译失败还能拿回来
        string? backupPath = null;
        try
        {
            var src = ProjectStore.PathFor(Project.GameId);
            if (File.Exists(src))
            {
                backupPath = src + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(src, backupPath, true);
            }
        }
        catch (Exception ex)
        {
            Log.Warn("备份项目失败：" + ex.Message);
        }

        var ids = affected.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var s in affected)
        {
            s.Translated = "";
            s.Failed = false;
            s.Error = "";
        }
        var clearedSaved = await ProjectSaveQueue.Enqueue(projectAtStart, "glossary-retranslate");
        if (!clearedSaved || !ReferenceEquals(Project, projectAtStart)) return;
        ApplyFilter();

        try
        {
            await RunTranslationAsync(seg => ids.Contains(seg.Id) && !seg.HasTranslation,
                $"按术语表重译 {ids.Count} 条");
        }
        catch (Exception ex)
        {
            Ui.Error("重译失败：" + ex.Message);
        }
        finally
        {
            ApplyFilter();
            RefreshLanguageHistogram();
            StatusText = $"按术语表重译完成（{ids.Count} 条）" +
                         (backupPath is null ? "" : "，原译文备份在：" + Path.GetFileName(backupPath));
        }
    }

    // ───────────────────────── 未落实巡检 ─────────────────────────

    private void InspectUnfulfilled()
    {
        if (Project is null) { Ui.Info("先选一个游戏并提取文本。"); return; }
        var hits = Glossary.FindUnfulfilled(Project.Segments, Project.GameId);
        _unfulfilled = hits;
        RetranslateUnfulfilledCommand.RaiseCanExecuteChanged();

        if (hits.Count == 0)
        {
            UnfulfilledText = "术语都落实了（没有发现不一致）";
            StatusText = "术语巡检：全部落实";
            Ui.Info("没有发现问题：所有命中术语的译文里都出现了对应的术语译文。\n\n（如果你刚改过术语，先点「替换旧译法」再巡检）");
            return;
        }

        var byTerm = hits.GroupBy(h => h.Source + "→" + h.Expected)
            .OrderByDescending(g => g.Count())
            .Select(g => $"{g.Key}：{g.Count()} 条").ToList();
        var samples = string.Join("\n", hits.Take(6).Select(h => "· " + h.Preview));
        UnfulfilledText = $"{hits.Count} 条译文的术语没落实（涉及 {byTerm.Count} 个术语）";
        StatusText = "术语巡检：" + UnfulfilledText;
        Ui.Info($"发现 {hits.Count} 条「原文命中术语、译文里却没有术语译文」的条目：\n\n" +
                string.Join("\n", byTerm.Take(8)) +
                (byTerm.Count > 8 ? $"\n…（共 {byTerm.Count} 个术语）" : "") +
                $"\n\n随便看几条：\n{samples}" +
                "\n\n可以点「重译未落实项」只重翻这些，不用整批重来。");
    }

    private async Task RetranslateUnfulfilledAsync()
    {
        if (Project is null || _unfulfilled.Count == 0) return;
        var projectAtStart = Project;
        if (!PrepareTranslation()) return;

        var ids = _unfulfilled.Select(h => h.Id).Distinct(StringComparer.Ordinal).ToHashSet();
        var affected = Project.Segments.Where(s => ids.Contains(s.Id)).ToList();
        if (affected.Count == 0) { Ui.Info("这批条目已经不在项目里了，请重新巡检。"); return; }

        if (!Ui.Confirm($"只重译这 {affected.Count} 条「术语没落实」的条目？\n\n" +
                        "· 会先备份项目文件\n· 其它条目不动\n· 会消耗少量翻译额度"))
            return;

        string? backupPath = null;
        try
        {
            var src = ProjectStore.PathFor(Project.GameId);
            if (File.Exists(src))
            {
                backupPath = src + ".bak-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                File.Copy(src, backupPath, true);
            }
        }
        catch (Exception ex) { Log.Warn("备份项目失败：" + ex.Message); }

        foreach (var s in affected)
        {
            if (!ids.Contains(s.Id)) continue;
            s.Translated = "";
            s.Failed = false;
            s.Error = "";
        }
        var clearedSaved = await ProjectSaveQueue.Enqueue(projectAtStart, "glossary-retranslate");
        if (!clearedSaved || !ReferenceEquals(Project, projectAtStart)) return;
        ApplyFilter();

        try
        {
            await RunTranslationAsync(seg => ids.Contains(seg.Id) && !seg.HasTranslation,
                $"重译未落实项 {affected.Count} 条");
        }
        catch (Exception ex) { Ui.Error("重译失败：" + ex.Message); }
        finally
        {
            ApplyFilter();
            _unfulfilled = new List<UnfulfilledHit>();
            RetranslateUnfulfilledCommand.RaiseCanExecuteChanged();
            UnfulfilledText = "已重译，可再巡检一次确认";
            StatusText = $"重译完成（{affected.Count} 条）" +
                         (backupPath is null ? "" : "，备份：" + Path.GetFileName(backupPath));
        }
    }

    // ───────────────────────── 冲突一键修复 ─────────────────────────

    private void FixConflicts()
    {
        var conflicts = Glossary.FindConflicts();
        if (conflicts.Count == 0) { Ui.Info("没有冲突，不用修。"); return; }

        var toDisable = new List<GlossaryEntry>();
        foreach (var (source, _) in conflicts)
        {
            var candidates = Glossary.Entries
                .Where(e => e.Enabled && GlossaryStore.SourcesOf(e)
                    .Any(s => string.Equals(s.Trim(), source, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (candidates.Count <= 1) continue;
            // 生效规则：本游戏的优先，其次取表格里靠前的
            var keep = candidates.FirstOrDefault(e => !string.IsNullOrEmpty(e.GameId)) ?? candidates[0];
            foreach (var e in candidates.Where(e => !ReferenceEquals(e, keep))) toDisable.Add(e);
        }
        var distinct = toDisable.Distinct().ToList();
        if (distinct.Count == 0) { Ui.Info($"检出 {conflicts.Count} 组冲突，但没有可以安全停用的条目。"); return; }

        var list = string.Join("\n", distinct.Take(8).Select(e => $"· 「{e.Source}」→「{e.Target}」" +
            (string.IsNullOrEmpty(e.GameId) ? "（全局）" : "（本游戏）")));
        if (!Ui.Confirm($"检出 {conflicts.Count} 组冲突，将停用 {distinct.Count} 条多余条目：\n\n{list}" +
                        (distinct.Count > 8 ? "\n…" : "") +
                        "\n\n规则：同一原文保留「本游戏」那条；都是全局时保留表格里靠前的那条。\n被停用的条目还在表里，可以手动再启用。"))
            return;

        foreach (var e in distinct) e.Enabled = false;
        Glossary.Save();
        ReloadGlossary();
        StatusText = $"已停用 {distinct.Count} 条冲突条目";
        Ui.Info($"完成：停用了 {distinct.Count} 条。剩下的冲突规则现在是确定的（本游戏优先）。");
    }
}
