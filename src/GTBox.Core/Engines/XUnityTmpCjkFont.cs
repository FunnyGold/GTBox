using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace GTBox.Core.Engines;

/// <summary>TMP 中文字体 fallback 插件的部署状态。</summary>
public enum XUnityTmpCjkFontState
{
    /// <summary>已把内嵌插件与 font-path.txt 写入游戏目录。</summary>
    Deployed,
    /// <summary>用户选择 none：不启用（并移除本工具先前部署的插件文件）。</summary>
    Disabled,
    /// <summary>auto 模式下没有找到可用字体：只提示，不影响 BepInEx/XUnity 安装。</summary>
    NotFound,
    /// <summary>显式指定的字体路径/扩展名/大小不合格：未部署。</summary>
    Invalid,
    /// <summary>IL2CPP 构建不适用（仅 BepInEx 5 / Unity Mono 的 TMP 插件）。</summary>
    UnsupportedIl2Cpp,
    /// <summary>旧版 Unity 不适用：Managed 中只有旧 TextCoreModule、缺少 UnityEngine.TextCoreFontEngineModule（插件无法加载）。</summary>
    UnsupportedRuntime,
    /// <summary>缺少 BepInEx 目录或写入失败。</summary>
    Failed,
}

/// <summary>TMP fallback 插件与目标游戏运行库的兼容性判断（只读）。</summary>
public enum XUnityTmpRuntimeCompat
{
    /// <summary>识别到 Managed 且含 UnityEngine.TextCoreFontEngineModule.dll + Unity.TextMeshPro.dll。</summary>
    Compatible,
    /// <summary>识别到 Managed，但缺少新 TextCore 字体引擎模块（如 Unity 2019.1 只有 UnityEngine.TextCoreModule.dll）。</summary>
    Incompatible,
    /// <summary>没有找到 *_Data\Managed（未知目录结构/测试夹具）：不做否定判断，沿用旧行为。</summary>
    Unknown,
}

/// <summary>一次 TMP 中文字体 fallback 部署的结果与可直接展示的中文说明。</summary>
public sealed class XUnityTmpCjkFontResult
{
    public XUnityTmpCjkFontState State { get; init; }
    public bool Deployed => State == XUnityTmpCjkFontState.Deployed;
    /// <summary>本次实际部署的字体绝对路径；未部署时为 null。</summary>
    public string? FontPath { get; init; }
    public string? FontFileName => string.IsNullOrEmpty(FontPath) ? null : Path.GetFileName(FontPath);
    /// <summary>插件 DLL 或 font-path.txt 至少有一个被写入/更新/移除。</summary>
    public bool Changed { get; init; }
    /// <summary>以“TMP中文字体fallback：”开头的单行状态说明。</summary>
    public string Message { get; init; } = "";
    /// <summary>不阻止部署但需要提醒用户的事项（例如无效的环境变量覆盖）。</summary>
    public string? Warning { get; init; }
}

/// <summary>
/// 把已验证的 TMP 中文 fallback POC（GtboxTmpCjkPoc2.dll）作为产品能力随 XUnity 安装器部署。
///
/// 约束：
/// - 字体二进制永远不打包/不复制；只把用户自备字体的绝对路径写进插件同目录 font-path.txt（UTF-8 无 BOM）。
/// - 插件本身内嵌在 GTBox.Core 资源里，运行时由插件读取 font-path.txt 或环境变量 GTBOX_TMP_CJK_FONT。
/// - 仅 Unity Mono（或未知构建，插件自身 fail-open）部署；IL2CPP 不部署。
/// - 插件内部仍会做 FontEngine 重载/TMP 兼容性检查；不兼容时只输出一条 Warning，不崩溃。
/// 本类只做路径解析、规则校验与文件写入，不启动游戏、不修改 POC 逻辑。
/// </summary>
public static class XUnityTmpCjkFont
{
    public const string EnvironmentVariable = "GTBOX_TMP_CJK_FONT";
    public const string PluginDirectoryName = "GtboxTmpCjkPoc2";
    public const string PluginDllName = "GtboxTmpCjkPoc2.dll";
    public const string ConfigFileName = "font-path.txt";
    /// <summary>GTBox.Core 中内嵌资源的清单名（与 csproj 的 LogicalName 一致）。</summary>
    public const string ResourceName = "GTBox.TmpCjkFont.GtboxTmpCjkPoc2.dll";

