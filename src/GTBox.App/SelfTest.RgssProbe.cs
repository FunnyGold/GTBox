using System.IO;
using System.Reflection;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>
    /// T2 RGSS 注入探针构建自测：锁定内嵌 32 位探针为 RGSS300/RGSS301 双库版本与两个导出，
    /// 且不再包含硬编码磁盘脚本路径（仅环境变量 GTBOX_RGSS_EVAL）。
    /// </summary>
    private static void TestRgssProbeBuild()
    {
        try
        {
            using var s = typeof(SelfTest).Assembly.GetManifestResourceStream("GTBoxRgssProbe32.dll");
            if (s is null)
            {
                Check("RGSS探针：内嵌 GTBoxRgssProbe32.dll 存在且含RGSS300/RGSS301双库/双导出/无硬编码路径", false, "内嵌资源缺失");
                return;
            }
            var bytes = new byte[s.Length];
            s.ReadExactly(bytes);
            var text = System.Text.Encoding.ASCII.GetString(bytes);
            var peOff = bytes.Length >= 0x40 ? BitConverter.ToInt32(bytes, 0x3C) : 0;
            var machine = peOff > 0 && peOff + 6 <= bytes.Length ? BitConverter.ToUInt16(bytes, peOff + 4) : (ushort)0;
            var ok = machine == 0x14C && bytes.Length >= 30000 &&
                     text.Contains("RGSS300.dll", StringComparison.Ordinal) &&
                     text.Contains("RGSS301.dll", StringComparison.Ordinal) &&
                     text.Contains("RGSS302.dll", StringComparison.Ordinal) &&
                     text.Contains("GTBoxRgssRun", StringComparison.Ordinal) &&
                     text.Contains("GTBoxRgssAuthInit", StringComparison.Ordinal) &&
                     text.Contains("GTBoxRgssRunAuth", StringComparison.Ordinal) &&
                     text.Contains("GTBoxRgssDisable", StringComparison.Ordinal) &&
                     text.Contains("GTBoxAgentProcess", StringComparison.Ordinal) &&
                     !text.Contains("_archive-20261229", StringComparison.Ordinal) &&
                     !text.Contains("rgss_eval.txt", StringComparison.Ordinal);
            Check("RGSS探针：内嵌 GTBoxRgssProbe32.dll 存在且含RGSS300/RGSS301双库/双导出+Disable/无硬编码路径", ok,
                $"machine=0x{machine:X} size={bytes.Length} rgss300={text.Contains("RGSS300.dll")} rgss301={text.Contains("RGSS301.dll")} archivePath={text.Contains("_archive-20261229")}");
        }
        catch (Exception ex)
        {
            Check("RGSS探针自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
