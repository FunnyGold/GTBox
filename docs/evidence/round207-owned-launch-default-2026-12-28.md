# NativeEmbedSession OwnedLaunch 默认启用（2026-12-28，Round66）

- 起点：H 安装 1.88.37+b6656b77690a3ba580a5342ec7f31ac69c2f181f（commit b6656b77）；本轮产品推进到 1.88.38（本地，未 push/未 Release/未签名）。
- 目标：G1/G4 —— 经过 Round205 opt-in 真实 harness 验证后，将 OwnedJob 挂起创建接入设为默认启用，同时保留显式 opt-out 旧路径。

## 1. 代码改动
- `src/GTBox.Core/Runtime/NativeEmbedSession.cs`
  - `OwnedLaunchOptIn()`：env `GTBOX_OWNED_LAUNCH` 未设置/空白时返回 true（默认启用）；`0`/`false` 返回 false（legacy Process.Start）；其它值返回 true（`1`/`true` 显式启用兼容）。日区 `useLocale` 路径不经过 OwnedLaunch。
  - 其余 Round205 所有权实现保持不变：普通启动/重试优先 `TryStartOwned`，失败回退 `Process.Start`；启动超时/取消失败/迟到清理 Dispose 自有 Job；`Stop(true)` 清理自有 Job；`Stop(false)`/`ReleaseOwnedForDetach` 走 `DetachAndRelease`；`NativeHostWindow.OnDetachClick` 调用 `ReleaseOwnedForDetach`。
- 未新增 selftest 断言（Debug 仍 1740、H 仍 1739）；新增真实 harness 覆盖 `Embed` 重设父窗口。

## 2. Harness 扩展与验证
- 扩展 `r205-owned-embed\harness\Program.cs`：新增 `embed-kill`/`embed-detach` 模式，用 Win32 `CreateWindowExW("STATIC", ...)` 创建宿主窗口，调用 `session.Embed(host)`；随后 `Stop(true)` 或 `Detach()+ReleaseOwnedForDetach()`；最后销毁宿主并显式清理测试游戏 PID。
- 真实运行（GoingFlat 4.4.1，隔离 `GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA`；每次无残留）：
  1) 默认（env 未设）embed-kill：`session_ok pid=25636 owned_count=1 hwnd=0x550B28 adopted=False`；`embed_ok=True embedded=True msg=已嵌入游戏窗口`；`kill_pid_gone=True owned_after=0`；exit0，无残留。
  2) 默认 embed-detach：`session_ok pid=8712 owned_count=1 hwnd=0x5D0BA6 adopted=False`；`embed_ok=True embedded=True`；`detach_embedded=False owned_before=1 owned_after=0 detach_pid_alive=True`；exit0，测试显式 Kill 后无残留。
  3) `GTBOX_OWNED_LAUNCH=0` embed-kill：`session_ok pid=11216 owned_count=0 hwnd=0x690AEA adopted=False`；`embed_ok=True embedded=True`；`kill_pid_gone=True owned_after=0`；exit0，无残留。
- 对照 Round205 opt-in（`GTBOX_OWNED_LAUNCH=1`）StartAsync/Stop kill/detach/legacy 结果见 `round205-owned-embed-2026-12-28.md`。
- Debug selftest：**1740/1740 PASS**（`r206-owned-default\selftest-debug\logs\selftest-20261228-141931.log`）。

## 3. 最终门禁（已收尾）
- 从干净 HEAD 92bf9e5c 重建 publish+setup 成功；H 安装 `1.88.38+92bf9e5cf623b35fc28ece239650b69de0091bad`；H release selftest **1739/1739 PASS**（`r206-owned-default\h-selftest\logs\selftest-20261228-142706.log`）；Debug selftest **1740/1740 PASS**。
- 本地镜像/dist 同步 1.88.38；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与下一步
- 真实 WPF `NativeHostWindow` 窗口/“脱离窗口”按钮点击、GTBox 主 UI 选游戏注入运行的完整点击路径尚未自动化（harness 验证 `StartAsync`/`Embed`/`Stop`/`Detach`/`ReleaseOwnedForDetach` 会话层；按钮 handler 代码只调用同一方法）。
- 仅 GoingFlat 4.4.1 单一样本 + 默认类 Win32 宿主；其它引擎/启动器/Unity/Godot 启动门控未在此轮重跑；默认启用后若 `TryStartSuspended` 失败会回退旧 `Process.Start` 并写日志。
- 日区 OwnLocale 启动仍走原路径（无 OwnedJob）；adopted existing 不绑 Job、不杀。
- 仅单机离线；不测「魔女」；未改真实 H/APPDATA；未 push/Release/签名。
