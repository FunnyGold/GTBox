# GodotScriptBridge 1.88.30–1.88.33 定点代码审查（重启版）

- 任务：task-257；仓库 `H:\File\DeepSeek\GTBox`，HEAD `9022529d`（1.88.33）。
- 范围：`src/GTBox.Core/Engines/GodotScriptBridge.cs`、`src/GTBox.Core/CommandLine/GodotScriptCommand.cs`、`src/GTBox.App/SelfTest.GodotScriptBridge.cs` 全文；`git diff 9d6ac221^..77a943b9` 三文件；`docs/evidence/round199/200/201` 摘要与 `round200-themedb-probe` 结论段。未扩大搜索。
- 方式：纯只读静态审查；未构建、未运行游戏、未启动进程、未测真实游戏/魔女；未改仓库/产品/游戏/真实 H 或 APPDATA。
- 总体结论：**未发现高危（崩溃、数据破坏、注入可利用）缺陷**。1.88.31 的自引用/循环修复在可达路径上成立；4.6 override 安全路径未被新参数破坏；`--theme-font` 在 autoload 转换后确实落入 `_ready`。主要问题集中在：输入控件纳入白名单后的隐私采集与编辑态副作用、`--theme-font` 项目主题分支的验证缺口、自测断言强度。以下 7 条按严重级排列（下文 `Bridge`=`GodotScriptBridge.cs`，`Cmd`=`GodotScriptCommand.cs`，`Self`=`SelfTest.GodotScriptBridge.cs`）。

## Findings

### 1 [中] `--dump-labels` 会把输入控件内容（含 `LineEdit.secret=true` 密码）明文写入 JSON，且无长度上限 —— 确定行为/风险
- 位置：`Bridge:199`（白名单含 LineEdit/TextEdit/CodeEdit）、`Bridge:212-216`（白名单节点统一 `get("text")` 后写入 `_seen_texts`）、`Bridge:231-242`（整表写出）；`Cmd:174,195`（输出/帮助未提示）。
- 触发：任意带登录/密码/昵称输入框的游戏加 `--dump-labels`；扫描到用户输入的 `text` 即采集。`secret` 只影响显示掩码，`get("text")` 仍返回明文。TextEdit/CodeEdit 大文本（如内置文本编辑器、日志框）整段进入 `_seen_texts` 并写出。
- 影响：密码/账号/私人输入明文落盘到 `labels.json`，而该文件按设计会被拿去翻译/共享；大文本造成 JSON 膨胀与每轮字符串驻留。round200 仅声明"不处理 secret 掩码显示"，未覆盖"dump 泄漏"这一后果。
- 建议：dump 分支对 `LineEdit.secret == true` 直接跳过；默认只 dump `Label/Button/LinkButton/CheckBox/CheckButton/OptionButton/RichTextLabel`（或让输入控件需显式开关）；对 TextEdit/CodeEdit 设长度阈值（如 >512 跳过或截断），并在帮助/输出中写明。

### 2 [中] 文本映射会改写输入控件内容；编辑态误替换、值链再替换/自映射循环写入无防护 —— 确定行为（编辑态部分为已知限制，链式/自映射为既有逻辑但被新控件放大）
- 位置：`Bridge:212-224`（`TEXT_MAP.has(s)` → `set("text")` → 各键 `add_theme_font_override`）、`Bridge:193`（每 300ms、上限 6000 节点）、`Bridge:227-228`（每次 changed>0 都写日志）；`Bridge:219-223`（RichTextLabel 连 `mono_font` 也换成 CJK 比例字体）。
- 触发与影响：
  - 用户在 `LineEdit/TextEdit/CodeEdit` 中输入的内容恰好等于任一映射 key 时，会被整段替换为译文，光标/选区重置；TextEdit/CodeEdit 为整段 `set("text")`，编辑态下还可能丢失 undo 栈/滚动位置（undo 行为需实测，标为风险）。
  - 映射值本身又是 key 时链式再替换：`{"A":"B","B":"C"}` 会把 A 最终变成 C；`{"A":"A"}` 或 `A↔B` 会每 300ms 重写并永远 `text_map_replaced=N` 刷日志（自映射/对换对 Label 也成立，属既有逻辑，输入控件下代价更大）。
  - RichTextLabel 被替换后 `mono_font` 被覆盖为 `_cjk`，`[code]/[codeblock]` 失去等宽（仅观感/布局）。
- 建议：编辑态不替换（`has_focus()` 或 `editable` 且未只读时跳过）；替换前 `if TEXT_MAP[s] == s: continue`，并考虑 `if TEXT_MAP_VALUES.has(s): continue` 保证幂等；RichTextLabel 仅覆盖 normal/bold/italics/bold_italics，保留 `mono_font`；changed 日志按节点集合变化而非每轮计数。