    /// <summary>auto 模式在 Windows Fonts 中按此顺序查找；只接受 Regular 的 otf/ttf 单文件。</summary>
    public static readonly string[] AutoFontFileNames =
    {
        "NotoSansCJK-Regular.otf",
        "SourceHanSansCN-Regular.otf",
        "NotoSansSC-Regular.otf",
    };

    // 与 TmpCjkFontPoc2.ValidateAndProbeFont 保持一致：16 KiB..64 MiB（含边界）。
    public const long MinFontBytes = 16 * 1024;
    public const long MaxFontBytes = 64 * 1024 * 1024;

    // 与 POC 相同的非 Regular 文件名黑名单；这些字体即使存在也只会被 POC 拒绝，安装时提前说明原因。
    private static readonly string[] NonRegularTokens =
        { "bold", "italic", "oblique", "black", "heavy", "thin", "light", "medium", "semi", "demi", "extra" };

    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static string PluginDirectory(string gameRoot)
        => Path.Combine(gameRoot, "BepInEx", "plugins", PluginDirectoryName);

    public static string PluginDllPath(string gameRoot)
        => Path.Combine(PluginDirectory(gameRoot), PluginDllName);

    public static string FontConfigPath(string gameRoot)
        => Path.Combine(PluginDirectory(gameRoot), ConfigFileName);

