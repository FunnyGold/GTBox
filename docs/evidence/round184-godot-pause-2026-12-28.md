# Godot F8 工具面板增加暂停/继续按钮真机验证（2026-12-28，Round184）

- 起点 H1.88.19/fdfb5027；本轮产品推进到 **1.88.20**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r184-godot-pause`；按 PID 结束，final 无 GoingFlat 残留；无 override.cfg/未写游戏目录。
- 对象：GoingFlat.exe（Godot 4.4.1；main_scene=`res://ui_alt/main.tscn`）。

## 1. 产品改动（1.88.20）
- `GodotScriptBridge` `--cheat-panel` 面板：
  - 新增 `_cheat_pause_btn: Button`、`_cheat_paused=false`、`_cheat_saved_scale=1.0`；背景尺寸 (220,136)；暂停按钮 `暂停游戏`，位置 (18,116)、size (204,34)、16px 同 fallback 字体，`pressed.connect(_on_cheat_pause)`；`cheat_panel_built speeds=5 buttons=2 initial_scale=...`。
  - `_on_cheat_pause()`：
    - 第一次点击：`_cheat_saved_scale = Engine.time_scale`、`_cheat_paused=true`、`Engine.time_scale=0.0`、按钮文本 `继续游戏`、日志 `cheat_paused=true saved_scale=... time_scale=0.0`；
    - 再点：`_cheat_paused=false`、`Engine.time_scale=_cheat_saved_scale`、按钮文本 `暂停游戏`、日志 `cheat_paused=false time_scale=...`。
  - `_on_cheat_speed()` 修改：若 `_cheat_paused` 则只更新 `_cheat_saved_scale=speed` 和按钮文本，不解除暂停（日志 `cheat_speed_pending=...`）；否则设置 `Engine.time_scale=speed`（日志 `cheat_time_scale=...`）。
  - 面板仍不参与 `--text-map`/`--dump-labels` 扫描。
- `GodotScriptCommand` 的 `--cheat-panel` 提示/帮助更新：时间速度按钮 + 暂停游戏/继续游戏按钮；日志 `cheat_panel_visible/cheat_time_scale/cheat_paused`。
- `SelfTest.GodotScriptBridge.cs` 新增第 7 条断言（暂停/继续按钮/time_scale=0/恢复保存倍率/暂停时调速挂起/日志/buttons=2）；并更新第 6 条旧断言匹配 `var speed = float(...)`/`Engine.time_scale = speed`。
  - 首次 Debug selftest 因第 6 条旧断言匹配旧赋值语句失败 1/1718；修正后 **1718/1718 PASS**（日志 `r184-godot-pause\selftest-debug2\logs\selftest-20261228-023211.log`）。

## 2. 真机 E2E（Debug CLI，`--no-overlay --cheat-panel`，隔离环境）
- 命令：`godotscript --game "<GoingFlat>" --launch --no-overlay --cheat-panel`；CLI exit0；PID31440；窗口 563x1011。
- 约17秒到年龄门；F8 发送后 OCR `GTBox 工具 (F8) / 时间速度×1 / 暂停游戏`（同屏年龄门）。
- 点击“暂停游戏”（OCR 框中心绝对 839,223）后 OCR：`GTBox 工具 (F8) / 时间速度×1 / 继续游戏`；游戏仍显示年龄门（停止推进）。
- 暂停中点击“时间速度”（绝对 838,176）后 OCR：`GTBox 工具 (F8) / 时间速度 ×2.0 / 继续游戏`（倍率待恢复，未解除暂停）。
- 点击“继续游戏”（绝对 838,223）后 OCR：`GTBox 工具 (F8) / 时间速度×2.0 / 暂停游戏`，年龄门继续显示。
- 隔离日志 `appdata\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
  `initialize / font built fallbacks=2 / cheat_panel_built speeds=5 buttons=2 initial_scale=1.0 / change_scene_to_file res://ui_alt/main.tscn => 0 / frames=90 current_scene=AltMain:<Control#...> / cheat_panel_visible=true / cheat_paused=true saved_scale=1.0 time_scale=0.0 / cheat_speed_pending=2.0 / cheat_paused=false time_scale=2.0`
- 证据截图/OCR：`r184-godot-pause\p0-before.png`、`p1-panel.png`、`p2-paused.png`、`p3-paused-speed.png`、`p4-resumed.png` 及同名 `.ocr.json`；按 PID 清理无残留；未改 PCK/EXE/存档；游戏目录 6 项不变。

## 3. 边界与风险
- **仅单机离线自有游戏**；`Engine.time_scale=0` 暂停是全局时间缩放（非游戏内暂停菜单/非暂停进程），可能影响游戏动画/计时/网络等；严禁联机/竞技/反作弊/DRM；风险自担。
- 仅时间速度+暂停两个按钮，无游戏专属作弊规则/内存读写/暂停菜单/无敌/资源修改/改键/回滚；关闭游戏或重启恢复默认 time_scale/暂停状态；暂停中 F8/按钮输入在当前样本验证可用，不代表所有游戏（如游戏自行禁用输入/低帧率）都可用。
- 面板显示 `×2.0`（float 字符串）与初始 `×1` 格式略不同；面板不参与文本映射/采集；`--overlay-text` 仍可能被 OCR 看到，可用 `--no-overlay`。
- 仅 GoingFlat/Godot 4.4.1 实测；4.6.3 `--script` 不生效（默认拒绝）；系统字体运行时加载不打包；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
