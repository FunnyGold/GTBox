namespace GTBox.App;

/// <summary>悬浮面板里的动作；Category = run / state / cheat。由宿主窗口提供。</summary>
public sealed class HostOverlayAction
{
    public string Label { get; init; } = "";
    public string Category { get; init; } = "run";
    public Func<Task>? Execute { get; init; }
    public bool Enabled { get; init; } = true;
    public string? DisabledReason { get; init; }
    public string? Confirm { get; init; }
    public string? Toast { get; init; }
    /// <summary>M3：可选 UI 自动化 Id（如 ExportMissDiagnosticsButton）；为空时只暴露中文名称。</summary>
    public string? AutomationId { get; init; }
    /// <summary>normal / primary / danger</summary>
    public string Visual { get; init; } = "normal";
}
