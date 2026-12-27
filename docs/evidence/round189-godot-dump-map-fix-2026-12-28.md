# `--dump-labels` + `--text-map` 译文去噪（TEXT_MAP_VALUES）真机验证（2026-12-28，Round189）

- 起点 H1.88.24/a889dd5d；本轮产品推进到 **1.88.25**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r189-godot-dump-map-fix`；按 PID 结束，final 无 GoingFlat 残留；无 override.cfg/未写游戏目录。
- 对象：GoingFlat.exe（Godot 4.4.1；main_scene=`res://ui_alt/main.tscn`）。

## 1. 问题与产品改动（1.88.25）
- Round188 组合回归发现：同时 `--dump-labels` + `--text-map` 时，dump 为 14 条（9 英文原文 + 5 中文译文），因为映射先替换、下一轮扫描又把译文当作“见到的文本”累积。模板应只保留原文，译文是噪声。
- 修复：
  - 生成脚本新增 `const TEXT_MAP_VALUES = { "译文": true, ... }`（来自 textMap 的 values：去重、Ordinal 排序；无映射时 `{}`），由新占位符 `__TEXT_MAP_VALUES__` 注入。
  - `_apply_text_map` 采集条件改为：`if s != "" and want_dump and not TEXT_MAP_VALUES.has(s): _seen_texts[s] = true`；替换逻辑仍对 `TEXT_MAP.has(s)` 生效（先采集原文、再替换）。
  - `--dump-labels` 帮助文本说明：与 `--text-map` 同时用时跳过映射中的译文值，只采集原文。
- 实现过程中发现并修复：初版模板误写 `const TEXT_MAP_VALUES = __TEXT_MAP_VALUES__`，而替换串本身已带 `const TEXT_MAP_VALUES = {...}`，造成重复前缀 GDScript 语法错误（脚本不初始化）；改为单独占位符后正常（再次说明模板改动需真机验证）。
- `SelfTest.GodotScriptBridge.cs` 新增第 12 条断言（`TEXT_MAP_VALUES` 集合/去重值/`not TEXT_MAP_VALUES.has(s)` 采集条件）；旧 dump 断言同步更新为新条件。
  - 首次 Debug selftest 因旧 dump 断言仍匹配旧条件失败 1/1723；更新后 **1723/1723 PASS**（日志 `r189-godot-dump-map-fix\selftest-debug2\logs\selftest-20261228-041129.log`）。

## 2. 真机组合回归（Debug CLI，隔离环境）
- 命令：`godotscript --game "<GoingFlat>" --launch --no-overlay --text-map goingflat-zh.json --dump-labels labels.json --cheat-rules rules-hotkey.json --eval-target engine --eval-gd "get('time_scale')"`
- CLI exit0；PID24724；窗口 563x1011；约9秒等到中文年龄门。
- 年龄门 OCR（`f1-chinese-age.png`）：
  `Going Flat / 04:05 / 开始之前 / 你已满18岁了吗？ / Going Flat含成人内容，请确认。 / 是的，我已满18岁`
  → `--text-map` 仍正常替换 5 条。
- `labels.json`：**9 条，均为英文原文**
  `Are you 18 or older?`、`BEFORE WE START`、`GOING\r\nFLAT`、`Going Flat is an adult story with explicit content.`、`No`、`ON THE RIG`、`Six months. One phone.`、`WAITING ON THE PHONE`、`Yes, I'm 18 or older`
  - `UNEXPECTED_KEYS []`：无中文译文（开始之前/你已满 18 岁了吗？/…），无 cheat 面板文本（时间速度/暂停游戏/GTBox 工具/三倍速/主场景类/结果:）。
- 日志 `appdata2\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
  `initialize / font built fallbacks=2 / cheat_panel_built speeds=5 buttons=2 rules=2 initial_scale=1.0 / eval_start target=engine code_len=17 / eval_result=1.0 / eval_execute_error= / eval_time_scale=1.0 / change_scene_to_file res://ui_alt/main.tscn => 0 / labels_dumped=4 / frames=90 current_scene=AltMain:<Control#...> / text_map_replaced=5 / labels_dumped=9`
  → 不再有 `labels_dumped=14`；组合功能仍正常（eval=1.0、text_map=5）。
- 按 PID 清理无残留；未改 PCK/EXE/存档；游戏目录 6 项不变。

## 3. 边界与风险
- 仅当原文恰好等于另一个映射的译文值（TEXT_MAP_VALUES 命中）时，该原文会被跳过采集；属极少数冲突情形；需要完整模板时可不用 `--text-map` 单独 `--dump-labels`。
- 若映射译文本身也是游戏里另一条真实原文，该条真实原文会被当作译文跳过；模板可手动补。
- 采集仍每300ms轮询、白名单控件、未访问/瞬时文本可能漏；不处理 RichTextLabel/自绘/i18n；不自动翻译。
- **仅单机离线自有游戏**；`--eval-gd`/`--cheat-rules` 执行用户表达式无沙箱；作弊/修改风险自担；严禁联机/竞技/反作弊/DRM。
- 仅 GoingFlat/Godot 4.4.1 实测；4.6.3 `--script` 不生效（默认拒绝）；系统字体运行时加载不打包；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