### 3 [低-中] `--theme-font` 项目主题分支与 4.4 `--script` 时序未验证，日志无法区分来源；`fallback_font` 设置基本无效却会覆盖游戏既有值 —— 风险/推测（证据缺口）
- 位置：`Bridge:164-182`（`ThemeDB.fallback_font=fb`、`dt.set_default_font`、`dt` 与 `pt` 各 3 槽 `_append_fallback`、单一 `rt_slots_patched` 合计）、`Bridge:415-416`（`_initialize` 内调用，autoload 转换后为 `_ready`）、`Cmd:197`（帮助把 `ThemeDB.fallback_font` 列为有效手段）。
- 事实与风险：
  - 4.4.1 证据仅 `project_theme=false`（GoingFlat 无项目主题）；4.6.3 的 `rt_slots_patched=3` 是默认主题+项目主题的合计，无法证明项目主题自身的 RTL 显式槽被 patch。若某 4.4 游戏在 `_initialize` 时刻 `ThemeDB.get_project_theme()` 尚未就绪或为 null，就静默只改默认主题，日志只体现 `project_theme=true/false` 一句，易误判。
  - 自家探针（round200-themedb-probe §0）已证明 `ThemeDB.fallback_font` 对默认主题控件基本无效，只影响直接读取它的自绘代码；仍全局赋值会把游戏自己的 `fallback_font` 顶掉（且不触发重绘），属无收益的副作用。`_apply_theme_font` 只在启动时执行一次，游戏之后替换主题/项目主题不会重打。
- 建议：日志拆分 `dt_slots`/`pt_slots`/`project_theme` 来源；补 4.4.1 非空 project theme 与 4.6.3 bold/italic 像素对照；若保留 `fallback_font` 赋值，在帮助中弱化为兜底/可能覆盖游戏原值；或改为仅当 `pt != null` 且确证有效时再设置。

### 4 [低] `_append_fallback` 防循环已成立，但一处判断实为死代码、间接链不设防、补丁标记为永久 —— 风险（当前无已知可达循环）
- 位置：`Bridge:147-162`。
- 核对结论：`f == fb`（防止映射后 `get_theme_font` 返回共享 `_cjk` 自引用）与 `arr.has(fb)`、`_patched_fonts` 去重在 append 之前，顺序正确；`fb.fallbacks` 固定为 `[emoji, extb]`，只要不 patch emoji/extb 自身（`fb.fallbacks.has(f)` 已拦），可达状态下不构成环；计数只在真实 append 成功时 +1，round200 实测 `font_fallback_patched=1` 一致。
- 残留点：`fb.fallbacks.has(f)` 实际上只可能命中 emoji/extb 两个本地新建对象，正常主题/项目字体永不命中，属死判断，真正的自引用保护是 `f == fb`；经 `base_font` 或其它字体间接回到 `fb` 的链不做判环（当前不可达，属未来维护风险）；`_patched_fonts[id]` 永久标记，一旦游戏运行时重赋 `font.fallbacks` 不会重 patch（低概率）。
- 建议：保留现保护；把 `fb.fallbacks.has(f)` 注释为仅防直接自引用或改成沿 fallback 链的有界检查；将 `_patched_fonts` 标记移到 append 成功后（语义更干净）。

### 5 [低] 4.6 override 安全未被 1.88.30–33 改动破坏；既有残余：非原子写残留与路径未转义 —— 既有风险（非本区间引入）
- 位置：`Bridge:570`（`BuildOverrideCfg` 直接拼 `"*"+path.Replace('\\','/')`）、`Bridge:573-583`（`IsOwnOverrideCfg` 只查两行/前缀/结尾引号）、`Bridge:603-608`（`File.WriteAllText` 后置 `wrote=true`）、`Bridge:640-643`（finally 仅 `wrote` 时删除）、`Bridge:632`（boot 成功后删）。
- 触发与影响：
  - `File.WriteAllText` 中途抛异常（磁盘满/杀软占用/权限）时 `wrote` 仍 false，已部分写入的 `override.cfg` 不会被 finally 清理，且下次会被判为"非 GTBox 的 override"而拒绝启动，需人工删除。既有，非新改动。
  - `BuildOverrideCfg` 不转义路径中的 `"` 或换行；`IsOwnOverrideCfg` 仅校验前缀/后缀，内嵌未转义引号的文件仍会被认作自有并删除。数据目录由 `GTBOX_DATA_DIR`（round200 隔离 env）重定向到含 `"`/换行的路径时可生成畸形或可注入的 override.cfg；触发条件需用户自设异常路径，风险低。既有。
- 对新改动的核对：`Generate` 新增 `themeFont` 仅影响脚本内容；`LaunchAutoload`/`Launch`/`IsOwnOverrideCfg` 在区间内无逻辑变更，未见新破坏。
- 建议：写前 `wrote=true`（或先写同目录临时文件再 `File.Move` 原子替换）；构造 cfg 时对路径做 ConfigFile 转义；`IsOwnOverrideCfg` 拒绝主体内未转义引号与尾随非空行。

