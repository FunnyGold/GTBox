using System;
using System.IO;
using System.Windows;

namespace PocEmbed;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var game = @"E:\Other\Game\F95Zon\未玩\TheHeroine-0.1.6.5-pc\TheHeroine.exe";
        var shot = Path.Combine(AppContext.BaseDirectory, "poc2.png");
        var log = Path.Combine(AppContext.BaseDirectory, "poc2.log");
        for (int i = 0; i < args.Length - 1; i++)
        {
            switch (args[i])
            {
                case "--game": game = args[++i]; break;
                case "--shot": shot = args[++i]; break;
                case "--log": log = args[++i]; break;
            }
        }

        try
        {
            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            var win = new EmbedWindow(game, shot, log);
            app.Run(win);
            return win.ExitCode;
        }
        catch (Exception ex)
        {
            File.AppendAllText(log, "FATAL " + ex + Environment.NewLine);
            return 2;
        }
    }
}
