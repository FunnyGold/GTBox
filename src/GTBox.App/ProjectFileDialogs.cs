using System.Windows;
using System.IO;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

internal static class ProjectDialogUi
{
    public static Window Build(string title, double width, double height)
    {
        var w = new Window
        {
            Title = title, Width = width, Height = height, MinWidth = 560, MinHeight = 300,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.CanResize,
            Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0)),
            FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei")
        };
        return w;
    }
    public static Style? PaperButton() => Application.Current?.TryFindResource("CButtonPaper") as Style;
    public static Style? SignalButton() => Application.Current?.TryFindResource("CButtonSignal") as Style;
    public static Border Card(UIElement child)
    {
        return new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F)),
            BorderThickness = new Thickness(3), Padding = new Thickness(20, 16, 20, 16), Child = child
        };
    }
    public static Button Btn(string text, string aid, bool signal = false)
    {
        var b = new Button { Content = text, Style = signal ? SignalButton() : PaperButton(), MinWidth = 96, Margin = new Thickness(0, 0, 10, 0) };
        if (signal) b.Foreground = Brushes.White;
        AutomationProperties.SetAutomationId(b, aid);
        AutomationProperties.SetName(b, text);
        return b;
    }
    public static TextBlock Txt(string text, double size, bool bold = false, string color = "#17140F", bool wrap = false) => new()
    {
        Text = text, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
        Foreground = (Brush)new BrushConverter().ConvertFromString(color)!, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        Margin = new Thickness(0, 0, 0, 8)
    };
}

/// <summary>Round106：多份有效 .gtbproj 选择弹窗（不自动挑最新；记住路径由 core 保存）。</summary>
public sealed class TranslationProjectChoiceDialog : Window
{
    public string? SelectedPath { get; private set; }
    private sealed record Row(ProjectCandidate C, bool Remembered)
    {
        public override string ToString()
        {
            var c = C;
            return $"{c.FileName}{(Remembered ? "  ★ 上次使用" : "")}\n{c.Path}\n修改时间 {c.ModifiedAt.ToLocalTime():yyyy-MM-dd HH:mm} · 语言 {c.Language} · 已译 {c.Done}/{c.Total} · 失败 {c.Failed}";
        }
    }
    public TranslationProjectChoiceDialog(GameEntry game, IReadOnlyList<ProjectCandidate> candidates, string? rememberedPath)
    {
        Title = "选择翻译工程 · " + game.DisplayTitle;
        Width = 800; Height = 560; MinWidth = 600; MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
        FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
        var root = new Grid { Margin = new Thickness(16) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var inner = new Grid();
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var head = ProjectDialogUi.Txt("TRANSLATION FILE · 选择翻译工程", 11, true, "#C8251C"); head.FontFamily = new FontFamily("Consolas"); inner.Children.Add(head);
        var title = ProjectDialogUi.Txt("当前游戏目录有多份有效 .gtbproj，请选择要使用的一份", 18, true); Grid.SetRow(title, 1); inner.Children.Add(title);
        var rows = candidates.Select(c => new Row(c, c.IsRemembered || (!string.IsNullOrWhiteSpace(rememberedPath) && string.Equals(c.Path, Path.GetFullPath(rememberedPath), StringComparison.OrdinalIgnoreCase)))).ToList();
        var list = new ListBox { ItemsSource = rows, DisplayMemberPath = null, Margin = new Thickness(0, 4, 0, 12), BorderBrush = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F)), BorderThickness = new Thickness(1), Background = Brushes.White, FontSize = 12 };
        var rememberedIdx = rows.FindIndex(r => r.Remembered);
        list.SelectedIndex = rememberedIdx >= 0 ? rememberedIdx : (rows.Count > 0 ? 0 : -1);
        AutomationProperties.SetAutomationId(list, "TranslationProjectChoiceList");
        AutomationProperties.SetName(list, "翻译工程候选列表");
        Grid.SetRow(list, 2); inner.Children.Add(list);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var use = ProjectDialogUi.Btn("使用所选", "TranslationFileUseSelectedButton", signal: true);
        var other = ProjectDialogUi.Btn("手动选择其他文件…", "TranslationFilePickOtherButton");
        var cancel = ProjectDialogUi.Btn("取消", "TranslationFileChoiceCancelButton");
        use.Click += (_, _) => { if (list.SelectedItem is Row r) { SelectedPath = r.C.Path; DialogResult = true; } };
        other.Click += (_, _) =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Title = "选择翻译工程文件（.gtbproj）", Filter = "GTBox 翻译工程 (*.gtbproj)|*.gtbproj|所有文件|*.*", CheckFileExists = true };
            if (d.ShowDialog(this) == true) { SelectedPath = d.FileName; DialogResult = true; }
        };
        cancel.IsCancel = true;
        cancel.Click += (_, _) => { SelectedPath = null; DialogResult = false; };
        buttons.Children.Add(use); buttons.Children.Add(other); buttons.Children.Add(cancel);
        Grid.SetRow(buttons, 3); inner.Children.Add(buttons);
        var card = ProjectDialogUi.Card(inner); root.Children.Add(card);
        Content = root;
        Loaded += (_, _) => list.Focus();
    }
}

/// <summary>Round106：旧工程首次确认迁移（仅点“立即迁移”返回 true；暂不迁移/关窗不迁移不删旧）。</summary>
public sealed class LegacyMigrationDialog : Window
{
    public LegacyMigrationDialog(IReadOnlyList<LegacyProjectInfo> items)
    {
        Title = "旧翻译工程迁移确认";
        Width = 820; Height = 560; MinWidth = 620; MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
        FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
        var root = new Grid { Margin = new Thickness(16) };
        var inner = new Grid();
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        inner.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var head = ProjectDialogUi.Txt("LEGACY PROJECTS · 旧翻译工程迁移", 11, true, "#C8251C"); head.FontFamily = new FontFamily("Consolas"); inner.Children.Add(head);
        var intro = ProjectDialogUi.Txt("发现 GTBox 数据目录里的旧翻译工程。迁移会把完整工程复制到各游戏根目录 .gtbproj，校验通过后删除 GTBox 本地旧工程；缓存/TM/备份后续另行处理。\n点「暂不迁移」不会移动/删除任何文件，本次启动仍可读取旧工程。", 12, false, "#6E6758", true);
        Grid.SetRow(intro, 1); inner.Children.Add(intro);
        var rows = items.Select(i =>
            $"{i.GameTitle}（{i.GameId}） · {i.Total} 条 · 已译 {i.Done}\n旧：{i.LegacyPath}\n目标：{i.ProposedTarget}").ToList();
        var list = new ListBox { ItemsSource = rows, Margin = new Thickness(0, 4, 0, 12), BorderBrush = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F)), BorderThickness = new Thickness(1), Background = Brushes.White, FontSize = 12 };
        AutomationProperties.SetAutomationId(list, "LegacyMigrationList");
        AutomationProperties.SetName(list, "待迁移旧工程列表");
        Grid.SetRow(list, 2); inner.Children.Add(list);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var go = ProjectDialogUi.Btn("立即迁移", "LegacyMigrationConfirmButton", signal: true);
        var no = ProjectDialogUi.Btn("暂不迁移", "LegacyMigrationCancelButton");
        go.Click += (_, _) => { DialogResult = true; };
        no.IsCancel = true;
        no.Click += (_, _) => { DialogResult = false; };
        buttons.Children.Add(go); buttons.Children.Add(no);
        Grid.SetRow(buttons, 3); inner.Children.Add(buttons);
        root.Children.Add(ProjectDialogUi.Card(inner));
        Content = root;
    }
}
