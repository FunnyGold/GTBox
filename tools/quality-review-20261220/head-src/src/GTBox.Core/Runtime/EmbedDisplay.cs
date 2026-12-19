namespace GTBox.Core.Runtime;

/// <summary>
/// 内嵌运行的显示尺寸计算。
///
/// 为什么需要它：之前 launch 参数写死 1600×900 ——
/// <list type="bullet">
/// <item>面板比它小 → 游戏先按 1600×900 渲染再被 MoveWindow 缩小，文字糊、UI 被重排；</item>
/// <item>面板比它大 → 游戏被拉伸，比例不对，或者画面被裁。</item>
/// </list>
///
/// 现在的做法：
/// <list type="number">
/// <item>启动前算出宿主面板的**物理像素**尺寸，直接按这个尺寸启动（游戏一出生就是目标大小）；</item>
/// <item>嵌入后用「等比 + 居中黑边（fit）」或「拉伸铺满（stretch）」把游戏窗口放到面板里；</item>
/// <item>老游戏改尺寸会崩的，可以钉死一个固定分辨率（fixed）。</item>
/// </list>
/// </summary>
public static class EmbedDisplay
{
    /// <summary>引擎能接受的启动分辨率参数；空串表示该引擎不认这类参数（用系统默认窗口）。</summary>
    public static string UnitArgs(string? engineId, int width, int height)
    {
        var w = Math.Clamp(width, 320, 7680);
        var h = Math.Clamp(height, 200, 4320);
        return (engineId ?? "").ToLowerInvariant() switch
        {
            // Unity：以窗口模式 + 指定分辨率启动（不加 -screen-fullscreen 0 会可能独占全屏，嵌不进）
            "unity" => $"-screen-fullscreen 0 -screen-width {w} -screen-height {h}",
            // Godot 3/4 都认 --resolution WxH，--windowed 保证不是全屏
            "godot" => $"--resolution {w}x{h} --windowed",
            _ => ""
        };
    }

    /// <summary>
    /// 选启动分辨率：
    /// mode = "follow" → 用宿主面板尺寸；"fixed" → 用用户钉死的宽高。
    /// 面板尺寸拿不到（布局还没算出来）时退回固定值。
    /// </summary>
    public static (int width, int height) PickLaunchSize(int hostWidth, int hostHeight,
        string? mode, int fixedWidth, int fixedHeight)
    {
        var fw = Math.Clamp(fixedWidth <= 0 ? 1280 : fixedWidth, 320, 7680);
        var fh = Math.Clamp(fixedHeight <= 0 ? 720 : fixedHeight, 200, 4320);
        var follow = !string.Equals(mode, "fixed", StringComparison.OrdinalIgnoreCase);
        if (follow && hostWidth >= 320 && hostHeight >= 200)
            return (hostWidth, hostHeight);
        return (fw, fh);
    }

    /// <summary>
    /// 把 srcW×srcH 的画面放进 hostW×hostH 的容器，返回相对容器的位置与大小。
    /// stretch=true 直接铺满（可能变形）；false 保持宽高比、居中、留黑边。
    /// </summary>
    public static (int x, int y, int width, int height) Fit(int srcW, int srcH, int hostW, int hostH, bool stretch)
    {
        hostW = Math.Max(64, hostW);
        hostH = Math.Max(64, hostH);
        if (stretch || srcW <= 0 || srcH <= 0)
            return (0, 0, hostW, hostH);

        var scale = Math.Min((double)hostW / srcW, (double)hostH / srcH);
        var w = Math.Max(1, (int)Math.Round(srcW * scale));
        var h = Math.Max(1, (int)Math.Round(srcH * scale));
        return ((hostW - w) / 2, (hostH - h) / 2, w, h);
    }

    /// <summary>
    /// DPI 修正：游戏进程若**不是 DPI 感知**的，Windows 会把它按系统缩放虚拟化，
    /// 这时给它物理像素尺寸会让内容比面板大一圈（表现为点击偏、画面被裁）。
    /// 这种情况下应该按**逻辑像素**（物理/dpi）设置窗口。
    /// </summary>
    public static (int width, int height) DpiAwareSize(int panelWidth, int panelHeight, double dpiScale, bool gameIsDpiUnaware)
    {
        panelWidth = Math.Max(64, panelWidth);
        panelHeight = Math.Max(64, panelHeight);
        if (!gameIsDpiUnaware || dpiScale <= 1.001) return (panelWidth, panelHeight);
        var w = Math.Max(64, (int)Math.Round(panelWidth / dpiScale));
        var h = Math.Max(64, (int)Math.Round(panelHeight / dpiScale));
        return (w, h);
    }

