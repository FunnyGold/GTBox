using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.CliHost;

public static class Program
{
    public static int Main(string[] args)
    {
        try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
        EncodingHelper.Register();
        AppPaths.Initialize();

        if (args.Length > 0 && (args[0].Equals("--version", StringComparison.OrdinalIgnoreCase) ||
                                args[0].Equals("-v", StringComparison.OrdinalIgnoreCase)))
        {
            var v = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(1, 0, 0);
            Console.WriteLine("GTBox CLI " + v.ToString(3));
            return 0;
        }
        return Cli.Run(args);
    }
}
