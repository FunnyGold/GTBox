using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace GTBox.App;

/// <summary>统一导入/导出译文的自绘弹窗：导出六格式；导入确认自动识别格式，无法识别时六格式手选。</summary>
public partial class TranslationTransferDialog : Window
{
    private sealed record Format(string Key, string Label, string Desc, string ExportId, string ImportId, bool PrimaryLabel);
    private static readonly Format[] Formats =
    {
        new("gtbproj", "翻译工程 .gtbproj（推荐）", "完整可编辑翻译工程（原文/译文/定位/状态），注入与后续读取默认使用；推荐作为主格式。", "ExportFormatGtbProj", "ImportFormatGtbProj", true),
        new("csv", "CSV 表格", "带 id / 原文 / 译文，可用 Excel 编辑；按 id 优先、原文兜底回填。", "ExportFormatCsv", "ImportFormatCsv", false),
        new("jsonl", "JSONL 行式", "每行一条、带 id；适合脚本与 AI 流式校对。", "ExportFormatJsonl", "ImportFormatJsonl", false),
        new("split", "分片 CSV 索引", "整套导入：读取 _index.csv 的导出文件列一次导入全部分片；只导入单张分片请直接选该 CSV（自动识别为 CSV）。", "ExportFormatSplit", "ImportFormatSplit", false),
        new("json", "JSON 交换", "{原文: 译文}，体积小；不带 id，按原文回填（控制码保护对 JSON 不生效）。", "ExportFormatJson", "ImportFormatJson", true),
        new("assetpack", "资产包 .gtbpack", "术语 + 已译句子，独立人工翻译记忆；只新增/按策略，不碰机翻缓存。", "ExportFormatAssetPack", "ImportFormatAssetPack", false),
        new("gamepatch", "汉化补丁 .gtboxpatch", "只含已译句子与定位元数据；导入只合并到当前项目，不写游戏文件。", "ExportFormatGamePatch", "ImportFormatGamePatch", true),
    };
    // 导出顺序：完整翻译工程 .gtbproj 第一，其后资产包、汉化补丁、其余原顺序；导入顺序保持原样。
    private static readonly Format[] ExportFormats =
        new[] { "gtbproj", "assetpack", "gamepatch", "csv", "jsonl", "split", "json" }
            .Select(k => Formats.Single(f => f.Key == k)).ToArray();

    internal static IReadOnlyList<string> ExportFormatKeysForTest => ExportFormats.Select(f => f.Key).ToArray();
    internal static IReadOnlyList<string> ImportFormatKeysForTest => Formats.Select(f => f.Key).ToArray();
    internal static IReadOnlyList<string> ExportFormatIdsForTest => ExportFormats.Select(f => f.ExportId).ToArray();

    public string? SelectedFormat { get; private set; }

    public TranslationTransferDialog(string mode, string? suggested, string? detail)
    {
        InitializeComponent();
        var isExport = !string.Equals(mode, "import", StringComparison.OrdinalIgnoreCase);
        CancelButton.Click += (_, _) => { SelectedFormat = null; DialogResult = false; };
        CancelButton.IsCancel = true;
        AutomationProperties.SetAutomationId(CancelButton, "TransferCancel");
        AutomationProperties.SetName(CancelButton, "取消");

        if (isExport)
        {
            TitleText.Text = "导出译文";
            LeadText.Text = "选择要导出的译文格式（当前筛选、只导未译、控制码与术语旁文件设置照常生效）：";
            OptionsGrid.Visibility = Visibility.Visible;
            foreach (var f in ExportFormats) AddOption(f, isExport: true);
            Loaded += (_, _) => OptionsGrid.Children.OfType<Button>().FirstOrDefault()?.Focus();
            return;
        }

        TitleText.Text = "导入译文";
        var detected = Formats.FirstOrDefault(f => f.Key == suggested);
        if (detected is not null)
        {
            LeadText.Text = detected.Key == "split"
                ? "检测到【分片 CSV】整套索引 _index.csv，是否按分片 CSV 格式导入全部分片到当前项目？"
                : $"检测到【{detected.Label}】格式译文，是否按 {detected.Label} 格式导入当前项目？";
            PathText.Text = detail ?? "";
            FormatDescText.Text = detected.Desc;
            OptionsGrid.Visibility = Visibility.Collapsed;
            OkButton.Content = "导入" + (detected.PrimaryLabel ? " " : "") + detected.Label + " 译文";
            if (detected.Key == "split") OkButton.Content = "导入全部分片 CSV 译文";
            if (detected.Key == "json") OkButton.Content = "导入 JSON 交换译文";
            if (detected.Key == "assetpack") OkButton.Content = "导入资产包 .gtbpack 译文";
            if (detected.Key == "gamepatch") OkButton.Content = "导入汉化补丁 .gtboxpatch 译文";
            OkButton.Visibility = Visibility.Visible;
            AutomationProperties.SetAutomationId(OkButton, "ImportConfirmSuggested");
            AutomationProperties.SetName(OkButton, OkButton.Content?.ToString() ?? "确认导入");
            OkButton.Click += (_, _) => { SelectedFormat = detected.Key; DialogResult = true; };
            Loaded += (_, _) => OkButton.Focus();
            return;
        }

        LeadText.Text = "无法自动识别该文件的译文格式，请手动选择按哪种格式导入当前项目：";
        PathText.Text = detail ?? "";
        FormatDescText.Text = "若文件损坏或格式不符，对应导入流程会校验并报错（不会修改数据）。";
        OptionsGrid.Visibility = Visibility.Visible;
        foreach (var f in Formats) AddOption(f, isExport: false);
        Loaded += (_, _) => OptionsGrid.Children.OfType<Button>().FirstOrDefault()?.Focus();
    }

    private void AddOption(Format f, bool isExport)
    {
        var btn = new Button
        {
            Style = (Style)FindResource("TransferOptionButton"),
            Height = double.NaN,
            Margin = new Thickness(0, 0, 8, 8),
            Padding = new Thickness(12, 9, 12, 9),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 78
        };
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
        panel.Children.Add(new TextBlock { Text = f.Label, Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x17, 0x14, 0x0F)), FontWeight = FontWeights.Bold, FontSize = 13,
                                           HorizontalAlignment = HorizontalAlignment.Left, TextAlignment = TextAlignment.Left, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = f.Desc, Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x67, 0x58)), FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0),
                                           HorizontalAlignment = HorizontalAlignment.Left, TextAlignment = TextAlignment.Left });
        btn.Content = panel;
        AutomationProperties.SetAutomationId(btn, isExport ? f.ExportId : f.ImportId);
        AutomationProperties.SetName(btn, isExport ? "导出为 " + f.Label : "导入 " + f.Label + " 译文");
        btn.ToolTip = f.Desc;
        btn.Click += (_, _) => { SelectedFormat = f.Key; DialogResult = true; };
        OptionsGrid.Children.Add(btn);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { SelectedFormat = null; Close(); }
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
