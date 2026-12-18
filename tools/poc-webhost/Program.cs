using System;
using System.IO;
using System.Text;
using System.Windows;

namespace PocWebHost;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var html = @"E:\Other\Game\F95Zon\未玩\Ashfall RPG v0.6.4\Ashfall RPG v0.6.4.html";
        var dict = @"E:\Other\Game\F95Zon\未玩\Ashfall RPG v0.6.4\Ashfall RPG v0.6.4_译文.json";
        var shot = Path.Combine(AppContext.BaseDirectory, "poc1.png");
        var log = Path.Combine(AppContext.BaseDirectory, "poc1.log");

        for (int i = 0; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "--html": html = args[++i]; break;
                case "--dict": dict = args[++i]; break;
                case "--shot": shot = args[++i]; break;
                case "--log": log = args[++i]; break;
            }
        }

        try
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var win = new PocWindow(html, dict, shot, log);
            app.Run(win);
            return win.ExitCode;
        }
        catch (Exception ex)
        {
            File.AppendAllText(log, "FATAL " + ex + Environment.NewLine, Encoding.UTF8);
            return 2;
        }
    }
}
