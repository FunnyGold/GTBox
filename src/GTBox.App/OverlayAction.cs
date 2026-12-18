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
    /// <summary>normal / primary / danger</summary>
    public string Visual { get; init; } = "normal";
}
