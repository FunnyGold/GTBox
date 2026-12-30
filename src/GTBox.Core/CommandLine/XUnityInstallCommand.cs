using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Linq;
using System.Security.Cryptography;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.Core.CommandLine;

/// <summary>
/// Unity 中文化的一键安装：把 BepInEx + XUnity.AutoTranslator 装进游戏，并写好 AutoTranslator 配置。
///
/// 为什么要装这两个：Unity 的文本在托管代码里，改包会破坏序列化（GTBox 对 Unity 只做提取）。
/// 社区标准方案是 BepInEx（注入框架）+ XUnity.AutoTranslator（运行时替换文本），再让 XUnity
/// 把翻译请求打到 GTBox 的 <c>xunity-serve</c> 端点。
///
/// 第三方 dll **不在 GTBox 里分发**：默认从官方渠道下载（BepInEx 5 Mono MIT；
/// BepInEx 6 IL2CPP LGPL-2.1-or-later；XUnity.AutoTranslator MIT），
/// 也可以用 <c>--from</c> 指向本地已有的 BepInEx 目录（离线）。
/// </summary>
public static class XUnityInstallCommand
{
    public const string BepInEx5Url =
        "https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.2/BepInEx_win_x64_5.4.23.2.zip";
    public const string XUnityBepInExUrl =
        "https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.1/XUnity.AutoTranslator-BepInEx-5.6.1.zip";

    // IL2CPP 构建：BepInEx 6（BepInEx-Unity.IL2CPP-win-x64）+ XUnity 的 BepInEx-IL2CPP 版
    // 注意：GitHub Release 的 v6.0.0-pre.2 太旧——它带的 Cpp2IL 只认 IL2CPP 元数据 23-29，
    // 而 Unity 6 的元数据是 v31，会报 "Unsupported metadata version found! We support 23-29, got 31"。
    // 所以用官方 nightly 构建站（builds.bepinex.dev）最新的 BE。
    public const string BepInEx6Il2CppUrl =
        "https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip";
    public const string XUnityIl2CppUrl =
        "https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.1/XUnity.AutoTranslator-BepInEx-IL2CPP-5.6.1.zip";

    // T4-B（Round136）：官方下载包 SHA-256（2026-12-30 实际下载复核；XUnity 两项与 GitHub release asset digest 一致）。
    // 下载后校验，不匹配则拒绝解压并返回失败，由既有安装事务自动回滚。
    public const string BepInEx5Sha256 = "f752ce4e838f4c305b9da1404b6745f2cff23b8bfd494f79f0c84d0a01f59b46";
    public const string XUnityBepInExSha256 = "fbb7d1bbe2c7cc168da6dccbc500fb74786a85a548f52495c8a1592ac46407f5";
    public const string BepInEx6Il2CppSha256 = "5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4";
    public const string XUnityIl2CppSha256 = "9d6b26e9d4957459bdb64b6d4852edb39cd5e8d31c28e0a157cefd6510ada811";

    /// <summary>下载 URL 对应的期望 SHA-256；未配置的来源返回 null（调用方应提示未校验）。</summary>
    public static string? ExpectedSha256For(string url) => url switch
    {
        BepInEx5Url => BepInEx5Sha256,
        XUnityBepInExUrl => XUnityBepInExSha256,
        BepInEx6Il2CppUrl => BepInEx6Il2CppSha256,
        XUnityIl2CppUrl => XUnityIl2CppSha256,
        _ => null,
    };

    /// <summary>校验文件 SHA-256 是否等于 expectedHex（64 位十六进制，大小写不敏感）。不匹配/格式非法/读取失败返回 false。</summary>
    public static bool VerifySha256(string filePath, string expectedHex, out string actualHex, out string error)
    {
        actualHex = "";
        error = "";
        try
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) { error = "文件不存在"; return false; }
            var expected = (expectedHex ?? "").Trim().ToLowerInvariant();
            if (expected.Length != 64 || expected.Any(c => !Uri.IsHexDigit(c))) { error = "期望的 SHA-256 格式非法（需 64 位十六进制）"; return false; }
            using var fs = File.OpenRead(filePath);
            actualHex = Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
            if (!string.Equals(actualHex, expected, StringComparison.Ordinal))
            {
                error = $"SHA-256 不匹配（期望 {expected}，实际 {actualHex}）";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：xunity --install --game <游戏目录> [--port 8731] [--from <BepInEx目录>] [--font <字体族或ttf>] [--tmp-font <TMP bundle>] [--tmp-cjk-font <字体绝对路径|auto|none>] [--il2cpp-auto] [--force]");
            Console.WriteLine("  字体：XUnity 只认**系统已装的字体族名**（如 Microsoft YaHei），GTBox 会自动挑一个中文字体");
            Console.WriteLine("  TMP fallback：--tmp-cjk-font auto（默认）在 Windows Fonts 找 Noto/Source Han Regular；none 关闭；也可给用户自备 .ttf/.otf 的绝对路径（只写路径，不复制字体）");
            Console.WriteLine();
        Console.WriteLine("  装什么：BepInEx（注入框架）+ XUnity.AutoTranslator（运行时替换文本）");
        Console.WriteLine("  第三方 dll 不在 GTBox 内分发：默认从官方 Release 下载，或 --from 指定本地目录");
        Console.WriteLine("  从官方源下载的 zip 会校验 SHA-256；不匹配则拒绝解压安装（按已有备份自动回滚）");
        Console.WriteLine("  安装后会自动写好 AutoTranslatorConfig.ini（Endpoint=CustomTranslate，指向 xunity-serve）");
            return 1;
        }

