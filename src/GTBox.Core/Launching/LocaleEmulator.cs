using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using GTBox.Core.Models;

namespace GTBox.Core.Launching;

/// <summary>
/// Locale Emulator 启动命令（已经过校验、引用正确）。只有 TryBuildLaunch 返回 true 时才可使用。
/// </summary>
public sealed record LocaleLaunchCommand(
    string FileName,
    string Arguments,
    string WorkingDirectory,
    string LeProcPath,
    string GamePath);

/// <summary>
/// Locale Emulator 2.5.0.1 启动器。使用 LEProc.exe 的 <c>-runas &lt;Profile Guid&gt; "游戏路径"</c>：
/// 该方式按 LEConfig.xml 中的全局 Profile 启动，不依赖 &lt;游戏&gt;.le.config，也不会弹出 LEGUI。
/// 注意：<c>-run</c> 在缺少 &lt;游戏&gt;.le.config 时会打开 LEGUI，且没有 <c>-profile</c> 参数，不能用于静默启动。
/// </summary>
public static class LocaleEmulator
{
    public const string LeProcFileName = "LEProc.exe";
    public const string EnvironmentVariable = "GTBOX_LOCALE_EMULATOR_DIR";
    public const string JapaneseProfileName = "Run in Japanese";
    public const string JapaneseLocation = "ja-JP";
    public const string JapaneseTimeZone = "Tokyo Standard Time";
    /// <summary>官方安装包 LEConfig.xml 中“Run in Japanese”的默认 GUID；实际启动以读取 LEConfig.xml 的结果为准。</summary>
    public const string DefaultJapaneseProfileGuid = "9c1a2cf0-2fe7-46e1-bdd5-51af11638c75";
    public const string ReferenceDirectory = @"H:\Game\Other\Locale.Emulator.2.5.0.1";

    /// <summary>
    /// 查找 LEProc.exe 的完整路径；任何异常、无效路径都返回 null，不抛异常。
    /// 优先级：configuredPath &gt; 环境变量 GTBOX_LOCALE_EMULATOR_DIR &gt; 参考目录 &gt; 程序目录下 Locale.Emulator*
    /// （含 tools\Locale.Emulator*）&gt; 常见安装位置。显式设置（configuredPath / 环境变量）一旦给出就是硬覆盖：
    /// 路径无效时返回 null，不再悄悄回退到其它安装，方便明确报错。
    /// configuredPath / 环境变量都可以是 LEProc.exe 文件，也可以是包含 LEProc.exe 的目录。
    /// </summary>
    public static string? ResolveLeProc(string? configuredPath = null)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
                return ResolveExplicit(configuredPath);

            var env = Environment.GetEnvironmentVariable(EnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(env))
                return ResolveExplicit(env);

            var reference = ResolveExplicit(ReferenceDirectory);
            if (reference is not null) return reference;

