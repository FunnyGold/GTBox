using System.Linq;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>整包翻译：提取 → 按「每份数据文件一次请求」发给引擎 → 收回来落库。</summary>
public partial class MainViewModel
{
    public AsyncRelayCommand WholePackTranslateCommand { get; private set; } = null!;

    /// <summary>上次翻译每个请求的耗时（慢的在前），显示在日志/状态区。</summary>
    private string _lastTimingSummary = "";
    public string LastTimingSummary
    {
        get => _lastTimingSummary;
        private set { _lastTimingSummary = value; OnPropertyChanged(); }
    }

    private void InitWholePackCommand()
    {
        WholePackTranslateCommand = new AsyncRelayCommand(WholePackTranslateAsync,
            () => SelectedGame is not null && !Busy);
    }

    /// <summary>整包模式下会切成几个请求（给确认框用真实数字）。</summary>
    public List<(int Count, string? Hint)> PreviewWholePack()
    {
        if (Project is null) return new List<(int, string?)>();
        var pending = Project.Segments.Where(s => IsPending(s, RetryFailed)).ToList();
        return TranslationService.PreviewChunks(pending, 400, 24000, "file");
    }

    private async Task WholePackTranslateAsync()
    {
        if (SelectedGame is null) { Ui.Info("先在游戏库里选一个游戏。"); return; }

        // 没提取过就先提取，一步到位
        if (Project is null)
        {
            await ExtractAsync();
            if (Project is null) return;
        }
        if (!PrepareTranslation()) return;

        var chunks = PreviewWholePack();
        var pending = chunks.Sum(c => c.Count);
        if (pending == 0) { Ui.Info("没有待翻译的条目（都翻完了，或都被排除/筛掉了）。"); return; }

        var sample = string.Join("\n", chunks.Take(4).Select(c =>
            "· " + (c.Hint is null ? "" : c.Hint.Split('（')[1].Split('）')[0]) + $"：{c.Count} 条"));
        if (!Ui.Confirm($"整包翻译：{pending} 条待翻，会分成 {chunks.Count} 个请求发给你配置的引擎。\n\n{sample}" +
                        (chunks.Count > 4 ? "\n…" : "") +
                        "\n\n· 一份数据文件的文本会一起发过去，模型能看到整段剧情，人称/用词更连贯\n" +
                        "· 单个文件超过 24000 字符会自动切块\n" +
                        "· 某个请求失败会自动二分重试，不会整批报废\n" +
                        "· 术语表、控制码保护、缓存都照常生效\n\n继续？"))
            return;

        // 临时切到整包作用域，跑完还原，别把用户的「上下文范围」设置改掉
        var previousScope = Settings.ContextScope;
        Settings.ContextScope = "file";
        OnPropertyChanged(nameof(ContextScopeIndex));
        try
        {
            await TranslateAsync();
        }
        finally
        {
            Settings.ContextScope = previousScope;
            OnPropertyChanged(nameof(ContextScopeIndex));
            SaveSettingsDebounced();
        }
        StatusText = $"整包翻译结束：{chunks.Count} 个请求 / {pending} 条";

        // 翻完直接问要不要回写（写前照样会自动备份，可一键还原）
        var done = Project?.Segments.Count(s => s.HasTranslation && s.Original != s.Translated) ?? 0;
        var engine = EngineRegistry.Get(SelectedGame.EngineId);
        if (done > 0 && engine.CanPatch &&
            Ui.Confirm($"整包翻译完成：{chunks.Count} 个请求 / {pending} 条，已译 {done} 条。\n\n" +
                       $"要现在回写游戏文件吗？（写前自动备份，可一键还原）"))
        {
            await ApplyCoreAsync(null, "整包翻译结果", askConfirm: false);
        }
    }
}
