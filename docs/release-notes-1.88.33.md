# GTBox 1.88.33 更新说明（Round202；本地构建，未 push/未 Release）

## G1：挂起创建 + Job 原子所有权底座
- `OwnedChildProcess.TryStartSuspended`：`CreateProcessW(CREATE_SUSPENDED)` 创建自有子进程 → 绑定 `OwnedJob` → 捕获 `OwnedProcessIdentity` → `ResumeThread`，消除旧 `Process.Start`→`Assign` 的启动竞态；失败只清理本次新建进程/关闭 Job；仅 `UseShellExecute=false`、继承当前环境（不支持自定义 Environment 块）；成功所有权交给返回的 `OwnedChildProcess`。
- `SelfTest.G1OwnedJob.cs` 新增 4 条断言：挂起创建后进程在 Job 内且身份匹配并运行、`TerminateJob` 终止、`Dispose` 幂等、拒绝 `UseShellExecute=true`/无效 exe 返回原因。
- Debug selftest **1733/1733 PASS**；H 1.88.33 安装/release selftest 见补记。
- 同时完成 lead 限定范围 G1/G4 现状调查：`docs/evidence/g1-g4-gap-2026-12-28.md`（G1 合成桥已有、TextBridge/CommandBridge 未定义；NativeEmbedSession 成熟但普通 `Process.Start` 未绑定 Job；G4.1 一体化状态机/G4.3 指标缺失）。
- 边界：仍为合成底座，`NativeEmbedSession`/`NativeHostWindow` 默认启动路径**未改动**；无入口闸门/DLL 注入/Rust 原生桥/真实引擎 Hook/产品 UI 接线；不杀外部进程；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。

## 最终门禁/安装补记
- 从干净HEAD 9cc50bff重建publish+setup成功；H安装`1.88.33+9cc50bff2f8b4d56e3b9e621e0643fdaa0f8bed3`；H release selftest **1732/1732 PASS**（含TryStartSuspended 4断言；日志r202-g1-suspended-owned\h-selftest\logs\selftest-20261228-115626.log）；Debug selftest **1733/1733**；本地镜像/dist同步1.88.33；GitHub保持45d74f8f（新提交未push）；未Release/签名。