            foreach (var dir in EnumerateAutoProbeDirectories())
            {
                var exe = TryGetLeProcFromDirectory(dir);
                if (exe is not null) return exe;
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 校验并构造 <c>-runas "日语 Profile" "游戏 exe"</c> 命令行记录。失败时 command 为 null，error 为中文原因。
    /// </summary>
    public static bool TryBuildLaunch(GameEntry game, string? configuredPath, out LocaleLaunchCommand command, out string error)
        => TryBuildLaunch(game, configuredPath, null, out command, out error);

    /// <summary>
    /// 同上，并追加内部可信的原始命令行片段 <paramref name="extraArguments"/>（例如
    /// <c>--remote-debugging-port=9222</c> 或 Unity 的 <c>-screen-fullscreen 0 -screen-width 1280 -screen-height 720</c>）。
    /// 片段按原样追加在已引用的游戏路径之后（仅裁掉首尾空白），其中的空格与引号不会被改写；不得传入未经验证的用户文本。
    /// </summary>
    public static bool TryBuildLaunch(GameEntry game, string? configuredPath, string? extraArguments,
        out LocaleLaunchCommand command, out string error)
    {
        command = null!;
        error = "";
        try
        {
            if (game is null)
            {
                error = "未提供游戏信息，无法以日语区启动。";
                return false;
            }

            var rawExe = (game.ExePath ?? "").Trim();
            if (rawExe.Length == 0)
            {
                error = "游戏主程序路径为空，无法以日语区启动。";
                return false;
            }

            string gamePath;
            try { gamePath = Path.GetFullPath(rawExe); }
            catch
            {
                error = $"游戏主程序路径无效：{game.ExePath}";
                return false;
            }
            if (!File.Exists(gamePath))
            {
                error = $"找不到游戏主程序：{gamePath}";
                return false;
            }

            var rawRoot = (game.RootDir ?? "").Trim();
            if (rawRoot.Length == 0)
            {
                error = "游戏目录为空，无法以日语区启动。";
                return false;
            }

            string rootDir;
            try { rootDir = Path.GetFullPath(rawRoot); }
            catch
            {
                error = $"游戏目录无效：{game.RootDir}";
                return false;
            }
            if (!Directory.Exists(rootDir))
            {
                error = $"找不到游戏目录：{rootDir}";
                return false;
            }

            var leProc = ResolveLeProc(configuredPath);
            if (leProc is null)
            {
                error = "未找到 Locale Emulator（LEProc.exe）。请确认已安装 Locale Emulator，或在设置中填写其安装目录 / LEProc.exe；"
                      + $"也可用环境变量 {EnvironmentVariable} 指定。";
                return false;
            }

            var profileGuid = ResolveJapaneseProfileGuid(leProc, out var profileError);
            if (profileGuid is null)
            {
                error = profileError;
                return false;
            }

            // 游戏路径作为一个参数整体传递：带空格时加引号，内部引号/反斜杠按 Windows 命令行规则转义。
            // LEProc 会把其余参数原样拼到目标程序的命令行；这里只传游戏 exe 一个参数，避免被再次拆分。
            var arguments = "-runas " + profileGuid + " " + QuoteArgument(gamePath);
            var extras = (extraArguments ?? "").Trim();
            if (extras.Length > 0)
                arguments += " " + extras;
            command = new LocaleLaunchCommand(leProc, arguments, rootDir, leProc, gamePath);
            return true;
        }
        catch (Exception ex)
        {
            error = "构造 Locale Emulator 启动参数失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 构造供 Process.Start 使用的 ProcessStartInfo。失败返回 null，error 为中文原因。
    /// UseShellExecute=false（LEProc 是启动器，直接 CreateProcess，不经 shell，不会把特殊字符当命令解释）。
    /// </summary>
    public static ProcessStartInfo? BuildStartInfo(GameEntry game, string? configuredPath, out string error)
        => BuildStartInfo(game, configuredPath, null, out error);

    /// <summary>同上，并把内部可信的额外参数片段原样追加到目标程序命令行。</summary>
    public static ProcessStartInfo? BuildStartInfo(GameEntry game, string? configuredPath, string? extraArguments, out string error)
    {
        if (!TryBuildLaunch(game, configuredPath, extraArguments, out var command, out error))
            return null;

        var psi = new ProcessStartInfo
        {
            FileName = command.FileName,
            Arguments = command.Arguments,
            WorkingDirectory = command.WorkingDirectory,
            UseShellExecute = false
        };

        // 与普通启动一致：Electron 游戏继承到 ELECTRON_RUN_AS_NODE=1 时会以 Node 模式启动后直接退出。
        if (string.Equals(game.EngineId, "electron", StringComparison.OrdinalIgnoreCase))
            psi.Environment.Remove("ELECTRON_RUN_AS_NODE");

        return psi;
    }

    /// <summary>
    /// 通过 LEProc 启动游戏。仅表示“已成功创建 LEProc 启动进程”，不等待、不保证游戏窗口一定出现。
    /// 失败返回 false 和面向用户的中文原因；绝不退化成普通启动。
    /// </summary>
    public static bool TryLaunch(GameEntry game, string? configuredPath, out string message)
        => TryLaunch(game, configuredPath, null, out message);

    /// <summary>同上，并把内部可信的额外参数片段原样追加到目标程序命令行。</summary>
    public static bool TryLaunch(GameEntry game, string? configuredPath, string? extraArguments, out string message)
    {
        var psi = BuildStartInfo(game, configuredPath, extraArguments, out var error);
        if (psi is null)
        {
            message = error;
            return false;
        }

        try
        {
            var process = Process.Start(psi);
            if (process is null)
            {
                message = "以日语区启动失败：系统未返回进程信息。";
                return false;
            }

            message = $"已以日语区启动《{GetTitle(game)}》";
            return true;
        }
        catch (Win32Exception ex)
        {
            message = $"以日语区启动失败：{ex.Message}（请确认 Locale Emulator 安装完整，并检查 LEProc.exe 的权限）";
            return false;
        }
        catch (Exception ex)
        {
            message = "以日语区启动失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>
    /// 按 Windows 命令行参数规则引用一个参数（与 .NET / CRT 的解析规则一致）：
    /// 不含空白和引号时原样返回；否则整体加双引号，并把引号前的反斜杠加倍、引号用反斜杠转义，
    /// 结尾的反斜杠也加倍，避免它把闭合引号转义掉。不会做任何 shell 展开。
    /// </summary>
    public static string QuoteArgument(string value)
    {
        if (value is null) return "\"\"";
        if (value.Length == 0) return "\"\"";
        if (value.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0)
            return value;

        var sb = new StringBuilder(value.Length + 8);
        sb.Append('"');
        var backslashes = 0;
        foreach (var ch in value)
        {
            if (ch == '\\')
            {
                backslashes++;
                continue;
            }
            if (ch == '"')
            {
                sb.Append('\\', backslashes * 2 + 1);
                sb.Append('"');
                backslashes = 0;
                continue;
            }
            if (backslashes > 0)
            {
                sb.Append('\\', backslashes);
                backslashes = 0;
            }
            sb.Append(ch);
        }
        if (backslashes > 0)
            sb.Append('\\', backslashes * 2);
        sb.Append('"');
        return sb.ToString();
    }

    // ───────────── 内部：路径探测 ─────────────

    private static string? ResolveExplicit(string path)
    {
        try
        {
            var p = ExpandPath(path);
            if (p.Length == 0) return null;
            if (Directory.Exists(p))
                return TryGetLeProcFromDirectory(p);
            if (File.Exists(p))
            {
                // 只信任名为 LEProc.exe 的文件，避免把用户随手填的其它程序当启动器执行。
                if (!string.Equals(Path.GetFileName(p), LeProcFileName, StringComparison.OrdinalIgnoreCase))
                    return null;
                return Path.GetFullPath(p);
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string ExpandPath(string? path)
    {
        var p = (path ?? "").Trim().Trim('"').Trim();
        if (p.Length == 0) return "";
        try { p = Environment.ExpandEnvironmentVariables(p); } catch { }
        return p.Trim();
    }

    private static string? TryGetLeProcFromDirectory(string dir)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return null;
            var exe = Path.Combine(dir, LeProcFileName);
            return File.Exists(exe) ? Path.GetFullPath(exe) : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 自动探测的目录候选：先程序目录（及其 tools 子目录）下的 Locale.Emulator* / Locale Emulator*，
    /// 再常见安装目录。按确定性顺序返回，不存在的目录由调用方跳过。
    /// </summary>
    private static IEnumerable<string> EnumerateAutoProbeDirectories()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();

        void Add(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            try
            {
                var full = Path.GetFullPath(dir);
                if (seen.Add(full)) list.Add(full);
            }
            catch { }
        }

        void AddLocaleFoldersUnder(string? parent)
        {
            if (string.IsNullOrWhiteSpace(parent)) return;
            try
            {
                if (!Directory.Exists(parent)) return;
                var dirs = new List<string>();
                foreach (var pattern in new[] { "Locale.Emulator*", "Locale Emulator*" })
                {
                    try { dirs.AddRange(Directory.EnumerateDirectories(parent, pattern)); }
                    catch { }
                }
                foreach (var dir in dirs.OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
                    Add(dir);
            }
            catch { }
        }

        string? appDir = null;
        try { appDir = AppContext.BaseDirectory; } catch { }
        AddLocaleFoldersUnder(appDir);
        if (!string.IsNullOrWhiteSpace(appDir))
        {
            try { AddLocaleFoldersUnder(Path.Combine(appDir, "tools")); } catch { }
        }

        foreach (var special in new[]
                 {
                     Environment.SpecialFolder.ProgramFiles,
                     Environment.SpecialFolder.ProgramFilesX86,
                     Environment.SpecialFolder.LocalApplicationData,
                     Environment.SpecialFolder.ApplicationData
                 })
        {
            try { Add(Path.Combine(Environment.GetFolderPath(special), "Locale Emulator")); } catch { }
        }
        try
        {
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (!string.IsNullOrWhiteSpace(local))
            {
                Add(Path.Combine(local, "LocaleEmulator"));
                Add(Path.Combine(local, "Programs", "Locale Emulator"));
            }
        }
        catch { }

        return list;
    }

    // ───────────── 内部：日语区 Profile ─────────────

    /// <summary>
    /// 读取 LEProc.exe 同目录的 LEConfig.xml，选取非管理员、Location=ja-JP 的 Profile 的 GUID。
    /// 不能写死 GUID：LEConfig 缺失时 Locale Emulator 会用 Guid.NewGuid() 新建默认 Profile，
    /// 不同安装的 GUID 可能不同。优先名为 “Run in Japanese” 的项，其次 Tokyo 时区，再次任意 ja-JP。
    /// </summary>
    private static string? ResolveJapaneseProfileGuid(string leProcPath, out string error)
    {
        error = "";
        try
        {
            var dir = Path.GetDirectoryName(leProcPath) ?? "";
            var configPath = Path.Combine(dir, "LEConfig.xml");
            if (!File.Exists(configPath))
            {
                error = $"未找到 Locale Emulator 配置文件：{configPath}。请先运行 Locale Emulator 安装/配置程序，生成含“{JapaneseProfileName}”的配置。";
                return null;
            }

            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true
            };
            XDocument doc;
            using (var reader = XmlReader.Create(configPath, settings))
                doc = XDocument.Load(reader);

            static string? Attr(XElement p, string name) => p.Attribute(name)?.Value?.Trim();
            static string? Elem(XElement p, string name) => p.Element(name)?.Value?.Trim();
            bool IsJapanese(XElement p) => string.Equals(Elem(p, "Location"), JapaneseLocation, StringComparison.OrdinalIgnoreCase);
            bool IsTokyo(XElement p) => string.Equals(Elem(p, "Timezone"), JapaneseTimeZone, StringComparison.OrdinalIgnoreCase);
            bool IsNotAdmin(XElement p) => !bool.TryParse(Elem(p, "RunAsAdmin"), out var admin) || !admin;
            bool IsNamedJapanese(XElement p) => string.Equals(Attr(p, "Name"), JapaneseProfileName, StringComparison.OrdinalIgnoreCase);

            var profiles = doc.Descendants("Profile")
                .Where(p => !string.IsNullOrWhiteSpace(Attr(p, "Guid")))
                .ToList();

            var profile = profiles.FirstOrDefault(p => IsJapanese(p) && IsNotAdmin(p) && IsNamedJapanese(p))
                       ?? profiles.FirstOrDefault(p => IsJapanese(p) && IsNotAdmin(p) && IsTokyo(p))
                       ?? profiles.FirstOrDefault(p => IsJapanese(p) && IsNotAdmin(p));
            if (profile is null)
            {
                error = $"Locale Emulator 配置 {configPath} 中没有可用的日语区 Profile（需要 Location={JapaneseLocation}、RunAsAdmin=false）。"
                      + "请用 LEGUI / LEInstaller 添加或修复配置。";
                return null;
            }

            var guid = Attr(profile, "Guid")!;
            if (!Guid.TryParse(guid, out _))
            {
                error = $"Locale Emulator 配置 {configPath} 的日语区 Profile GUID 无效：{guid}";
                return null;
            }
            return guid;
        }
        catch (Exception ex)
        {
            error = $"读取 Locale Emulator 配置失败（{Path.Combine(Path.GetDirectoryName(leProcPath) ?? "", "LEConfig.xml")}）：{ex.Message}";
            return null;
        }
    }

    private static string GetTitle(GameEntry game)
    {
        if (!string.IsNullOrWhiteSpace(game.Title)) return game.Title;
        if (!string.IsNullOrWhiteSpace(game.DisplayTitle)) return game.DisplayTitle;
        return "游戏";
    }
}
