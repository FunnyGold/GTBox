# NativeEmbedSession 接入 OwnedJob（opt-in）（2026-12-28，Round205）

- 起点：H 安装 1.88.35+ae22e13a26a8b889327b1f5348b85c5c8b48f3a4（commit ae22e13a）；本轮产品推进到 1.88.36（本地，未 push/未 Release/未签名）。
- 目标：G1/G4 —— 将 Round202 的 `TryStartSuspended` 与 Round204 的 `DetachAndRelease` 接入真实 `NativeEmbedSession`，先以 env `GTBOX_OWNED_LAUNCH=1` opt-in 灰度，默认保持旧路径。

## 1. 代码改动
- `src/GTBox.Core/Runtime/NativeEmbedSession.cs`
  - 新增 `OwnedLaunchOptIn()`（`GTBOX_OWNED_LAUNCH=1/true`）、`_ownedChildren`、`OwnedChildrenCount` 诊断、构造器可选 `ownedChildren` 参数、`TryStartOwned`、`DisposeOwnedChildren`、`DetachOwnedChildren`、`ReleaseOwnedForDetach()`。
  - `StartAsync`：普通非日区 `startTask` 在 opt-in 时先 `TryStartOwned`，失败回退 `Process.Start`（含既有 shell 回退）；重试启动同样；成功会话携带 owned 列表。
  - 启动超时/取消的迟到 ContinueWith、主清理、外层失败 catch 均 `DisposeOwnedChildren`；`Stop(true)` 在既有清理后 Dispose 自有 Job；`Stop(false)`/`ReleaseOwnedForDetach()` 走 `DetachAndRelease`（不杀）；`Dispose` 清理剩余自有 Job。
  - 日区 OwnLocale 路径与 adopted existing 路径不做 Job 绑定。
- `src/GTBox.App/NativeHostWindow.xaml.cs`：`OnDetachClick` 在 `_session?.Detach()` 后调用 `_session?.ReleaseOwnedForDetach()`。
- 未改默认路径（env 未设时行为同 1.88.35）；无新 selftest 计数（仍 Debug 1737 / H 1736）。

## 2. 验证
### 2.1 Debug selftest
- **1737/1737 PASS**（`r205-owned-embed\selftest-debug2\logs\selftest-20261228-133241.log`）。

### 2.2 真实 harness（`r205-owned-embed\harness`，Core 项目引用）
- 游戏：GoingFlat 4.4.1（`E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe`），隔离 `GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA`；调用 `NativeEmbedSession.StartAsync(game, 60s, ..., "", 1280, 720)`，随后直接 `Stop`；**未做 Embed/SetParent**。
- `GTBOX_OWNED_LAUNCH=1` + kill：
  - `mode=kill env_owned=1`
  - `session_ok pid=26712 owned_count=1 hwnd=0x460BF8 adopted=False`
  - `kill_pid_gone=True`；收尾 `procs=none`。
- `GTBOX_OWNED_LAUNCH=1` + detach（`Stop(false)`）：
  - `mode=detach env_owned=1`
  - `session_ok pid=6140 owned_count=1 hwnd=0x730ACE adopted=False`
  - `detach_pid_alive=True`（随后 harness 显式 Kill 自身测试 PID）；收尾无残留。
- env 未设 + kill（legacy 对照）：
  - `mode=kill env_owned=`
  - `session_ok pid=3180 owned_count=0 hwnd=0x2A0BA6 adopted=False`
  - `kill_pid_gone=True`；收尾 `procs_final=none`。
- 三次运行均 exit 0；无残留 GoingFlat 进程；未修改游戏目录/存档；未触碰真实 APPDATA。

## 3. 最终门禁（已收尾）
- 从干净 HEAD 0720a43c 重建 publish+setup 成功；H 安装 `1.88.36+0720a43c81d3ab3f66dd98bb697d2fafd32fbb23`；H release selftest **1736/1736 PASS**（`r205-owned-embed\h-selftest\logs\selftest-20261228-134040.log`）；Debug selftest **1737/1737 PASS**。
- 本地镜像/dist 同步 1.88.36；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与下一步
- opt-in 默认关闭；真实 UI 嵌入后的窗口重启/关闭/“脱离窗口”按钮点击未自动化验收；harness 只验证 `StartAsync`/`Stop`/`DetachAndRelease` 所有权语义（`DetachOwnedChildren` 与 `ReleaseOwnedForDetach` 同一路径）。
- 启动超时/取消/迟到清理中的 Owned 路径以代码走查+既有 selftest 为主，未构造真实迟到场景；`TryStartSuspended` 的 shell fallback 不适用（回退旧 Process.Start）。
- 下一步：在真实 GTBox UI 用 env 灰度（嵌入 GoingFlat/小样本，测试关闭→游戏退出、脱离→游戏继续、取消→清理、无残留），通过后再考虑默认启用；随后做 G1 TextBridge/CommandBridge 事件。
- 仅单机离线；不测「魔女」；未改真实 H/APPDATA；未 push/Release/签名。
