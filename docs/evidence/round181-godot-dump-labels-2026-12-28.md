# Godot 运行时标签采集 `godotscript --dump-labels`：翻译工作流闭环（2026-12-28，Round181）

- 起点 H1.88.16/840d6681；本轮产品推进到 **1.88.17**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r181-godot-dump-labels`；按 PID 结束，final 无 GoingFlat 残留；无 override.cfg/未写游戏目录。
- 对象：GoingFlat.exe（Godot 4.4.1；main_scene=`res://ui_alt/main.tscn`）。

## 1. 产品改动（1.88.17）
- `GodotScriptBridge.BuildBootScript/Generate` 增加 `labelDumpPath`：
  - 生成 `const LABEL_DUMP_PATH = "..."`（CLI 先 `Path.GetFullPath`，反斜杠规范为 `/`，并做 GDScript 字符串转义）；空则 `""`。
  - 新增 `var _seen_texts = {}`、`_last_dump_count = -1`；`_apply_text_map()` 变为通用扫描：`current_scene == null` 才返回；`want_map = TEXT_MAP.size() > 0`、`want_dump = LABEL_DUMP_PATH != ""`。
  - 对白名单控件（`Label/Button/LinkButton/CheckBox/CheckButton/OptionButton`）非空 `text`：若 `want_dump` 则 `_seen_texts[s] = true`（跨扫描/换页累积去重）；若 `want_map and TEXT_MAP.has(s)` 则替换文本并给该节点加 fallback 字体（沿用 Round178）。
  - 当 `want_dump` 且 `_seen_texts.size()` 变化：按 key 排序生成 `{"原文":"原文"}` 模板，`JSON.stringify(out, "  ")` 写入 `LABEL_DUMP_PATH`（UTF-8），日志 `labels_dumped=N`（N=当前去重总数）。
  - `_process` 扫描条件：`(TEXT_MAP.size() > 0 or LABEL_DUMP_PATH != "") and Time.get_ticks_msec() - _text_scan_ms >= 300`。
  - 若 `FileAccess.open` 失败，当前不写文件也不写 `labels_dumped`（边界；路径权限/目录问题未单测）。
- `GodotScriptCommand`：
  - 新增 `--dump-labels <文件>`：解析为绝对路径并创建父目录；传给 `Generate`；打印采集路径（“可直接翻译 value 后作为 --text-map”）；可与 `--text-map`/`--no-overlay`/`--overlay-text` 同时用。
  - 用法帮助补充 `--dump-labels`；保留 Round179 版本门（仅默认 Godot 4.4.x，4.6.3 默认拒绝）。
- `SelfTest.GodotScriptBridge.cs` 新增第 4 条断言：校验 `LABEL_DUMP_PATH` 路径转义/`_seen_texts`/`keys.sort()`/`JSON.stringify(out, "  ")`/`labels_dumped=`/扫描条件；并更新第 2 条旧断言匹配新的扫描条件（`(TEXT_MAP.size() > 0 or LABEL_DUMP_PATH != "") and Time...`）。
  - 首次运行 Debug selftest 因旧断言固定旧条件失败 1/1715；修正断言后 **1715/1715 PASS**（日志 `r181-godot-dump-labels\selftest-debug2\logs\selftest-20261228-013752.log`）。

## 2. 真机 E2E（Debug CLI）
- 命令（隔离 env：`r181...\data/appdata/localappdata`）：
  `gtbox-cli.exe godotscript --game "<GoingFlat>" --launch --no-overlay --dump-labels "H:\...\r181-godot-dump-labels\labels.json"`
- CLI：exit 0，stdout 打印生成脚本路径/标签采集路径/启动 PID=29896；`labels.json` 父目录/文件路径无误。
- 隔离日志 `appdata\Godot\app_userdata\Going Flat\gtbox_runtime.log`：
  `initialize / change_scene_to_file res://ui_alt/main.tscn => 0 / labels_dumped=4 / frames=90 current_scene=AltMain:<Control#...> / labels_dumped=9`
- `labels.json`（UTF-8 JSON，排序 key，9条）：
  - `Are you 18 or older?`
  - `BEFORE WE START`
  - `GOING\r\nFLAT`（实际两个换行；JSON key 含 CRLF）
  - `Going Flat is an adult story with explicit content.`
  - `No`
  - `ON THE RIG`
  - `Six months. One phone.`
  - `WAITING ON THE PHONE`
  - `Yes, I'm 18 or older`
  → 采集同时覆盖加载页4条与年龄门5条（跨页累积）；把 value 改成中文后即可作为 `--text-map`（直接键值模板）。
- 22 秒后按 PID 结束，无 GoingFlat 残留；`--no-overlay` 下未改 PCK/EXE、无 override.cfg、未写游戏目录。

## 3. 边界与后续
- 仅采集白名单控件 `text`；不采集 RichTextLabel、自绘/位图字、i18n 资源、TextEdit/LineEdit、隐藏/未实例化/未访问页面的文本。
- 每300ms轮询采集：短于轮询间隔的瞬时提示/过场文本可能漏采；未访问页面不会出现；需多轮/换页后原文件会累积（不是覆盖清空旧键）。
- 采集文件为 `{"原文":"原文"}` 模板，values 需人工/工具翻译；不自动翻译；不处理布局裁切/富文本标记。
- 仅 GoingFlat 4.4.1 实测；其它 Godot 版本/游戏未测；4.6.3 `--script` 不生效（Round179）；系统字体运行时加载不打包。
- 未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
