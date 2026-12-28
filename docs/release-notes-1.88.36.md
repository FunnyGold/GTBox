# GTBox 1.88.36 更新说明（Round205；本地构建，未 push/未 Release）

## G1/G4：NativeEmbedSession 接入 OwnedJob（opt-in `GTBOX_OWNED_LAUNCH=1`）
- 启动：普通非日区直接启动在 env `GTBOX_OWNED_LAUNCH=1` 时先 `OwnedChildProcess.TryStartSuspended`（CREATE_SUSPENDED→OwnedJob→OwnedProcessIdentity→ResumeThread）；失败/异常回退旧 `Process.Start`（含 shell 回退），不阻断启动。日区 OwnLocale 路径保持原样。
- 会话持有 `_ownedChildren`（`OwnedChildrenCount` 诊断）；重试启动也走同一 Owned/回退逻辑；启动超时/取消的迟到清理与失败清理会 Dispose 自有 Job（只清本次自启树，不碰既有/外部进程）。
- 停止：`Stop(killGame=true)` 在既有 `EndLaunchedProcess`/`CleanupOwnedRemaining` 后 Dispose 自有 Job；`Stop(killGame=false)` 调用 `DetachOwnedChildren`；新增 `ReleaseOwnedForDetach()`；`NativeHostWindow.OnDetachClick` 在 `Detach()` 后调用 `ReleaseOwnedForDetach()`，使“脱离窗口”立即清除 `KILL_ON_JOB_CLOSE` 并释放 Job/Process 句柄，宿主崩溃也不再连带游戏。
- adopted existing 永不创建 Job/不杀；默认 env 未设置时完全走旧路径。
- 真实 harness（`r205-owned-embed\harness`，引用 Core，GoingFlat 4.4.1，隔离 env；调用 `StartAsync`/`Stop`，未执行 Embed 重设父窗口）：
  - owned=1 kill：`session_ok pid=26712 owned_count=1 hwnd=0x460BF8 adopted=False` → `kill_pid_gone=True`，无残留；
  - owned=1 detach：`session_ok pid=6140 owned_count=1 ...` → `detach_pid_alive=True`；测试随后显式结束（无残留）；
  - env 未设 legacy kill：`owned_count=0`、`kill_pid_gone=True`；旧路径正常。
- Debug selftest **1737/1737 PASS**；H 1.88.36 安装/release selftest 见补记。
- 边界：默认关闭；真实 UI 嵌入（SetParent 后关闭/脱离按钮点击）未自动化验收（harness 只验证 StartAsync/Stop 所有权/脱离释放）；`OwnedChildrenCount` 只用于诊断；仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。证据：`docs/evidence/round205-owned-embed-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD 0720a43c重建publish+setup成功；H安装`1.88.36+0720a43c81d3ab3f66dd98bb697d2fafd32fbb23`；H release selftest **1736/1736 PASS**（日志r205-owned-embed\h-selftest\logs\selftest-20261228-134040.log）；Debug selftest **1737/1737**；本地镜像/dist同步1.88.36；GitHub保持45d74f8f（新提交未push）；未Release/签名。
