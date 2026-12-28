using System.IO;
using GTBox.Core.Injection;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>G1 EarlyInjector 快速失败自测（不启动进程；真实注入在审计 harness 验证）。</summary>
    private static void TestG1EarlyInjector()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "selftest-work", "g1-early-injector-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var exe = Environment.ProcessPath ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var missingTarget = EarlyInjector.Launch(new EarlyInjectorOptions
            {
                ExecutablePath = Path.Combine(dir, "missing-target.exe"),
                PayloadDllPath = Path.Combine(dir, "missing-payload.dll")
            });
            Check("G1 EarlyInjector：目标缺失快速失败且未启动进程",
                !missingTarget.Success && missingTarget.ProcessId == 0 &&
                (missingTarget.Stage is "TargetNotFound" or "InvalidTarget"),
                $"{missingTarget.Stage}: {missingTarget.Error}");

            var missingPayload = EarlyInjector.Launch(new EarlyInjectorOptions
            {
                ExecutablePath = exe,
                PayloadDllPath = Path.Combine(dir, "missing-payload.dll")
            });
            Check("G1 EarlyInjector：payload缺失快速失败（MissingHookDll）且未启动进程",
                !missingPayload.Success && missingPayload.Stage == "MissingHookDll" && missingPayload.ProcessId == 0,
                $"{missingPayload.Stage}: {missingPayload.Error}");

            var emptyPayload = EarlyInjector.Launch(new EarlyInjectorOptions
            {
                ExecutablePath = exe,
                PayloadDllPath = "   "
            });
            Check("G1 EarlyInjector：未指定payload直接拒绝（InvalidPayload）",
                !emptyPayload.Success && emptyPayload.Stage == "InvalidPayload" && emptyPayload.ProcessId == 0,
                $"{emptyPayload.Stage}: {emptyPayload.Error}");
        }
        catch (Exception ex)
        {
            Check("G1 EarlyInjector自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
