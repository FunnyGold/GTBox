# 修复 G1 OwnedJob 自测弹 CMD 窗口（2026-12-28，Round77）

- 现象：用户报告老是弹出 CMD 窗口，显示 `[出现错误 2147942632 (0x800700e8) (启动“"C:\Windows\system32\cmd.exe" /d /c ping -n 20 127.0.0.1 > nul”时)]`。
- 定位：`git grep` 全仓库唯一该命令在 `src/GTBox.App/SelfTest.G1OwnedJob.cs:23`（G1 Job 自测的短命 `cmd.exe` 子进程，非游戏/外部命令）。`ProcessStartInfo` 本身设了 `UseShellExecute=false, CreateNoWindow=true`，但 `OwnedChildProcess.TryStartSuspended` 的自研 `CreateProcessW` 路径只传 `CREATE_SUSPENDED=0x4`，忽略 `CreateNoWindow`/`WindowStyle`，所以 3 个挂起创建自测子进程会新建可见控制台窗口；Job 很快 Terminate 时可能出现 `0x800700e8`（Win32 232 ERROR_NO_DATA，管道被关闭）控制台错误。
- 修复前监控：selftest 期间可见 CMD 窗口（据用户反馈及代码路径确认）。
- 修复（`src/GTBox.Core/Injection/OwnedJob.cs`）：
  - 常量 `CreateNoWindowFlag=0x08000000`、`StartfUseShowWindow=0x1`、`SwHide=0`/`SwShowNormal=1`/`SwShowMinimized=2`/`SwShowMaximized=3`。
  - `TryStartSuspended` 计算 `flags=CreateSuspended`；`psi.CreateNoWindow` 时 `flags |= CreateNoWindowFlag`。
  - `hidden = psi.CreateNoWindow || psi.WindowStyle == Hidden`；hidden 或 WindowStyle != Normal 时设置 `si.dwFlags=StartfUseShowWindow`、`si.wShowWindow=hidden?SW_HIDE:...`。
  - `CreateProcessW(... flags ...)` 替代固定 `CreateSuspended`。
  - 游戏启动 PSI（`NativeEmbedSession`）`CreateNoWindow` 默认 false、WindowStyle Normal → 不设隐藏/不增加 CREATE_NO_WINDOW，行为不变。
- 回归自测（`SelfTest.G1OwnedJob.cs`）：在挂起创建 Dispose 校验后新增 `winStarted = TryStartSuspended(SleepPsi(), ...)`，`Thread.Sleep(250)`，`Refresh()`，断言 `MainWindowHandle == IntPtr.Zero`，随后 TerminateJob(10)/WaitForExit(1500)/Dispose。

## 验证
- Debug build CLI/App exit0；Debug selftest **1753/1753 PASS**（`r218-cmd-window-fix\selftest-monitor\logs\selftest-20261228-185214.log`）。
- G1 Job 断言全部 PASS（含新增：`挂起创建尊重 CreateNoWindow（cmd 子进程无可见主窗口） — pid=37812 hwnd=0x0`）。
- selftest 监控（`EmbedProbe.NativeProbe.TopWindows` + WMI `cmd.exe` 轮询，15ms 间隔）：未出现任何 cmd/ping 可见窗口、`ConsoleWindowClass` 弹窗或 `0x800700e8/2147942632/出现错误` 窗口；唯一 cmd 进程（PID 33664，oopz overlay，11:33 创建）与本次自测无关，无 ping 子进程残留。
- 安装版 H 1.88.48 复核：H 安装 `1.88.48+d361052eeb9ea02fa6928a5b2d2e8db7e1cdde18`（GTBox/CLI 一致）；从干净 HEAD d361052e 重建 publish+setup 成功；H release selftest **1752/1752 PASS**（`r218-cmd-window-fix\h-selftest-monitor\logs\selftest-20261228-190300.log`）；监控（TopWindows + WMI cmd ping 轮询）`seen cmd(ping) processes: none`、`seen visible cmd/error windows: none`；新断言 `挂起创建尊重 CreateNoWindow（cmd 子进程无可见主窗口） — pid=34272 hwnd=0x0` PASS；无残留 ping cmd/GTBox 进程。
- 本地镜像/dist 同步 1.88.48；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。
- 注：0x800700e8 是控制台管道关闭（ERROR_NO_DATA）而非数据/游戏错误；本修复消除可见控制台与快速终止的窗口，若错误弹窗仍来自其它第三方工具需另行定位。

## 边界
- 未测 GUI 游戏启动回归（NativeEmbedSession 游戏 PSI 不设 CreateNoWindow，按代码分支不受影响；本轮回归以 G1 Job 自测与代码路径为准）。
- 只修复 GTBox 自身 `TryStartSuspended` 的窗口标志；旧版本（<=1.88.47）仍会弹；其它第三方启动项不在范围。
- 仅本地构建/安装；未 push/Release/签名；未测魔女；未改真实游戏/APPDATA。
