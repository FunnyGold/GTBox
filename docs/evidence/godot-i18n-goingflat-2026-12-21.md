# GoingFlat Godot i18n 安全副本失效定位与修复（task-93，2026-12-21）

范围：`GodotAdapter.cs`、`GodotRunCopy.cs`、`tools\compat-godot-i18n\`、本报告。
隔离根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-i18n\`（下称 `WORK`）；只读原游戏 `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe`（682,295,936 B，LastWriteTime 2026-12-21 12:46:58，事后核对未变）及 triage 的隔离 pristine 副本。未 commit/push/Release/签名、未联网、未写 H 真实数据；未改其他引擎。

## 1. 结论（根因）

**不是“标准 Godot 编译 `.translation` 表”问题——GoingFlat 的 PCK 里根本没有 `.translation`。根因是游戏自研 i18n 加载器 + 英文内置：「英文界面由编译脚本内置，运行时不读取 `i18n/en.json`」；旧安全副本写的 21,357 处 en.json 标记虽然确实写进了 PCK，但英文界面永远不会使用它。**

独立只读解析（`tools\compat-godot-i18n\inspect_pck.py`，针对隔离 pristine exe；输出 `WORK\pck-summary.txt`）：

- 内嵌 PCK：base=97,528,320、pck_size=584,767,604、v2、Godot 4.4.1、flags=0x2、11663 条。
- 目录内 **`.translation` = 0 个、`.translation.remap` = 0 个**；`i18n/` 下只有 10 个纯文本 JSON：`ar.json, de.json, en.json, es.json, fr.json, ja.json, pt_BR.json, ru.json, tr.json, zh_CN.json`（en 1,337,652 B、zh_CN 1,309,418 B）。
- `project.binary` 字符串：`autoload/Loc -> *res://core/loc.gd`；主场景 `res://ui_alt/main.tscn`。
- 解压 `core/loc.gdc`（GDSC + zstd，`dump_gdc_strings.py`，输出 `WORK\loc-gdc-strings.txt`）：含 `res://i18n/%s.json`、`Invalid translation file: `、`Unsupported language: `、语言表 `en/ar/de/.../zh_CN`、`/root/Save`、`lang`、`/root/Game`。即游戏自己用 FileAccess 读 JSON。
- 解压 `core/export_selftest.gdc`（`scan_gdc_strings.py`，输出 `WORK\gdc-hits.txt`）出现：`Missing shipped translation map`、`Invalid shipped translation map`、`Empty shipped translation map`、`Could not switch language to `、**`EXPORT_SELFTEST: ... translation_maps=%d entries=%d English=built-in`**。说明非英语才使用随包语言表，英语是内置原文。
- 首屏年龄门与内容提示的文案（`Are you 18 or older?`、`Going Flat is an adult story with explicit content.`、`CONTENT NOTE` 等）是 `ui_alt/alt_menus.gdc`、`ui\shell\shell.gdc` 的编译期字面量，不在 `i18n/en.json` 的运行时查找路径上；因此“首屏仍英文”本身不能证明 i18n 没生效，也不能被历史 overlay 证据误导（历史 overlay 同时改了 `alt_menus.gdc` 1 处定长替换，且报告称 `Are you 18 or older?` 仍在 shell.gdc）。

### 1.1 旧 run-copy 真实点击穿透验证（English 内置确证）

工具：`tools\compat-godot-i18n\observe_i18n.py`（triage `observe.py` 的副本，新增：`PrintWindow(PW_RENDERFULLCONTENT)` 独占截取本窗口防并行 agent 窗口遮挡；`PostMessage` 鼠标消息投递避免抢焦点；wheel 动作）。只操作自启 PID，APPDATA/LOCALAPPDATA/TEMP 指向 `WORK\runtime\*`，输出 `WORK\screenshots\*`。

旧失败副本 `new-godot-triage\data\goingflat\godot-run\2666…\GoingFlat.exe`（meta `ValuesChanged=21920`、en.json 已写 21,357 标记）：