    /// <summary>
    /// 只读检查目标游戏是否具备本插件依赖的运行库：
    /// 插件引用 UnityEngine.TextCoreFontEngineModule（Unity 2020+/2021.3 拆分出的新模块）与 Unity.TextMeshPro。
    /// 旧版 Unity（实测 A Small Village/Unity 2019.1.0f2）只有 UnityEngine.TextCoreModule.dll（旧合并模块），
    /// 插件程序集无法加载，BepInEx 只显示 Loading 而无任何 [TmpCjkPoc2] 运行日志。
    /// 没有 *_Data\Managed 时返回 Unknown（不阻止部署，保持旧行为/兼容测试夹具）。
    /// </summary>
    public static XUnityTmpRuntimeCompat CheckTmpRuntime(string gameRoot, out string reason)
    {
        reason = "";
        try
        {
            if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(gameRoot)) return XUnityTmpRuntimeCompat.Unknown;
            var dataDirs = Directory.EnumerateDirectories(gameRoot, "*_Data", SearchOption.TopDirectoryOnly).ToList();
            if (dataDirs.Count == 0) return XUnityTmpRuntimeCompat.Unknown;
            var hasManaged = false;
            var hasNewTextCore = false;
            var hasTmp = false;
            foreach (var data in dataDirs)
            {
                var managed = Path.Combine(data, "Managed");
                if (!Directory.Exists(managed)) continue;
                hasManaged = true;
                if (File.Exists(Path.Combine(managed, "UnityEngine.TextCoreFontEngineModule.dll"))) hasNewTextCore = true;
                if (File.Exists(Path.Combine(managed, "Unity.TextMeshPro.dll"))) hasTmp = true;
            }
            if (!hasManaged) return XUnityTmpRuntimeCompat.Unknown;
            if (!hasNewTextCore)
            {
                reason = "未找到 UnityEngine.TextCoreFontEngineModule.dll（旧版 Unity 只有 UnityEngine.TextCoreModule.dll 等旧 TextCore 模块，与本插件依赖的新字体引擎模块不兼容）";
                return XUnityTmpRuntimeCompat.Incompatible;
            }
            if (!hasTmp)
            {
                reason = "未找到 Unity.TextMeshPro.dll（游戏未包含 TMP）";
                return XUnityTmpRuntimeCompat.Incompatible;
            }
            return XUnityTmpRuntimeCompat.Compatible;
        }
        catch (Exception ex)
        {
            reason = ex.Message;
            return XUnityTmpRuntimeCompat.Unknown;
        }
    }

    /// <summary>Windows Fonts 目录；系统未提供时返回 null（仅 auto 扫描用）。</summary>
    public static string? SystemFontsDirectory()
    {
        try
        {
            var fonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            if (!string.IsNullOrWhiteSpace(fonts)) return fonts;
            var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!string.IsNullOrWhiteSpace(windows)) return Path.Combine(windows, "Fonts");
        }
        catch { }
        return null;
    }

    /// <summary>读取 GTBox.Core 内嵌的 POC DLL 字节；返回的是副本，调用方无法改动资源缓存。</summary>
    public static byte[] ReadEmbeddedPlugin()
    {
        using var stream = typeof(XUnityTmpCjkFont).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
            throw new InvalidOperationException("GTBox.Core 缺少内嵌资源：" + ResourceName);
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// 部署（或关闭）TMP 中文字体 fallback。
    /// </summary>
    /// <param name="gameRoot">游戏根目录（已识别/安装过的目录）。</param>
    /// <param name="option"><c>null</c>/空/<c>auto</c> = 自动；<c>none</c> = 关闭；其它 = 用户显式字体绝对路径。</param>
    /// <param name="isIl2Cpp">true 时跳过部署（IL2CPP 不适用该 Mono/BepInEx 5 插件）。</param>
    /// <param name="fontsDirectory">测试接缝：覆盖 auto 扫描的字体目录；为 null 时用系统 Windows Fonts。</param>
    public static XUnityTmpCjkFontResult Deploy(string gameRoot, string? option = null, bool isIl2Cpp = false,
        string? fontsDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(gameRoot))
            return Failed("游戏目录为空，无法部署 TMP 中文字体 fallback");

        var mode = (option ?? "").Trim();
        if (mode.Length == 0) mode = "auto";

        if (mode.Equals("none", StringComparison.OrdinalIgnoreCase))
            return Disable(gameRoot);

        if (isIl2Cpp)
        {
            return new XUnityTmpCjkFontResult
            {
                State = XUnityTmpCjkFontState.UnsupportedIl2Cpp,
                Message = "TMP中文字体fallback：未部署（IL2CPP 构建不支持；仅 BepInEx 5 / Unity Mono 的兼容版本生效）"
            };
        }

        var compat = CheckTmpRuntime(gameRoot, out var compatReason);
        if (compat == XUnityTmpRuntimeCompat.Incompatible)
        {
            return new XUnityTmpCjkFontResult
            {
                State = XUnityTmpCjkFontState.UnsupportedRuntime,
                Message = "TMP中文字体fallback：不适用（" + compatReason + "；已跳过部署，不写插件）"
            };
        }

        var (fontPath, invalidReason, warning) = ResolveFont(mode, fontsDirectory);
        if (fontPath is null)
        {
            if (invalidReason is not null)
            {
                return new XUnityTmpCjkFontResult
                {
                    State = XUnityTmpCjkFontState.Invalid,
                    Warning = warning,
                    Message = "TMP中文字体fallback：未部署（字体不可用：" + invalidReason + "；本次未写入，已有部署（如有）保持不变）"
                };
            }
            return new XUnityTmpCjkFontResult
            {
                State = XUnityTmpCjkFontState.NotFound,
                Warning = warning,
                Message = "TMP中文字体fallback：未部署（未找到可用的中文字体：按序查找 " +
                          string.Join(" / ", AutoFontFileNames) +
                          "；可用 --tmp-cjk-font <绝对路径> 指定，安装不受影响；本次未写入，已有部署（如有）保持不变）"
            };
        }

        var bepDir = Path.Combine(gameRoot, "BepInEx");
        if (!Directory.Exists(bepDir))
        {
            return new XUnityTmpCjkFontResult
            {
                State = XUnityTmpCjkFontState.Failed,
                FontPath = fontPath,
                Warning = warning,
                Message = "TMP中文字体fallback：部署失败（未找到 BepInEx 目录：" + bepDir + "，未写入插件）"
            };
        }

        var pluginDir = PluginDirectory(gameRoot);
        var dllPath = PluginDllPath(gameRoot);
        var cfgPath = FontConfigPath(gameRoot);
        string? dllTemp = null;
        string? cfgTemp = null;
        var changed = false;
        try
        {
            byte[] payload;
            try { payload = ReadEmbeddedPlugin(); }
            catch (Exception ex)
            {
                return new XUnityTmpCjkFontResult
                {
                    State = XUnityTmpCjkFontState.Failed,
                    FontPath = fontPath,
                    Warning = warning,
                    Message = "TMP中文字体fallback：部署失败（读取内嵌插件失败：" + ex.GetType().Name + "：" + ex.Message + "）"
                };
            }
            if (payload.Length == 0)
            {
                return new XUnityTmpCjkFontResult
                {
                    State = XUnityTmpCjkFontState.Failed,
                    FontPath = fontPath,
                    Warning = warning,
                    Message = "TMP中文字体fallback：部署失败（内嵌插件为空：" + ResourceName + "）"
                };
            }

            Directory.CreateDirectory(pluginDir);

            // 先写临时文件再同目录替换：游戏正在运行、旧 DLL 被占用时不会留下半截 DLL。
            // 已完全相同则不改写（幂等）；旧内容不同（升级/被改动）则覆盖。
            if (!File.Exists(dllPath) || !BytesEqual(dllPath, payload))
            {
                dllTemp = Path.Combine(pluginDir, PluginDllName + ".tmp-" + Guid.NewGuid().ToString("N"));
                File.WriteAllBytes(dllTemp, payload);
                File.Move(dllTemp, dllPath, overwrite: true);
                dllTemp = null;
                changed = true;
            }

            var configText = fontPath + "\n";
            var existingText = File.Exists(cfgPath) ? File.ReadAllText(cfgPath, Encoding.UTF8) : null;
            if (!string.Equals(existingText, configText, StringComparison.Ordinal))
            {
                cfgTemp = Path.Combine(pluginDir, ConfigFileName + ".tmp-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(cfgTemp, configText, Utf8NoBom);
                File.Move(cfgTemp, cfgPath, overwrite: true);
                cfgTemp = null;
                changed = true;
            }

            return new XUnityTmpCjkFontResult
            {
                State = XUnityTmpCjkFontState.Deployed,
                FontPath = fontPath,
                Changed = changed,
                Warning = warning,
                Message = "TMP中文字体fallback：已部署（字体 " + Path.GetFileName(fontPath) +
                          "；仅Unity/TMP兼容版本生效，失败fail-open不崩）"
            };
        }
        catch (Exception ex)
        {
            return new XUnityTmpCjkFontResult
            {
                State = XUnityTmpCjkFontState.Failed,
                FontPath = fontPath,
                Changed = changed,
                Warning = warning,
                Message = "TMP中文字体fallback：部署失败（" + ex.GetType().Name + "：" + ex.Message +
                          "；请先退出游戏后重试，或检查目录写入权限：" + pluginDir + "）"
            };
        }
        finally
        {
            try { if (dllTemp is not null && File.Exists(dllTemp)) File.Delete(dllTemp); } catch { }
            try { if (cfgTemp is not null && File.Exists(cfgTemp)) File.Delete(cfgTemp); } catch { }
        }
    }

    /// <summary>
    /// 仅解析字体（不写盘）：供 --check 只读展示与自测使用。
    /// 返回 null 路径时，<paramref name="invalidReason"/> 非空表示显式指定不合法；两者都空表示 auto 没找到。
    /// </summary>
    public static (string? FontPath, string? InvalidReason, string? Warning) ResolveFont(string? option,
        string? fontsDirectory = null)
    {
        var mode = (option ?? "").Trim();
        if (mode.Length == 0 || mode.Equals("auto", StringComparison.OrdinalIgnoreCase))
        {
            var envRaw = Environment.GetEnvironmentVariable(EnvironmentVariable);
            string? warning = null;
            if (!string.IsNullOrWhiteSpace(envRaw))
            {
                var envPath = envRaw.Trim().Trim('"');
                if (ValidateFontPath(envPath, explicitPath: true, out var envReason))
                    return (Path.GetFullPath(envPath), null, null);
                warning = "环境变量 " + EnvironmentVariable + " 的值不可用（" + envReason + "），安装器已忽略" +
                          "；但插件运行时仍优先读取该环境变量，若保持无效会 fail-open 禁用，请移除或修正。";
            }

            var dir = fontsDirectory ?? SystemFontsDirectory();
            if (!string.IsNullOrWhiteSpace(dir))
            {
                foreach (var name in AutoFontFileNames)
                {
                    var candidate = Path.Combine(dir, name);
                    if (ValidateFontPath(candidate, explicitPath: true, out _))
                        return (Path.GetFullPath(candidate), null, warning);
                }
            }
            return (null, null, warning);
        }

        var path = mode.Trim().Trim('"');
        if (!ValidateFontPath(path, explicitPath: true, out var reason))
            return (null, reason, null);
        return (Path.GetFullPath(path), null, null);
    }

    /// <summary>
    /// 与 POC 的预检规则对齐（不实际加载字体；真实 FontEngine 探测由插件运行时完成并 fail-open）。
    /// </summary>
    public static bool ValidateFontPath(string? path, bool explicitPath, out string reason)
    {
        reason = "";
        if (string.IsNullOrWhiteSpace(path)) { reason = "字体路径为空"; return false; }
        var p = path.Trim().Trim('"');
        if (!Path.IsPathFullyQualified(p)) { reason = "必须是绝对路径：" + p; return false; }

        var ext = Path.GetExtension(p).ToLowerInvariant();
        if (ext != ".otf" && ext != ".ttf")
        {
            reason = "扩展名不受支持（" + (ext.Length == 0 ? "无扩展名" : ext) + "），只接受 .ttf/.otf（不支持 .ttc/.woff 等）";
            return false;
        }

        var stem = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
        foreach (var token in NonRegularTokens)
        {
            if (stem.Contains(token))
            {
                reason = "文件名含非 Regular 字样（" + token + "），插件只接受 Regular 字体";
                return false;
            }
        }

        try
        {
            if (!File.Exists(p)) { reason = "文件不存在：" + p; return false; }
            var attrs = File.GetAttributes(p);
            if ((attrs & FileAttributes.Directory) != 0) { reason = "路径是目录而不是字体文件：" + p; return false; }
            if ((attrs & FileAttributes.ReparsePoint) != 0) { reason = "不接受符号链接/重解析点字体：" + p; return false; }
            var size = new FileInfo(p).Length;
            if (size < MinFontBytes || size > MaxFontBytes)
            {
                reason = "字体大小 " + size + " 字节，不在允许范围 " + MinFontBytes + ".." + MaxFontBytes + " 字节（16 KiB–64 MiB）";
                return false;
            }
        }
        catch (Exception ex)
        {
            reason = "无法读取字体文件（" + ex.GetType().Name + "：" + ex.Message + "）";
            return false;
        }
        return true;
    }

    /// <summary>
    /// 只读描述安装目录里的 TMP fallback 状态（供 xunity --check 使用，不写任何文件）。
    /// </summary>
    public static string DescribeStatus(string gameRoot, bool isIl2Cpp = false)
    {
        const string prefix = "TMP中文字体fallback：";
        if (isIl2Cpp)
            return prefix + "不适用（IL2CPP 构建，本插件仅用于 BepInEx 5 / Unity Mono）";

        if (CheckTmpRuntime(gameRoot, out var compatReason) == XUnityTmpRuntimeCompat.Incompatible)
            return prefix + "不适用（" + compatReason + "；不部署）";

        var dllPath = PluginDllPath(gameRoot);
        var cfgPath = FontConfigPath(gameRoot);
        if (!File.Exists(dllPath))
        {
            return Directory.Exists(Path.Combine(gameRoot, "BepInEx"))
                ? prefix + "未部署（可用 xunity --install 部署）"
                : prefix + "未部署（尚未安装 BepInEx）";
        }

        bool dllMatches;
        try { dllMatches = BytesEqual(dllPath, ReadEmbeddedPlugin()); }
        catch { dllMatches = false; }
        if (!dllMatches) return prefix + "未部署（插件文件与当前内嵌版本不一致，重跑 xunity --install 可覆盖）";

        string? configured = null;
        try
        {
            if (File.Exists(cfgPath))
            {
                configured = File.ReadAllLines(cfgPath, Encoding.UTF8)
                    .Select(l => l.Trim().Trim('\uFEFF'))
                    .FirstOrDefault(l => l.Length > 0 && !l.StartsWith("#") && !l.StartsWith(";"))
                    ?.Trim('"');
            }
        }
        catch { }

        if (string.IsNullOrWhiteSpace(configured))
            return prefix + "插件已部署，但未写 font-path.txt（插件运行时只会输出一条 Warning 并 fail-open）";
        if (!ValidateFontPath(configured, explicitPath: true, out var reason))
            return prefix + "插件已部署，但字体路径不可用（" + reason + "；插件运行时 fail-open）";

        var env = Environment.GetEnvironmentVariable(EnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(env))
        {
            var envPath = env.Trim().Trim('"');
            if (ValidateFontPath(envPath, explicitPath: true, out _))
                return prefix + "已部署（字体 " + Path.GetFileName(envPath) + "，由环境变量 " + EnvironmentVariable +
                       " 覆盖 font-path.txt；仅Unity/TMP兼容版本生效，失败fail-open不崩）";
            return prefix + "已部署，但环境变量 " + EnvironmentVariable + " 的值无效并会覆盖 font-path.txt（插件运行时 fail-open）";
        }

        return prefix + "已部署（字体 " + Path.GetFileName(configured) + "；仅Unity/TMP兼容版本生效，失败fail-open不崩）";
    }

    /// <summary>none：不部署；若本工具此前部署过受管文件则移除，避免“关了却还在生效”。</summary>
    private static XUnityTmpCjkFontResult Disable(string gameRoot)
    {
        var pluginDir = PluginDirectory(gameRoot);
        var dllPath = PluginDllPath(gameRoot);
        var cfgPath = FontConfigPath(gameRoot);
        var removed = new List<string>();
        try
        {
            foreach (var file in new[] { dllPath, cfgPath })
            {
                if (File.Exists(file)) { File.Delete(file); removed.Add(Path.GetFileName(file)); }
            }
            if (Directory.Exists(pluginDir) && !Directory.EnumerateFileSystemEntries(pluginDir).Any())
                Directory.Delete(pluginDir);
        }
        catch (Exception ex)
        {
            return new XUnityTmpCjkFontResult
            {
                State = XUnityTmpCjkFontState.Failed,
                Changed = removed.Count > 0,
                Message = "TMP中文字体fallback：关闭失败（无法移除先前部署的插件文件：" + ex.GetType().Name + "：" + ex.Message +
                          "；请先退出游戏后重试，或手动删除 " + pluginDir + "）"
            };
        }

        return new XUnityTmpCjkFontResult
        {
            State = XUnityTmpCjkFontState.Disabled,
            Changed = removed.Count > 0,
            Message = removed.Count > 0
                ? "TMP中文字体fallback：已关闭（--tmp-cjk-font none，不部署；已移除先前部署的 " + string.Join("、", removed) + "）"
                : "TMP中文字体fallback：已关闭（--tmp-cjk-font none，不部署）"
        };
    }

    private static XUnityTmpCjkFontResult Failed(string message)
        => new() { State = XUnityTmpCjkFontState.Failed, Message = "TMP中文字体fallback：部署失败（" + message + "）" };

    private static bool BytesEqual(string file, byte[] expected)
    {
        try
        {
            var info = new FileInfo(file);
            if (info.Length != expected.Length) return false;
            return SHA256.HashData(File.ReadAllBytes(file)).AsSpan().SequenceEqual(SHA256.HashData(expected));
        }
        catch { return false; }
    }
}
