using System.Windows.Controls;

namespace GTBox.App.Views;

/// <summary>新前端覆盖面板 04F 状态页（从零新建；预览用快照模型，运行时数据由 ConstructivistHostOverlayWindow 状态页承载）。</summary>
public partial class ConstructivistOverlayStatusView : UserControl
{
    public sealed class StatusSnapshot
    {
        public string GameTitle { get; init; } = "A Small Village";
        public string EngineSummary { get; init; } = "UNITY 2019.1 · 运行时翻译注入 · 已注入";
        public string InjectStatus { get; init; } = "■ 已注入";
        public string HealthTitle { get; init; } = "■ 运行正常";
        public string HeartbeatText { get; init; } = "最后心跳 12:04:03 · 已注入";
        public string Uptime { get; init; } = "UP 00:42:18";
        public string EngineName { get; init; } = "Unity 2019.1";
        public string Aspect { get; init; } = "16:9 原生";
        public string InjectChannel { get; init; } = "BepInEx + XUnity";
        public string Resolution { get; init; } = "1262 × 710";
        public string Runtime { get; init; } = "00:42:18";
        public string Fps { get; init; } = "60 fps";
        public string HitCount { get; init; } = "131";
        public string SubHits { get; init; } = "374";
        public string CheatPanel { get; init; } = "F8 已注入";
        public string MapPreview { get; init; } = "—";
        public string ErrorTitle { get; init; } = "没有错误记录";
        public string ErrorDetail { get; init; } = "最近一次注入成功：12:04:03 · 重试 0 次";
        public string LogText { get; init; } = "12:04:03 注入完成 · hits 131 / subHits 374 / looked 2,467\n12:04:03 已嵌入游戏窗口 · 1262 × 710 · 居中\n12:04:02 作弊面板已注入（游戏内按 F8 呼出）\n12:03:58 自动重排 开 · 系统光标 隐藏";
    }

    public ConstructivistOverlayStatusView()
    {
        InitializeComponent();
        DataContext = new StatusSnapshot();
    }

    public ConstructivistOverlayStatusView(StatusSnapshot snapshot)
    {
        InitializeComponent();
        DataContext = snapshot;
    }
}
