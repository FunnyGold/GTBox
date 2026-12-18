using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>术语表第 2 步：合并清理（停用不删，可撤销）+ 锁定。</summary>
public partial class MainViewModel
{
    public RelayCommand CleanupGlossaryCommand { get; private set; } = null!;
    public RelayCommand UndoCleanupGlossaryCommand { get; private set; } = null!;

    private List<GlossaryEntry> _lastCleanupDisabled = new();

    private void InitGlossaryCleanup()
    {
        CleanupGlossaryCommand = new RelayCommand(CleanupGlossary, () => Glossary.Entries.Count > 0);
        UndoCleanupGlossaryCommand = new RelayCommand(UndoCleanupGlossary, () => _lastCleanupDisabled.Count > 0);
    }

    private void CleanupGlossary()
    {
        var plan = GlossaryCleanup.Plan(Glossary.Entries, SelectedGame?.Id);
        if (plan.IsEmpty)
        {
            Ui.Info(GlossaryCleanup.Describe(plan));
            StatusText = "术语表清理：没有需要处理的条目";
            return;
        }
        if (!Ui.Confirm(GlossaryCleanup.Describe(plan) +
                        "\n\n停用后仍然保留在表里（可以手动再启用，或点「撤销清理」）。现在执行吗？"))
            return;

        _lastCleanupDisabled = GlossaryCleanup.Apply(plan);
        Glossary.Save();
        ReloadGlossary();
        StatusText = $"术语表清理：停用 {_lastCleanupDisabled.Count} 条";
        Ui.Info($"已停用 {_lastCleanupDisabled.Count} 条（没有删除）。\n\n" +
                "如果觉得不对，点「撤销清理」可以全部恢复。");
        Log.Info($"术语表合并清理：停用 {_lastCleanupDisabled.Count} 条");
    }

    private void UndoCleanupGlossary()
    {
        if (_lastCleanupDisabled.Count == 0) { Ui.Info("没有可撤销的清理。"); return; }
        var n = _lastCleanupDisabled.Count;
        GlossaryCleanup.Undo(_lastCleanupDisabled);
        _lastCleanupDisabled = new List<GlossaryEntry>();
        Glossary.Save();
        ReloadGlossary();
        StatusText = $"已撤销清理：重新启用 {n} 条";
        Ui.Info($"已重新启用 {n} 条。");
    }

    /// <summary>锁定/解锁选中条目（界面按钮调用）。</summary>
    public void SetGlossaryLocked(IEnumerable<GlossaryEntry> entries, bool locked)
    {
        var list = entries.ToList();
        if (list.Count == 0) return;
        foreach (var e in list) e.Locked = locked;
        Glossary.Save();
        ReloadGlossary();
        StatusText = locked ? $"已锁定 {list.Count} 条" : $"已解锁 {list.Count} 条";
    }
}