### 6 [低] 自测只做子串断言，缺关键组合与负例；`_ready` 调用点、防循环顺序无回归保护 —— 测试覆盖不足
- 位置：`Self:195-237`（fallback/rich/input/theme 四段）、`Self:168-183`（autoload）、`Self:184-194`（override）。
- 缺失：`autoloadMode:true + themeFont:true` 未断言 `_apply_theme_font()` 仍在 `_ready`（当前代码因整段改名成立，但可被重构破坏）；`themeFont+fallbackAll+textMap` 组合无断言；`_append_fallback` 只断言 guard 文本存在，不验证 `f == fb`/`arr.has(fb)` 位于 `arr.append(fb)` 之前，也无法发现行为回归；`IsOwnOverrideCfg` 无"内嵌引号/尾随空行"负例；输入控件的 secret dump、编辑态、值链/自映射均无断言。`Self:232` 只断言 `dt.get_font`，未断言 `pt.get_font`。
- 说明：不启动进程的定位下无法做 GDScript 解析/执行，子串断言是合理下限；但上述顺序/组合断言无需运行即可补。
- 建议：加 `IndexOf(guard) < IndexOf("arr.append(fb)")`；加 autoload+themeFont、三开关组合断言；补 `IsOwnOverrideCfg("[autoload]\nGTBoxBoot=\"*a\"b\"")` 等负例；如允许，增加一个不拉起 Exe 的最小 GDScript 语法定点夹具（可后续）。

### 7 [低] CLI 帮助与实际行为不一致（4.6 `--launch`、dump 范围）；布尔开关只能按存在判断 —— 文档/易用性问题
- 位置：`Cmd:192`（"`--launch`：…用 `exe --script` 启动"）与 `Cmd:201`（4.6.x 实际走 override.cfg）矛盾；`Cmd:195` 仍写 dump 扫描"Label/Button 等 text"，未提已纳入的 RichTextLabel/LineEdit/TextEdit/CodeEdit；`Cmd:170,169` 与 `Cmd:21`（`--theme-font`/`--fallback-all` 只看 key 是否存在，`--theme-font false` 仍启用）；`Cmd:173` 映射说明未提示会改输入控件内容。
- 建议：`--launch` 行按版本分支描述；dump 行明确白名单与脱敏/长度限制；对开关类参数拒绝或忽略显式假值，或在帮助中注明"无参数开关"。

## 未发现问题的核对项（对应任务 1–4）
- `--theme-font` 的 null 检查：`_append_fallback` 首行判 null；`dt`/`pt` 判 null；`rf`/`pf` 判 null；`fb` 由 `_ensure_font()` 恒非空；GDScript 语法（`for … in`、三元/字符串拼接）与 4.4/4.6 API 名（`ThemeDB.get_default_theme/get_project_theme`、`Theme.set_default_font/get_font`）与 evidence 实机日志一致。
- 4.6 autoload 转换后 `_apply_theme_font()` 确在 `_ready()` 内（`ToAutoloadScript` 仅把 `func _initialize():` 头改为 `func _ready():` 并前置 `_root`/`_log`，函数体未动，`if THEME_FONT:` 紧随 marker 之后、`_add_overlay()` 之前）；4.4 下在 `_initialize()`、4.6 下在 autoload `_ready()` 时主场景尚未创建，主题先于控件生效。仅缺断言（见 Finding 6）。
- `--theme-font` × `--fallback-all` × `--text-map`：共享 `_cjk` 被 `f == fb` 拦截、已 patch 字体被 `_patched_fonts` 拦截，round200/201 实测无 `Cyclic font fallback`、计数不重复。
- `--fallback-all` 对 LineEdit/TextEdit/CodeEdit 只处理 `font` 主题键：round200 evidence 已核对 4.4/4.6 类 XML 仅声明 `font`，故不列为漏 patch；`placeholder_text` 不参与替换/采集属已声明限制（但应并入 Finding 1 的帮助提示）。
- 4.6 override 启动失败语义：进程未启动时 `finally` 删除 override 并返回失败；60s 无 marker 也删除并返回 false，保留既有一致性；新参数不参与该路径。

## 优先级 Top 3
1. **P1（Finding 1）**：`--dump-labels` 对 `LineEdit.secret`/输入控件/大 TextEdit 的明文采集与大文件问题——先加跳过与长度阈值，并修帮助说明。
2. **P2（Finding 2）**：输入控件编辑态误替换与自映射/值链循环写——先加"编辑态跳过 + `TEXT_MAP[s]==s` 跳过 + 可选值集合跳过"，避免影响实际输入与日志刷屏。
3. **P3（Finding 3 + Finding 6）**：补 `--theme-font` 项目主题 4.4/4.6 证据与日志拆分，同时补 autoload+themeFont、guard 顺序、override 负例断言，锁住本轮修复。

（报告完；本次审查仅静态阅读，未改动任何仓库/产品文件。）
