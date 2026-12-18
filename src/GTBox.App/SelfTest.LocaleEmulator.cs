using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Launching;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>
    /// P0-1 自研日区启动（GTBox.Locale）集成自测。**不启动任何真实游戏/探针进程**，只做：
    /// 能力预检（合成 PE 头 + 真实随包 Hook 文件）、路线判定（MV/MZ/Twine 内置宿主不接受注入）、
    /// Electron 语言参数构造、MvMzInjector 失败快速返回、旧 settings.json 兼容、旧 LE 类型已删除。
    /// </summary>
    private static void TestOwnLocaleSupport()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "selftest-work", "own-locale-tests-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            // ── 1. GameEntry.RunInJapanese：默认值、属性通知、文案、JSON 往返 ──
            var plain = new GameEntry();
            Check("own-locale：RunInJapanese 默认 false", !plain.RunInJapanese, $"RunInJapanese={plain.RunInJapanese}");
            var flagged = new GameEntry { Id = "loc-1", Title = "日区测试", EngineId = "renpy" };
            var changed = new List<string>();
            flagged.PropertyChanged += (_, e) => { if (e.PropertyName is not null) changed.Add(e.PropertyName); };
            flagged.RunInJapanese = true;
            Check("own-locale：切换 RunInJapanese 发出属性通知且 LaunchLocaleText 为「日区启动」",
                changed.Contains(nameof(GameEntry.RunInJapanese)) && changed.Contains(nameof(GameEntry.LaunchLocaleText)) &&
                flagged.LaunchLocaleText == "日区启动",
                "changed=" + string.Join(",", changed));
            var flagJson = JsonSerializer.Serialize(flagged);
            var roundTrip = JsonSerializer.Deserialize<GameEntry>(flagJson);
            Check("own-locale：RunInJapanese=true 可 JSON 往返",
                roundTrip is not null && roundTrip.RunInJapanese && flagJson.Contains("\"RunInJapanese\":true", StringComparison.Ordinal),
                flagJson.Contains("\"RunInJapanese\":true", StringComparison.Ordinal) ? "JSON 含 RunInJapanese:true" : flagJson);

            // ── 2. 旧 LE 类型/字段已彻底删除 ──
            Check("own-locale：Core 中已不存在 LocaleEmulator（LEProc/LEConfig）类型",
                typeof(OwnLocaleSupport).Assembly.GetType("GTBox.Core.Launching.LocaleEmulator") is null,
                "GTBox.Core.Launching.LocaleEmulator = null");
            Check("own-locale：AppSettings 不再有 LocaleEmulatorPath 属性",
                typeof(AppSettings).GetProperty("LocaleEmulatorPath") is null,
                "AppSettings.LocaleEmulatorPath = null");

            // 旧 settings.json 带 LocaleEmulatorPath（以及其它未知字段）必须能读，且保存时不再写回。
            // 这里用与 SettingsStore.Load 相同的 System.Text.Json 选项（PropertyNameCaseInsensitive=true）在内存中验证。
            var legacyJson = "{\"Version\":1,\"SourceLang\":\"ja\",\"TargetLang\":\"zh-CN\",\"Concurrency\":3," +
                             "\"LocaleEmulatorPath\":\"C:\\\\Old\\\\Locale.Emulator.2.5.0.1\",\"SomeFutureField\":123}";
            var serializerOptions = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            AppSettings? legacy = null;
            string? legacyError = null;
            try { legacy = JsonSerializer.Deserialize<AppSettings>(legacyJson, serializerOptions); }
            catch (Exception ex) { legacyError = ex.Message; }
            Check("own-locale：旧 settings.json 含已删除的 LocaleEmulatorPath 仍可反序列化（未知字段被忽略）",
                legacy is not null && legacy.Concurrency == 3 && legacy.SourceLang == "ja" && legacyError is null,
                legacyError ?? $"Concurrency={legacy?.Concurrency}, SourceLang={legacy?.SourceLang}");
            var reserialized = legacy is null ? "" : JsonSerializer.Serialize(legacy, serializerOptions);
            Check("own-locale：重新序列化不再写出 LocaleEmulatorPath",
                reserialized.Length > 0 && !reserialized.Contains("LocaleEmulatorPath", StringComparison.Ordinal),
                reserialized.Contains("LocaleEmulatorPath", StringComparison.Ordinal) ? "仍含 LocaleEmulatorPath" : "已不含旧字段");

            // ── 3. Hook 随包文件：own-locale\{x64,x86}\ 只有 Hook DLL（libunwind 已静态链接，无额外运行时 DLL），没有探针 exe ──
            var hookDir = OwnLocaleSupport.GetHookDirectory();
            Check("own-locale：Hook 根目录位于程序目录下 own-locale",
                string.Equals(Path.GetFileName(hookDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)), "own-locale", StringComparison.OrdinalIgnoreCase),
                hookDir);
            var x64FilesOk = OwnLocaleSupport.AreHookFilesInstalled(OwnLocaleTargetArch.X64, out var missingX64);
            Check("own-locale：输出 own-locale\\x64 含 gtbox_locale_hook.dll（libunwind 已静态链接，无 libunwind.dll 依赖）",
                x64FilesOk, x64FilesOk ? "已随包落地" : "缺失：" + missingX64);
            var x86FilesOk = OwnLocaleSupport.AreHookFilesInstalled(OwnLocaleTargetArch.X86, out var missingX86);
            Check("own-locale：输出 own-locale\\x86 含 gtbox_locale_hook.dll（x86 已启用；libunwind 已静态链接）",
                x86FilesOk, x86FilesOk ? "已随包落地" : "缺失：" + missingX86);
            Check("own-locale：own-locale 目录不含探针 exe（gtbox_locale_probe.exe）",
                !File.Exists(Path.Combine(hookDir, "x64", "gtbox_locale_probe.exe")) &&
                !File.Exists(Path.Combine(hookDir, "x86", "gtbox_locale_probe.exe")),
                hookDir);

            // ── 4. PE 静态判读：合成 PE 头（不执行任何程序） ──
            var nativeX64 = WriteSyntheticPe(dir, "NativeX64.exe", 0x8664, pe32Plus: true, clr: false, ilOnly: false, entryRva: 0x1000);
            var nativeX86 = WriteSyntheticPe(dir, "NativeX86.exe", 0x14C, pe32Plus: false, clr: false, ilOnly: false, entryRva: 0x1000);
            var netAnyCpu = WriteSyntheticPe(dir, "NetAnyCpu.exe", 0x14C, pe32Plus: false, clr: true, ilOnly: true, entryRva: 0);
            var netX64 = WriteSyntheticPe(dir, "NetX64.exe", 0x8664, pe32Plus: true, clr: true, ilOnly: true, entryRva: 0);
            var dotnetHost = WriteSyntheticPe(dir, "DotNetHost.exe", 0x8664, pe32Plus: true, clr: false, ilOnly: false, entryRva: 0x11AD0, marker: "hostfxr.dll");
            var arm64 = WriteSyntheticPe(dir, "Arm64.exe", 0xAA64, pe32Plus: true, clr: false, ilOnly: false, entryRva: 0x1000);
            var notPe = Path.Combine(dir, "not-pe.exe");
            File.WriteAllText(notPe, "这不是 PE 文件", new UTF8Encoding(false));

            Check("own-locale：合成原生 x64 PE 被 OwnLocaleLauncher 判为 X64",
                OwnLocaleLauncher.DetectTargetArchitecture(nativeX64, out var d64) == OwnLocaleTargetArch.X64, d64);
            var facts64 = OwnLocaleSupport.InspectPe(nativeX64);
            Check("own-locale：原生 x64 判读：IsPe/非托管/有入口点/Arch=X64",
                facts64.IsPe && !facts64.HasClrHeader && !facts64.LooksLikeDotNetHost && facts64.EntryPointRva == 0x1000 && facts64.Arch == OwnLocaleTargetArch.X64,
                $"machine=0x{facts64.Machine:X4}, entry=0x{facts64.EntryPointRva:X}, managed={facts64.HasClrHeader}");

            var r64 = OwnLocaleSupport.EvaluateExecutable(nativeX64);
            if (x64FilesOk)
                Check("own-locale：原生 x64 + Hook 已随包 → 预检支持（OwnLocaleNativeHook），提示写明回执与 x64",
                    r64.Supported && r64.Capability == OwnLocaleCapability.OwnLocaleNativeHook && r64.Arch == OwnLocaleTargetArch.X64 && !r64.IsManaged &&
                    r64.Hint.Contains("ACP=932", StringComparison.Ordinal) && r64.Hint.Contains("x64", StringComparison.Ordinal),
                    $"supported={r64.Supported} capability={r64.Capability} hint={r64.Hint}");
            else
                Check("own-locale：Hook 组件缺失时原生 x64 预检必须不支持并指出缺失文件",
                    !r64.Supported && r64.Reason.Contains("组件缺失", StringComparison.Ordinal) && r64.Reason.Contains("gtbox_locale_hook.dll", StringComparison.Ordinal),
                    r64.Reason);

            var r86 = OwnLocaleSupport.EvaluateExecutable(nativeX86);
            if (x86FilesOk)
                Check("own-locale：原生 x86 + Hook 已随包 → 预检支持（OwnLocaleNativeHook），Arch=X86，提示写明原生 x86 与回执",
                    r86.Supported && r86.Capability == OwnLocaleCapability.OwnLocaleNativeHook && r86.Arch == OwnLocaleTargetArch.X86 && !r86.IsManaged &&
                    r86.Hint.Contains("ACP=932", StringComparison.Ordinal) && r86.Hint.Contains("原生 x86", StringComparison.Ordinal),
                    $"supported={r86.Supported} capability={r86.Capability} hint={r86.Hint}");
            else
                Check("own-locale：x86 Hook 组件缺失时 x86 预检不支持并指出缺失文件",
                    !r86.Supported && r86.Reason.Contains("组件缺失", StringComparison.Ordinal) && r86.Reason.Contains("x86", StringComparison.Ordinal), r86.Reason);

            // .NET/CLR 托管：最终能力矩阵为「实验性支持」（Hint 必须标实验性）；Hook 缺失时仍不支持。
            var rAnyCpu = OwnLocaleSupport.EvaluateExecutable(netAnyCpu);
            if (x64FilesOk)
                Check("own-locale：.NET AnyCPU（IL-only，判为 x64）预检支持但属实验性，IsManaged=true，Hint 标实验性/.NET",
                    rAnyCpu.Supported && rAnyCpu.IsManaged && rAnyCpu.Arch == OwnLocaleTargetArch.X64 && rAnyCpu.Capability == OwnLocaleCapability.OwnLocaleNativeHook &&
                    rAnyCpu.Hint.Contains("实验性", StringComparison.Ordinal) && rAnyCpu.Hint.Contains(".NET", StringComparison.Ordinal),
                    $"IsManaged={rAnyCpu.IsManaged}; hint={rAnyCpu.Hint}");
            else
                Check("own-locale：Hook 缺失时 .NET AnyCPU 预检不支持（组件缺失）", !rAnyCpu.Supported && rAnyCpu.IsManaged && rAnyCpu.Reason.Contains("组件缺失", StringComparison.Ordinal), rAnyCpu.Reason);

            var rNet64 = OwnLocaleSupport.EvaluateExecutable(netX64);
            if (x64FilesOk)
                Check("own-locale：.NET x64（CLR 头、入口 RVA=0）预检支持（实验性，不再以入口 RVA=0 拒绝托管）",
                    rNet64.Supported && rNet64.IsManaged && rNet64.Arch == OwnLocaleTargetArch.X64 && rNet64.Hint.Contains("实验性", StringComparison.Ordinal), rNet64.Hint);
            else
                Check("own-locale：Hook 缺失时 .NET x64 预检不支持（组件缺失）", !rNet64.Supported && rNet64.IsManaged && rNet64.Reason.Contains("组件缺失", StringComparison.Ordinal), rNet64.Reason);

            var rHost = OwnLocaleSupport.EvaluateExecutable(dotnetHost);
            if (x64FilesOk)
                Check("own-locale：.NET apphost 形态（原生 x64 但含 hostfxr.dll 特征）按托管「实验性」支持（不误判成普通原生 x64）",
                    rHost.Supported && rHost.IsManaged && rHost.Capability == OwnLocaleCapability.OwnLocaleNativeHook &&
                    rHost.Hint.Contains("实验性", StringComparison.Ordinal) && rHost.Hint.Contains(".NET", StringComparison.Ordinal),
                    $"IsManaged={rHost.IsManaged}; hint={rHost.Hint}");
            else
                Check("own-locale：Hook 缺失时 .NET apphost 预检不支持（组件缺失）", !rHost.Supported && rHost.IsManaged && rHost.Reason.Contains("组件缺失", StringComparison.Ordinal), rHost.Reason);

            var rArm = OwnLocaleSupport.EvaluateExecutable(arm64);
            Check("own-locale：ARM64 等非 x86/x64 目标预检不支持并说明位数",
                !rArm.Supported && rArm.Arch == OwnLocaleTargetArch.Unsupported && rArm.Reason.Contains("位数", StringComparison.Ordinal), rArm.Reason);

            var rNotPe = OwnLocaleSupport.EvaluateExecutable(notPe);
            Check("own-locale：非 PE 文件预检不支持（不抛异常）", !rNotPe.Supported && rNotPe.Reason.Contains("PE", StringComparison.Ordinal), rNotPe.Reason);

            var rEmpty = OwnLocaleSupport.EvaluateExecutable("  ");
            Check("own-locale：空 exe 路径预检不支持", !rEmpty.Supported && rEmpty.Reason.Contains("路径为空", StringComparison.Ordinal), rEmpty.Reason);
            var rMissing = OwnLocaleSupport.EvaluateExecutable(Path.Combine(dir, "missing.exe"));
            Check("own-locale：找不到 exe 预检不支持并给出路径", !rMissing.Supported && rMissing.Reason.Contains("找不到游戏主程序", StringComparison.Ordinal), rMissing.Reason);

            // ── 5. 路线级预检 Evaluate(GameEntry)：MV/MZ/Twine 内置宿主不启动 exe → 不支持；Electron → 语言参数 ──
            var twine = new GameEntry { Id = "tw", Title = "Twine", EngineId = "twine", ExePath = nativeX64, RootDir = dir };
            var rTwine = OwnLocaleSupport.Evaluate(twine);
            Check("own-locale：Twine 路线预检不支持，原因说明内置宿主不启动 exe",
                !rTwine.Supported && rTwine.Reason.Contains("Twine", StringComparison.Ordinal) && rTwine.Reason.Contains("不启动游戏 exe", StringComparison.Ordinal),
                rTwine.Reason);
            Check("own-locale：Twine 的 TryGetUnavailableReason 返回 true 且原因非空",
                OwnLocaleSupport.TryGetUnavailableReason(twine, out var twineWhy) && twineWhy.Length > 0, twineWhy);

            foreach (var mvEngine in new[] { "mv", "mz" })
            {
                var mv = new GameEntry { Id = mvEngine, Title = mvEngine.ToUpperInvariant(), EngineId = mvEngine, ExePath = nativeX64, RootDir = dir };
                var rMv = OwnLocaleSupport.Evaluate(mv);
                Check($"own-locale：{mvEngine.ToUpperInvariant()} 路线预检不支持（内置 WebView2 宿主不启动 exe，即使 exe 是原生 x64）",
                    !rMv.Supported && rMv.Reason.Contains("MV/MZ", StringComparison.Ordinal) && rMv.Reason.Contains("不启动游戏 exe", StringComparison.Ordinal),
                    rMv.Reason);
            }

            var nativeGame = new GameEntry { Id = "rn", Title = "原生 x64 测试", EngineId = "renpy", ExePath = nativeX64, RootDir = dir };
            var rNative = OwnLocaleSupport.Evaluate(nativeGame);
            var nativeHasHint = OwnLocaleSupport.TryGetSupportedHint(nativeGame, out var okHint);
            if (x64FilesOk)
                Check("own-locale：原生引擎（renpy）路线 + 原生 x64 → 预检支持，且 TryGetSupportedHint 给出回执提示",
                    rNative.Supported && rNative.Capability == OwnLocaleCapability.OwnLocaleNativeHook &&
                    nativeHasHint && okHint.Contains("回执", StringComparison.Ordinal) &&
                    !OwnLocaleSupport.TryGetUnavailableReason(nativeGame, out _),
                    rNative.Hint);
            else
                Check("own-locale：原生引擎路线在 Hook 缺失时预检不支持", !rNative.Supported && rNative.Reason.Contains("组件缺失", StringComparison.Ordinal), rNative.Reason);

            var x86Game = new GameEntry { Id = "x86", Title = "x86 原生", EngineId = "renpy", ExePath = nativeX86, RootDir = dir };
            var rX86Game = OwnLocaleSupport.Evaluate(x86Game);
            if (x86FilesOk)
                Check("own-locale：原生引擎 + x86 exe 路线预检支持（x86 已启用），Hint 写明原生 x86",
                    rX86Game.Supported && rX86Game.Capability == OwnLocaleCapability.OwnLocaleNativeHook && rX86Game.Arch == OwnLocaleTargetArch.X86 &&
                    rX86Game.Hint.Contains("原生 x86", StringComparison.Ordinal), rX86Game.Hint);
            else
                Check("own-locale：x86 Hook 缺失时 x86 路线预检不支持（组件缺失）", !rX86Game.Supported && rX86Game.Reason.Contains("组件缺失", StringComparison.Ordinal), rX86Game.Reason);

            // 不支持目标走统一启动入口必须“快速失败、不创建进程、不退化普通启动”
            var armGame = new GameEntry { Id = "arm", Title = "ARM64 原生", EngineId = "renpy", ExePath = arm64, RootDir = dir };
            var failArm = OwnLocaleSupport.LaunchProcess(armGame, null, dir);
            Check("own-locale：LaunchProcess 对 ARM64 目标快速失败（Result=null，未尝试启动）",
                !failArm.Ok && failArm.Process is null && failArm.Result is null && failArm.Message.Contains("位数", StringComparison.Ordinal), failArm.Message);
            var failMissing = OwnLocaleSupport.LaunchProcess(new GameEntry { Id = "m", Title = "缺失", EngineId = "renpy", ExePath = Path.Combine(dir, "none.exe"), RootDir = dir }, null, dir);
            Check("own-locale：LaunchProcess 找不到 exe 时明确失败", !failMissing.Ok && failMissing.Message.Contains("找不到游戏主程序", StringComparison.Ordinal), failMissing.Message);

            var electron = new GameEntry { Id = "el", Title = "Electron 测试", EngineId = "electron", ExePath = nativeX64, RootDir = dir };
            var rElectron = OwnLocaleSupport.Evaluate(electron);
            Check("own-locale：Electron 预检支持，能力为 ElectronLanguageArgs，提示只改界面语言、不改 ANSI 代码页",
                rElectron.Supported && rElectron.Capability == OwnLocaleCapability.ElectronLanguageArgs &&
                rElectron.Hint.Contains("--lang=ja-JP", StringComparison.Ordinal) &&
                rElectron.Hint.Contains("--accept-lang=ja-JP,ja", StringComparison.Ordinal) &&
                rElectron.Hint.Contains("ANSI", StringComparison.Ordinal),
                rElectron.Hint);
            var rElectronMissing = OwnLocaleSupport.Evaluate(new GameEntry { Id = "el2", Title = "E2", EngineId = "electron", ExePath = Path.Combine(dir, "missing-electron.exe") });
            Check("own-locale：Electron exe 缺失时预检不支持", !rElectronMissing.Supported && rElectronMissing.Reason.Contains("找不到游戏主程序", StringComparison.Ordinal), rElectronMissing.Reason);

            // ── 6. Electron 启动参数：日区开关 → --lang/--accept-lang（不经过 LE/LEProc） ──
            electron.RunInJapanese = true;
            var electronPsi = ElectronRuntimeSession.BuildStartInfo(electron, 9444);
            Check("own-locale：Electron 日区启动附加 --remote-debugging-port 与 --lang=ja-JP/--accept-lang=ja-JP,ja",
                electronPsi.Arguments.Contains("--remote-debugging-port=9444", StringComparison.Ordinal) &&
                electronPsi.Arguments.Contains("--lang=ja-JP", StringComparison.Ordinal) &&
                electronPsi.Arguments.Contains("--accept-lang=ja-JP,ja", StringComparison.Ordinal),
                electronPsi.Arguments);
            Check("own-locale：Electron 启动信息直接指向游戏 exe（不再出现 LEProc），UseShellExecute=false",
                string.Equals(electronPsi.FileName, nativeX64, StringComparison.OrdinalIgnoreCase) && !electronPsi.UseShellExecute &&
                !electronPsi.FileName.Contains("LEProc", StringComparison.OrdinalIgnoreCase),
                electronPsi.FileName);
            Check("own-locale：Electron 启动环境移除 ELECTRON_RUN_AS_NODE",
                !electronPsi.EnvironmentVariables.ContainsKey("ELECTRON_RUN_AS_NODE"));
            electron.RunInJapanese = false;
            var electronPlain = ElectronRuntimeSession.BuildStartInfo(electron, 9444);
            Check("own-locale：Electron 普通启动不带 --lang 语言参数，仍带调试端口",
                electronPlain.Arguments.Contains("--remote-debugging-port=9444", StringComparison.Ordinal) &&
                !electronPlain.Arguments.Contains("--lang", StringComparison.Ordinal) &&
                !electronPlain.Arguments.Contains("--accept-lang", StringComparison.Ordinal),
                electronPlain.Arguments);

            // ── 7. MvMzInjector：BuildStartInfo 只构造普通启动；日区启动走 OwnLocale，且不支持目标在启动前快速失败 ──
            var mvMaker = new GameEntry { Id = "mvl", Title = "MV 日区", EngineId = "mv", ExePath = nativeX64, RootDir = dir, RunInJapanese = true };
            var mvPsi = MvMzInjector.BuildStartInfo(mvMaker, 9555);
            Check("own-locale：MvMzInjector.BuildStartInfo 只返回游戏 exe 的普通启动（FileName=exe、带调试端口、无 LEProc）",
                string.Equals(mvPsi.FileName, nativeX64, StringComparison.OrdinalIgnoreCase) &&
                mvPsi.Arguments.Contains("--remote-debugging-port=9555", StringComparison.Ordinal) &&
                !mvPsi.FileName.Contains("LEProc", StringComparison.OrdinalIgnoreCase),
                $"FileName={mvPsi.FileName}; Args={mvPsi.Arguments}");
            Check("own-locale：MvMzInjector 普通启动信息移除 NW_JS_AS_NODE/ELECTRON_RUN_AS_NODE",
                !mvPsi.EnvironmentVariables.ContainsKey("NW_JS_AS_NODE") && !mvPsi.EnvironmentVariables.ContainsKey("ELECTRON_RUN_AS_NODE"));

            var dict = RuntimeDictionary.FromSegments(new[] { new Segment { Original = "こんにちは", Translated = "你好" } });
            var mvArm = new GameEntry { Id = "mva", Title = "MV ARM64", EngineId = "mv", ExePath = arm64, RootDir = dir, RunInJapanese = true };
            var mvFail = MvMzInjector.LaunchAsync(mvArm, dict, null, 1).GetAwaiter().GetResult();
            Check("own-locale：MvMzInjector 日区启动对不支持的 ARM64 目标在启动前返回明确错误（Process=null，不退化普通启动）",
                !mvFail.Ok && mvFail.Process is null && !string.IsNullOrEmpty(mvFail.Error) && mvFail.Error!.Contains("位数", StringComparison.Ordinal),
                mvFail.Error ?? "(null)");
            var mvNotPe = new GameEntry { Id = "mvnp", Title = "MV 非 PE", EngineId = "mv", ExePath = notPe, RootDir = dir, RunInJapanese = true };
            var mvPeFail = MvMzInjector.LaunchAsync(mvNotPe, dict, null, 1).GetAwaiter().GetResult();
            Check("own-locale：MvMzInjector 日区启动对非 PE 目标在启动前返回明确错误（Process=null）",
                !mvPeFail.Ok && mvPeFail.Process is null && !string.IsNullOrEmpty(mvPeFail.Error) && mvPeFail.Error!.Contains("PE", StringComparison.Ordinal),
                mvPeFail.Error ?? "(null)");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    /// <summary>
    /// 生成最小合成 PE（只用于预检静态判读自测，不能被正常执行）：DOS 头 + PE 签名 + COFF/可选头 + 可选 CLR 目录 + 入口 RVA。
    /// </summary>
    private static string WriteSyntheticPe(string dir, string name, ushort machine, bool pe32Plus, bool clr, bool ilOnly,
        int entryRva, string? marker = null)
    {
        const int peOff = 0x80;
        var b = new byte[0x400];
        b[0] = (byte)'M';
        b[1] = (byte)'Z';
        BitConverter.GetBytes(peOff).CopyTo(b, 0x3C);
        b[peOff] = (byte)'P';
        b[peOff + 1] = (byte)'E';
        BitConverter.GetBytes(machine).CopyTo(b, peOff + 4);
        BitConverter.GetBytes((ushort)1).CopyTo(b, peOff + 6); // NumberOfSections
        BitConverter.GetBytes((ushort)(pe32Plus ? 240 : 224)).CopyTo(b, peOff + 20); // SizeOfOptionalHeader
        var opt = peOff + 24;
        BitConverter.GetBytes((ushort)(pe32Plus ? 0x20B : 0x10B)).CopyTo(b, opt);
        BitConverter.GetBytes(entryRva).CopyTo(b, opt + 16); // AddressOfEntryPoint
        var dd = opt + (pe32Plus ? 112 : 96);
        if (clr)
        {
            const int clrRva = 0x200;
            BitConverter.GetBytes((uint)clrRva).CopyTo(b, dd + 14 * 8); // COM Descriptor RVA
            BitConverter.GetBytes((uint)0x48).CopyTo(b, dd + 14 * 8 + 4); // COM Descriptor Size
            BitConverter.GetBytes(ilOnly ? 1u : 0u).CopyTo(b, clrRva + 16); // COR20 Flags
        }
        if (!string.IsNullOrEmpty(marker))
        {
            var bytes = Encoding.ASCII.GetBytes(marker);
            Array.Copy(bytes, 0, b, 0x300, bytes.Length);
        }
        var path = Path.Combine(dir, name);
        File.WriteAllBytes(path, b);
        return path;
    }
}
