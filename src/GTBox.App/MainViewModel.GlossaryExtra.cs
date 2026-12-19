using System.IO;
using System.Net.Http;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>术语表增强：让术语走引擎翻译 + 强制覆盖译文。</summary>
public partial class MainViewModel
{
    public AsyncRelayCommand TranslateGlossaryCommand { get; private set; } = null!;
    public RelayCommand ToggleGlossaryEnforceCommand { get; private set; } = null!;

    public bool GlossaryEnforce
    {
        get => Settings.GlossaryEnforce;
        set
        {
            if (Settings.GlossaryEnforce == value) return;
            Settings.GlossaryEnforce = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(GlossaryEnforceText));
            SaveSettingsDebounced();
        }
    }

    public string GlossaryEnforceText => GlossaryEnforce ? "强制覆盖：开" : "强制覆盖：关";

    private void InitGlossaryTools()
    {
        TranslateGlossaryCommand = new AsyncRelayCommand(TranslateGlossaryAsync, () => !Busy);
        ToggleGlossaryEnforceCommand = new RelayCommand(ToggleGlossaryEnforce);
    }

    /// <summary>让术语表自己的原文走一遍翻译引擎，把译文填进表格。</summary>
    private async Task TranslateGlossaryAsync()
    {
        var entries = Glossary.Entries;
        var need = entries.Count(e => e.Enabled && !string.IsNullOrWhiteSpace(e.Source) &&
                                      (string.IsNullOrWhiteSpace(e.Target) || e.Target == e.Source));
        var plan = ProviderFallback.BuildPlan(Settings);
        var chainText = plan.Fallbacks.Count > 0
            ? $"\n\n已启用自动回退：{TranslationProviders.NameOf(plan.Primary.Id)} → {string.Join(" → ", plan.Fallbacks.Select(p => TranslationProviders.NameOf(p.Id)))}"
            : "";
        if (entries.Count == 0) { Ui.Info("术语表是空的。先加几条，或用「扫描当前游戏」自动提取。"); return; }
        if (need == 0)
        {
            if (!Ui.Confirm($"所有启用条目都已有译文（{entries.Count(e => e.Enabled)} 条）。\n\n要重新翻一遍、覆盖现有译文吗？"))
                return;
        }
        else if (!Ui.Confirm($"有 {need} 条术语还没有译文，现在用「{TranslationProviders.NameOf(Settings.ProviderId)}」翻译？\n\n" +
                             "只翻术语本身（不改正文译文），不消耗正文缓存。" + chainText))
            return;

        if (!PrepareProvider()) return;
        if (Settings.SourceLang == Settings.TargetLang)
        {
            Ui.Info("源语言和目标语言相同，没法翻译术语。");
            return;
        }

        using var translateGlossaryBusy = AcquireBusy("翻译术语");
        BusyText = "正在翻译术语…";
        ResetProgress();
        try
        {
            var ps = Settings.GetProvider(Settings.ProviderId);
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(10, Settings.TimeoutSeconds)) };
            var overwrite = need == 0;
            var progress = new Progress<(int done, int total)>(p =>
            {
                ReportProgress(p.total == 0 ? 0 : p.done * 100.0 / p.total);
                BusyText = $"正在翻译术语 {p.done}/{p.total}";
            });
            // H4：改走 AppSettings 重载——预算预检/逐批熔断、真实 usage 入账（含失败尝试）、主→备自动回退都在 Core 内完成。
            var result = await GlossaryTranslator.TranslateAsync(
                entries, Settings, Settings.SourceLang, Settings.TargetLang, overwrite,
                (done, total) => ((IProgress<(int, int)>)progress).Report((done, total)), CancellationToken.None, http);

            // UsageLedger 已在 Core 中把真实 usage 累加进 Settings；这里负责落盘与统计刷新。
            if (result.TotalTokens > 0)
            {
                try { SaveSettingsDebounced(); RefreshStats(); }
                catch (Exception ex) { Log.Warn("术语翻译 usage 入账后刷新失败：" + ex.Message); }
            }
            Glossary.Save();
            ReloadGlossary();
            var usedText = string.Join("、", result.UsedProviderIds.Select(id => TranslationProviders.NameOf(id)));
            var budgetMsg = result.BudgetStopped
                ? (result.Errors.FirstOrDefault(e => e.Contains("预算上限", StringComparison.Ordinal))
                   ?? GlossaryTranslator.BudgetReachedMessage(Settings, result.TotalTokens > 0))
                : "";
            var usageText = result.TotalTokens > 0
                ? TranslationService.FormatUsage(result.PromptTokens, result.CompletionTokens, result.TotalTokens, result.UsageResponses, ps)
                : "";
            var status = result.Summary;
            if (result.FallbackUsed) status += $"（已回退：{usedText}）";
            if (result.BudgetStopped) status += " · 已达 token 预算上限，已停止";
            if (usageText.Length > 0) status += " · " + usageText;
            StatusText = status;

            var lines = new List<string> { result.Summary };
            if (result.FallbackUsed) lines.Add($"主引擎失败后已自动回退，实际使用：{usedText}");
            if (usageText.Length > 0)
                lines.Add(usageText + $" · 累计 {UsageLedger.CumulativeTokens(Settings):N0} tokens（{Settings.UsageRequestsTotal} 次带 usage）");
            if (result.BudgetStopped) lines.Add(budgetMsg);
            if (result.Errors.Count > 0 && !result.Errors[0].Contains("预算上限", StringComparison.Ordinal))
                lines.Add("第一个错误：" + result.Errors[0]);
            if (!result.BudgetStopped) lines.Add("确认没问题后，可以点「强制覆盖译文」把这些译法强制套到已有译文上。");
            Ui.Info(string.Join("\n\n", lines));
            Log.Info(status);
        }
        catch (OperationCanceledException) { StatusText = "术语翻译已取消"; }
        catch (Exception ex)
        {
            StatusText = "术语翻译失败：" + ex.Message;
            Ui.Error("术语翻译失败：" + ex.Message);
        }
    }

    /// <summary>开关强制覆盖：打开时顺便问一句要不要马上套到已有译文。</summary>
    private void ToggleGlossaryEnforce()
    {
        var next = !GlossaryEnforce;
        GlossaryEnforce = next;
        if (!next)
        {
            StatusText = "已关闭术语强制覆盖（之后翻译不再强制套用术语）";
            return;
        }

        var done = Project?.Segments.Count(x => x.HasTranslation) ?? 0;
        if (done == 0)
        {
            StatusText = "已开启术语强制覆盖（之后翻译都会套用）";
            return;
        }
        if (Ui.Confirm($"已开启强制覆盖。要顺便把这 {done} 条已有译文里的术语也强制替换一遍吗？\n\n" +
                       "· 只替换译文里出现的术语原文，不调用模型、不花额度\n" +
                       "· 替换前会自动保存项目（可还原最近备份）"))
        {
            _ = EnforceGlossaryNowAsync();
        }
    }

    /// <summary>把术语强制套到所有已有译文上。</summary>
    private async Task EnforceGlossaryNowAsync()
    {
        if (Project is null) return;
        var segments = Project.Segments.Where(x => x.HasTranslation).ToList();
        using var enforceGlossaryBusy = AcquireBusy("术语强制覆盖");
        BusyText = "正在用术语覆盖译文…";
        try
        {
            var (changed, replaced) = await Task.Run(() =>
            {
                int c = 0, r = 0;
                foreach (var s in segments)
                {
                    var text = Glossary.Enforce(s.Translated, Project.GameId, out var n);
                    if (n > 0 && text != s.Translated)
                    {
                        s.Translated = text;
                        c++;
                        r += n;
                    }
                }
                return (c, r);
            });

            await ProjectSaveQueue.Enqueue(Project, "glossary-enforce");
            RefreshStats();
            ApplyFilter();
            StatusText = $"术语强制覆盖：{changed} 条译文，共替换 {replaced} 处";
            Ui.Info(changed == 0
                ? "没有可替换的地方——译文里已经不含术语原文了。"
                : $"完成：{changed} 条译文被改，共 {replaced} 处。\n\n不满意可以「还原最近备份」。");
        }
        catch (Exception ex)
        {
            Ui.Error("强制覆盖失败：" + ex.Message);
        }
    }
}
