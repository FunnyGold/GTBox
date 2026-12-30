# Round273 证据：T5-E A1 前置静态核查——GoingFlat 4.4.1 PCK 字体/项目配置（只读，不启动游戏）

日期：2026-12-31 07:4x；轮次：Round273；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，无代码改动）；非作弊 UI 验收；审计 `r368-t5e-a1-static`。

## 1. 方法
- 只读对 `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe` 执行 H 1.88.99 `gtbox-cli pck --list --all`（682,295,936B，PCK v2 / Godot 4.4.1 / 11,663 文件），`--get` 临时提取 `project.binary`（1,324B）与 `fonts/NotoSansSC/NotoSansSC.ttf.import` 并在审计内对导入字体运行 `fontprobe --sample --json`。未启动游戏/未注入/未触碰 APPDATA；临时字体提取物用后删除。

## 2. PCK 内字体资源（`list-all.txt`）
- CJK/多语言：`NotoSansSC`（fontdata **13,290,728B**，带 `fonts/NotoSansSC/OFL.txt`）、`NotoSansJP`（6,916,454B，OFL）、`NotoSans`（1,357,925B）、`NotoSansArabic`（521,639B）。
- emoji/符号：`NotoColorEmoji`（10,342,168B）。
- 其他：`BarlowCondensed-Bold`（60,789B）、`InstrumentSerif-Italic`（41,532B）、`InterVariable`（509,231B）、`PlayfairDisplay`（152,863B）。
- **A1 候选**：`[gui] theme/custom_font` 可尝试指向 PCK 内 NotoSansSC（OFL；无需打包 Windows 商业字体）。导入文件 `NotoSansSC.ttf.import`：`importer=font_data_dynamic`、`type=FontFile`、`path="res://.godot/imported/NotoSansSC.ttf-347af6c5234bb6473dcce145b245a210.fontdata"`。
- 注意：`res://` 指向源名（`res://fonts/NotoSansSC/NotoSansSC.ttf`）还是直接 `.fontdata` 在 4.4.1 导出/内嵌 PCK 下可用，**尚未真机验证**。

## 3. 项目配置（`project.binary`）
- `application/config/name = Going Flat`；`main_scene = res://ui_alt/main.tscn`；autoload 存在 `Loc -> *res://core/loc.gd`、`Game -> *res://core/game_state.gd`、`Save -> *res://core/save.gd`。
- 原始 bytes 中 **未找到** `disable_project_settings_override`，也未出现 `custom_font`/`gui`/`theme`/`fallback` 键（不排除默认值或运行时设置；仍需真机确认 `override.cfg` 是否被读取）。
- `ui/theme/going_flat.tres.remap`（103B）等存在；游戏自带自定义主题/字体，A1 只影响无显式字体的默认主题控件，不自动修游戏自定义 Font。

## 4. 内置 NotoSansSC 的覆盖（`NotoSansSC-probe.json.txt`）
- `familyHint=Noto Sans SC Thin`（fontdata 临时提取物）；60 样本 present **53**，missing **7**：U+20BB7、U+20000、U+2A6A5、U+2714、U+1F600、U+1F3AE、U+25AF。
- 结论：PCK 内 Noto Sans SC 可作 A1 候选/JCJK 基础，但**单靠它无法达到样本 0 缺字**；增补平面与 emoji/符号仍需 ExtB + Segoe UI Emoji（或 OFL 对应字体）链。A2 `--fallback-all`/`--theme-font`（脚本分支，非注入）已有 4.4.1/4.6.3 历史真机日志，但本轮未重跑/未做真实渲染像素验收。

## 5. 边界与下一步
- 本轮无 `override.cfg` 实际写入/无游戏启动；A1 真正效果（4.4.1 内嵌 PCK + `--main-pack` 组合）仍待隔离副本 A/B 截图/OCR 验证；A2 对 4.7.0 Justan / 4.7.2 Mobhent：`godotscript` 仅支持 4.4.x/4.6.x，4.7 `--force` 只按 `--script` 尝试（4.6 已忽略该参数），未验证。
- 数据保护：未启动/未触碰 APPDATA；未复制字体到产品；PCK/EXE 原样本只读；临时提取字体/project.binary 已删除。
- 未 push（本地领先9，下一节点 Round275）。