- `goingflat-old-rob2`（args `--windowed --resolution 1024x576 --language en`）：点击 `(281,838)` 年龄确认 → CONTENT NOTE → 点击 `(281,930) I understand` → 更新说明 → 点击 `(282,713) Continue` → 主菜单。
- t16/t22/t28 仍为编译字面量页面英文（预期）；**t34/t40/t46/t52 主菜单 OCR 全文仍英文**：`A PHONE STORY / GOING FLAT / New game / Saves / Load a save or replay any day / Settings / Desk mode / Language / Quit / Support on Patreon / v0.4.0`。这些正是 `i18n/en.json` 中已被替换成 `【中】汉化测试文本：…` 的 UI 文案（旧 PCK 中 en.json 标记 21,357 已独立复核，见 triage §4.1 与 `inspect_i18n.py`）。
- `--language zh_CN` 对照（`goingflat-old-zhCN`）：主菜单同样全英文 → Loc 不读取 Godot 引擎的 `--language` 参数，只按自身语言状态选表。
- 点击主菜单 `Language` 打开 `PHONE SETTINGS / Language` 列表（`goingflat-old-langmenu`），选项包括 English、Türkçe、العربية、Deutsch、Português (Brasil)、Русский、Español、Français、日本語、简体中文…；在新副本 `new-runcopy-zhselect` 中误选到 Español 后界面立刻变成西班牙语（`Idioma / Continuar / Atrás / ¿Cómo quieres jugar?`），证明 **Loc 确实按语言选择读取随包 i18n/<语言>.json**，英文内置不读 en.json 是唯一失效点。
- 说明：并行 GUI 测试会抢占前台/遮挡画面；早期用 ImageGrab 的截图（`goingflat-old-click1/2/3`）底部曾出现纯黑/别家窗口，不可作为按钮不存在的依据；后续统一使用 PrintWindow 结果。

## 2. 产品修复（安全边界内）

### `src\GTBox.Core\Engines\GodotAdapter.cs`

