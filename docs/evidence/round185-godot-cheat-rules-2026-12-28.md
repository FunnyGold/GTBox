# Godot F8 自定义规则按钮 `godotscript --cheat-rules` 真机验证（2026-12-28，Round185）

- 起点 H1.88.20/a217b678；本轮产品推进到 **1.88.21**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r185-godot-cheat-rules`；按 PID 结束，final 无 GoingFlat 残留；无 override.cfg/未写游戏目录。
- 对象：GoingFlat.exe（Godot 4.4.1；main_scene=`res://ui_alt/main.tscn`）。

## 1. 产品改动（1.88.21）
- 新增 `GodotCheatRule(string Label, string Target, string Expr)` record。
- `GodotScriptBridge.BuildBootScript/Generate` 新增 `cheatRules`：
  - 生成 `var _cheat_rules = [ {"label": "...", "target": "...", "expr": "..."}, ... ]`（空数组 `[]`；标签/目标/表达式用 `EscapeGd` 转义，支持引号/反斜杠/换行）。
  - `_build_cheat_panel`：背景高度 `136 + _cheat_rules.size() * 40`；在速度/暂停按钮后为每条规则建 Button（同 fallback 字体 16px，`position=(18,154+i*40)`、size (204,34)、`pressed.connect(_on_cheat_rule.bind(i))`）；日志 `cheat_panel_built speeds=5 buttons=2 rules=N initial_scale=...`。
  - 目标解析抽为 `_resolve_target_name(t)`：`engine`→Engine；`scene`/空→self；`current_scene`→current_scene；`autoload:Name`→`root.get_node_or_null(Name)`；`node:Path`→去掉 `/root/` 前缀后 `root.get_node_or_null(path)`；其它→null。`_resolve_eval_target()` 改为调用它。
  - `_on_cheat_rule(index)`：读取 label/target/expr；写 `cheat_rule_start label=... target=...`；base 空写 `cheat_rule_target_null=...` 返回；`Expression.new().parse(expr)` 失败写 `cheat_rule_parse_error=...` 返回；否则 `execute([], base)`，写 `cheat_rule_result=...`、`cheat_rule_error=...`、`cheat_rule_time_scale=...`。错误只记日志，不中断脚本。
- `GodotScriptCommand` 新增 `--cheat-rules <JSON>`：
  - JSON 数组，每项对象：必填非空 `label`（≤32字符）与 `expr`，`target` 可省略默认 `scene`；最多 8 条；非法JSON/非数组/空 rules/字段缺失/label过长 → 明确报错 exit1。
  - `--cheat-rules` 自动启用 `--cheat-panel`（无需再写）；打印规则数量与“日志 cheat_rule_*；单机离线自有游戏，作弊/修改风险自担”。
  - 用法/帮助补充；Round179版本门保持（仅默认 Godot 4.4.x）。
- `SelfTest.GodotScriptBridge.cs` 新增第 8 条断言（规则数组生成/转义/按钮 bind/面板增高/`_resolve_target_name`/`cheat_rule_*`日志）；更新 eval 旧断言匹配 `_resolve_target_name` 重构后的 `if t == "engine":`。
  - Debug selftest **1719/1719 PASS**（日志 `r185-godot-cheat-rules\selftest-debug\logs\selftest-20261228-025101.log`）。

## 2. 真机 E2E（Debug CLI，隔离环境）
- 规则文件 `r185-godot-cheat-rules\rules.json`：
  ```json
  [
    {"label":"三倍速","target":"engine","expr":"set('time_scale', 3.0)"},
    {"label":"引擎类","target":"engine","expr":"get_class()"},
    {"label":"主场景类","target":"current_scene","expr":"get_class()"}
  ]
  ```
- 命令：`godotscript --game "<GoingFlat>" --launch --no-overlay --cheat-rules goingflat-rules.json`（`--cheat-rules` 自动启用 F8 面板）；CLI exit0；PID20176；窗口 563x1011。
- 约17秒到年龄门；发 F8 后截图 OCR（`r1-panel.png`）：
  `Going Flat / 02:47 / GTBoX 工具 (F8) / 时间速度×1 / 暂停游戏 / 三倍速 / 引擎类 / 主场景类 / ... / Yes,I'm18orolder / No`
  → 固定两按钮 + 3 个规则按钮全部显示，与游戏年龄门同屏。
- 按 OCR 框中心依次点击：
  - “主场景类”（绝对 839,373）→ 日志 `cheat_rule_start label=主场景类 target=current_scene`、`cheat_rule_result=Control`、`cheat_rule_error=`、`cheat_rule_time_scale=1.0`
  - “三倍速”（绝对 839,271）→ `cheat_rule_start label=三倍速 target=engine`、`cheat_rule_result=<null>`、`cheat_rule_error=`、`cheat_rule_time_scale=3.0`
  - “引擎类”（绝对 839,322）→ `cheat_rule_start label=引擎类 target=engine`、`cheat_rule_result=Engine`、`cheat_rule_error=`、`cheat_rule_time_scale=3.0`
- 隔离日志 `appdata\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
  `initialize / font built fallbacks=2 / cheat_panel_built speeds=5 buttons=2 rules=3 initial_scale=1.0 / change_scene_to_file res://ui_alt/main.tscn => 0 / frames=90 current_scene=AltMain:<Control#...> / cheat_panel_visible=true / （上述3组 cheat_rule_*）`
- 截图/OCR 证据：`r185-godot-cheat-rules\r0-before.png`、`r1-panel.png`、`r2-after-scene.png`、`r3-after-speed.png`、`r4-after-engine.png` 及同名 `.ocr.json`；按 PID 清理无残留；未改 PCK/EXE/存档；游戏目录 6 项不变。

## 3. 边界与风险
- **仅单机离线自有游戏**；规则 expr 是用户自行提供的 GDScript Expression，在游戏进程内执行、无沙箱/权限隔离；可调用目标对象方法/属性；作弊/修改风险由使用者承担；严禁联机/竞技/反作弊/DRM。
- 表达式仅单表达式（方法调用/属性/运算），不支持语句块/循环；表达式在点击时解析，错误只写日志（不提前校验）；无内置游戏规则/具体作弊效果模板；规则按钮不显示执行结果（仅日志）。
- 最多8条规则；label≤32字符；规则按钮无滚动，面板高度随规则数增加（8条时615? 实际136+8×40=456 基准像素，未在所有游戏窗口/缩放下验证是否超出屏幕；GoingFlat 3条实测正常）；无改键/排序/禁用/持久化/回滚。
- 面板仍不参与 `--text-map`/`--dump-labels` 扫描；`--overlay-text` 仍可能被OCR看到，可用 `--no-overlay`。
- 仅 GoingFlat/Godot 4.4.1 实测；4.6.3 `--script` 不生效（默认拒绝）；系统字体运行时加载不打包；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
