// GTBox 自研日区启动 .NET 8 探针：由 apphost 启动，验证文化、编码提供程序、时区与 P/Invoke NLS 实测值。
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

internal static class Program
{
    [DllImport("kernel32.dll")] private static extern uint GetACP();
    [DllImport("kernel32.dll")] private static extern uint GetOEMCP();
    [DllImport("kernel32.dll")] private static extern uint GetUserDefaultLCID();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetLocaleInfoW(uint lcid, uint lctype, StringBuilder data, int cch);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetDateFormatW(uint lcid, uint flags, ref SYSTEMTIME date, string format, StringBuilder data, int cch);
    [DllImport("kernel32.dll")] private static extern int GetTimeZoneInformation(out TZI tzi);
    [DllImport("kernel32.dll")] private static extern void GetLocalTime(out SYSTEMTIME st);

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEMTIME { public ushort wYear, wMonth, wDayOfWeek, wDay, wHour, wMinute, wSecond, wMilliseconds; }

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
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Console.OutputEncoding = new UTF8Encoding(false);
        Console.WriteLine("runtime=" + RuntimeInformation.FrameworkDescription);
        Console.WriteLine("is64bitProcess=" + Environment.Is64BitProcess);
        Console.WriteLine("currentCulture=" + CultureInfo.CurrentCulture.Name);
        Console.WriteLine("currentUICulture=" + CultureInfo.CurrentUICulture.Name);
        Console.WriteLine("defaultEncodingCodePage=" + Encoding.Default.CodePage);
        Console.WriteLine("getAcp=" + GetACP());
        Console.WriteLine("getOemCp=" + GetOEMCP());
        Console.WriteLine("getUserDefaultLCID=0x" + GetUserDefaultLCID().ToString("x4"));
        Console.WriteLine("shortDatePattern=" + CultureInfo.CurrentCulture.DateTimeFormat.ShortDatePattern);
        Console.WriteLine("longDatePattern=" + CultureInfo.CurrentCulture.DateTimeFormat.LongDatePattern);
        Console.WriteLine("currencySymbolCodePoints=" + HexPoints(CultureInfo.CurrentCulture.NumberFormat.CurrencySymbol));
        Console.WriteLine("timeZoneInfoLocalId=" + TimeZoneInfo.Local.Id);
        Console.WriteLine("timeZoneInfoBaseUtcOffset=" + TimeZoneInfo.Local.BaseUtcOffset);
        GetTimeZoneInformation(out var tzi);
        Console.WriteLine("getTimeZoneInformation_bias=" + tzi.Bias + " stdNameCodePoints=" + HexPoints(tzi.StandardName ?? ""));
        var li = new StringBuilder(128);
        GetLocaleInfoW(0x0400, 0x0000002A, li, 128);
        Console.WriteLine("getLocaleInfoW_dayName1CodePoints=" + HexPoints(li.ToString()));
        GetLocalTime(out var st);
        Console.WriteLine("getLocalTime=" + st.wYear.ToString("0000") + "-" + st.wMonth.ToString("00") + "-" + st.wDay.ToString("00") + "T" + st.wHour.ToString("00") + ":" + st.wMinute.ToString("00"));
        var db = new StringBuilder(128);
        GetDateFormatW(0x0400, 1, ref st, null, db, 128);
        Console.WriteLine("getDateFormatW_user_shortDate=" + db);
        var sjis = Encoding.GetEncoding(932);
        byte[] bytes = sjis.GetBytes("\u65e5\u672c\u8a9e");
        var hex = new StringBuilder(); foreach (byte b in bytes) hex.Append(b.ToString("x2"));
        Console.WriteLine("encoding932_japaneseHex=" + hex);
        Console.WriteLine("encoding932_decoded=" + sjis.GetString(bytes));
        string path = "anime-\u65e5\u672c\u8a9e.txt";
        File.WriteAllText(path, "ok");
        Console.WriteLine("unicodeFilePathWrite=" + File.Exists(path));
        Console.WriteLine("== probe end ==");
    }
}
