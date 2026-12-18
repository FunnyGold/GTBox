using System.Reflection;
using System.Text;
using System.IO;
using GTBox.App;
using GTBox.Core;

namespace CoverP1Harness;

/// <summary>只跑 P1.1 封面自测的隔离小工具；不启动界面、不连接或写入真实游戏库。</summary>
internal static class Program
{
    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        var temp = Path.Combine(Path.GetTempPath(), "gtbox-cover-p1-harness-" + Guid.NewGuid().ToString("N"));
        AppPaths.Initialize(temp);
        try
        {
            var type = typeof(SelfTest);
            var method = type.GetMethod("TestCoverAutoAndManual", BindingFlags.NonPublic | BindingFlags.Static)
                         ?? throw new MissingMethodException("TestCoverAutoAndManual not found");
            method.Invoke(null, null);
            var flags = BindingFlags.NonPublic | BindingFlags.Static;
            var report = (StringBuilder)(type.GetField("Report", flags)!.GetValue(null) ?? new StringBuilder());
            var pass = (int)type.GetField("_pass", flags)!.GetValue(null)!;
            var fail = (int)type.GetField("_fail", flags)!.GetValue(null)!;
            var text = report.ToString();
            Console.Write(text);
            Console.WriteLine($"P1.1 cover harness: PASS={pass}, FAIL={fail}");
            // 带 BOM，Windows PowerShell 5.1 等按 ANSI 猜编码的读取器也能正确显示中文。
            try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "cover-p1-result.log"), text, new UTF8Encoding(true)); } catch { }
            return fail == 0 && pass > 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 2;
        }
        finally
        {
            try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
        }
    }
}
