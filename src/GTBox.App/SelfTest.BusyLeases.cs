using System.Collections.Generic;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>
    /// 纯逻辑自测：Busy 多所有者租约、旧式 Busy 计数兼容、ProgressPercent 并发清零保护与命令刷新。
    /// 只构造无界面 MainViewModel 并直接操作租约/进度，不启动窗口、不联网、不启动真实下载。
    /// </summary>
    private static void TestBusyLeases()
    {
        MainViewModel? vm = null;
        var held = new List<IDisposable>(); // 统一兜底释放，避免用例异常后残留 Busy 污染后续自测
        try
        {
            vm = new MainViewModel(new NullUi());

            Check("忙碌租约：初始无持有者且状态归零",
                !vm.Busy && vm.NotBusy && vm.BusyOwners.Count == 0 && vm.LegacyBusyDepth == 0 &&
                vm.BusyText.Length == 0 && vm.ProgressPercent == 0 && !vm.ProgressIndeterminate,
                $"Busy={vm.Busy}，BusyOwners={vm.BusyOwners.Count}，LegacyBusyDepth={vm.LegacyBusyDepth}");

            // ── 1) 同 owner 重入 + 幂等 Dispose ──
            var a1 = vm.AcquireBusy("x");
            held.Add(a1);
            var b1 = vm.AcquireBusy("x");
            held.Add(b1);
            Check("忙碌租约：同名 owner 重入得到两枚独立持有",
                vm.Busy && !vm.NotBusy && vm.BusyOwners.Count == 2 && vm.BusyOwners.Count(n => n == "x") == 2,
                $"BusyOwners=[{string.Join("、", vm.BusyOwners)}]");
            vm.BusyText = "同 owner 重入";
            a1.Dispose();
            Check("忙碌租约：释放第一枚仍忙且只剩一枚",
                vm.Busy && vm.BusyOwners.Count == 1 && vm.BusyOwners[0] == "x" && vm.BusyText == "同 owner 重入",
                $"Busy={vm.Busy}，BusyOwners=[{string.Join("、", vm.BusyOwners)}]");
            a1.Dispose();
            Check("忙碌租约：重复 Dispose 幂等，不影响剩余持有",
                vm.Busy && vm.BusyOwners.Count == 1 && vm.BusyOwners[0] == "x" && vm.BusyText == "同 owner 重入",
                $"Busy={vm.Busy}，BusyOwners=[{string.Join("、", vm.BusyOwners)}]");
            b1.Dispose();
            Check("忙碌租约：最后一枚释放后 Busy=false、NotBusy=true、不确定进度与文案收起",
                !vm.Busy && vm.NotBusy && !vm.ProgressIndeterminate && vm.BusyText.Length == 0 && vm.BusyOwners.Count == 0,
                $"Busy={vm.Busy}，NotBusy={vm.NotBusy}，ProgressIndeterminate={vm.ProgressIndeterminate}，BusyText=\"{vm.BusyText}\"");

            // ── 2) 租约 vs 旧式 setter：旧式清零不抢所有权 ──
            var lease2 = vm.AcquireBusy("租约所有者");
            held.Add(lease2);
            vm.BusyText = "租约文案";
            vm.Busy = false;
            Check("租约兼容：持租约时旧式 Busy=false 不清租约",
                vm.Busy && vm.BusyOwners.Count == 1 && vm.BusyText == "租约文案",
                $"Busy={vm.Busy}，BusyOwners={vm.BusyOwners.Count}，BusyText=\"{vm.BusyText}\"");
            vm.Busy = true;  // 旧式 true 入栈一个匿名计数
            vm.Busy = false; // 旧式 false 只出栈自己的匿名计数，租约仍持有
            Check("租约兼容：旧式 Busy true→false 后租约仍为 true",
                vm.Busy && vm.NotBusy == false && vm.BusyOwners.Count == 1 && vm.LegacyBusyDepth == 0 && vm.BusyText == "租约文案",
                $"Busy={vm.Busy}，BusyOwners={vm.BusyOwners.Count}，LegacyBusyDepth={vm.LegacyBusyDepth}");
            vm.BusyText = "";
            Check("租约兼容：旧式 BusyText=\"\" 不清租约非空文案",
                vm.Busy && vm.BusyText == "租约文案",
                $"Busy={vm.Busy}，BusyText=\"{vm.BusyText}\"");
            lease2.Dispose();
            Check("租约兼容：租约最后释放后才清空文案并归零",
                !vm.Busy && vm.NotBusy && vm.BusyText.Length == 0 && vm.BusyOwners.Count == 0,
                $"Busy={vm.Busy}，BusyText=\"{vm.BusyText}\"");

            // ── 3) 旧式 legacy 嵌套：两层入栈只退一层仍忙 ──
            vm.Busy = true; // 深度 1
            vm.BusyText = "A";
            vm.Busy = true; // 深度 2
            vm.ProgressPercent = 42;
            vm.Busy = false; // 深度 1
            Check("旧式嵌套：两层退一层仍忙且保留文案与进度",
                vm.Busy && !vm.NotBusy && vm.LegacyBusyDepth == 1 && vm.BusyOwners.Count == 0 &&
                vm.BusyText == "A" && vm.ProgressPercent == 42 && !vm.ProgressIndeterminate,
                $"Busy={vm.Busy}，LegacyBusyDepth={vm.LegacyBusyDepth}，BusyText=\"{vm.BusyText}\"，ProgressPercent={vm.ProgressPercent}");
            vm.Busy = false; // 深度 0
            Check("旧式嵌套：最后一层退出后 Busy 归零、文案清空、进度归零",
                !vm.Busy && vm.NotBusy && vm.LegacyBusyDepth == 0 && vm.BusyText.Length == 0 &&
                vm.ProgressPercent == 0 && !vm.ProgressIndeterminate,
                $"Busy={vm.Busy}，LegacyBusyDepth={vm.LegacyBusyDepth}，ProgressPercent={vm.ProgressPercent}");

            // ── 4) ProgressPercent 并发清零保护 ──
            // 4a. 两位持有者时 setter 写 0 被忽略；最后一位释放统一归零。
            var p4a = vm.AcquireBusy("进度所有者A");
            held.Add(p4a);
            vm.ProgressPercent = 55;
            Check("进度保护：唯一持有者可写入 55",
                vm.ProgressPercent == 55 && vm.Busy && !vm.ProgressIndeterminate,
                $"ProgressPercent={vm.ProgressPercent}，ProgressIndeterminate={vm.ProgressIndeterminate}");
            var p4b = vm.AcquireBusy("进度所有者B");
            held.Add(p4b);
            vm.ProgressPercent = 0;
            Check("进度保护：两位持有者并存时写 0 保持 55",
                vm.ProgressPercent == 55 && vm.Busy && !vm.ProgressIndeterminate,
                $"ProgressPercent={vm.ProgressPercent}，持有者={vm.BusyOwners.Count}");
            p4b.Dispose();
            Check("进度保护：后取租约先释放仍保持 55",
                vm.ProgressPercent == 55 && vm.Busy && !vm.ProgressIndeterminate && vm.BusyOwners.Count == 1,
                $"ProgressPercent={vm.ProgressPercent}，持有者={vm.BusyOwners.Count}");
            p4a.Dispose();
            Check("进度保护：最后一个租约释放后 Busy=false、ProgressPercent=0",
                !vm.Busy && vm.NotBusy && vm.ProgressPercent == 0 && !vm.ProgressIndeterminate && vm.BusyOwners.Count == 0,
                $"Busy={vm.Busy}，ProgressPercent={vm.ProgressPercent}");

            // 4b. 唯一持有者仍可写 0（例如队列切换到下一条从头开始）。
            var p4c = vm.AcquireBusy("进度唯一所有者");
            held.Add(p4c);
            vm.ProgressPercent = 42;
            vm.ProgressPercent = 0;
            Check("进度保护：唯一持有者写 0 可归零且仍忙",
                vm.ProgressPercent == 0 && vm.Busy && vm.ProgressIndeterminate,
                $"ProgressPercent={vm.ProgressPercent}，Busy={vm.Busy}，ProgressIndeterminate={vm.ProgressIndeterminate}");
            p4c.Dispose();
            Check("进度保护：唯一持有者释放后恢复非忙",
                !vm.Busy && !vm.ProgressIndeterminate && vm.ProgressPercent == 0,
                $"Busy={vm.Busy}，ProgressPercent={vm.ProgressPercent}");

            // 4c. 多租约并存时 ResetProgress() 可显式归零。
            var p4d = vm.AcquireBusy("重置持有者1");
            held.Add(p4d);
            var p4e = vm.AcquireBusy("重置持有者2");
            held.Add(p4e);
            vm.ProgressPercent = 63;
            Check("进度保护：多持有者时非 0 进度正常生效",
                vm.ProgressPercent == 63 && vm.Busy && !vm.ProgressIndeterminate,
                $"ProgressPercent={vm.ProgressPercent}");
            vm.ResetProgress();
            Check("进度保护：多持有者时 ResetProgress() 显式置 0",
                vm.ProgressPercent == 0 && vm.Busy && vm.ProgressIndeterminate,
                $"ProgressPercent={vm.ProgressPercent}，ProgressIndeterminate={vm.ProgressIndeterminate}");
            p4d.Dispose();
            Check("进度保护：重置后释放一枚仍忙且进度为 0",
                vm.ProgressPercent == 0 && vm.Busy && vm.BusyOwners.Count == 1 && vm.ProgressIndeterminate,
                $"ProgressPercent={vm.ProgressPercent}，持有者={vm.BusyOwners.Count}");
            p4e.Dispose();
            Check("进度保护：重置场景全部释放后归零",
                !vm.Busy && vm.ProgressPercent == 0 && !vm.ProgressIndeterminate && vm.BusyOwners.Count == 0,
                $"Busy={vm.Busy}，ProgressPercent={vm.ProgressPercent}");

            // 4d. 多租约并存时 ReportProgress(0) 允许回调回退到 0。
            var p4f = vm.AcquireBusy("报告持有者1");
            held.Add(p4f);
            var p4g = vm.AcquireBusy("报告持有者2");
            held.Add(p4g);
            vm.ReportProgress(50);
            Check("进度保护：多持有者时 ReportProgress(50) 生效",
                vm.ProgressPercent == 50 && vm.Busy && !vm.ProgressIndeterminate,
                $"ProgressPercent={vm.ProgressPercent}");
            vm.ProgressPercent = 0;
            Check("进度保护：ReportProgress(50) 后 setter 写 0 仍被拦截",
                vm.ProgressPercent == 50 && vm.Busy,
                $"ProgressPercent={vm.ProgressPercent}");
            vm.ReportProgress(0);
            Check("进度保护：多持有者时 ReportProgress(0) 允许回退到 0",
                vm.ProgressPercent == 0 && vm.Busy && vm.ProgressIndeterminate,
                $"ProgressPercent={vm.ProgressPercent}，ProgressIndeterminate={vm.ProgressIndeterminate}");
            p4f.Dispose();
            p4g.Dispose();
            Check("进度保护：报告场景全部释放后归零",
                !vm.Busy && vm.ProgressPercent == 0 && !vm.ProgressIndeterminate && vm.BusyOwners.Count == 0,
                $"Busy={vm.Busy}，ProgressPercent={vm.ProgressPercent}");

            // ── 5) 更新下载重试场景模拟：检查租约先持有，下载流程再取租约 ──
            // 真实流程中 DownloadAndInstallAsync 位于 CheckUpdateAsync 的 using 内，两租约并存；
            // 下载进度用 ReportProgress（允许重试回退 0），更新进度另有独立的 UpdateProgressPercent。
            var checkLease = vm.AcquireBusy("更新检查");
            held.Add(checkLease);
            Check("更新模拟：检查租约激活且更新专用进度独立为 0",
                vm.Busy && vm.BusyOwners.Count == 1 && vm.BusyOwners[0] == "更新检查" && vm.UpdateProgressPercent == 0,
                $"BusyOwners=[{string.Join("、", vm.BusyOwners)}]，UpdateProgressPercent={vm.UpdateProgressPercent}");
            var downloadLease = vm.AcquireBusy("更新下载安装");
            held.Add(downloadLease);
            Check("更新模拟：检查与下载两租约并存",
                vm.Busy && vm.BusyOwners.Count == 2 && vm.BusyOwners.Contains("更新检查") &&
                vm.BusyOwners.Contains("更新下载安装") && vm.UpdateProgressPercent == 0,
                $"BusyOwners=[{string.Join("、", vm.BusyOwners)}]");
            vm.ReportProgress(50);
            Check("更新模拟：下载回调 ReportProgress(50) 生效且不串改进度专用字段",
                vm.ProgressPercent == 50 && vm.Busy && !vm.ProgressIndeterminate && vm.UpdateProgressPercent == 0,
                $"ProgressPercent={vm.ProgressPercent}，UpdateProgressPercent={vm.UpdateProgressPercent}");
            vm.ProgressPercent = 0;
            Check("更新模拟：两租约并存时旧清理写 0 不清下载进度",
                vm.ProgressPercent == 50 && vm.Busy && !vm.ProgressIndeterminate,
                $"ProgressPercent={vm.ProgressPercent}");
            vm.ReportProgress(0); // 模拟下载失败重试，回调允许从 50 回退到 0
            Check("更新模拟：下载重试回调可回退 0 并转为不确定进度",
                vm.ProgressPercent == 0 && vm.ProgressIndeterminate && vm.Busy,
                $"ProgressPercent={vm.ProgressPercent}，ProgressIndeterminate={vm.ProgressIndeterminate}");
            vm.ReportProgress(50); // 重试后重新上报进度
            Check("更新模拟：重试后再次 ReportProgress(50) 恢复确定进度",
                vm.ProgressPercent == 50 && !vm.ProgressIndeterminate && vm.Busy,
                $"ProgressPercent={vm.ProgressPercent}，ProgressIndeterminate={vm.ProgressIndeterminate}");
            vm.Busy = false; // 模拟旧式收尾误清零：无匿名计数可出栈，不应释放租约或进度
            Check("更新模拟：旧式 Busy=false 不清租约和下载进度",
                vm.Busy && vm.ProgressPercent == 50 && vm.BusyOwners.Count == 2 && vm.LegacyBusyDepth == 0,
                $"Busy={vm.Busy}，ProgressPercent={vm.ProgressPercent}，持有者={vm.BusyOwners.Count}");
            downloadLease.Dispose();
            Check("更新模拟：下载租约先释放，检查租约继续持有进度",
                vm.Busy && vm.ProgressPercent == 50 && vm.BusyOwners.Count == 1 && vm.BusyOwners[0] == "更新检查",
                $"Busy={vm.Busy}，ProgressPercent={vm.ProgressPercent}，BusyOwners=[{string.Join("、", vm.BusyOwners)}]");
            checkLease.Dispose();
            Check("更新模拟：检查租约最后释放，进度归零、持有者清空",
                !vm.Busy && vm.NotBusy && vm.ProgressPercent == 0 && !vm.ProgressIndeterminate && vm.BusyOwners.Count == 0,
                $"Busy={vm.Busy}，ProgressPercent={vm.ProgressPercent}，BusyOwners={vm.BusyOwners.Count}");

            // ── 6) 命令刷新：Busy 0↔非 0 翻转时刷新，计数内部增减不重复刷新 ──
            Check("命令刷新：空闲时普通 !Busy 命令可用、Stop 禁用",
                vm.CheckUpdateCommand.CanExecute(null) && vm.FetchModelsCommand.CanExecute(null) && !vm.StopCommand.CanExecute(null),
                $"CheckUpdate={vm.CheckUpdateCommand.CanExecute(null)}，FetchModels={vm.FetchModelsCommand.CanExecute(null)}，Stop={vm.StopCommand.CanExecute(null)}");
            int raised = 0;
            vm.CheckUpdateCommand.CanExecuteChanged += (_, _) => raised++;

            var cmdLease1 = vm.AcquireBusy("命令刷新");
            held.Add(cmdLease1);
            Check("命令刷新：租约激活后普通 !Busy 命令禁用、Stop 启用",
                !vm.CheckUpdateCommand.CanExecute(null) && !vm.FetchModelsCommand.CanExecute(null) &&
                vm.StopCommand.CanExecute(null) && raised == 1,
                $"CheckUpdate={vm.CheckUpdateCommand.CanExecute(null)}，FetchModels={vm.FetchModelsCommand.CanExecute(null)}，Stop={vm.StopCommand.CanExecute(null)}，事件={raised}");

            var cmdLease2 = vm.AcquireBusy("命令刷新2");
            held.Add(cmdLease2);
            Check("命令刷新：计数 1→2 不重复刷新也不恢复命令",
                !vm.CheckUpdateCommand.CanExecute(null) && vm.StopCommand.CanExecute(null) &&
                raised == 1 && vm.BusyOwners.Count == 2,
                $"事件={raised}，持有者={vm.BusyOwners.Count}");

            cmdLease1.Dispose();
            Check("命令刷新：计数 2→1 仍禁用且不重复刷新",
                vm.Busy && !vm.CheckUpdateCommand.CanExecute(null) && vm.StopCommand.CanExecute(null) && raised == 1,
                $"事件={raised}，持有者={vm.BusyOwners.Count}");

            cmdLease2.Dispose();
            Check("命令刷新：最后释放恢复普通 !Busy 命令可用并禁用 Stop",
                !vm.Busy && vm.CheckUpdateCommand.CanExecute(null) && vm.FetchModelsCommand.CanExecute(null) &&
                !vm.StopCommand.CanExecute(null) && raised == 2 && vm.BusyOwners.Count == 0,
                $"事件={raised}，持有者={vm.BusyOwners.Count}");
        }
        catch (Exception ex)
        {
            Check("忙碌租约：自测执行不抛异常", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            // 兜底：无论用例正常结束还是中途异常，都释放本次取得的租约并归还旧式计数。
            foreach (var lease in held)
            {
                try { lease.Dispose(); } catch { }
            }
            if (vm is not null)
            {
                try { while (vm.LegacyBusyDepth > 0) vm.Busy = false; } catch { }
                try { vm.Busy = false; } catch { }
                Check("忙碌租约：用例结束后无持有者残留且状态归零",
                    !vm.Busy && vm.NotBusy && vm.BusyOwners.Count == 0 && vm.LegacyBusyDepth == 0 &&
                    vm.BusyText.Length == 0 && vm.ProgressPercent == 0 && !vm.ProgressIndeterminate,
                    $"Busy={vm.Busy}，BusyOwners={vm.BusyOwners.Count}，LegacyBusyDepth={vm.LegacyBusyDepth}，BusyText=\"{vm.BusyText}\"，ProgressPercent={vm.ProgressPercent}");
            }
        }
    }
}
