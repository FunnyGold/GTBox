using System.IO;
using System.Text;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>v1.69.10：更新不再弹 cmd 窗口（wscript 隐藏启动）+ 提取防呆。</summary>
    private static void TestHiddenUpdateAndExtractGuard()
    {
        try
        {
            // 1) 更新启动器：用 wscript 跑 VBS，cmd 窗口样式 0（隐藏）
            var script = @"H:\Game\Other\GTBox\data\updates\apply-update.cmd";
            var vbs = UpdateService.BuildUpdateLauncherVbs(script);
            var hasRun = vbs.Contains("sh.Run \"cmd /c \"\"" + script + "\"\"\", 0, False");
            Check("更新：VBS 启动器用窗口样式 0 隐藏 cmd", hasRun, vbs.Replace("\r\n", " / "));

            var psi = UpdateService.BuildLauncher(@"H:\Game\Other\GTBox\data\updates\apply-update.vbs");
            Check("更新：用 wscript.exe 启动（不产生控制台窗口）",
                psi.FileName.Equals("wscript.exe", StringComparison.OrdinalIgnoreCase) &&
                psi.Arguments.Contains("//nologo") &&
                psi.Arguments.Contains("apply-update.vbs") &&
                psi.CreateNoWindow &&
                psi.WindowStyle == System.Diagnostics.ProcessWindowStyle.Hidden,
                psi.FileName + " " + psi.Arguments);

            // 2) 提取防呆用的语言判断
            Check("提取防呆：源语言判断正确",
                MainViewModel.IsCjkLanguage("ja") && MainViewModel.IsCjkLanguage("zh-CN") &&
                MainViewModel.IsCjkLanguage("ko") && !MainViewModel.IsCjkLanguage("en") &&
                !MainViewModel.IsCjkLanguage("ru"),
                "ja/zh/ko = CJK，en/ru = 非 CJK");

            Check("提取防呆：能识别原文里的中日韩字符",
                MainViewModel.HasCjk("勇者が来た") && MainViewModel.HasCjk("你好，旅人") &&
                MainViewModel.HasCjk("안녕하세요") && !MainViewModel.HasCjk("Hello there"),
                "");
        }
        catch (Exception ex)
        {
            Check("v1.69.10 修复：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
