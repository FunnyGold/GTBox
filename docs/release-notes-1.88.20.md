# GTBox 1.88.20 更新说明（Round184；本地构建，未 push/未 Release）

## G3.5：`godotscript --cheat-panel` F8 面板新增暂停/继续
- 面板第二个按钮“暂停游戏/继续游戏”：暂停保存倍率并设 `Engine.time_scale=0.0`；继续恢复保存倍率；暂停中调速只更新待恢复倍率（`cheat_speed_pending`）；日志 `cheat_paused=true saved_scale=... time_scale=0.0` / `cheat_paused=false time_scale=...`。
- 真机 GoingFlat：F8 后 OCR `时间速度×1 / 暂停游戏`；点击暂停→`继续游戏`；暂停中调速→`时间速度 ×2.0 / 继续游戏`；继续→`暂停游戏 / 时间速度×2.0`；日志按序含 `cheat_paused=true saved_scale=1.0 time_scale=0.0`、`cheat_speed_pending=2.0`、`cheat_paused=false time_scale=2.0`；按PID清理无残留，游戏目录6项不变。
- 新增1断言（并更新旧赋值断言）；Debug selftest 1718/1718；H门禁/安装见补记。
- 仅单机离线自有游戏；全局时间缩放非游戏内暂停，可能影响动画/计时；无游戏专属规则/内存修改/回滚；仅 Godot 4.4.1。证据：docs/evidence/round184-godot-pause-2026-12-28.md。未 push/未签名。
