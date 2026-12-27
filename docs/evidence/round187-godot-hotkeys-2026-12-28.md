# Godot 规则热键 F1..F12 `godotscript --cheat-rules key` 真机验证（2026-12-28，Round187）

- 起点 H1.88.22/1df70f28；本轮产品推进到 **1.88.23**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r187-godot-hotkeys`；按 PID 结束，final 无 GoingFlat 残留；无 override.cfg/未写游戏目录。
- 对象：GoingFlat.exe（Godot 4.4.1；main_scene=`res://ui_alt/main.tscn`）。

## 1. 产品改动（1.88.23）
- `GodotCheatRule` record 增加可选 `Key`（`string? Key = null`）。
- `--cheat-rules <JSON>` 每项新增可选 `"key":"F1".."F12"`：
  - CLI 规范化大写并校验仅 F1..F12；非法 key → 明确报错 exit1；缺省无热键；重复键未禁止（同时触发各自规则）。
  - 打印规则数 + 带热键规则数。
  - 规则 JSON 内嵌 `"key": "F9"`（仅在提供时）；其余字段同前。
- 生成脚本：
  - `var _cheat_key_down = []`；`_build_cheat_panel` 为每条规则 append(false)。
  - `_key_code(k)`：`match` 映射 F1..F12 → KEY_F1..KEY_F12，其它返回 -1。
  - `_process` 在 `CHEAT_PANEL` 分支内遍历规则：读取 `key`，解析 keycode，`Input.is_key_pressed(kc)`；按下沿（pressed and not _cheat_key_down[i]）置位并写 `cheat_rule_hotkey=<键> label=<规则>`，然后调用 `_on_cheat_rule(i)`（与点击按钮同路径：目标解析/Expression/`cheat_rule_start/result/error/time_scale`/状态 Label 更新）；松开复位 `_cheat_key_down[i]=false` 防连发。
  - 面板按钮点击仍可用；状态 Label 同步显示热键执行结果。
- `SelfTest.GodotScriptBridge.cs` 新增第 10 条断言（key 序列化/`_cheat_key_down`/`cheat_rule_hotkey=`/`Input.is_key_pressed(kc)`/`_key_code` 映射 F9/F12/松开复位）；`三倍速` 测试规则加 `"F9"` 并保留原 rulesOk 断言。
  - Debug selftest **1721/1721 PASS**（日志 `r187-godot-hotkeys\selftest-debug\logs\selftest-20261228-033329.log`）。

## 2. 真机 E2E（Debug CLI，`--no-overlay --cheat-rules rules-hotkey.json`，隔离环境）
- 规则 `r187-godot-hotkeys\rules-hotkey.json`：
  ```json
  [
    {"label":"三倍速","target":"engine","expr":"set('time_scale', 3.0)","key":"F9"},
    {"label":"主场景类","target":"current_scene","expr":"get_class()"}
  ]
  ```
- CLI exit0，stdout：`自定义规则：2 条按钮（其中 1 条带 F1..F12 热键；...）`；PID11152；窗口 563x1011。
- 约9秒等到年龄门；**不打开 F8 面板**，窗口前置后按 F9（`keybd_event VK_F9` 按住 300ms 松开）：
  - 截图 `h0-after-f9.png` OCR 仅年龄门（面板未显示，符合预期）。
  - 隔离日志 `appdata\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
    `initialize / font built fallbacks=2 / cheat_panel_built speeds=5 buttons=2 rules=2 initial_scale=1.0 / change_scene_to_file res://ui_alt/main.tscn => 0 / frames=90 current_scene=AltMain:<Control#...> / cheat_rule_hotkey=F9 label=三倍速 / cheat_rule_start label=三倍速 target=engine / cheat_rule_result=<null> / cheat_rule_error= / cheat_rule_time_scale=3.0`
    → **F9 在面板关闭时触发了规则 0，Engine.time_scale 设为 3.0，无错误**；单次按键只记录一次 `cheat_rule_hotkey`（防连发/按下沿）。
- 随后按 F8 打开面板，截图 `h1-panel.png` OCR：
  `GTBoX工具 (F8) / 时间速度×1 / 暂停游戏 / 三倍速 / 主场景类 / 结果:<null> / ...`；日志 `cheat_panel_visible=true`。
  → 热键执行后状态 Label 同步显示 `结果:<null>`（hty 三倍速 set 返回 null）。
- 按 PID 清理无残留；未改 PCK/EXE/存档；游戏目录 6 项不变；无 override.cfg。

## 3. 边界与风险
- **仅单机离线自有游戏**；热键/按钮执行用户提供的 GDScript Expression，无沙箱/仅单表达式/点击或按键时才解析；作弊/修改风险自担；严禁联机/竞技/反作弊/DRM。
- 热键仅 F1..F12；**F8 保留为面板开关**，若规则 key 也设为 F8 则同帧可能同时切换面板并触发规则（未禁止重复/F8；不建议）；重复 key 不禁止，多个规则会同时触发；无修饰键（Ctrl/Alt/Shift）组合；热键在游戏失焦时不触发；按下沿防连发，但低帧率下极短按键可能漏检。
- 规则按钮/状态 Label 与热键共用 `_on_cheat_rule`；无内置游戏规则/无回滚/无持久化；仅最多8条、label≤32、无滚动。
- 仅 GoingFlat/Godot 4.4.1 实测；4.6.3 `--script` 不生效（默认拒绝）；系统字体运行时加载不打包；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
