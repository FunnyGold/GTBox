# GTBox 1.88.38 更新说明（Round66；本地构建，未 push/未 Release）

## G1/G4：NativeEmbedSession OwnedLaunch 默认启用（opt-out）
- `NativeEmbedSession.OwnedLaunchOptIn()` 默认返回 true：普通非日区直接启动默认先 `OwnedChildProcess.TryStartSuspended`（CREATE_SUSPENDED→OwnedJob→身份→Resume），失败/异常回退旧 `Process.Start`（含 shell 回退），不阻断启动。
- 显式 `GTBOX_OWNED_LAUNCH=0` 或 `false` 可退回 legacy 旧路径；`1`/`true` 仍显式启用；日区 OwnLocale 路径与 adopted existing 不变。
- 既有所有权语义：`Stop(killGame=true)` 清理后用 Job kill-on-close 兜底自有树；`Stop(false)`/`ReleaseOwnedForDetach()`/NativeHostWindow 脱离按钮调用 `DetachAndRelease` 清除 KILL_ON_JOB_CLOSE 后释放句柄，不杀游戏。
- 真实 harness（`r205-owned-embed\harness`，Core 引用，GoingFlat 4.4.1，隔离 env，含 `Embed` 到 Win32 宿主窗口）：
  - 默认 embed-kill：`pid=25636 owned_count=1 embed_ok=True embedded=True` → `kill_pid_gone=True owned_after=0`，无残留；
  - 默认 embed-detach：`pid=8712 owned_count=1 embed_ok=True embedded=True` → `detach_embedded=False owned_before=1 owned_after=0 detach_pid_alive=True`（随后测试显式结束），无残留；
  - `GTBOX_OWNED_LAUNCH=0` embed-kill：`pid=11216 owned_count=0 embed_ok=True embedded=True` → `kill_pid_gone=True`，无残留。
- Debug selftest **1740/1740 PASS**；H 1.88.38 安装/release selftest 见补记。
- 边界：真实 GTBox WPF UI 冒烟已通过（见 Round208/补记：默认 env 点击 `RunModeButton`→嵌入模式→以所选方式运行→嵌入；关闭宿主游戏退出；覆盖层真实点击“脱离窗口”后关闭宿主游戏仍存活；游戏目录未变；测后无残留）；日区 OwnLocale 启动不走此路径；默认启用后若某游戏挂起创建失败会回退旧路径并记日志；仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。证据：`docs/evidence/round207-owned-launch-default-2026-12-28.md`、`docs/evidence/round208-owned-ui-smoke-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD 92bf9e5c重建publish+setup成功；H安装`1.88.38+92bf9e5cf623b35fc28ece239650b69de0091bad`；H release selftest **1739/1739 PASS**（日志r206-owned-default\h-selftest\logs\selftest-20261228-142706.log）；Debug selftest **1740/1740**；真实harness embed-kill/embed-detach/opt-out通过；本地镜像/dist同步1.88.38；GitHub保持45d74f8f（新提交未push）；未Release/签名。