        if (Directory.Exists(path))
        {
            var exes = GTBox.Core.Engines.EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); return 1; }
            path = GTBox.Core.Engines.EngineDetector.Detect(exes[0]).RootDir;
        }
        if (!Directory.Exists(path)) { Console.WriteLine("找不到游戏目录：" + path); return 1; }

        var force = o.ContainsKey("force");
        var port = int.TryParse(o.GetValueOrDefault("port", "8731"), out var pt) && pt > 0 && pt < 65536 ? pt : 8731;
        var fromDir = o.GetValueOrDefault("from");

        // 判断 Unity 构建类型：Mono 用 BepInEx 5；IL2CPP 需要 BepInEx 6（BE），不在自动安装范围
        var il2cpp = File.Exists(Path.Combine(path, "GameAssembly.dll"));
        var mono = Directory.Exists(Path.Combine(path, "MonoBleedingEdge"))
                   || Directory.EnumerateDirectories(path, "*_Data", SearchOption.TopDirectoryOnly)
                       .Any(d => Directory.Exists(Path.Combine(d, "Managed")));
        Console.WriteLine($"游戏：{path}");
        Console.WriteLine($"构建：{(il2cpp ? "IL2CPP" : mono ? "Mono" : "未知")}");

        // IL2CPP 是否允许自动装：设置页的开关（默认关）。命令行 --il2cpp-auto / --no-il2cpp-auto 可临时覆盖。
        var allowIl2Cpp = o.ContainsKey("il2cpp-auto")
                           || (!o.ContainsKey("no-il2cpp-auto") && SettingsStore.Load().AllowIl2CppAutoInstall);

        if (il2cpp && !allowIl2Cpp)
        {
            Console.WriteLine();
            Console.WriteLine("IL2CPP 构建需要 BepInEx 6（Unity.IL2CPP）——GTBox 的「IL2CPP 自动安装」开关是**关闭**的。");
            Console.WriteLine("两种做法：");
            Console.WriteLine("  A) 在 GTBox 设置里打开「允许自动安装 IL2CPP 修改器」（或本次加 --il2cpp-auto），重跑本命令；");
            Console.WriteLine("  B) 手动装：");
            Console.WriteLine("     1) 下载 BepInEx 6 的 BepInEx-Unity.IL2CPP-win-x64-*.zip 解压到游戏根目录");
            Console.WriteLine("     2) 下载 XUnity.AutoTranslator-BepInEx-IL2CPP-*.zip 解压到游戏根目录");
            Console.WriteLine("     3) 回来跑：xunity --install --game \"" + path + "\" --force  （只补配置）");
            return 3;
        }

        var ok = true;
        var installedBepThisRun = false;
        // T4-B（Round129）：安装前事务备份（只在游戏文件夹内 _gtbox_backup\xunity-<时间戳>），失败自动回滚；可用 --no-backup 跳过。
        var noBackup = o.ContainsKey("no-backup");
        var backupDir = "";
        if (!noBackup)
        {
            if (XUnityTransaction.CreateBackup(path, out backupDir, out var bkErr) is null)
            {
                Console.WriteLine("安装前备份失败：" + bkErr + "；为安全未做任何写入。可加 --no-backup 显式跳过备份（不推荐）。");
                return 2;
            }
            Console.WriteLine("  备份：已把将变更项（winhttp.dll / version.dll / doorstop_config.ini / .doorstop_version / BepInEx）备份到游戏文件夹内：" + backupDir);
        }
        else Console.WriteLine("  --no-backup：跳过安装前备份（失败将无法自动回滚）");
        var pluginsDir = Path.Combine(path, "BepInEx", "plugins");
        var hadXUnityBefore = Directory.Exists(pluginsDir) &&
                             Directory.EnumerateFiles(pluginsDir, "*XUnity*", SearchOption.AllDirectories).Any();

        // ① BepInEx
        var hasDoorstop = File.Exists(Path.Combine(path, "winhttp.dll")) || File.Exists(Path.Combine(path, "version.dll"));
        var hasBep = Directory.Exists(Path.Combine(path, "BepInEx"));
        if (!hasBep || !hasDoorstop || force)
        {
            if (!string.IsNullOrWhiteSpace(fromDir) && Directory.Exists(Path.Combine(fromDir, "BepInEx")))
            {
                ok &= CopyBepInExFrom(fromDir, path);
                if (ok) installedBepThisRun = true;
            }
            else
            {
                ok &= InstallZip(il2cpp ? BepInEx6Il2CppUrl : BepInEx5Url, path, il2cpp ? "BepInEx 6 (IL2CPP)" : "BepInEx 5");
                if (ok) installedBepThisRun = true;
            }
        }
        else
        {
            Console.WriteLine("  BepInEx：已装，跳过（--force 可重装）");
        }

        // ② XUnity.AutoTranslator
        var plugins = Path.Combine(path, "BepInEx", "plugins");
        var hasXUnity = Directory.Exists(plugins) &&
                        Directory.EnumerateFiles(plugins, "*XUnity*", SearchOption.AllDirectories).Any();
        if (!hasXUnity || force)
        {
            if (!string.IsNullOrWhiteSpace(fromDir) &&
                Directory.Exists(Path.Combine(fromDir, "BepInEx", "plugins", "XUnity.AutoTranslator")))
            {
                ok &= CopyDir(Path.Combine(fromDir, "BepInEx", "plugins"), Path.Combine(path, "BepInEx", "plugins"));
            }
            else
            {
                ok &= InstallZip(il2cpp ? XUnityIl2CppUrl : XUnityBepInExUrl, path,
                    il2cpp ? "XUnity (IL2CPP)" : "XUnity.AutoTranslator");
            }
            if (ok)
                Console.WriteLine("  XUnity：" + DescribeXUnityInstall(hadXUnityBefore, installedBepThisRun, force));
        }
        else
        {
            // 离线 --from 的 BepInEx 目录自带 plugins\XUnity.AutoTranslator 时，CopyBepInExFrom 已把它带进来了；
            // 这不是“以前就装过、这次跳过”，而是本次刚随 BepInEx 复制安装完成。
            Console.WriteLine("  XUnity：" + (installedBepThisRun && !hadXUnityBefore
                ? DescribeXUnityInstall(false, true, false)
                : "已装，跳过（--force 可重装）"));
        }

        if (!ok)
        {
            Console.WriteLine();
            Console.WriteLine("安装没完全成功。可以用 --from 指向本地已有的 BepInEx 目录离线安装：");
            Console.WriteLine("  xunity --install --game \"" + path + "\" --from <含 BepInEx\\ 的目录> --force");
            if (!string.IsNullOrEmpty(backupDir))
            {
                var rb = XUnityTransaction.Rollback(path, backupDir);
                Console.WriteLine((rb.ok ? "已自动回滚到安装前状态：" : "自动回滚失败：") + rb.msg);
            }
            return 2;
        }

        // ③ 中文字体（可选）：复制进游戏并写进 XUnity 配置，解决"中文显示方块"
        var fontName = o.GetValueOrDefault("font");
        if (string.IsNullOrWhiteSpace(fontName))
            fontName = SettingsStore.Load().UnityCjkFontPath;
        var fontResult = ResolveCjkFont(fontName);
        Console.WriteLine("  字体：" + fontResult.note);

        // TMP 字体（可选）：TextMeshPro 不认 OverrideFont，只认 asset bundle。
        // GTBox 不生成 bundle，只把用户提供的 bundle 复制进游戏并写路径。
        var tmpSrc = o.GetValueOrDefault("tmp-font");
        if (string.IsNullOrWhiteSpace(tmpSrc)) tmpSrc = SettingsStore.Load().UnityTmpFontPath;
        var tmpResult = CopyTmpFont(path, tmpSrc);
        if (!string.IsNullOrEmpty(tmpResult.note)) Console.WriteLine("  TMP 字体：" + tmpResult.note);

        // ③b TMP 中文字体 fallback（产品化内置 POC 插件）：只在 BepInEx+XUnity 就绪后部署。
        // 只写插件 DLL 与 font-path.txt（字体绝对路径），不复制字体；IL2CPP 分支返回 Unsupported 不写盘。
        var tmpCjk = XUnityTmpCjkFont.Deploy(path, o.GetValueOrDefault("tmp-cjk-font"), il2cpp);
        Console.WriteLine("  " + tmpCjk.Message);
        if (!string.IsNullOrWhiteSpace(tmpCjk.Warning)) Console.WriteLine("  ⚠ " + tmpCjk.Warning);

        // ④ 写配置
        var cfgPath = Path.Combine(path, "BepInEx", "config", "AutoTranslatorConfig.ini");
        var cfgResult = WriteConfig(cfgPath, port, force, fontResult.family, tmpResult.relative);
        Console.WriteLine("  配置：" + cfgResult);

        // 显式字体不可用或插件写入失败 = 本次安装未完整完成（退出码 2，沿用“部分文件未成功”的语义）。
        // auto 没找到字体只是提示，不算失败；none 主动关闭也不算失败。
        if (tmpCjk.State is XUnityTmpCjkFontState.Invalid or XUnityTmpCjkFontState.Failed)
        {
            Console.WriteLine();
            Console.WriteLine("安装未完全成功：BepInEx + XUnity 已处理，但 TMP 中文字体 fallback 未部署（原因见上方）。");
            Console.WriteLine("  修正后可用 --tmp-cjk-font <字体绝对路径|auto|none> 重跑本命令；不需要该功能可加 --tmp-cjk-font none。");
            if (!string.IsNullOrEmpty(backupDir))
            {
                var rb = XUnityTransaction.Rollback(path, backupDir);
                Console.WriteLine((rb.ok ? "已自动回滚到安装前状态：" : "自动回滚失败：") + rb.msg);
            }
            return 2;
        }

        Console.WriteLine();
        Console.WriteLine("安装完成。接下来：");
        Console.WriteLine($"  1) 先抽文本并翻译：extract → translate（也可以先只翻一部分做试跑）");
        Console.WriteLine($"  2) 起后端：GTBox.exe --cli xunity-serve --game \"{path}\" --port {port}");
        Console.WriteLine("  3) 从 GTBox 启动游戏（或直接双击），画面就会显示中文");
        Console.WriteLine("  回滚/卸载：xunity --rollback --game \"" + path + "\"（回滚最近一次备份）；xunity --uninstall --game \"" + path + "\"；健康检查：xunity --health --game \"" + path + "\"");
        if (!string.IsNullOrEmpty(backupDir))
            Console.WriteLine("  本次安装备份（游戏文件夹内）：" + backupDir + "（可 --rollback --game <游戏> --backup <目录> 精确回滚）");
        return 0;
    }

    // ───────── T4-B（Round129）：事务回滚 / 卸载 / 健康检查 ─────────
    /// <summary>
    /// T4-C（Round131）：一键准备——事务化安装/配置（失败自动回滚）→ 导出项目译文到 BepInEx\Translation → 健康检查摘要。
    /// 不启动游戏、不起长驻后端（启动仍由 GTBox 运行该游戏/或手动启动 + xunity-serve 完成）。
    /// </summary>
    public static int RunPrepare(string[] args)
    {
        var root = ResolveGameRoot(args, out var exit); if (root is null) return exit;
        try
        {
            var exes = GTBox.Core.Engines.EngineDetector.FindCandidateExes(root);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + root); return 1; }
            var det = GTBox.Core.Engines.EngineDetector.Detect(exes[0]);
            if (!string.Equals(det.EngineId, "unity", StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"“一键准备”仅支持 Unity 游戏（识别为 {det.EngineName}/{det.EngineId}）；其它引擎请用对应方式。");
                return 1;
            }
        }
        catch (Exception ex) { Console.WriteLine("识别引擎失败：" + ex.Message); return 1; }

        Console.WriteLine("== ① 安装/配置（事务化，失败自动回滚） ==");
        var rc = Run(args);
        if (rc != 0) { Console.WriteLine("准备中止：安装步骤失败（exit " + rc + "），已按备份回滚（如已备份）。"); return rc; }

        Console.WriteLine();
        Console.WriteLine("== ② 导出译文到游戏 BepInEx\\Translation ==");
        var expArgs = new[] { "--game", root, "--export", "auto" };
        var expExit = XUnityCommand.Run(expArgs);
        if (expExit != 0) Console.WriteLine("提示：导出未完成（exit " + expExit + "）；请先 extract/translate（或导入译文）后重跑 --prepare。");

        Console.WriteLine();
        Console.WriteLine("== ③ 健康检查 ==");
        var h = RunHealth(args);
        Console.WriteLine(h == 0
            ? "一键准备完成：组件齐全、" + (expExit == 0 ? "译文已导出。" : "暂无译文（请先翻译后重跑）。") + "接下来用 GTBox 运行该游戏（或手动启动 + xunity-serve 后端）。"
            : "一键准备结束但健康检查未通过（见上）。");
        return h;
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }
        return o;
    }

    private static string? ResolveGameRoot(string[] args, out int exit)
    {
        exit = 0;
        var o = ParseOptions(args);
        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path)) { Console.WriteLine("需要 --game <游戏目录>"); exit = 1; return null; }
        if (Directory.Exists(path))
        {
            var exes = GTBox.Core.Engines.EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); exit = 1; return null; }
            path = GTBox.Core.Engines.EngineDetector.Detect(exes[0]).RootDir;
        }
        if (!Directory.Exists(path)) { Console.WriteLine("找不到游戏目录：" + path); exit = 1; return null; }
        return path;
    }

    /// <summary>xunity --rollback --game <目录> [--backup latest|<备份目录>]：恢复安装前状态（只接受该游戏目录 _gtbox_backup 下的备份）。</summary>
    public static int RunRollback(string[] args)
    {
        var root = ResolveGameRoot(args, out var exit); if (root is null) return exit;
        var o = ParseOptions(args);
        var b = o.GetValueOrDefault("backup");
        var bdir = string.IsNullOrWhiteSpace(b) || b.Equals("latest", StringComparison.OrdinalIgnoreCase)
            ? XUnityTransaction.FindLatestBackup(root) : b;
        if (bdir is null) { Console.WriteLine("没有找到安装备份（_gtbox_backup/xunity-*）：" + root); return 3; }
        var (ok, msg) = XUnityTransaction.Rollback(root, bdir);
        Console.WriteLine(msg);
        return ok ? 0 : 2;
    }

    /// <summary>xunity --uninstall --game <目录>：有安装备份则回滚到安装前；无备份则删除安装项（winhttp/version/doorstop_config/.doorstop_version/BepInEx）。</summary>
    public static int RunUninstall(string[] args)
    {
        var root = ResolveGameRoot(args, out var exit); if (root is null) return exit;
        var latest = XUnityTransaction.FindLatestBackup(root);
        if (latest is not null)
        {
            Console.WriteLine("找到安装备份，执行回滚：" + latest);
            var (ok, msg) = XUnityTransaction.Rollback(root, latest);
            Console.WriteLine(msg);
            return ok ? 0 : 2;
        }
        var (ok2, msg2) = XUnityTransaction.RemoveInstalled(root);
        Console.WriteLine(msg2 + "（未找到备份，按安装项删除）");
        return ok2 ? 0 : 2;
    }

    /// <summary>xunity --health --game <目录>：只读健康检查（Mono/IL2CPP、Doorstop 代理与 target、BepInEx.dll 版本、XUnity 插件、TMP fallback、最近安装备份）。</summary>
    public static int RunHealth(string[] args)
    {
        var root = ResolveGameRoot(args, out var exit); if (root is null) return exit;
        var il2cpp = File.Exists(Path.Combine(root, "GameAssembly.dll"));
        var mono = Directory.Exists(Path.Combine(root, "MonoBleedingEdge"))
                   || Directory.EnumerateDirectories(root, "*_Data", SearchOption.TopDirectoryOnly)
                       .Any(d => Directory.Exists(Path.Combine(d, "Managed")));
        Console.WriteLine("Unity 健康检查：" + root);
        Console.WriteLine("  构建：" + (il2cpp ? "IL2CPP" : mono ? "Mono" : "未知") + (il2cpp && mono ? "（同时检测到 Mono 目录）" : ""));
        var door = new[] { "winhttp.dll", "version.dll" }.Select(n => Path.Combine(root, n)).FirstOrDefault(File.Exists);
        Console.WriteLine("  ① Doorstop 代理：" + (door is null ? "未找到 winhttp.dll/version.dll" : Path.GetFileName(door) + "（存在）"));
        var cfg = Path.Combine(root, "doorstop_config.ini");
        if (File.Exists(cfg))
        {
            var lines = File.ReadAllLines(cfg);
            var target = lines.FirstOrDefault(l => l.TrimStart().StartsWith("target_assembly", StringComparison.OrdinalIgnoreCase))?.Split('=', 2).ElementAtOrDefault(1)?.Trim() ?? "";
            var enabled = lines.FirstOrDefault(l => l.TrimStart().StartsWith("enabled", StringComparison.OrdinalIgnoreCase))?.Contains("true", StringComparison.OrdinalIgnoreCase) == true;
            var targetFile = Path.Combine(root, target.Replace('/', Path.DirectorySeparatorChar));
            Console.WriteLine($"     doorstop_config.ini：enabled={enabled}，target_assembly={target}，目标存在={(string.IsNullOrEmpty(target) ? false : File.Exists(targetFile))}");
        }
        else Console.WriteLine("     doorstop_config.ini：不存在");
        var bepDll = Path.Combine(root, "BepInEx", "core", "BepInEx.dll");
        var ver = "";
        try { if (File.Exists(bepDll)) ver = System.Diagnostics.FileVersionInfo.GetVersionInfo(bepDll).FileVersion ?? ""; } catch { }
        Console.WriteLine("  ② BepInEx.dll：" + (File.Exists(bepDll) ? "存在（版本 " + ver + "）" : "缺失"));
        var plugins = Path.Combine(root, "BepInEx", "plugins");
        var xunity = Directory.Exists(plugins)
            ? Directory.EnumerateFiles(plugins, "XUnity.AutoTranslator.Plugin.*.dll", SearchOption.AllDirectories).ToList()
            : new List<string>();
        Console.WriteLine("  ③ XUnity 插件：" + (xunity.Count > 0 ? string.Join(" / ", xunity.Select(Path.GetFileName)) : "未找到"));
        Console.WriteLine("     " + GTBox.Core.Engines.XUnityTmpCjkFont.DescribeStatus(root, il2cpp));
        var latest = XUnityTransaction.FindLatestBackup(root);
        Console.WriteLine("  ④ 安装备份：" + (latest is null ? "无（_gtbox_backup/xunity-* 不存在）" : latest + "（可 xunity --rollback --game <目录> 回滚）"));
        var healthy = door is not null && File.Exists(bepDll) && xunity.Count > 0;
        Console.WriteLine("  体检结果：" + (healthy ? "基础组件齐全" : "缺少基础组件（可用 xunity --check / xunity --install 处理）"));
        return healthy ? 0 : 3;
    }

    /// <summary>
    /// 首次 xunity --install 的真实情况说明。离线 --from 的 BepInEx 目录常自带 plugins\XUnity.AutoTranslator，
    /// CopyBepInExFrom 已把它带进游戏；随后检查 hasXUnity=true 不能再说“已装，跳过”（那是本次刚装好的）。
    /// </summary>
    internal static string DescribeXUnityInstall(bool hadXUnityBefore, bool installedBepInExThisRun, bool force)
    {
        if (hadXUnityBefore) return "已按 --force 重新安装/复制";
        if (installedBepInExThisRun) return "已随 BepInEx 一并复制安装完成";
        return "已安装完成";
    }

    /// <summary>
    /// 选一个系统里已装的**中文字体族名**写进 XUnity 的 OverrideFont。
    /// 为什么不是复制字体文件：实测 XUnity 会报
    /// "The specified override font is not available. Available fonts: Arial, ..."，
    /// 它只认系统字体族名（Unity 的 Font.CreateDynamicFontFromOSFont 也走系统字体）。
    /// </summary>
    private static (string? family, string note) ResolveCjkFont(string? prefer)
    {
        // 常见中文字体族（按显示效果排序）
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(prefer))
        {
            // 允许直接写族名，或给字体文件名（msyh.ttc → Microsoft YaHei）
            var p = prefer.Trim();
            if (p.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
            {
                var fn = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                if (fn.StartsWith("msyh")) candidates.Add("Microsoft YaHei");
                else if (fn.StartsWith("simhei")) candidates.Add("SimHei");
                else if (fn.StartsWith("simsun")) candidates.Add("SimSun");
                else if (fn.Contains("noto")) candidates.Add("Noto Sans SC");
                else if (fn.StartsWith("dengxian")) candidates.Add("DengXian");
            }
            else candidates.Add(p);
        }
        candidates.AddRange(new[] { "Microsoft YaHei", "SimHei", "SimSun", "DengXian", "Noto Sans SC", "Microsoft JhengHei" });

        var installed = InstalledFontFamilies();
        foreach (var name in candidates)
        {
            if (installed.Any(x => x.Equals(name, StringComparison.OrdinalIgnoreCase)))
                return (name, "使用系统字体族 " + name + "（OverrideFont/FallbackFont）");
        }
        return (null, "系统里没找到可用的中文字体族（中文可能显示方块）；可安装 Noto Sans SC / 微软雅黑后再试");
    }

    /// <summary>读注册表里的已装字体族（不引 System.Drawing 的重依赖）。</summary>
    private static HashSet<string> InstalledFontFamilies()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts");
            if (key is not null)
            {
                foreach (var valueName in key.GetValueNames())
                {
                    // 形如 "Microsoft YaHei & Microsoft YaHei UI (TrueType)"
                    var name = valueName;
                    var paren = name.IndexOf('(');
                    if (paren > 0) name = name[..paren];
                    foreach (var part in name.Split('&'))
                    {
                        var t = part.Trim();
                        if (t.Length > 0) set.Add(t);
                    }
                }
            }
        }
        catch { }
        // 常见别名：注册表里可能写 "Microsoft YaHei & Microsoft YaHei UI"
        return set;
    }

    /// <summary>
    /// 复制用户提供的 TMP 字体 bundle（XUnity 只认 asset bundle，不认 ttf）。
    /// 返回相对游戏根目录的路径，写进 OverrideFontTextMeshPro。
    /// </summary>
    private static (string? relative, string note) CopyTmpFont(string gameRoot, string? bundlePath)
    {
        if (string.IsNullOrWhiteSpace(bundlePath)) return (null, "");
        if (!File.Exists(bundlePath)) return (null, "指定的 bundle 不存在：" + bundlePath);
        try
        {
            var dir = Path.Combine(gameRoot, "BepInEx", "fonts");
            Directory.CreateDirectory(dir);
            var name = Path.GetFileName(bundlePath);
            File.Copy(bundlePath, Path.Combine(dir, name), true);
            var relative = "BepInEx/fonts/" + name;
            return (relative, $"已复制 {name} → BepInEx/fonts/，写入 OverrideFontTextMeshPro={relative}");
        }
        catch (Exception ex)
        {
            return (null, "复制失败：" + ex.Message);
        }
    }

    /// <summary>把本地已有的 BepInEx 目录（含 winhttp.dll / doorstop_config.ini）拷进去。</summary>
    private static bool CopyBepInExFrom(string src, string gameRoot)
    {
        var n = 0;
        foreach (var f in new[] { "winhttp.dll", "doorstop_config.ini", ".doorstop_version" })
        {
            var s = Path.Combine(src, f);
            if (File.Exists(s)) { File.Copy(s, Path.Combine(gameRoot, f), true); n++; }
        }
        if (Directory.Exists(Path.Combine(src, "BepInEx")))
        {
            CopyDir(Path.Combine(src, "BepInEx"), Path.Combine(gameRoot, "BepInEx"));
            n++;
        }
        Console.WriteLine($"  BepInEx：从本地复制 {n} 项（{src}）");
        return Directory.Exists(Path.Combine(gameRoot, "BepInEx"));
    }

    /// <summary>下载 zip 并解到游戏根目录（zip 里通常就是 BepInEx/ + winhttp.dll）。</summary>
    private static bool InstallZip(string url, string gameRoot, string label)
    {
        // 不用 Path.GetTempPath()：本机沙箱/权限会挡住 %TEMP%（Access denied），
        // 统一放 GTBox 自己的 data	mp 下，可写且好清理。
        var tmpRoot = Path.Combine(AppPaths.DataDir, "tmp");
        Directory.CreateDirectory(tmpRoot);
        var tmpDir = Path.Combine(tmpRoot, "xunity-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(tmpDir);
            var zip = Path.Combine(tmpDir, "pkg.zip");
            Console.WriteLine($"  {label}：下载中… {url}");
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("GTBox");
                using var resp = http.GetAsync(url).GetAwaiter().GetResult();
                if (!resp.IsSuccessStatusCode)
                {
                    Console.WriteLine($"  {label}：下载失败 HTTP {(int)resp.StatusCode}");
                    return false;
                }
                using var fs = File.Create(zip);
                resp.Content.CopyToAsync(fs).GetAwaiter().GetResult();
            }
            var size = new FileInfo(zip).Length;
            var expectedHash = ExpectedSha256For(url);
            if (expectedHash is not null)
            {
                if (!VerifySha256(zip, expectedHash, out var actualHash, out var hashError))
                {
                    Console.WriteLine($"  {label}：SHA-256 校验失败：{hashError}；已拒绝解压安装");
                    return false;
                }
                Console.WriteLine($"  {label}：SHA-256 校验通过（{actualHash}；{size / 1024.0:0} KB）");
            }
            else Console.WriteLine($"  {label}：该下载源未配置 SHA-256，跳过校验（{size / 1024.0:0} KB）");
            var unpack = Path.Combine(tmpDir, "x");
            ZipFile.ExtractToDirectory(zip, unpack, overwriteFiles: true);
            // zip 顶层若只有一个文件夹，就把里面的内容当根
            // zip 通常直接是 BepInEx/ + winhttp.dll；有的包多套一层（如 GameName/BepInEx/...）。
            // 注意别把 BepInEx 自己当"包装层"下沉——那会把 core/plugins 装到游戏根目录。
            var top = Directory.GetFileSystemEntries(unpack);
            var rootSrc = unpack;
            if (top.Length == 1 && Directory.Exists(top[0]) &&
                !Path.GetFileName(top[0]).Equals("BepInEx", StringComparison.OrdinalIgnoreCase))
                rootSrc = top[0];
            var looksRight = File.Exists(Path.Combine(rootSrc, "winhttp.dll"))
                             || Directory.Exists(Path.Combine(rootSrc, "BepInEx"));
            if (!looksRight)
            {
                // 再往下找一层
                foreach (var d in Directory.GetDirectories(rootSrc))
                {
                    if (File.Exists(Path.Combine(d, "winhttp.dll")) || Directory.Exists(Path.Combine(d, "BepInEx")))
                    { rootSrc = d; break; }
                }
            }
            CopyDir(rootSrc, gameRoot);
            Console.WriteLine($"  {label}：安装完成（{size / 1024.0:0} KB）");
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"  {label}：安装失败 {ex.GetType().Name}：{ex.Message}");
            return false;
        }
        finally
        {
            try { Directory.Delete(tmpDir, true); } catch { }
        }
    }

    private static bool CopyDir(string src, string dst)
    {
        try
        {
            foreach (var dir in Directory.GetDirectories(src, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(dst, Path.GetRelativePath(src, dir)));
            foreach (var file in Directory.GetFiles(src, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(dst, Path.GetRelativePath(src, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, true);
            }
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine("    复制失败：" + ex.Message);
            return false;
        }
    }

/// <summary>写 AutoTranslator 配置：Endpoint=CustomTranslate、Language=zh、Url 指向 xunity-serve。</summary>
    private static string WriteConfig(string cfgPath, int port, bool force, string? fontFile, string? tmpFont)
    {
        try
        {
            if (!File.Exists(cfgPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(cfgPath)!);
                // 没有就写一份最小可用配置（BepInEx 首次运行后也会自己生成完整版）
                // 用官方端点名 CustomTranslate（不是旧文档误写的 Custom）：实测 XUnity 5.6.1
                // 只有 Endpoint=CustomTranslate 才会读取 [Custom] Url 并请求 GTBox 本地后端；
                // GoogleTranslateCompat 是 XUnity 自带的在线 Google 端点，不会走本地服务。
                var minimal = string.Join("\r\n", new[]
                {
                    "[Service]",
                    "Endpoint=CustomTranslate",
                    "FallbackEndpoint=",
                    "",
                    "[General]",
                    "Language=zh",
                    "FromLanguage=en",
                    "",
                    "[Google]",
                    "ServiceUrl=http://127.0.0.1:" + port + "/",
                    "",
                    "[Custom]",
                    "Url=http://127.0.0.1:" + port + "/",
                    "",
                    "[Behaviour]",
                    "OverrideFont=" + (fontFile ?? ""),
                    "FallbackFont=" + (fontFile ?? ""),
                    "OverrideFontTextMeshPro=" + (tmpFont ?? ""),
                    "FallbackFontTextMeshPro=" + (tmpFont ?? ""),
                    ""
                });
                File.WriteAllText(cfgPath, minimal, new System.Text.UTF8Encoding(false));
                return "已新建 " + cfgPath;
            }

            var lines = File.ReadAllLines(cfgPath).ToList();
            var section = "";
            var setUrl = false;
            for (var i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                if (line.StartsWith('[') && line.EndsWith(']')) { section = line[1..^1].Trim(); continue; }
                var t = line.TrimStart();
                if (t.StartsWith("Endpoint=") && section.Equals("Service", StringComparison.OrdinalIgnoreCase))
                lines[i] = "Endpoint=CustomTranslate";
                else if (t.StartsWith("Language=") && section.Equals("General", StringComparison.OrdinalIgnoreCase))
                    lines[i] = "Language=zh";
                else if (t.StartsWith("FromLanguage=") && section.Equals("General", StringComparison.OrdinalIgnoreCase))
                    lines[i] = "FromLanguage=en";
                else if (t.StartsWith("ServiceUrl=") && section.Equals("Google", StringComparison.OrdinalIgnoreCase))
                {
                    lines[i] = "ServiceUrl=http://127.0.0.1:" + port + "/";
                    setUrl = true;
                }
                else if (t.StartsWith("Url=") && section.Equals("Custom", StringComparison.OrdinalIgnoreCase))
                    lines[i] = "Url=http://127.0.0.1:" + port + "/";
                else if (t.StartsWith("OverrideFont=") && section.Equals("Behaviour", StringComparison.OrdinalIgnoreCase))
                    lines[i] = "OverrideFont=" + (fontFile ?? "");
                else if (t.StartsWith("FallbackFont=") && section.Equals("Behaviour", StringComparison.OrdinalIgnoreCase))
                    lines[i] = "FallbackFont=" + (fontFile ?? "");
                else if (t.StartsWith("OverrideFontTextMeshPro=") && section.Equals("Behaviour", StringComparison.OrdinalIgnoreCase))
                    lines[i] = "OverrideFontTextMeshPro=" + (tmpFont ?? "");
                else if (t.StartsWith("FallbackFontTextMeshPro=") && section.Equals("Behaviour", StringComparison.OrdinalIgnoreCase))
                    lines[i] = "FallbackFontTextMeshPro=" + (tmpFont ?? "");
            }
            if (!setUrl)
            {
                var gi = lines.FindIndex(l => l.Trim().Equals("[Google]", StringComparison.OrdinalIgnoreCase));
                if (gi >= 0) lines.Insert(gi + 1, "ServiceUrl=http://127.0.0.1:" + port + "/");
            }
            File.WriteAllLines(cfgPath, lines, new System.Text.UTF8Encoding(false));
            return "已更新 " + cfgPath;
        }
        catch (Exception ex)
        {
            return "写入失败：" + ex.Message;
        }
    }
}
