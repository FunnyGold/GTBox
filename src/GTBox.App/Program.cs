using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.App;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        EncodingHelper.Register();
        try { AppPaths.Initialize(); }
        catch (Exception ex)
        {
            MessageBox.Show("初始化数据目录失败：" + ex.Message, "GTBox", MessageBoxButton.OK, MessageBoxImage.Error);
            return 1;
        }

        if (args.Any(a => a.Equals("--selftest", StringComparison.OrdinalIgnoreCase)))
            return SelfTest.Run(args);

        if (args.Length > 1 && args[0].Equals("--cli", StringComparison.OrdinalIgnoreCase))
            return Cli.Run(args);

        if (args.Any(a => a.Equals("--version", StringComparison.OrdinalIgnoreCase)))
        {
            Console.WriteLine("GTBox " + UpdateService.CurrentVersion.ToString(3));
            return 0;
        }

        var app = new App();
        app.InitializeComponent();
        app.DispatcherUnhandledException += (_, e) =>
        {
            Log.Error("未处理异常：" + e.Exception);
            MessageBox.Show("发生未处理的错误：\n" + e.Exception.Message + "\n\n详情已写入日志：" + AppPaths.LogsDir,
                "GTBox", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };

        // 界面自检：显示窗口 → 等布局完成 → 导出可视化树 → 退出
        if (args.Any(a => a.Equals("--uidump", StringComparison.OrdinalIgnoreCase)))
        {
            var sb = new StringBuilder();
            UiDump.AttachBindingTrace(sb);
            var win = new MainWindow { ShowActivated = true };
            win.Show();
            var pageArg = args.FirstOrDefault(a => a.StartsWith("--page=", StringComparison.OrdinalIgnoreCase));
            if (pageArg != null && int.TryParse(pageArg[7..], out var pageNo))
                win.Dispatcher.BeginInvoke(new Action(() => { if (win.DataContext is MainViewModel vm) vm.PageIndex = pageNo; }),
                    DispatcherPriority.Background);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                try
                {
                    sb.AppendLine("窗口：" + win.Title + "  " + win.ActualWidth + "x" + win.ActualHeight);
                    sb.AppendLine(new string('=', 60));
                    sb.Append(UiDump.Dump(win));
                }
                catch (Exception ex) { sb.AppendLine("导出失败：" + ex); }
                var text = sb.ToString();
                Console.WriteLine(text);
                try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "uidump.log"), text, new UTF8Encoding(false)); } catch { }
                app.Shutdown();
            };
            timer.Start();
            app.Run(win);
            return 0;
        }

        app.Run(new MainWindow());
        return 0;
    }
}
