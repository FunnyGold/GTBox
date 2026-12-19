// GTBox 自研日区启动 .NET Framework 4.x 探针（用系统自带 csc.exe 编译，分别 /platform:x64 与 /platform:x86）。
// 输出为 ASCII/UTF-8；中文星期名用十六进制码点表示，避免控制台代码页干扰。
using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

internal static class Probe
{
    [DllImport("kernel32.dll")]
    private static extern uint GetACP();
    [DllImport("kernel32.dll")]
    private static extern uint GetOEMCP();
    [DllImport("kernel32.dll")]
    private static extern uint GetUserDefaultLCID();
    [DllImport("kernel32.dll")]
    private static extern ushort GetUserDefaultLangID();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetLocaleInfoW(uint lcid, uint lctype, StringBuilder data, int cch);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetDateFormatW(uint lcid, uint flags, ref SYSTEMTIME date, string format, StringBuilder data, int cch);
    [DllImport("kernel32.dll")]
    private static extern int GetTimeZoneInformation(out TZI tzi);
    [DllImport("kernel32.dll")]
    private static extern void GetLocalTime(out SYSTEMTIME st);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME
    {
        public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct TZI
    {
        public int Bias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string StandardName;
        public SYSTEMTIME StandardDate;
        public int StandardBias;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DaylightName;
        public SYSTEMTIME DaylightDate;
        public int DaylightBias;
    }

    private static string HexPoints(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s) sb.Append(((int)c).ToString("x4")).Append(' ');
        return sb.ToString().Trim();
    }

    private static void Main()
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        Console.WriteLine("runtime=" + RuntimeInformation.FrameworkDescription);
        Console.WriteLine("is64bitProcess=" + Environment.Is64BitProcess);
        Console.WriteLine("currentCulture=" + CultureInfo.CurrentCulture.Name);
        Console.WriteLine("currentUICulture=" + CultureInfo.CurrentUICulture.Name);
        Console.WriteLine("defaultEncodingCodePage=" + Encoding.Default.CodePage);
        Console.WriteLine("getAcp=" + GetACP());
        Console.WriteLine("getOemCp=" + GetOEMCP());
        Console.WriteLine("getUserDefaultLCID=0x" + GetUserDefaultLCID().ToString("x4"));
        Console.WriteLine("getUserDefaultLangID=0x" + GetUserDefaultLangID().ToString("x4"));
        Console.WriteLine("shortDatePattern=" + CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern);
        Console.WriteLine("longDatePattern=" + CultureInfo.CurrentCulture.DateTimeFormat.LongDatePattern);
        Console.WriteLine("currencySymbolCodePoints=" + HexPoints(CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol));
        Console.WriteLine("timeZoneInfoLocalId=" + TimeZoneInfo.Local.Id);
        Console.WriteLine("timeZoneInfoBaseUtcOffset=" + TimeZoneInfo.Local.BaseUtcOffset);
        TZI tzi;
        int tzrc = GetTimeZoneInformation(out tzi);
        Console.WriteLine("getTimeZoneInformation_rc=" + tzrc + " bias=" + tzi.Bias + " stdNameCodePoints=" + HexPoints(tzi.StandardName ?? ""));
        var li = new StringBuilder(128);
        GetLocaleInfoW(0x0400, 0x0000002A, li, 128);
        Console.WriteLine("getLocaleInfoW_dayName1CodePoints=" + HexPoints(li.ToString()));
        SYSTEMTIME st;
        GetLocalTime(out st);
        Console.WriteLine("getLocalTime=" + st.wYear.ToString("0000") + "-" + st.wMonth.ToString("00") + "-" + st.wDay.ToString("00") + "T" + st.wHour.ToString("00") + ":" + st.wMinute.ToString("00"));
        var db = new StringBuilder(128);
        GetDateFormatW(0x0400, 1, ref st, null, db, 128);
        Console.WriteLine("getDateFormatW_user_shortDate=" + db);
        // Shift-JIS 文件名：.NET Framework 的 Encoding.GetEncoding(932) 在未装日语系统区域时默认不可用，
        // 但 System.Text.Encoding 仍以 .NET 自身代码页表工作；这里只验证 ACP 转换与 .NET 文化/时区取值。
        byte[] sjis = Encoding.GetEncoding(932).GetBytes("\u65e5\u672c\u8a9e");
        var hex = new StringBuilder(); foreach (byte b in sjis) hex.Append(b.ToString("x2"));
        Console.WriteLine("dotnetEncoding932_japaneseHex=" + hex);
        string path = "anime-\u65e5\u672c\u8a9e.txt";
        System.IO.File.WriteAllText(path, "ok");
        Console.WriteLine("unicodeFilePathWrite=" + System.IO.File.Exists(path));
        Console.WriteLine("== probe end ==");
    }
}
