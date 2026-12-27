# Godot 4 运行时文本替换 + fallback 字体注入：`godotscript --text-map` 真机 E2E（2026-12-28，Round178）

- 起点 H1.88.14/16ac9f31；本轮产品推进到 **1.88.15**（本地，未 push/Release/签名）。未测魔女；未改 GoingFlat EXE/PCK/存档/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r178-godot-node-probe`；按精确 PID 结束，final 无残留；游戏目录 6 项未变（无 override.cfg/无新文件）。
- 对象：GoingFlat.exe（Godot 4.4.1，内嵌 PCK，main_scene=`res://ui_alt/main.tscn`）。

## 1. 节点树探测：年龄门是真实 `Label`
- 用外部 `--script` SceneTree 探针（`r178-godot-node-probe\tree_probe3.gd`）加载主场景后，按时间（15s，frames=666）dump 场景树到 `user://gtbox_probe_tree.log`：
  - `scene=AltMain:<Control#...>`；`count=86 classes={"Control":32,"ColorRect":9,"VBoxContainer":8,"Panel":1,"MarginContainer":4,"Label":14,"TextureRect":2,"PanelContainer":3,"HBoxContainer":1,"Node":3,"AudioStreamPlayer":9}`
  - 加载/标题页 Labels：`Six months. One phone.`、`GOING FLAT`、`WAITING ON THE PHONE`、`ON THE RIG`
  - 年龄门 Labels（位于 `@Control@44/@Control@45/@Control@47/@Control@82/@MarginContainer@88/@VBoxContainer@89/...`）：
    - `@Label@90 text=BEFORE WE START`
    - `@Label@91 text=Are you 18 or older?`
    - `@Label@92 text=Going Flat is an adult story with explicit content.`
    - `@Label@94 text=Yes, I'm 18 or older`
    - `@Label@96 text=No`
  - → 说明可通过运行时替换 `Label.text` 实现游戏内中文注入，并用 `add_theme_font_override("font", ...)` 让替换文本用带 fallback 的字体渲染。

## 2. 产品改动（1.88.15）
- `GodotScriptBridge.BuildBootScript(..., textMap)`：
  - 生成 `const TEXT_MAP = { "原文": "译文", ... }`（按 key 排序；GDScript 字符串转义 `\` `"` `\n` `\r` `\t`；空映射生成 `{}`）。
  - 新增 `_ensure_font()`：首次需要时构建 SystemFont 微软雅黑/SimHei… + 系统 `seguiemj.ttf`/`simsunb.ttf` fallbacks（复用 Round177）。
  - 新增 `_apply_text_map()`：从 `current_scene` 遍历（最多6000节点），仅当节点 class 为 `Label/Button/LinkButton/CheckBox/CheckButton/OptionButton` 且 `text` 精确等于映射 key 时：`node.set("text", 译文)` + `node.add_theme_font_override("font", _ensure_font())`；统计 `changed` 并写日志 `text_map_replaced=N`（只在有替换时写）。
  - `_process` 中每 300ms 重扫一次（`Time.get_ticks_msec`）；加载/换页后新出现的文本也会被替换。
  - `_add_overlay` 改为用 `_ensure_font()`；保留 Round177 的 overlay 开关/`--overlay-text`/`--main-scene`。
- `GodotScriptCommand` 新增 `--text-map <JSON>`：
  - 读取 UTF-8 JSON 对象 `{"原文":"译文"}`；跳过非字符串值/空 key/空 value；无可用映射 or 坏 JSON → 明确报错 exit1（不启动/不生成）。
  - `Generate`/`BuildBootScript` 接收映射；用法/`--check` 说明已更新（`--check` 也提示 `--text-map` 仅精确替换可见 Label/Button 类节点并注入 fallback 字体）。
- `SelfTest.GodotScriptBridge.cs` 新增第 2 断言：校验 `TEXT_MAP` 字典生成、key/value 转义、`_apply_text_map` 周期扫描、`node.set("text", ...)`、`add_theme_font_override("font", _ensure_font())`、`TEXT_MAP.size() > 0 and Time.get_ticks_msec()`。Debug selftest **1713/1713 PASS**（日志 `r178-godot-node-probe\selftest-debug\logs\selftest-20261228-004804.log`）。

## 3. 真机端到端（Debug CLI，年龄门中文替换）
- 映射文件 `r178-godot-node-probe\goingflat-zh.json`（5 条）：
  ```json
  {
    "BEFORE WE START": "开始之前",
    "Are you 18 or older?": "你已满 18 岁了吗？",
    "Going Flat is an adult story with explicit content.": "Going Flat 含成人内容，请确认。",
    "Yes, I'm 18 or older": "是的，我已满 18 岁",
    "No": "否"
  }
  ```
- 命令：`gtbox-cli.exe godotscript --game "<GoingFlat>" --launch --no-overlay --text-map <goingflat-zh.json>`（APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 隔离 `r178...\tm-*`）。
- 结果：CLI exit 0（快速返回）；生成脚本嵌入 TEXT_MAP；启动 PID 26556；22 秒后可见窗口 563x1011（`Going Flat`）。
- 隔离日志 `tm-appdata\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
  `initialize / change_scene_to_file res://ui_alt/main.tscn => 0 / frames=90 current_scene=AltMain:<Control#...> / font built fallbacks=2 / text_map_replaced=5`
- 截图 `r178-godot-node-probe\textmap-window.png`；OCR 6 行：
  - `Going Flat`（窗口标题）
  - `00:45`（游戏内时间）
  - **`开始之前`**（原 `BEFORE WE START`）
  - **`你已满18岁了吗？`**（原 `Are you 18 or older?`）
  - **`Going Flat 含成人内容，请确认。`**（原长句）
  - **`是的，我已满18岁`**（原 `Yes, I'm 18 or older`）
  - “否”（原 `No`）未在 OCR 结果中单独出现（小字/截图时刻可能未识别），但日志 `text_map_replaced=5` 表明 5 个 Label 均已替换。
- 观察：只有被替换的 Label 被加 fallback 字体；没有改 PCK/EXE、没有 override.cfg、游戏目录没有新文件；界面中文实际由 Godot 运行时用微软雅黑 fallback 字体渲染（非 OCR 覆盖层，--no-overlay）。

## 4. 负向/边界
- `--text-map bad-map.json`（非法 JSON）：`读取 --text-map JSON 失败：...`，exit 1；`{}` 空映射：提示无可用字符串映射，exit 1。
- 仅精确匹配 `text`（大小写/空格/换行必须完全一致）；仅 `Label/Button/LinkButton/CheckBox/CheckButton/OptionButton`；不处理 `RichTextLabel`、自绘 `_draw` 文字、位图字、局部化表/i18n 资源、TextEdit/LineEdit。
- 未做布局适配/自动缩字号/换行/裁切检测（本次中文较短能显示；长译文可能溢出）；未做自动翻译/词库持久化/多轮动态文本全量验证（每300ms重扫，已替换文本不会重复匹配 key）。
- 仅 GoingFlat 4.4.1 实测；其它 Godot 版本/游戏/加密 PCK/动态主场景未测；系统字体仅运行时加载不打包；不处理多语言/字体许可。
- 未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
