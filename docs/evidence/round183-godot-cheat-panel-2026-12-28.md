# Godot F8 工具面板 `godotscript --cheat-panel` 真机验证（2026-12-28，Round183）

- 起点 H1.88.18/fb23ec14；本轮产品推进到 **1.88.19**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r183-godot-cheat-panel`；按 PID 结束，final 无 GoingFlat 残留；无 override.cfg/未写游戏目录。
- 对象：GoingFlat.exe（Godot 4.4.1；main_scene=`res://ui_alt/main.tscn`）。

## 1. 产品改动（1.88.19）
- `GodotScriptBridge.BuildBootScript/Generate` 新增 `cheatPanel`（默认 false）：
  - 生成 `const CHEAT_PANEL = true/false`；vars：`_cheat_layer: CanvasLayer`、`_cheat_btn: Button`、`_cheat_open`、`_f8_down`、`_cheat_idx=0`、`_cheat_speeds=[1.0,2.0,4.0,8.0,0.5]`。
  - `_build_cheat_panel()`（在 `_initialize` 调；内部若 `not CHEAT_PANEL` 直接 return）：CanvasLayer layer=260；ColorRect 深色背景 position (10,40) size (220,100)；Label `GTBox 工具 (F8)`（字体 `_ensure_font()`，16px 黄色，position (18,46)）；Button `时间速度 ×1`（同字体，16px，position (18,78) size (204,36)），`pressed.connect(_on_cheat_speed)`；初始 `visible=false`；`root.add_child`；日志 `cheat_panel_built speeds=5 initial_scale=...`。
  - `_on_cheat_speed()`：`_cheat_idx=(_cheat_idx+1)%_cheat_speeds.size()`；`Engine.time_scale=float(_cheat_speeds[_cheat_idx])`；更新按钮文本 `时间速度 ×` + `str(speed)`；日志 `cheat_time_scale=...`。
  - `_process`：`Input.is_key_pressed(KEY_F8)` 边沿检测切换 `_cheat_open`/`_cheat_layer.visible`，日志 `cheat_panel_visible=true/false`。
  - `_apply_text_map()` 遍历时遇到 `_cheat_layer` 或其子孙 `continue`（不参与文本映射/标签采集）。
- `GodotScriptCommand` 新增 `--cheat-panel` 开关（在 Generate 前读取）；打印“F8工具面板：已启用（F8 显示/隐藏；按钮循环设置 Engine.time_scale ×1→×2→×4→×8→×0.5；日志 cheat_panel_visible/cheat_time_scale；单机离线自有游戏）”；用法/帮助补充。
- `SelfTest.GodotScriptBridge.cs` 新增第 6 条断言：`const CHEAT_PANEL = true`、`Input.is_key_pressed(KEY_F8)`、`_cheat_layer.layer = 260`、`_cheat_btn.pressed.connect(_on_cheat_speed)`、`Engine.time_scale = float(_cheat_speeds[_cheat_idx])`、`cheat_panel_visible=`、`cheat_time_scale=`、`时间速度 ×`、`_cheat_layer.is_ancestor_of(node)`。Debug selftest **1717/1717 PASS**（日志 `r183-godot-cheat-panel\selftest-debug\logs\selftest-20261228-021410.log`）。

## 2. 真机 E2E（Debug CLI，`--no-overlay --cheat-panel`，隔离环境）
- 命令：`godotscript --game "<GoingFlat>" --launch --no-overlay --cheat-panel`；CLI exit0；PID31140。
- 约 17 秒后主场景年龄门可见，窗口 563x1011；**F8 前**截图 OCR：`Going Flat / 02:11 / BEFOREWESTART / Are you i8 or older? / Going Flatisan adult storywith explicit / content. / Yes,I'm18orolder / No`（无面板）。
- `SetForegroundWindow` 后发送 F8（`keybd_event VK_F8` down/up）：等 1.2s 截图 OCR：
  `Going Flat / 02:11 / GTBox 工具 (F8) / 时间速度 ×1 / Are you 18 or older? / Going Flatisan adult storywith explicit / content. / Yes,I'm18orolder` → **F8 面板显示，与游戏年龄门同屏**。
- 按 OCR 框中心点击“时间速度 ×1”（窗口绝对坐标 838,176，窗口相对约 160,154）：等 1.5s 截图 OCR：
  `Going Flat / 02:11 / GTBox 工具 (F8) / 时间速度 ×2.0 / Are you 18 or older? / ... / Yes,I'm18orolder / No` → 按钮文本更新为 ×2.0，年龄门仍正常。
- 隔离日志 `appdata\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
  `initialize / font built fallbacks=2 / cheat_panel_built speeds=5 initial_scale=1.0 / change_scene_to_file res://ui_alt/main.tscn => 0 / frames=90 current_scene=AltMain:<Control#...> / cheat_panel_visible=true / cheat_time_scale=2.0`
- 截图/OCR 证据：`r183-godot-cheat-panel\before-f8.png`、`after-f8.png`、`after-click.png` 及同名 `.ocr.json`；按 PID 清理无残留；未改 PCK/EXE/存档；游戏目录 6 项不变。

## 3. 边界与风险
- **仅单机离线自有游戏**；面板修改 `Engine.time_scale` 是运行时作弊/加速工具，严禁联机/竞技/反作弊/DRM；风险由使用者承担。
- 仅一个“时间速度”按钮（循环 ×1→×2→×4→×8→×0.5）；无游戏专属作弊规则、内存读写、暂停/无敌/资源修改等；无回滚/恢复（关闭游戏或重启恢复默认 time_scale）；F8 仅在面板启用时监听、无改键。
- 面板字体使用系统字体 fallback 链（微软雅黑+Segoe UI Emoji+SimSun-ExtB，运行时加载不打包）；按钮显示 `×2.0`（float 字符串）与初始 `×1` 格式略不同，属显示细节。
- 面板节点不参与 `--text-map`/`--dump-labels`（`_cheat_layer` 子树跳过）；但若同时 `--overlay-text` 诊断条仍可能被 OCR 看到，可用 `--no-overlay`。
- 仅 GoingFlat/Godot 4.4.1 实测；4.6.3 `--script` 不生效（默认拒绝）；无 F8 面板以外的 UI/多窗口/手柄/改键；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
