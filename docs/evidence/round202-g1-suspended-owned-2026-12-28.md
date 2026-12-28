# G1 挂起创建 + Job 原子所有权底座（2026-12-28，Round202）

- 起点：H 安装 1.88.32+77a943b9644873f3b045065a654bae8ddbe4cf53（commit 77a943b9）；本轮产品推进到 1.88.33（本地，未 push/未 Release/未签名）。
- 背景：子智能体 `g1-gap-survey` 长时间无产出并被用户停止；lead 直接做了限定范围 G1/G4 源码调查，报告见 `docs/evidence/g1-g4-gap-2026-12-28.md`。

## 1. 代码改动
- `src/GTBox.Core/Injection/OwnedJob.cs`
  - 新增 `OwnedChildProcess.TryStartSuspended(ProcessStartInfo, out OwnedChildProcess?, out string)`：`CreateProcessW(CREATE_SUSPENDED)` 创建挂起子进程 → 立即 `OwnedJob.Create`/`Assign` → `OwnedProcessIdentity.TryCapture` → `ResumeThread`；任一步失败 `TerminateProcess` 本次新建进程、Dispose Job/Process，返回 false+原因；成功后 `OwnedChildProcess` 持有进程/Job 所有权。
  - 只接受 `UseShellExecute=false`；不传递自定义 Environment（继承当前进程环境）；更新类注释，明确旧 TryStart 竞态与 TryStartSuspended 的边界（仍无入口闸门，不冒充 Early Injector）。
  - P/Invoke：CreateProcessW/ResumeThread/TerminateProcess/CloseHandle + STARTUPINFOW/PROCESS_INFORMATION（位于 OwnedChildProcess 内）。
- `src/GTBox.App/SelfTest.G1OwnedJob.cs`：新增 4 条断言（挂起创建→Job 内运行+身份匹配、TerminateJob 终止、Dispose 幂等、拒绝 UseShellExecute=true/无效 exe）。
- 未改 `NativeEmbedSession`/`NativeHostWindow` 默认启动路径。

## 2. 验证
- Debug selftest：**1733/1733 PASS**（`r202-g1-suspended-owned\selftest-debug3\logs\selftest-20261228-114712.log`）；基线 1.88.32 为 1729，新增 4 断言。
- 测试子进程仅为自有短命 `cmd.exe /d /c ping -n 20 127.0.0.1 > nul`；不依赖网络/游戏/外部进程；不把当前测试进程放入 Job，不按名/PID 清理外部进程。
- 编译过程中修正两处实现问题（P/Invoke 结构体作用域需在 OwnedChildProcess 内；CloseHandle 需在该类内声明），最终 Debug 构建 0 错。

## 3. 最终门禁（已收尾）
- 从干净 HEAD 9cc50bff 重建 publish+setup 成功；H 安装 `1.88.33+9cc50bff2f8b4d56e3b9e621e0643fdaa0f8bed3`；H release selftest **1732/1732 PASS**（`r202-g1-suspended-owned\h-selftest\logs\selftest-20261228-115626.log`）；Debug selftest **1733/1733 PASS**。
- 本地镜像/dist 同步 1.88.33；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与下一步
- `TryStartSuspended` 仍是 G1 合成底座：没有入口闸门、DLL 注入、Rust 原生桥、真实引擎 Hook 或产品 UI 接线；默认游戏启动/嵌入路径未改动。
- 下一步（切片 A）：在 `NativeEmbedSession.StartAsync` 普通直接启动分支接入（先环境开关/失败回退旧 Process.Start，持有 OwnedChildProcess 到会话结束，adopted existing 永不 Job/不杀），并做真实嵌入关闭/取消回归；之后做切片 B（TextBridge/CommandBridge 事件）与切片 C（G4.3 指标/G4.1 状态机）。
- 不杀外部进程；仅单机离线；不测「魔女」；未改真实 H/APPDATA；未 push/Release/签名。
