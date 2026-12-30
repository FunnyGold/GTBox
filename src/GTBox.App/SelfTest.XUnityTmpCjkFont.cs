using System.IO;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Engines;

namespace GTBox.App;

/// <summary>
/// XUnity 安装器的 TMP 中文字体 fallback 部署自测（纯文件/资源提取/路径解析，不启动游戏）。
/// 只操作 selftest 工作目录下的临时 game/fonts，不写仓库、不复制字体进游戏。
/// </summary>
public static partial class SelfTest
{
    private static void TestXUnityTmpCjkFont(string root)
    {
        const string pocSha256 = "9EEF8CF876AE6F83B6A8F0997ED2E9FAB0D1B8742E28411C3FED048A037FC3D8";
        const string dllName = XUnityTmpCjkFont.PluginDllName;
        const string cfgName = XUnityTmpCjkFont.ConfigFileName;
        var work = Path.Combine(root, "XUnityTmpCjkFont");
        var oldEnv = Environment.GetEnvironmentVariable(XUnityTmpCjkFont.EnvironmentVariable);

        static string MakeFont(string dir, string name, int bytes)
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, name);
            var data = new byte[bytes];
            for (var i = 0; i < data.Length; i++) data[i] = (byte)((i * 31 + 7) & 0xFF);
            File.WriteAllBytes(path, data);
            return path;
        }

        static string? FindToolPocDll()
        {
            DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory);
            for (var i = 0; i < 10 && dir is not null; i++, dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, "tools", "compat-new-unity-xunity", "tmp-font-poc", dllName);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        static bool SameBytes(byte[] a, byte[] b)
            => a.Length == b.Length && a.AsSpan().SequenceEqual(b);

        try
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
            Directory.CreateDirectory(work);
            Environment.SetEnvironmentVariable(XUnityTmpCjkFont.EnvironmentVariable, null);

            // ① 嵌入资源：长度/SHA 必须与仓库内已编译 POC DLL 一致（不重新编译、不改 POC）。
            var embedded = XUnityTmpCjkFont.ReadEmbeddedPlugin();
            var toolDll = FindToolPocDll();
            var toolBytes = toolDll is null ? Array.Empty<byte>() : File.ReadAllBytes(toolDll);
            var embeddedSha = Convert.ToHexString(SHA256.HashData(embedded));
            // 安装版（Release 发布目录）不带 tools/ 源码工具；此时以内嵌资源的固定长度/SHA 为准，
            // 只有在仓库/开发树能定位工具 POC DLL 时才额外要求逐字节一致。
            var expectedBytes = toolDll is not null ? toolBytes : embedded;
            Check("TMP fallback：内嵌 DLL 长度/SHA256 与工具 POC DLL 一致",
                embedded.Length == 15360 && embeddedSha == pocSha256 &&
                (toolDll is null || (toolBytes.Length == embedded.Length && SameBytes(embedded, toolBytes))),
                $"embedded={embedded.Length} tool={(toolDll is null ? "absent(installed)" : toolBytes.Length.ToString())} sha={embeddedSha}");

            // 准备 fake 字体（仅 selftest 临时目录；POC 不运行，安装器只校验路径/扩展/大小并写路径）。
            var fontsDir = Path.Combine(work, "fonts");
            var noto = MakeFont(fontsDir, "NotoSansCJK-Regular.otf", 20 * 1024);
            _ = MakeFont(fontsDir, "SourceHanSansCN-Regular.otf", 24 * 1024);
            _ = MakeFont(fontsDir, "NotoSansSC-Regular.otf", 22 * 1024);
            var envFont = MakeFont(Path.Combine(work, "envfonts"), "UserRegular.otf", 32 * 1024);
            var explicitFont = MakeFont(Path.Combine(work, "usefonts"), "MyChinese-Regular.ttf", 48 * 1024);

            var game = Path.Combine(work, "game-auto");
            Directory.CreateDirectory(Path.Combine(game, "BepInEx", "plugins"));
            var pluginDir = XUnityTmpCjkFont.PluginDirectory(game);
            var dllPath = XUnityTmpCjkFont.PluginDllPath(game);
            var cfgPath = XUnityTmpCjkFont.FontConfigPath(game);

            // ② 未给选项 = auto：按序首选 Windows Fonts 里的 Noto；只写 DLL + font-path.txt，不复制字体。
            var rAuto = XUnityTmpCjkFont.Deploy(game, null, false, fontsDir);
            var written = File.Exists(dllPath) ? File.ReadAllBytes(dllPath) : Array.Empty<byte>();
            var cfgBytes = File.Exists(cfgPath) ? File.ReadAllBytes(cfgPath) : Array.Empty<byte>();
            var cfgText = Encoding.UTF8.GetString(cfgBytes);
            var noBom = !(cfgBytes.Length >= 3 && cfgBytes[0] == 0xEF && cfgBytes[1] == 0xBB && cfgBytes[2] == 0xBF);
            Check("TMP fallback auto：默认首选 Noto 并输出已部署文案",
                rAuto.Deployed && rAuto.State == XUnityTmpCjkFontState.Deployed && rAuto.FontPath == noto &&
                rAuto.Message.StartsWith("TMP中文字体fallback：已部署（字体 NotoSansCJK-Regular.otf；") &&
                rAuto.Message.Contains("fail-open"),
                rAuto.Message);
            Check("TMP fallback auto：提取的 DLL 字节/SHA 与工具一致",
                SameBytes(written, expectedBytes) && Convert.ToHexString(SHA256.HashData(written)) == pocSha256,
                $"len={written.Length} sha={Convert.ToHexString(SHA256.HashData(written))}");
            Check("TMP fallback auto：font-path.txt 为 UTF-8 无 BOM 的字体绝对路径，字体未复制进游戏",
                noBom && cfgText == noto + "\n" &&
                !Directory.EnumerateFiles(game, "*.otf", SearchOption.AllDirectories).Any() &&
                !Directory.EnumerateFiles(game, "*.ttf", SearchOption.AllDirectories).Any() &&
                File.Exists(noto) && rAuto.Warning is null,
                $"cfg={cfgText.Trim()} bom={!noBom}");
            Check("TMP fallback 状态文案：--check 可只读看到已部署字体",
                XUnityTmpCjkFont.DescribeStatus(game) ==
                "TMP中文字体fallback：已部署（字体 NotoSansCJK-Regular.otf；仅Unity/TMP兼容版本生效，失败fail-open不崩）",
                XUnityTmpCjkFont.DescribeStatus(game));

            // ③ auto 下有效环境变量优先于系统候选；无效环境变量被忽略并给出明确提醒。
            Environment.SetEnvironmentVariable(XUnityTmpCjkFont.EnvironmentVariable, envFont);
            var rEnv = XUnityTmpCjkFont.Deploy(game, "auto", false, fontsDir);
            Check("TMP fallback auto：GTBOX_TMP_CJK_FONT 有效值优先",
                rEnv.Deployed && rEnv.FontPath == envFont && rEnv.Warning is null &&
                File.ReadAllText(cfgPath, Encoding.UTF8) == envFont + "\n",
                rEnv.Message);

            Environment.SetEnvironmentVariable(XUnityTmpCjkFont.EnvironmentVariable, Path.Combine(work, "absent", "Missing-Regular.otf"));
            var rInvalidEnv = XUnityTmpCjkFont.Deploy(game, "auto", false, fontsDir);
            Check("TMP fallback auto：无效环境变量被忽略并警告，回退到系统候选",
                rInvalidEnv.Deployed && rInvalidEnv.FontPath == noto &&
                !string.IsNullOrWhiteSpace(rInvalidEnv.Warning) &&
                rInvalidEnv.Warning!.Contains("GTBOX_TMP_CJK_FONT") &&
                File.ReadAllText(cfgPath, Encoding.UTF8) == noto + "\n",
                rInvalidEnv.Warning ?? "(无警告)");

            // ④ 显式绝对路径（.ttf）优先于环境变量，并覆盖旧配置。
            Environment.SetEnvironmentVariable(XUnityTmpCjkFont.EnvironmentVariable, envFont);
            var rExplicit = XUnityTmpCjkFont.Deploy(game, explicitFont, false, fontsDir);
            Check("TMP fallback 显式路径：接受 >16KB 的 .ttf 绝对路径并写 font-path.txt",
                rExplicit.Deployed && rExplicit.FontPath == explicitFont &&
                File.ReadAllText(cfgPath, Encoding.UTF8) == explicitFont + "\n" &&
                !Directory.EnumerateFiles(game, "*.ttf", SearchOption.AllDirectories).Any(),
                rExplicit.Message);

            // 显式非法：相对路径 / .ttc / 过小 (<16KiB) 都必须被拒绝且不覆盖原有部署。
            var ttc = MakeFont(fontsDir, "BadFont.ttc", 20 * 1024);
            var tiny = MakeFont(fontsDir, "Tiny-Regular.otf", 8 * 1024);
            var rRel = XUnityTmpCjkFont.Deploy(game, @"relative\fake.ttf", false, fontsDir);
            var rExt = XUnityTmpCjkFont.Deploy(game, ttc, false, fontsDir);
            var rTiny = XUnityTmpCjkFont.Deploy(game, tiny, false, fontsDir);
            Check("TMP fallback 显式路径校验：相对路径/.ttc/<16KiB 均拒绝并说明原因，原部署不变",
                rRel.State == XUnityTmpCjkFontState.Invalid && !rRel.Deployed && rRel.Message.Contains("绝对路径") &&
                rExt.State == XUnityTmpCjkFontState.Invalid && !rExt.Deployed && rExt.Message.Contains("扩展名") &&
                rTiny.State == XUnityTmpCjkFontState.Invalid && !rTiny.Deployed && rTiny.Message.Contains("字体大小") &&
                SameBytes(File.ReadAllBytes(dllPath), expectedBytes) &&
                File.ReadAllText(cfgPath, Encoding.UTF8) == explicitFont + "\n",
                $"{rRel.Message} | {rExt.Message} | {rTiny.Message}");

            // ⑤ auto 候选顺序：首选缺失时回退到 SourceHanSansCN；重复安装幂等；旧 DLL/配置被覆盖。
            Environment.SetEnvironmentVariable(XUnityTmpCjkFont.EnvironmentVariable, null);
            var fontsDir2 = Path.Combine(work, "fonts-sourcehan");
            var sourceHan = MakeFont(fontsDir2, "SourceHanSansCN-Regular.otf", 24 * 1024);
            var rFallback = XUnityTmpCjkFont.Deploy(game, null, false, fontsDir2);
            Check("TMP fallback auto：Noto 缺失时回退 SourceHanSansCN-Regular.otf",
                rFallback.Deployed && rFallback.FontPath == sourceHan &&
                File.ReadAllText(cfgPath, Encoding.UTF8) == sourceHan + "\n",
                rFallback.Message);

            var rAgain = XUnityTmpCjkFont.Deploy(game, null, false, fontsDir2);
            var filesAfterRepeat = Directory.GetFiles(pluginDir).Select(Path.GetFileName).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            Check("TMP fallback 重复安装幂等：内容一致不改写、无临时残留",
                rAgain.Deployed && !rAgain.Changed &&
                SameBytes(File.ReadAllBytes(dllPath), expectedBytes) &&
                File.ReadAllText(cfgPath, Encoding.UTF8) == sourceHan + "\n" &&
                filesAfterRepeat.SequenceEqual(new[] { cfgName, dllName }),
                $"changed={rAgain.Changed} files={string.Join(",", filesAfterRepeat)}");

            File.WriteAllText(dllPath, "stale-old-poc-dll", new UTF8Encoding(false));
            File.WriteAllText(cfgPath, "C:\\old\\OldFont.otf\n", new UTF8Encoding(false));
            var rOverwrite = XUnityTmpCjkFont.Deploy(game, null, false, fontsDir2);
            Check("TMP fallback 更新：旧 DLL 与旧配置都被覆盖回当前版本",
                rOverwrite.Deployed && rOverwrite.Changed &&
                SameBytes(File.ReadAllBytes(dllPath), expectedBytes) &&
                File.ReadAllText(cfgPath, Encoding.UTF8) == sourceHan + "\n",
                rOverwrite.Message);

            // ⑥ none：主动关闭；新目录不部署，已部署目录移除本工具受管文件。
            var rNone = XUnityTmpCjkFont.Deploy(game, "none", false, fontsDir2);
            Check("TMP fallback none：关闭并移除先前部署的受管 DLL/font-path.txt",
                rNone.State == XUnityTmpCjkFontState.Disabled && !rNone.Deployed &&
                rNone.Message.Contains("已关闭") && rNone.Message.Contains("不部署") &&
                !File.Exists(dllPath) && !File.Exists(cfgPath) && !Directory.Exists(pluginDir),
                rNone.Message);

            var gameNone = Path.Combine(work, "game-none");
            Directory.CreateDirectory(Path.Combine(gameNone, "BepInEx"));
            var rNoneFresh = XUnityTmpCjkFont.Deploy(gameNone, "none", false, fontsDir);
            Check("TMP fallback none：新目录不创建插件与配置",
                rNoneFresh.State == XUnityTmpCjkFontState.Disabled && !rNoneFresh.Deployed &&
                !Directory.Exists(XUnityTmpCjkFont.PluginDirectory(gameNone)) &&
                !File.Exists(XUnityTmpCjkFont.FontConfigPath(gameNone)),
                rNoneFresh.Message);

            // ⑦ IL2CPP 不部署；缺少 BepInEx 明确失败不写盘；auto 找不到字体只提示不算失败。
            var gameIl2 = Path.Combine(work, "game-il2cpp");
            Directory.CreateDirectory(Path.Combine(gameIl2, "BepInEx"));
            var rIl2 = XUnityTmpCjkFont.Deploy(gameIl2, "auto", true, fontsDir);
            Check("TMP fallback IL2CPP：跳过部署、不创建插件目录",
                rIl2.State == XUnityTmpCjkFontState.UnsupportedIl2Cpp && !rIl2.Deployed &&
                rIl2.Message.Contains("IL2CPP") &&
                !Directory.Exists(XUnityTmpCjkFont.PluginDirectory(gameIl2)),
                rIl2.Message);

            var gameNoBep = Path.Combine(work, "game-no-bep");
            Directory.CreateDirectory(gameNoBep);
            var rNoBep = XUnityTmpCjkFont.Deploy(gameNoBep, "auto", false, fontsDir);
            Check("TMP fallback 缺少 BepInEx：明确提示部署失败且不创建目录",
                rNoBep.State == XUnityTmpCjkFontState.Failed && !rNoBep.Deployed &&
                rNoBep.Message.Contains("部署失败") && rNoBep.Message.Contains("未找到 BepInEx 目录") &&
                !Directory.Exists(Path.Combine(gameNoBep, "BepInEx")),
                rNoBep.Message);

            var emptyFonts = Path.Combine(work, "fonts-empty");
            Directory.CreateDirectory(emptyFonts);
            var gameNotFound = Path.Combine(work, "game-not-found");
            Directory.CreateDirectory(Path.Combine(gameNotFound, "BepInEx", "plugins"));
            var rNotFound = XUnityTmpCjkFont.Deploy(gameNotFound, null, false, emptyFonts);
            Check("TMP fallback auto 未找到字体：只提示未找到、不部署、不视为失败（无误导文案）",
                rNotFound.State == XUnityTmpCjkFontState.NotFound && !rNotFound.Deployed &&
                rNotFound.Message.Contains("未找到") && !rNotFound.Message.StartsWith("TMP中文字体fallback：已部署") &&
                !Directory.Exists(XUnityTmpCjkFont.PluginDirectory(gameNotFound)),
                rNotFound.Message);

            // Round141：运行库兼容性——旧 Unity 2019（仅 UnityEngine.TextCoreModule.dll）不适用，应跳过部署不写插件；
            // 新 Unity（UnityEngine.TextCoreFontEngineModule.dll）→ Compatible；无 Managed（测试夹具/未知）→ Unknown 沿用旧行为。
            var oldUnity = Path.Combine(work, "old-unity");
            Directory.CreateDirectory(Path.Combine(oldUnity, "Old_Data", "Managed"));
            File.WriteAllText(Path.Combine(oldUnity, "Old_Data", "Managed", "Unity.TextMeshPro.dll"), "stub");
            File.WriteAllText(Path.Combine(oldUnity, "Old_Data", "Managed", "UnityEngine.TextCoreModule.dll"), "stub");
            Directory.CreateDirectory(Path.Combine(oldUnity, "BepInEx", "plugins"));
            var oldCompat = XUnityTmpCjkFont.CheckTmpRuntime(oldUnity, out var oldReason);
            var rOld = XUnityTmpCjkFont.Deploy(oldUnity, "auto", false, fontsDir);
            var newUnity = Path.Combine(work, "new-unity");
            Directory.CreateDirectory(Path.Combine(newUnity, "New_Data", "Managed"));
            File.WriteAllText(Path.Combine(newUnity, "New_Data", "Managed", "Unity.TextMeshPro.dll"), "stub");
            File.WriteAllText(Path.Combine(newUnity, "New_Data", "Managed", "UnityEngine.TextCoreFontEngineModule.dll"), "stub");
            var newCompat = XUnityTmpCjkFont.CheckTmpRuntime(newUnity, out _);
            var unknownUnity = Path.Combine(work, "unknown-unity");
            Directory.CreateDirectory(unknownUnity);
            var unknownCompat = XUnityTmpCjkFont.CheckTmpRuntime(unknownUnity, out _);
            Check("TMP fallback 运行库兼容性：旧版仅 TextCoreModule → Incompatible/不部署不写插件；含 TextCoreFontEngineModule → Compatible；无 Managed → Unknown",
                oldCompat == XUnityTmpRuntimeCompat.Incompatible && oldReason.Contains("TextCoreFontEngineModule") &&
                rOld.State == XUnityTmpCjkFontState.UnsupportedRuntime && !rOld.Deployed && rOld.Message.Contains("不适用") &&
                !Directory.Exists(XUnityTmpCjkFont.PluginDirectory(oldUnity)) &&
                newCompat == XUnityTmpRuntimeCompat.Compatible && unknownCompat == XUnityTmpRuntimeCompat.Unknown,
                $"old={oldCompat}/{rOld.State} new={newCompat} unknown={unknownCompat} msg={rOld.Message}");
        }
        catch (Exception ex)
        {
            Check("TMP fallback 自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Environment.SetEnvironmentVariable(XUnityTmpCjkFont.EnvironmentVariable, oldEnv); } catch { }
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
        }
    }
}
