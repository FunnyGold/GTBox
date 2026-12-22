using System.Globalization;
using System.Runtime.InteropServices;

namespace GTBox.Core.Runtime;

/// <summary>
/// 启动前窄自愈：仅 Naninovel 游戏、仅 LocalLow 下 0 字节的 NaninovelData\Saves\Settings.json，
/// 原样改名为同目录唯一备份让游戏重建。非 0/缺失/其它引擎不碰；任何失败只告警，不阻塞启动。
/// </summary>
internal static class NaninovelEmptySettingsGuard
{
    internal const string BackupMarker = ".gtbox-empty-bak-";
    private static readonly Guid LocalAppDataLowFolder = new("A520A1A4-1780-4FF6-BD18-167343C5AF16");

    /// <summary>返回 true 仅表示本次确实把一个 0 字节 Settings.json 改名备份成功。</summary>
    internal static bool TryHeal(string? exePath, string? localLowRoot = null,
        Action<string>? info = null, Action<string>? warn = null, DateTime? now = null)
    {
        info ??= Log.Info;
        warn ??= Log.Warn;
        try
        {
            if (string.IsNullOrWhiteSpace(exePath)) return false;
            var fullExe = Path.GetFullPath(exePath);
            if (!File.Exists(fullExe)) return false;
            var exeDir = Path.GetDirectoryName(fullExe);
            if (string.IsNullOrEmpty(exeDir)) return false;
            var dataDir = Path.Combine(exeDir, Path.GetFileNameWithoutExtension(fullExe) + "_Data");
            // 窄标记：必须是带 Naninovel 运行时的 Unity 目录；不看产品名，不碰其它引擎/普通 Unity。
            var hasNaninovel = File.Exists(Path.Combine(dataDir, "Managed", "Elringus.Naninovel.Runtime.dll"))
                || Directory.Exists(Path.Combine(dataDir, "StreamingAssets", "NaninovelData"));
            if (!hasNaninovel) return false;
            var appInfo = Path.Combine(dataDir, "app.info");
            if (!File.Exists(appInfo)) return false;
            var lines = File.ReadAllLines(appInfo);
            if (lines.Length < 2) return false;
            var company = lines[0].Trim();
            var product = lines[1].Trim();
            if (!IsSafeSegment(company) || !IsSafeSegment(product)) return false;

            var lowRoot = string.IsNullOrWhiteSpace(localLowRoot) ? GetLocalLowRoot() : Path.GetFullPath(localLowRoot);
            if (string.IsNullOrEmpty(lowRoot)) return false;
            var original = Path.Combine(lowRoot, company, product, "NaninovelData", "Saves", "Settings.json");
            var fi = new FileInfo(original);
            if (!fi.Exists || fi.Length != 0) return false; // 仅 0 字节；非 0/缺失/不可读一律不碰

            var stamp = (now ?? DateTime.Now).ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            var stem = original + BackupMarker + stamp;
            var backup = stem;
            for (var n = 2; File.Exists(backup); n++)
                backup = stem + "-" + n.ToString(CultureInfo.InvariantCulture);

            File.Move(original, backup);
            var moved = new FileInfo(backup);
            if (!moved.Exists || moved.Length != 0)
            {
                try { if (!File.Exists(original) && File.Exists(backup)) File.Move(backup, original); } catch { }
                warn($"[Naninovel自愈] 备份后校验失败，已尝试回退并将按原样启动：{original}");
                return false;
            }
            info($"[Naninovel自愈] 检测到 0 字节设置：{original}；已可逆备份为：{backup}；游戏将重建 Settings.json（未删除 GlobalSave 或其它文件）。");
            return true;
        }
        catch (Exception ex)
        {
            // 可逆自愈是可选优化：权限/IO/路径异常绝不能阻塞游戏启动。
            warn($"[Naninovel自愈] 跳过（不阻塞启动）：{ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static bool IsSafeSegment(string value)
        => !string.IsNullOrWhiteSpace(value) && value != "." && value != ".."
           && value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    private static string? GetLocalLowRoot()
    {
        var id = LocalAppDataLowFolder;
        IntPtr p = IntPtr.Zero;
        try
        {
            return SHGetKnownFolderPath(ref id, 0, IntPtr.Zero, out p) == 0 && p != IntPtr.Zero
                ? Marshal.PtrToStringUni(p) : null;
        }
        finally { if (p != IntPtr.Zero) Marshal.FreeCoTaskMem(p); }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, IntPtr hToken, out IntPtr ppszPath);
}
