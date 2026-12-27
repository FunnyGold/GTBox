# Godot F8 规则结果状态 Label 真机验证 + GDScript 三元语法修复（2026-12-28，Round186）

- 起点 H1.88.21/230d851f；本轮产品推进到 **1.88.22**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r186-godot-rule-status`；按 PID 结束，final 无 GoingFlat 残留；无 override.cfg/未写游戏目录。
- 对象：GoingFlat.exe（Godot 4.4.1；main_scene=`res://ui_alt/main.tscn`）；规则文件沿用 `rules.json`（三倍速/引擎类/主场景类）。

## 1. 产品改动（1.88.22）
- `GodotScriptBridge` F8 面板：
  - 新增 `var _cheat_status: Label = null`。
  - `_build_cheat_panel`：仅当 `_cheat_rules.size() > 0` 时，背景/面板高度为 `136 + 规则数*40 + 34`，并在规则按钮下方添加状态 Label（同 fallback 字体，14px，浅绿，position=(18,154+n*40)，size (204,28)，初始文本 `结果: 就绪`）。
  - `_on_cheat_rule`：
    - target 为空：日志 `cheat_rule_target_null=...` + 状态 `错误: 目标为空`；
    - 解析失败：日志 `cheat_rule_parse_error=...` + 状态 `错误: 解析失败`；
    - 执行后：状态 `结果: ` + `str(rv)`（如 `结果: Control`、`结果: Engine`、`结果: <null>`）；日志 `cheat_rule_result/error/time_scale` 保持。
  - 无规则（仅速度/暂停面板）布局不变（136 高，不添加状态 Label）。
- `SelfTest.GodotScriptBridge.cs` 新增第 9 条断言（状态 Label 变量/高度公式/初始文本/成功结果/两类错误提示）；`--cheat-rules` 旧断言保持。
  - Debug selftest **1720/1720 PASS**（日志 `r186-godot-rule-status\selftest-debug\logs\selftest-20261228-031606.log`）。

## 2. 测试中发现并修复的真实语法问题
- 初版把“有规则时 +34 高”写成 C 风格三元 `(_cheat_rules.size() > 0 ? 34 : 0)`；**GDScript 不支持 `? :`**（条件表达式是 `a if cond else b`）。结果生成脚本解析失败：游戏无窗口/无 `gtbox_runtime.log`（第一轮 E2E 无窗口；第二轮等待 24s 仍无窗口/无日志）。
- 改为 `(34 if _cheat_rules.size() > 0 else 0)` 并更新自测断言后，脚本正常初始化、面板/规则/日志全部工作。说明：生成脚本的语法错误在 4.4.1 下会让 `--script` 主循环失败且没有 GTBox 日志；后续改模板需用 selftest+真机同时验证。
- 另：等待窗口时曾把早期 GODOT 启动画面当成就绪，过早在 splash 按 F8 导致面板未开；改为轮询 OCR 直到年龄门出现（约9秒）后再发 F8，稳定成功。

## 3. 真机 E2E（Debug CLI，`--no-overlay --cheat-rules rules.json`，隔离环境）
- CLI exit0；PID30540；窗口 563x1011。
- 轮询到年龄门（OCR `BEFORE WE START / Are you.i8 or older? / ... / Yes,I'm18orolder / No`）。
- 发 F8 后 OCR（`s1-panel.png`）：
  `Going Flat / 03:13 / GTBoX工具 (F8) / 时间速度 ×1 / 暂停游戏 / 三倍速 / 引擎类 / 主场景类 / 结果：就绪 / ...` → 状态 Label 初始“结果：就绪”。
- 按 OCR 框中心点击“主场景类”（绝对 839,373）后 OCR：
  `... / 主场景类 / 结果：Control / ...` → 成功结果显示 `结果：Control`。
- 点击“引擎类”（绝对 839,322）后 OCR：
  `... / 引擎类 / 主场景类 / 结果：Engine / ...` → 成功结果显示 `结果：Engine`。
- 日志 `appdata\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
  `initialize / font built fallbacks=2 / cheat_panel_built speeds=5 buttons=2 rules=3 initial_scale=1.0 / change_scene_to_file res://ui_alt/main.tscn => 0 / frames=90 current_scene=AltMain:<Control#...> / cheat_panel_visible=true / cheat_rule_start label=主场景类 target=current_scene / cheat_rule_result=Control / cheat_rule_error= / cheat_rule_time_scale=1.0 / cheat_rule_start label=引擎类 target=engine / cheat_rule_result=Engine / cheat_rule_error= / cheat_rule_time_scale=1.0`
- 证据截图/OCR：`r186-godot-rule-status\s0-age.png`、`s1-panel.png`、`s2-scene.png`、`s3-engine.png` 及同名 `.ocr.json`；按 PID 清理无残留；未改 PCK/EXE/存档；游戏目录 6 项不变。

## 4. 边界与风险
- 状态 Label 仅显示最后一次规则执行结果（`结果: <值>`）或简短错误（`错误: 目标为空`/`错误: 解析失败`）；不显示完整错误文本/时间戳；速度/暂停按钮不改状态 Label（仍显示上次规则结果或“就绪”）。
- 无规则时面板不显示状态 Label（保持 136 高）；规则最多8条、无滚动；文本过长可能被 Label 宽度 (204) 截断（本次 Control/Engine 可读）。
- **仅单机离线自有游戏**；用户表达式无沙箱/仅单表达式/点击时才解析；无内置游戏规则/无回滚；作弊/修改风险自担；严禁联机/竞技/反作弊/DRM。
- 仅 GoingFlat/Godot 4.4.1 实测；4.6.3 `--script` 不生效（默认拒绝）；系统字体运行时加载不打包；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