    /// <summary>
    /// 人工校准：把窗口矩形绕中心缩放 scalePercent%，再加水平/垂直偏移。
    /// 用于"画面/点击整体偏了一点"的游戏（DPI 自动修正救不了的那种）。
    /// </summary>
    public static (int x, int y, int width, int height) ApplyCalibration(
        int x, int y, int width, int height, int panelWidth, int panelHeight,
        int offsetX, int offsetY, int scalePercent)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        var scale = Math.Clamp(scalePercent <= 0 ? 100 : scalePercent, 50, 200) / 100.0;
        var w = Math.Max(1, (int)Math.Round(width * scale));
        var h = Math.Max(1, (int)Math.Round(height * scale));
        var cx = x + width / 2 + offsetX;
        var cy = y + height / 2 + offsetY;
        var nx = cx - w / 2;
        var ny = cy - h / 2;
        return (nx, ny, w, h);
    }

    /// <summary>
    /// 游戏窗口的宽高比能不能拿来算"等比黑边"。
    /// 有三种情况不可信：①等于我们自己给的启动比例（那是我们摆的）②比 1.1 还"方"（多半是启动器/占位窗口）
    /// ③离谱到 &gt;4 或者 ≤0。不可信时返回 false，调用方应按"铺满面板"处理。
    /// </summary>
    public static bool IsTrustworthyAspect(double windowAspect, double launchAspect)
    {
        if (windowAspect <= 0) return false;
        if (windowAspect < 1.1 || windowAspect > 4.0) return false;
        if (launchAspect > 0 && Math.Abs(windowAspect - launchAspect) < 0.02) return false;
        return true;
    }

    /// <summary>
    /// 常见设计比例（按名字取）。返回 0 表示未知。
    /// </summary>
    public static double AspectByName(string? name) => (name ?? "").Trim().ToLowerInvariant() switch
    {
        "16:9" or "169" => 16.0 / 9,
        "16:10" => 1.6,
        "4:3" or "43" => 4.0 / 3,
        "3:2" => 1.5,
        "21:9" => 21.0 / 9,
        "1:1" => 1.0,
        _ => 0
    };

    /// <summary>
    /// 按"设计比例"把窗口放进面板：取能容纳的最大尺寸，保持比例。
    /// 这样游戏按自己的比例渲染（16:9 就是 16:9），不会被面板的接近方形比例压扁。
    /// </summary>
    public static (int width, int height) FitAspect(double aspect, int hostWidth, int hostHeight)
    {
        hostWidth = Math.Max(320, hostWidth);
        hostHeight = Math.Max(200, hostHeight);
        if (aspect <= 0) return (hostWidth, hostHeight);
        var w = Math.Min(hostWidth, (int)Math.Round(hostHeight * aspect));
        var h = (int)Math.Round(w / aspect);
        if (h > hostHeight)
        {
            h = hostHeight;
            w = (int)Math.Round(h * aspect);
        }
        return (Math.Max(320, w), Math.Max(200, h));
    }

    /// <summary>
    /// 猜游戏的设计比例：
    /// <list type="bullet">
    /// <item>MV/MZ：读 <c>package.json</c> 里的 window.width/height（MV 默认 816×624，MZ 默认 1280×720）</item>
    /// <item>Unity：读注册表 PlayerPrefs 的 Screenmanager Resolution Width/Height（玩家存过的窗口分辨率）</item>
    /// <item>其它：0（调用方回落 16:9）</item>
    /// </list>
    /// 拿不到就返回 0，绝不瞎猜（宁可 16:9 也不要算错）。
    /// </summary>
    public static double DetectDesignAspect(string? engineId, string? rootDir, string? exePath)
    {
        var engine = (engineId ?? "").ToLowerInvariant();
        try
        {
            if (engine is "mv" or "mz")
            {
                var aspect = AspectFromPackageJson(rootDir ?? "", exePath ?? "");
                if (aspect > 0) return aspect;
            }
            if (engine == "unity")
            {
                var aspect = AspectFromUnityPlayerPrefs(exePath ?? "");
                if (aspect > 0) return aspect;
            }
        }
        catch { }
        return 0;
    }

    private static double AspectFromPackageJson(string rootDir, string exePath)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(rootDir))
        {
            candidates.Add(Path.Combine(rootDir, "package.json"));
            candidates.Add(Path.Combine(rootDir, "www", "package.json"));
        }
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            var dir = Path.GetDirectoryName(exePath);
            if (!string.IsNullOrEmpty(dir))
            {
                candidates.Add(Path.Combine(dir, "package.json"));
                candidates.Add(Path.Combine(dir, "www", "package.json"));
            }
        }
        foreach (var f in candidates)
        {
            if (!File.Exists(f)) continue;
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(f));
            if (!doc.RootElement.TryGetProperty("window", out var win)) continue;
            if (!win.TryGetProperty("width", out var w) || !win.TryGetProperty("height", out var h)) continue;
            if (w.TryGetInt32(out var ww) && h.TryGetInt32(out var hh) && ww > 0 && hh > 0)
                return (double)ww / hh;
        }
        return 0;
    }

    private static double AspectFromUnityPlayerPrefs(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) return 0;
        var ver = System.Diagnostics.FileVersionInfo.GetVersionInfo(exePath);
        var company = ver.CompanyName;
        var product = ver.ProductName;
        if (string.IsNullOrWhiteSpace(company) || string.IsNullOrWhiteSpace(product)) return 0;
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey($@"Software\{company}\{product}");
        if (key is null) return 0;
        var w = key.GetValue("Screenmanager Resolution Width") as int?;
        var h = key.GetValue("Screenmanager Resolution Height") as int?;
        if (w is > 0 && h is > 0) return (double)w.Value / h.Value;
        return 0;
    }
}
