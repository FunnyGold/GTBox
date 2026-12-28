# G1 OwnedJob 脱离语义基础（2026-12-28，Round204）

- 起点：H 安装 1.88.34+f0da41f334addaa822b799f7a4705a0395b0d6da（commit f0da41f3）；本轮产品推进到 1.88.35（本地，未 push/未 Release/未签名）。
- 目标：为 `NativeEmbedSession` 的 OwnedJob opt-in 接线准备“脱离窗口不误杀游戏”的安全语义，避免 Job 句柄关闭时 `KILL_ON_JOB_CLOSE` 把用户有意独立运行的游戏结束。

## 1. 代码改动
- `src/GTBox.Core/Injection/OwnedJob.cs`
  - `OwnedJob.SetKillOnClose(bool enabled)`：`QueryInformationJobObjectNative` 读取 `JOBOBJECT_EXTENDED_LIMIT_INFORMATION`，修改 `LimitFlags` 的 `KILL_ON_JOB_CLOSE`，再 `SetInformationJobObject` 写回；返回 true；已释放抛 ObjectDisposedException，Win32 失败抛 Win32Exception。用于 detach 前清除 kill-on-close。
  - `OwnedChildProcess.DetachAndRelease(out string error)`：原子置 `_disposed` → `Job.SetKillOnClose(false)` → Dispose Job、Dispose Process 句柄，不等待/不杀；SetKillOnClose 失败时恢复 `_disposed=0` 并返回错误（保留所有权供调用方按 kill 语义清理）。
- `src/GTBox.App/SelfTest.G1OwnedJob.cs`：新增 2 条断言：
  - 清除 `KILL_ON_JOB_CLOSE` 后关闭 Job 句柄，自有子进程仍存活（随后测试显式 Kill(true) 清理）；
  - `DetachAndRelease` 后自有进程继续独立运行（随后测试 Kill(true) 清理）。
- 未改 `NativeEmbedSession`/`NativeHostWindow` 默认启动/嵌入路径；本轮无 CLI 参数/行为变更。

## 2. 验证
- Debug selftest：**1737/1737 PASS**（`r204-g1-job-detach\selftest-debug2\logs\selftest-20261228-131007.log`）；上一版 1735，新增 2 断言。
- 测试进程仅为自有短命 `cmd.exe /d /c ping -n 20 127.0.0.1 > nul`；不依赖网络/游戏/外部进程；不把当前测试进程放入 Job，不按名/PID 清理外部进程；每个测试均在结束时显式 Kill 自己的测试子进程。
- 首次测试验证 `SetKillOnClose(false)` 后释放 Job 句柄不杀子进程（进程仍存活），确认 Windows 允许清除该标志并生效；随后 `DetachAndRelease` 封装测试通过。

## 3. 最终门禁（已收尾）
- 从干净 HEAD ae22e13a 重建 publish+setup 成功；H 安装 `1.88.35+ae22e13a26a8b889327b1f5348b85c5c8b48f3a4`；H release selftest **1736/1736 PASS**（`r204-g1-job-detach\h-selftest\logs\selftest-20261228-131914.log`）；Debug selftest **1737/1737 PASS**。
- 本地镜像/dist 同步 1.88.35；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 下一步（NativeEmbedSession 接线设计）
- 普通非日区启动（`useLocale=false`）在 opt-in（如 `GTBOX_OWNED_LAUNCH=1`）时 `OwnedChildProcess.TryStartSuspended(psi, ...)`；记录 OwnedChildProcess 到会话字段；失败回退现有 `Process.Start` 路径。
- `Stop(killGame=true)`：现有 `EndLaunchedProcess`/`CleanupOwnedRemaining` 之后 Dispose OwnedChildProcess（Job kill-on-close 补强自有树清理）；`killGame=false`（用户脱离/接管既存）：调用 `DetachAndRelease()`，不清杀。
- 启动取消/超时/迟到 startTask 路径需同步处理 owned 列表（Job 关闭只清本次自启进程；不碰外部）；adopted existing 永不创建 Job/不杀。
- 需真实嵌入/脱离/关闭回归（先用 env opt-in 灰度），再决定默认启用。
- 仅单机离线；不测「魔女」；未改真实 H/APPDATA；未 push/Release/签名。