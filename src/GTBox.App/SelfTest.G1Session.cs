using System.IO;
using GTBox.Core.Injection;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>
    /// G1Session 会话编排快速自测（不启动进程；真实注入/握手/回滚在审计 harness 验证）。
    /// </summary>
    private static void TestG1Session()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "selftest-work", "g1-session-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            var missingTarget = G1Session.Launch(new G1SessionOptions
            {
                ExecutablePath = Path.Combine(dir, "missing-target.exe"),
            });
            Check("G1Session：目标缺失快速失败（TargetNotFound）且未启动/回滚",
                !missingTarget.Success && missingTarget.Stage == "TargetNotFound" &&
                missingTarget.ProcessId == 0 && !missingTarget.RolledBack,
                $"{missingTarget.Stage}: {missingTarget.Error}");

            var exe = Environment.ProcessPath ?? Path.Combine(Environment.SystemDirectory, "cmd.exe");
            var missingBootstrap = G1Session.Launch(new G1SessionOptions
            {
                ExecutablePath = exe,
                BootstrapDllPath = Path.Combine(dir, "missing-bootstrap.dll"),
            });
            Check("G1Session：bootstrap缺失快速失败（MissingBootstrap）且未启动进程",
                !missingBootstrap.Success && missingBootstrap.Stage == "MissingBootstrap" &&
                missingBootstrap.ProcessId == 0,
                $"{missingBootstrap.Stage}: {missingBootstrap.Error}");

            var x64 = G1Session.ResolveBootstrapPath("x64", AppContext.BaseDirectory);
            var x86 = G1Session.ResolveBootstrapPath("x86", AppContext.BaseDirectory);
            Check("G1Session：随包 g1\\{x64,x86}\\gtbox_g1_bootstrap.dll 存在",
                File.Exists(x64) && File.Exists(x86),
                $"x64={(File.Exists(x64) ? "ok" : "missing")} x86={(File.Exists(x86) ? "ok" : "missing")}");
        }
        catch (Exception ex)
        {
            Check("G1Session自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
