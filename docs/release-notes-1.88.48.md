# GTBox 1.88.48 更新说明（Round77；本地构建，未 push/未 Release）

## 修复：G1 OwnedJob 自测反复弹出 CMD 窗口
- 现象：运行 `GTBox.exe --selftest` 时反复弹出 CMD 窗口，命令行 `“C:\Windows\system32\cmd.exe” /d /c ping -n 20 127.0.0.1 > nul`；有时伴随错误 `2147942632 (0x800700e8)`。
- 根因：`OwnedChildProcess.TryStartSuspended`（`src/GTBox.Core/Injection/OwnedJob.cs`）用 `CreateProcessW` 启动子进程时只传了 `CREATE_SUSPENDED`，没有像 `Process.Start` 那样尊重 `ProcessStartInfo.CreateNoWindow` / `WindowStyle`；G1 OwnedJob 自测用 `cmd.exe` 短命 `ping` 子进程，每次 `--selftest` 会经该路径启动多个可见控制台。`0x800700e8` = Win32 232 (`ERROR_NO_DATA`，“pipe is being closed”)，是控制台子进程被快速终止时的控制台/管道错误；不是 GTBox 数据或游戏错误。
- 修复：
  - 当 `psi.CreateNoWindow == true` 时，`dwCreationFlags |= CREATE_NO_WINDOW (0x08000000)`；
  - 设 `STARTF_USESHOWWINDOW`，`CreateNoWindow`/`WindowStyle.Hidden` → `SW_HIDE`，Minimized/Maximized 映射 `SW_SHOWMINIMIZED/SW_SHOWMAXIMIZED`；
  - `WindowStyle.Normal` 且未 CreateNoWindow（如 GUI 游戏启动 PSI）保持原行为，不改变游戏窗口显示。
- 回归自测：`SelfTest.G1OwnedJob` 增加“挂起创建尊重 CreateNoWindow（cmd 子进程无可见主窗口）”（启动 → 250ms → `MainWindowHandle == 0` → TerminateJob）；Debug **1753/1753**。

## 验证
- Debug selftest **1753/1753 PASS**（`r218-cmd-window-fix\selftest-monitor\logs\selftest-20261228-185214.log`）；监控期间无可见 cmd/ping 窗口或错误弹窗；`G1 Job` 全部断言通过（含新断言 `pid=37812 hwnd=0x0`）。
- 安装版 H 1.88.48 安装 `1.88.48+d361052eeb9ea02fa6928a5b2d2e8db7e1cdde18`；H release selftest **1752/1752 PASS**（`r218-cmd-window-fix\h-selftest-monitor\logs\selftest-20261228-190300.log`），含新断言 `pid=34272 hwnd=0x0`；安装版 selftest 监控无任何可见 cmd/错误窗口、无残留 ping cmd；本地镜像/dist 同步 1.88.48；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。
- 影响范围：仅 `OwnedChildProcess.TryStartSuspended` 的启动标志/STARTUPINFO；`Process.Start` 旧路径与游戏启动参数不变；不涉及注入/作弊/翻译逻辑。
- 若之后仍看到 `cmd.exe ... ping -n 20 127.0.0.1` 弹窗，请确认 GTBox 已升级到 1.88.48+（旧 1.88.47 及更早版本仍会弹）；其它第三方启动项/覆盖工具不在本修复范围。
