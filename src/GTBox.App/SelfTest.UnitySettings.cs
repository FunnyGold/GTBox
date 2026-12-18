using System.IO;
using System.Text;
using GTBox.Core;

namespace GTBox.App;

/// <summary>
/// Unity 相关设置的读写与落盘：①允许自动装 IL2CPP 修改器 ②中文字体路径。
/// 这两项会直接影响 xunity --install 的行为，必须保证改完能存住。
/// </summary>
public static partial class SelfTest
{
    private static void TestUnitySettings()
    {
        var backupFile = AppPaths.SettingsFile;
        string? backup = null;
        try
        {
            if (File.Exists(backupFile)) backup = File.ReadAllText(backupFile);

            var s = SettingsStore.Load();
            var oldAllow = s.AllowIl2CppAutoInstall;
            var oldFont = s.UnityCjkFontPath;

            // ① 默认是"关"（不允许自动装 IL2CPP）
            Check("Unity 设置：IL2CPP 自动安装默认关闭", oldAllow == false, "AllowIl2CppAutoInstall=" + oldAllow);

            // ①b 内嵌自动重排默认开、且能落盘
            var oldAuto = s.EmbedAutoRelayout;
            Check("Unity 设置：内嵌自动重排默认开启", oldAuto, "EmbedAutoRelayout=" + oldAuto);
            s.EmbedAutoRelayout = false;
            SettingsStore.Save(s);
            Check("Unity 设置：内嵌自动重排能落盘", !SettingsStore.Load().EmbedAutoRelayout, "重读为 false");
            s.EmbedAutoRelayout = oldAuto;
            SettingsStore.Save(s);

            // ①c 内嵌隐藏系统箭头：默认开、能落盘
            var oldHide = s.EmbedHideSystemCursor;
            Check("Unity 设置：内嵌默认隐藏系统箭头", oldHide, "EmbedHideSystemCursor=" + oldHide);
            s.EmbedHideSystemCursor = false;
            SettingsStore.Save(s);
            Check("Unity 设置：内嵌隐藏系统箭头能落盘", !SettingsStore.Load().EmbedHideSystemCursor, "重读为 false");
            s.EmbedHideSystemCursor = oldHide;
            SettingsStore.Save(s);

            // ② 改完能存、读回来还在
            s.AllowIl2CppAutoInstall = true;
            s.UnityCjkFontPath = @"C:\Windows\Fonts\msyh.ttc";
            SettingsStore.Save(s);
            var reread = SettingsStore.Load();
            Check("Unity 设置：开关能落盘", reread.AllowIl2CppAutoInstall, "重读为 true");
            Check("Unity 设置：字体路径能落盘",
                reread.UnityCjkFontPath == @"C:\Windows\Fonts\msyh.ttc", reread.UnityCjkFontPath);

            // ③ 恢复原值，别改用户的设置
            s.AllowIl2CppAutoInstall = oldAllow;
            s.UnityCjkFontPath = oldFont;
            SettingsStore.Save(s);
            var final = SettingsStore.Load();
            Check("Unity 设置：自测会恢复原值",
                final.AllowIl2CppAutoInstall == oldAllow && final.UnityCjkFontPath == oldFont,
                $"allow={final.AllowIl2CppAutoInstall} font={final.UnityCjkFontPath}");
        }
        catch (Exception ex)
        {
            Check("Unity 设置：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
            try { if (backup is not null) File.WriteAllText(backupFile, backup, new UTF8Encoding(false)); } catch { }
        }
    }
}
