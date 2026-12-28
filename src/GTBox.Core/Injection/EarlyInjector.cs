using System.Diagnostics;
using GTBox.Core.Launching;

namespace GTBox.Core.Injection;

/// <summary>
/// G1 通用早期注入选项：把自研早期注入器（挂起创建→入口闸门→远程 LoadLibraryW）用于任意 payload DLL。
/// 仅面向单机离线自有程序；不用于联机/竞技/反作弊/DRM 目标。
/// </summary>
public sealed class EarlyInjectorOptions
{
    public string ExecutablePath { get; set; } = "";
    public string? Arguments { get; set; }
    public string? WorkingDirectory { get; set; }
    /// <summary>要注入的 payload DLL 绝对路径（按目标位数选择 x64/x86 版本由调用方负责）。</summary>
    public string PayloadDllPath { get; set; } = "";
    public string? ReceiptDirectory { get; set; }
    public TimeSpan InjectionTimeout { get; set; } = TimeSpan.FromSeconds(10);
    public bool InheritEnvironment { get; set; } = true;
    public IDictionary<string, string>? EnvironmentOverrides { get; set; }
    public bool TerminateOnFailure { get; set; } = true;
}

/// <summary>G1 通用早期注入结果：成功时 ModuleBase/InjectionThreadId/EntryGateUsed 为可观测事实（不依赖 locale 回执）。</summary>
public sealed class EarlyInjectionResult
{
    public bool Success { get; init; }
    public string Stage { get; init; } = "";
    public string? Error { get; init; }
    public int ProcessId { get; init; }
    public string TargetArch { get; init; } = "";
    public string PayloadDllPath { get; init; } = "";
    public long ModuleBase { get; init; }
    public uint InjectionThreadId { get; init; }
    public bool EntryGateUsed { get; init; }
    public bool ReceiptSkipped { get; init; }
    public long ElapsedMs { get; init; }
}

/// <summary>
/// G1 通用自研早期注入器（Round94 起）：
/// <list type="bullet">
/// <item>复用 OwnLocaleLauncher 的 CREATE_SUSPENDED→入口闸门→Resume→远程 LoadLibraryW→放行入口流程；</item>
/// <item>支持任意 payload DLL（HookDllPath）并跳过 locale 回执文件校验（SkipReceipt）；</item>
/// <item>返回 ModuleBase（LoadLibraryW 返回值）、InjectionThreadId、EntryGateUsed 作为注入观测值；</item>
/// <item>T1 后续将接入命名管道+token/HMAC 握手/capabilities/ping/shutdown/detach，替换当前仅模块加载观测。</item>
/// </list>
/// 仅使用 Windows 自带 API；不调用第三方注入器。
/// </summary>
public static class EarlyInjector
{
    public static EarlyInjectionResult Launch(EarlyInjectorOptions? options)
    {
        if (options is null) throw new ArgumentNullException(nameof(options));
        var sw = Stopwatch.StartNew();
        if (string.IsNullOrWhiteSpace(options.PayloadDllPath))
        {
            sw.Stop();
            return new EarlyInjectionResult
            {
                Success = false,
                Stage = "InvalidPayload",
                Error = "未指定要注入的 PayloadDllPath。",
                ElapsedMs = sw.ElapsedMilliseconds
            };
        }

        var result = OwnLocaleLauncher.Launch(new OwnLocaleLaunchOptions
        {
            ExecutablePath = options.ExecutablePath,
            Arguments = options.Arguments,
            WorkingDirectory = options.WorkingDirectory,
            HookDllPath = options.PayloadDllPath,
            SkipReceipt = true,
            ReceiptDirectory = options.ReceiptDirectory,
            InjectionTimeout = options.InjectionTimeout,
            InheritEnvironment = options.InheritEnvironment,
            EnvironmentOverrides = options.EnvironmentOverrides,
            TerminateOnFailure = options.TerminateOnFailure,
            RequireAllHooks = false
        });
        sw.Stop();
        return new EarlyInjectionResult
        {
            Success = result.Success,
            Stage = result.Stage,
            Error = result.Error,
            ProcessId = result.ProcessId,
            TargetArch = result.TargetArch ?? "",
            PayloadDllPath = result.HookDllPath ?? "",
            ModuleBase = result.ModuleBase,
            InjectionThreadId = result.InjectionThreadId,
            EntryGateUsed = result.UsedEntryGate,
            ReceiptSkipped = result.ReceiptSkipped,
            ElapsedMs = sw.ElapsedMilliseconds
        };
    }
}