- 新增 `GodotI18nRuntime` + `InspectI18nRuntime(GodotPck)`（只读）：扫描目录统计 `.translation/.translation.remap`、`i18n/*.json`；解压 ≤4MB 的 `.gdc`（及 `.gd`）查找自读 JSON 加载器标记（`res://i18n/%s.json` 或 `res://i18n/`+`Invalid translation file`）与 `English=built-in` 标记。字段：`CompiledOnly = HasCompiledTranslations && !CustomJsonLoader`、`EnglishTableIneffective = CustomJsonLoader && EnglishBuiltin`。
- `Extract`：
  - `CompiledOnly`（标准 Godot 编译 `.translation` 且无自读 JSON 加载器）：**跳过 i18n 表提取**并警告“标准 Godot 编译 i18n 纯文本安全副本不可用；i18n/*.json 只是导入源，写回不会生效”。
  - `EnglishTableIneffective`：提取后警告英文内置、en.json 不作为英文界面，安全副本将写目标语言表且需游戏内切语言。
  - 其他自读 JSON 的自定义 i18n 游戏（无 `English=built-in` 标记）：行为不变。
- `ApplyCore`：
  - `i18nSegs>0 && CompiledOnly`：**清空待写 i18n 段、不写任何 JSON、不计入 FilesChanged/ValuesChanged**，警告“标准 Godot 编译 i18n（.translation…）：纯文本安全副本不能修改编译翻译表；已跳过 N 条，写 i18n/*.json 不会生效”。
  - `mergeI18nInPlace && EnglishTableIneffective && rel=="i18n/en.json"`：不再写 en.json；改把译文合并进目标语言表 `i18n/{TargetLang}.json`（已存在则读原表合并、缺失则新建整表），逐条进度与警告；**不再声称“游戏实际加载的语言表”是 en.json**。最终文案明确“英文界面保持原文，不会自动变中文；需在游戏内 Settings → Language 选择简体中文 后才会读取该表（不会自动切换；请切换后核对画面）”。
  - 非内置游戏保持原就地替换；overlay 的二进制定长替换逻辑未动。

### `src\GTBox.Core\Engines\GodotRunCopy.cs`

- 保留 lead 新加的旁置文件/DLL/data 目录复制逻辑（未回退）。
- `Build` 在复制大文件前先只读探测：
  - `CompiledOnly` 且没有其他非 i18n 安全文本译文 → 直接返回 `(false, "标准 Godot 编译 i18n（N 个 .translation/.remap）：纯文本安全副本不能修改编译翻译表，写入 i18n/*.json 源表不会在游戏生效；未创建副本（需原生桥/重新编译方案）。")`，不创建目录/半成品。
  - `CompiledOnly` 但还有 tracks/captions 等安全文本 → 继续写这些纯文本，ApplyCore 跳过 i18n 并警告。
  - `EnglishTableIneffective` 且项目含 i18n 段：成功返回文案带明确注意：`en.json 不会写入；改为写 i18n/zh_CN.json；英文界面保持原文，不会自动变中文；需游戏内 Settings → Language 选择 简体中文 后才会读取该语言表（不会自动切换；中文画面请切换后确认）`。CLI/RuntimePrep 会原样显示该 warning/msg。

## 3. 验证结果

### 3.1 编译

- `dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug --no-restore`：0 错误（21 警告，均为既有文件）。
- `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore`：0 错误（24 警告）。

### 3.2 新 CLI 对 GoingFlat（隔离 GTBOX_DATA_DIR=`WORK\data`）

项目：复制 triage 隔离项目（翻译段：`i18n/en.json` 21,357、`pck|assets/audio/music/tracks.json` 26、`pck|assets/audio/voice/captions.json` 541；TargetLang=zh-CN→zh_CN）。命令 `gtbox-cli.exe godotoverlay --game <原 exe 只读> --run-copy`，日志 `WORK\new-cli-goingflat-run-copy.log`：

- exit 0，19s；进度 `i18n/zh_CN.json：写入 21357 条译文（英文内置、不读 en.json，改为合并目标语言表；需在游戏内切换语言）`、tracks 25 处、captions 538 处。
- 警告原文（关键）：`检测到英文为内置文案（English=built-in）：写 i18n/en.json 不会改变英文界面，已跳过 en.json、改为写入目标语言表 i18n/zh_CN.json；需在游戏内 Settings → Language 选择目标语言后才会读取该表（不会自动切换；英文界面保持原文，请切换后核对画面）。`
- 返回原文含：`注意：该游戏英文为内置文案（脚本含 English=built-in，不读取 i18n/en.json），i18n 译文已改写入目标语言表 i18n/zh_CN.json（en.json 不会写入）；英文界面保持原文，不会自动变中文。需在游戏内 Settings → Language 选择 简体中文 后才会读取该语言表（不会自动切换；中文画面请切换后确认）。`
- 副本目录 `WORK\data\godot-run\2666dcdd787afe4d8daecfd4b8d80d93\`：`GoingFlat.exe` pck_size=585,197,328、entries=11663（`WORK\new-runcopy-pck-summary.txt`），外加旁置说明/license 文件与 meta；无 `.gtbox-new`、无半成品。

独立回读新副本 PCK（`inspect_pck.py --read-entry`）：

| 条目 | keys | `【中】汉化测试文本` 标记数 | 结论 |
|---|---:|---:|---|
| `i18n/en.json` | 21,388 | **0** | 旧无效写入已消除（原 exe 同样 0） |
| `i18n/zh_CN.json` | 21,388 | **21,357** | 目标语言表实际写入标记；大小由 1,309,418 → 1,727,000 B |
| `tracks.json` / `captions.json` | — | 25 / 538 处 | 原有纯文本写回保留 |

新副本真实启动（`WORK\screenshots\new-runcopy-lang2` 与 `new-runcopy-zhselect`，隔离 APPDATA，PrintWindow 抓取）：

- 年龄页→CONTENT NOTE→更新说明→主菜单 OCR 仍英文（符合“英文内置、安全副本不改 .gdc”的明确警告；声明的生效条件不是英文界面自动变中文）。
- `new-runcopy-lang2`：主菜单点击 Language 后 OCR 为 `PHONE SETTINGS / Language / English / Türkçe / Deutsch / Português (Brasil) / Русский / Español / Français / 日本語 / 简体中文 / Back`，简体中文选项位于约 `(110,846)`（滚轮下移后）。
- `new-runcopy-zhselect`：自动点击时序偏差误点了 Español，UI 切为西班牙语，**未完成“选择简体中文后 OCR 到 21,357 标记中文画面”的端到端实证**。因此产品结论严格限定为：① 已确证旧 en.json 写入不生效并已停止写它；② 新 zh_CN.json 已实际写入且独立回读 21,357 标记；③ 语言菜单切换真实有效（Español 实证 Loc 会读对应语言表）；④ **简体中文表被选中后的具体画面中文显示待补验**（需手动在 Language 列表点简体中文后 OCR，本轮并行 GUI 时序未成功命中）。返回文案已相应写“中文画面请切换后确认”，不宣称自动生效或已验证中文画面。
- 真实截图/OCR 前后：旧失败副本 `screenshots\goingflat-old-rob2`（主菜单全英文，en.json 已标记 21,357）；新副本 `screenshots\new-runcopy-lang2`（全英文+警告+语言列表简体中文可见）、`new-runcopy-zhselect`（Español 切换后西班牙语 OCR）。原始 exe 仅只读，未被修改。

### 3.3 回归与测试

- `GTBox.exe --selftest`（Debug，GTBOX_DATA_DIR=`WORK\selftest-data`）：**1430 / 1430 全部通过，exit 0**，日志 `WORK\selftest-debug.log`（并行其他 agent 已加入 9 条断言，故高于任务下发基线 1421；本轮未改 SelfTest 文件，未新增应用内断言，全部由任务工具/真实样本验证）。
- 既有 Godot run-copy/i18n 相关 selftest（合成 PCK、旁置复制、overlay/i18n 等）全部通过；对非 `English=built-in` 游戏走原分支，理论上不受影响。
- 未在时限内重跑 Sachiko/Mobhent/Byte 真实大包的端到端 run-copy（每包 40–160s）；这是本轮残余未验项，建议 lead 在 1.87.24 构建后抽 Mobhent/Byte `--check`/run-copy 冒烟。`CompiledOnly` 新拒绝分支未在真实标准 `.translation` 游戏上跑（现有样本无该形态），仅 selftest/静态路径覆盖；GoingFlat 真实走的是 `EnglishTableIneffective` 重定向分支。

## 4. 工具与证据文件

- `tools\compat-godot-i18n\inspect_pck.py`：PCK v1–v4（独立/内嵌 exe）只读解析、摘要、按正则提取、按名读条目。
- `tools\compat-godot-i18n\dump_gdc_strings.py`：GDSC+zstd 脚本解压与可读字符串。
- `tools\compat-godot-i18n\scan_gdc_strings.py`：批量解压 `.gdc` 并按关键词输出上下文（定位 `res://i18n/%s.json`、`English=built-in`、`alt_menus.gdc` 首屏字面量）。
- `tools\compat-godot-i18n\observe_i18n.py`：隔离启动 + PrintWindow 抓本窗口 + PostMessage 点击 + 滚轮 + WinOCR。
- `WORK\pck-summary.txt`、`WORK\extract-selected.log`、`WORK\loc-gdc-strings.txt`、`WORK\project-binary-strings.txt`、`WORK\gdc-hits.txt`、`WORK\new-cli-goingflat-run-copy.log`、`WORK\new-runcopy-pck-summary.txt`、`WORK\new-runcopy-en.json`、`WORK\new-runcopy-zh_CN.json`、`WORK\selftest-debug.log`、`WORK\screenshots\{goingflat-old-rob2,goingflat-old-zhCN,goingflat-old-langmenu,new-runcopy-lang1,new-runcopy-lang2,new-runcopy-zhselect}\`。

## 5. 残余风险/待办

1. 简体中文选中后的画面 OCR 中文标记未完成（建议用新副本手动点 Language→滚轮→简体中文，确认 21,357 标记在菜单显示；若 Loc 有缓存/重载问题再调整）。
2. CompiledOnly 新分支未上真实 `.translation` 样本；现有样本仅 GoingFlat 自定义 JSON 形态。
3. 英文内置标记检测依赖脚本明文 `English=built-in`（GoingFlat 4.4.1 实证）；若其他自研框架用不同标记，不会误报，仍按原逻辑写 en.json（可能对它们是生效的）。
4. 大游戏真实回归（Mobhent/Byte/Sachiko）未重跑，需 lead 构建后冒烟。
