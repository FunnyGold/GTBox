# `godotscript` F8 保留规则键 + 全功能组合真机回归（2026-12-28，Round188）

- 起点 H1.88.23/42eb08b3；本轮产品推进到 **1.88.24**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r188-godot-integration`；按 PID 结束，final 无 GoingFlat 残留；无 override.cfg/未写游戏目录。
- 对象：GoingFlat.exe（Godot 4.4.1；main_scene=`res://ui_alt/main.tscn`）。

## 1. 产品改动（1.88.24）
- `GodotScriptBridge.IsAllowedRuleKey(string? key)`：大小写不敏感 trim/upper；允许 `F1..F7`、`F9..F12`；**F8 保留为面板开关**；`F0/F13/G1/空/null` 拒绝。
- `--cheat-rules` 解析：
  - 不再用 F1..F12 集合；改调 `IsAllowedRuleKey(key)`；`key=F8` → 明确报错 `--cheat-rules key 只支持 F1..F7/F9..F12（F8 保留为面板开关）：F8`，exit1。
  - 增加 `usedKeys`：重复 key（大小写不敏感）时打印 `提示：热键 F9 在多个规则中重复，按下会同时触发这些规则。`，但仍继续（不禁止）。
  - 打印/帮助文本更新为 F1..F7/F9..F12、F8 保留、重复提示。
- `SelfTest.GodotScriptBridge.cs` 新增第 11 条断言（`IsAllowedRuleKey`：F1/f9/F7/F12 true；F8/f8/F0/F13/G1/空/null false）。
  - Debug selftest **1722/1722 PASS**（日志 `r188-godot-integration\selftest-debug\logs\selftest-20261228-035201.log`）。

## 2. CLI 负向验证（Debug）
- `rules-f8.json`（1条 key=F8）：`godotscript --generate --cheat-rules rules-f8.json` → **exit1**，输出 `--cheat-rules key 只支持 F1..F7/F9..F12（F8 保留为面板开关）：F8`。
- `rules-dup.json`（两条 F9/f9）：`--generate` → **exit0**，先输出 `提示：热键 F9 在多个规则中重复，按下会同时触发这些规则。`，随后生成脚本与正常提示。

## 3. 全功能组合真机回归（Debug CLI，隔离环境）
- 命令：
  `godotscript --game "<GoingFlat>" --launch --no-overlay --text-map goingflat-zh.json --dump-labels integration-labels.json --cheat-rules rules-hotkey.json --eval-target engine --eval-gd "get('time_scale')"`
  - 同时启用：文本映射（中文年龄门5条）+ 标签采集 + 自定义 F8 规则（F9 热键）+ 一次性 engine eval + F8 面板（由 rules 自动启用）+ `--no-overlay`。
- CLI exit0；PID34876；窗口 563x1011；约9秒等到中文年龄门。
- 年龄门 OCR（`i1-chinese-age.png`）：
  `Going Flat / 03:49 / 开始之前 / 你已满18岁了吗？ / Going Flat含成人内容，请确认。 / 是的，我已满 18岁`
  → `--text-map` 在组合场景下仍生效（5 条中文 Label 实渲染）。
- `integration-labels.json`：
  - 14 条 keys：9 英文原文（`Are you 18 or older?`、`BEFORE WE START`、`GOING\r\nFLAT`、`Going Flat is an adult story with explicit content.`、`No`、`ON THE RIG`、`Six months. One phone.`、`WAITING ON THE PHONE`、`Yes, I'm 18 or older`）+ 5 中文译文（`开始之前`、`你已满 18 岁了吗？`、`Going Flat 含成人内容，请确认。`、`是的，我已满 18 岁`、`否`）。
  - 因 map 先替换再采集：`_seen_texts` 同时累积原文与替换后的译文；符合当前设计（dump 文档需注意会同时包含原/译文本）。
  - **`CHEAT_PANEL_LEAKS []`**：无 `时间速度/暂停游戏/GTBox 工具/三倍速/主场景类/结果:` 等面板文本 → panel 子树跳过对 dump 生效。
- 关闭面板状态按 F9（年龄门已出现后按住300ms）：日志
  `cheat_rule_hotkey=F9 label=三倍速 / cheat_rule_start label=三倍速 target=engine / cheat_rule_result=<null> / cheat_rule_error= / cheat_rule_time_scale=3.0`。
- 随后按 F8 打开面板，OCR（`i2-hotkey-panel.png`）：
  `GTBoX工具 (F8) / 时间速度×1 / 暂停游戏 / 岁了吗？ / 三倍速 / 确认。 / 主场景类 / 结果:<null> / 是的，我已满18岁`
  → 面板/规则按钮/状态 Label 与中文年龄门同屏；状态 Label 同步热键结果。
- 隔离日志 `appdata\Godot\app_userdata\Going Flat\gtbox_runtime.log`（节选/顺序）：
  `initialize / font built fallbacks=2 / cheat_panel_built speeds=5 buttons=2 rules=2 initial_scale=1.0 / eval_start target=engine code_len=17 / eval_result=1.0 / eval_execute_error= / eval_time_scale=1.0 / change_scene_to_file res://ui_alt/main.tscn => 0 / labels_dumped=4 / frames=90 current_scene=AltMain:<Control#...> / text_map_replaced=5 / labels_dumped=9 / labels_dumped=14 / cheat_rule_hotkey=F9 label=三倍速 / cheat_rule_start... / cheat_rule_result=<null> / cheat_rule_error= / cheat_rule_time_scale=3.0 / cheat_panel_visible=true`
  → 全部功能同跑互不冲突；eval 先于主场景（engine 目标约2s）得到初始 time_scale=1.0；随后热键设 3.0。
- 证据截图/OCR：`i1-chinese-age.png`、`i2-hotkey-panel.png` 及同名 `.ocr.json`；`integration-labels.json`；按 PID 清理无残留；未改 PCK/EXE/存档；游戏目录 6 项不变。

## 4. 边界与风险
- 热键 key 拒绝 F8（保留面板开关）；重复键仅提示不禁止（按下同时触发各自规则）；仅 F1..F7/F9..F12，无 Ctrl/Alt/Shift 组合；失焦不触发；低帧率极短按键可能漏检。
- `--dump-labels` 与 `--text-map` 同用时，采集同时包含原文与替换后的译文（因为 map 先替换再累积）；需要纯原文模板时只用 `--dump-labels` 不加 `--text-map`；需要纯译后标签时另处理。
- **仅单机离线自有游戏**；`--eval-gd`/`--cheat-rules` 执行用户提供的 GDScript Expression，无沙箱/仅单表达式/执行时解析；作弊/修改风险自担；严禁联机/竞技/反作弊/DRM。
- 仅 GoingFlat/Godot 4.4.1 实测；4.6.3 `--script` 不生效（默认拒绝）；系统字体运行时加载不打包；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
