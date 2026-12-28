# R200 — Godot 4.4.1 ThemeDB / 主题级 CJK fallback 合成探针

- 日期：2026-12-27/28（Asia/Shanghai）
- 审计目录：`H:\File\DeepSeek\gtbox-audit-20261224\r200-themedb-probe\`
- 状态：**已完成**。全部实验运行结束，`Get-Process GoingFlat` 复查为空，**已释放 GoingFlat**；未再启动。
- 证据口径：全部结论来自 GoingFlat 自带 Godot **4.4.1-stable (official)** 的真实运行（`--script` 合成探针），并辅以 Godot 4.4.1 源码核对机制。**未测 4.6.3、未进入真实游戏 UI、未测非空 project theme**（见 §6 边界）。

---

## 0. 结论先行（TL;DR）

1. **`ThemeDB.fallback_font` 可在运行时赋值**，无报错，readback 一致；但**对本项目里普通 Label/Button/自绘 `get_theme_font()` 基本无效**：它们解析到的是**默认主题的 `default_font`**（内置 OpenSans SemiBold，`allow_system_fallback=true`），不会走到 `ThemeDB.fallback_font`。只有**代码直接读取 `ThemeDB.fallback_font`** 的地方会被改变，而且设置后**不会自动重绘**，需 `queue_redraw()`（或其它重绘触发）。
2. **`ThemeDB.get_default_theme()` 可写**，不是只读；`set_font("font", "Label", f)` 成功且立即影响使用该 type/name 的控件，并自动触发主题变更重绘。更强的单一开关是 **`dt.set_default_font(f)`**：一次替换所有“未显式指定字体”的默认主题字体槽（R02/R03/R07/R08/R09/R10/R11/R12/R15 均随之变化）。
3. **显式 Latin-only 字体（Barlow）造成的缺字，`ThemeDB.fallback_font` 与默认主题都修不了**：Label/Button/RichTextLabel 的 `add_theme_font_override`、控件级 `theme`、`LabelSettings.font` 在 p1→p2→p3 的像素变化均为 **0**，OCR 只读出缺字占位（`国/圖/[/[]` 等）。能显示的只有“字体自身挂载了 CJK fallback 链”（R07/R08/R12）或显式换成 CJK 字体（R06）。**因此不能替代现有 `--fallback-all` 的逐字体追加。**
4. **非白名单控件**（PopupMenu/ItemList/TabBar/LineEdit/TextEdit，以及 OptionButton/CheckBox）**不受 `ThemeDB.fallback_font` 影响**（切换 fallback 时逐行 diff 全 0）；它们走默认主题字体，所以在 `set_default_font(latin)` 后会缺字、`set_default_font(cjk)` 后恢复。**能扩大覆盖的是默认主题/项目主题的默认字体替换，而不是 `fallback_font`。**
5. **产品化建议**：不要把“只设 `ThemeDB.fallback_font`”包装成 `--theme-fallback`（4.4.1 上名不副实）。若做主题级能力，应定义为“**默认主题 `default_font` 替换（+ 如存在 project theme 则同样处理）+ RichTextLabel bold/italics/bold_italics 等显式字体槽单独处理 + `fallback_font` 兜底**”，且只作为 `--fallback-all` 的**补充**、按游戏/版本灰度验证。4.6.3 全部列为**待后续**验证。

---

## 1. 环境、主题基线与运行方式

### 1.1 实测环境

| 项 | 值 | 证据 |
|---|---|---|
| 引擎 | `4.4.1-stable (official)`，build hash `49a5bc7b616bd04689a2c89e89bda41f50241464` | `logs/r200-explore.gd.log:3` |
| 可执行文件 | `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe`（未修改） | `logs/r200-explore.run.json` |
| 渲染 | OpenGL API 3.3.0 / Compatibility / NVIDIA Tesla P4 | `logs/r200-explore.stdout.log` |
| 系统 | Windows 10.0.22621；屏幕 1920x1080 | `logs/r200-explore.gd.log:4-6` |
| 项目 | `Going Flat`；`gui/theme/custom=""`、`gui/theme/custom_font=""`、`gui/theme/default_font=<null>` | `logs/r200-explore.gd.log:9-18` |
| project theme | **`null`**（`ThemeDB.get_project_theme()` 返回空对象） | `logs/r200-explore.gd.log:62`；`logs/r200-defaulttheme.gd.log` |
| 默认主题 | 61 个 type；22 个 type 有字体项，共 **28 个 (type,name) 字体槽** | `logs/r200-explore.gd.log:36-61`；脚本 `scripts/analyze_theme_slots` 等价统计已写入本报告 |
| 默认主题 `default_font` | 内置 OpenSans SemiBold `FontFile`，`allow_system_fallback=true`、`fallbacks=0`、`has_char(中)=false`，但**实际能渲染中文**（系统 fallback） | `logs/r200-explore.gd.log:31,34`；`r200-defaulttheme` p1 |
| 隔离 | 每次运行独立 `env/appdata/<exp>`、`env/localappdata/<exp>`、`env/data/<exp>`；引擎自报 `user_data_dir` 在审计目录 | 各 `logs/*.gd.log` 的 `user_data_dir=`；`scripts/run_probe.py` |
| 真实 APPDATA / 游戏目录 / GTBox 仓库 / H 安装 | **未写入、未修改** | 运行日志显示 user dir 已重定向；只写 `r200-themedb-probe\` |

> `has_char(中)=false` 并不代表不能显示中文：`allow_system_fallback=true` 的字体在 shaping 时会临时落系统字体。因此本报告**不单独依赖 `has_char`**，以截图 OCR + 逐行像素 diff 为准。

### 1.2 运行命令

统一由 `scripts/run_probe.py` 启动：设置隔离 env、以 `cwd=游戏目录` 执行
`GoingFlat.exe --script <绝对脚本路径>`，在脚本写出的 phase marker 出现后按 PID 枚举顶层窗口，用 `DwmGetWindowAttribute + PIL ImageGrab` 另存外部窗口截图；进程退出后复制 `godot.log`。实际命令：

```powershell
cd H:\File\DeepSeek\gtbox-audit-20261224\r200-themedb-probe
$env:PYTHONIOENCODING='utf-8'
python scripts\run_probe.py r200-explore     scripts\explore.gd      40
python scripts\run_probe.py r200-fallback    scripts\fallback.gd     50
python scripts\run_probe.py r200-defaulttheme scripts\default_theme.gd 80
python scripts\run_probe.py r200-explicit    scripts\explicit.gd     45
# 预备性窗口尺寸试验（非核心证据）：r200-resize / scripts\resize_test.gd
```

所有 5 次运行：`exitCode=0`、`timedOut=false`（`logs/*.run.json`）；合并 stdout/stderr 中检索 `ERROR|WARNING|SCRIPT|Invalid` 均为 0 条。每次运行 PID：explore=15808、resize=9492、fallback=4040、defaulttheme=22656、explicit=26936；结束时均已退出。

### 1.3 证据判读方法

- 截图：引擎内 `root.get_texture().get_image().save_png()`（1400x900，`content_scale_mode=DISABLED`，1 逻辑像素=1 物理像素），另存每个 phase 的**外部窗口截图** `shots/*.window.png`（1402x932，含标题栏）。
- OCR：`rapidocr_onnxruntime`（`scripts/analyze.py`，结果 `logs/<exp>.<phase>.ocr.json`）。**OCR 把 `𠮷` 读成“吉”，不读 emoji**；缺字占位常被读成 `国/圖/[/[]/:` 等。行号前缀偶有 `Ro1`/`RO1` 误读。
- 像素：`scripts/analyze.py` 对 `logs/<exp>.layout.json` 的每行矩形统计 `ink_pixels`（亮度>150）、墨迹 bbox/跨度、彩色像素，并计算 phase 间逐行 `changed_pixels`（每通道差绝对值和>30）。**核心判据是逐行 changed 计数**，不受 OCR 误读影响。
- 说明：本会话无视觉模型可用（`modlens` 未配置、当前模型不接受图像输入），**未做人工目视复核**；结论基于引擎内截图 + 外部窗口图 + OCR + 像素统计的一致性。

---

## 2. 实验与证据

### 2.1 A：API / 默认主题盘点（`r200-explore`）

- 脚本：`scripts/explore.gd`；日志：`logs/r200-explore.gd.log`、`logs/r200-explore.stdout.log`；截图：`shots/r200-explore_p1..p4.png`（4 张 SHA256 完全相同 `1efc3516…`）。
- ThemeDB 属性表：`fallback_font` type=24(Object) hint=17(Resource) `hint_string=Font`，**usage=0**；`set_fallback_font`/`get_fallback_font` 方法均存在；`ThemeDB.has_signal("changed")=false`。
- 赋值结果（原文摘录）：
  - 赋值前：`FALLBACK before=Font(FontFile) id=-9223372017594531153 path=<none> allow_system_fallback=true fallbacks=0 has_char(中)=false ...`（即默认主题 default_font 同一对象）
  - `ThemeDB.fallback_font = latin_strict` → `same=true`，`Font(FontFile) path=res://...BarlowCondensed-Bold.ttf-...fontdata allow_system_fallback=false fallbacks=0 has_char(中)=false`
  - `ThemeDB.fallback_font = cjk` → `same=true`，`Font(SystemFont) names=["Microsoft YaHei","SimHei","Noto Sans CJK SC"] allow_system_fallback=false has_char(中)=true`
  - **无任何 ERROR/WARNING/脚本错误**。
- 默认主题修改：`dt.set_font("font","Label",latin_strict)` → `DT_AFTER ... readback ... same=true`；恢复原字体 → `same_as_prev=true`。**不是只读，无报错**。
- project theme：`PROJECT_THEME=<null>`，未调用 `set_font`（不适用）。
- 默认主题字体槽：22 个 type / 28 槽：
  - 单槽 `font`：OptionButton、CheckBox、CheckButton、LineEdit、TextEdit、CodeEdit、TabContainer、TabBar、ColorPickerButton、Button、MenuBar、LinkButton、MenuButton、Label、ProgressBar、GraphNodeTitleLabel、ItemList、TooltipLabel（18 个）
  - `Window: title_font`；`PopupMenu: font, font_separator`；`Tree: title_button_font, font`
  - `RichTextLabel: normal_font, bold_font, italics_font, bold_italics_font, mono_font`
- 初始基线：`fallback_font=latin_strict` 时，一个无 override 的 Label 仍显示中文（p1..p4 OCR `RO Label default: 中文测`，四图哈希相同）→ **Label 不用 fallback_font**，已提前印证结论。

### 2.2 B：`ThemeDB.fallback_font` 覆盖范围（`r200-fallback`）

- 脚本：`scripts/fallback.gd`；日志：`logs/r200-fallback.gd.log`、`.stdout.log`、`.analysis.json`；OCR：`logs/r200-fallback.<phase>.ocr.json`；截图：`shots/r200-fallback_<phase>.png` 与 `*.window.png`。
- 测试行（15 行，全部同一句 `中文测试𠮷😀`，30px）：R01 Label、R02 Button、R03 自绘 `get_theme_font("font")`（隐式 Control 类型）、R04 自绘 `get_theme_font("font","Label")`、R05 自绘直接 `ThemeDB.fallback_font`、R06 Label+空 `Theme.new()`、R07 自绘 `get_theme_font("font","R200GhostType")`、R08 RichTextLabel（无 override）、R09 ItemList、R10 TabBar、R11 LineEdit、R12 TextEdit、R13 OptionButton、R14 CheckBox、R15 PopupMenu（`popup()` 显示在底部）。
- phase：
  - `p1`：节点创建**前** `ThemeDB.fallback_font = latin_strict`（Barlow，无系统 fallback）
  - `p2a_noqueue`：节点创建**后**改 `= cjk_full`（YaHei/SimHei/Noto SC + SimSun-ExtB + Segoe UI Emoji fallback 链），不手动重绘
  - `p2b_redraw`：同样状态，全部行 `queue_redraw()`
  - `p3_chain`：改 `= latin_after`（Barlow 自身挂 CJK/emoji/extB 链），重绘
  - `p4_popup`：`= cjk_full`，显示 PopupMenu

**逐行像素 diff（changed pixels）**

| 行 | p1→p2a（无重绘） | p2a→p2b（重绘） | p2b→p3（换链） | 有效字体（p1 日志） | 判读 |
|---|---:|---:|---:|---|---|
| R01 Label 无 override | 0 | 0 | 0 | 默认主题 FontFile `…153`（OpenSans） | 不读 fallback |
| R02 Button 无 override | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| R03 自绘 `get_theme_font("font")` | 0 | 0 | 0 | 默认主题 FontFile `…153`（**不是** fallback） | 不读 fallback |
| R04 自绘 `get_theme_font("font","Label")` | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| **R05 自绘直接 `ThemeDB.fallback_font`** | **0** | **10045** | **10184** | Barlow（p1）/ cjk_full（p2b）/ latin_after（p3） | **唯一受影响；需显式重绘** |
| R06 Label+空 Theme | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| R07 自绘 GhostType | 0 | 0 | 0 | **默认主题 FontFile `…153`** | 不读 fallback（即使 type 未定义） |
| R08 RichTextLabel 无 override | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| R09 ItemList | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| R10 TabBar | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| R11 LineEdit | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| R12 TextEdit | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| R13 OptionButton | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| R14 CheckBox | 0 | 0 | 0 | 默认主题 FontFile `…153` | 不读 fallback |
| R15 PopupMenu | —（p4 才出现） | — | — | 默认主题 FontFile `…153` | 不读 fallback（另见 2.3） |

- 整图 diff：`p1→p2a` = **0 像素**（与 `p2b` 仅 R05 差 10045 px）；`p2b→p3` 仅 R05 差 10184 px。
- OCR 佐证：p1 中 `R05 draw ThemeDB.fallback_font:` **后面没有中文**；p2b/p3 变为 `...fallback font: 中文测试吉`（`𠮷`→吉，emoji 未读出）。其余行 p1 已读作 `中文测试吉`，且像素零变化——说明不是“fallback 生效”，而是默认 OpenSans 的系统 fallback 本来就能显示中文。
- 结论：**`fallback_font` 只对直接读取它的代码生效；赋值在节点创建前/后均可，但运行后修改必须触发重绘（p1==p2a，p2b 才变）。`get_theme_font()` 在默认主题存在 `default_font` 时永远拿不到 `ThemeDB.fallback_font`，包括显式未知 type。**

### 2.3 C：默认主题 `set_font` / `set_default_font`（`r200-defaulttheme`）

- 脚本：`scripts/default_theme.gd`；日志：`logs/r200-defaulttheme.gd.log`、`.stdout.log`、`.analysis.json`；OCR/截图同名 phase。
- 行：R01 Label、R02 Button、R03 自绘 get_theme_font()、R04 自绘 Label type、R05 自绘直接 fallback、R06 Label+空 Theme、R07 自绘 GhostType、R08 RichTextLabel 普通、R09 ItemList、R10 TabBar、R11 LineEdit、R12 TextEdit、**R13 RichTextLabel BBCode bold**、**R14 BBCode italics**、R15 PopupMenu。
- 起点：`fallback_font=latin_strict`（节点创建前）；默认主题未改。

| phase | 操作 | 观察 |
|---|---|---|
| p1_baseline | 无 | 除 R05（直接 fallback=Barlow，OCR 无中文）外，其余行均显示中文（OCR `中文测试吉`） |
| p2a_setfont_latin_noqueue | 节点后 `dt.set_font("font","Label",latin_strict)`，不手动重绘 | **R01/R04/R06 立即变成缺字**（8160/10155/8981 px diff），其余 0；`p2a` 与 `p2b` 哈希相同 → **主题变更自动重绘** |
| p3a_setfont_cjk_noqueue | `dt.set_font("font","Label",cjk_full)` | R01/R04/R06 恢复中文（8062/10011/8697 px），其余 0 |
| p4a_defaultfont_latin_noqueue | `dt.set_default_font(latin_strict)`（Label 显式槽仍为 cjk_full） | **R02 Button 8345、R03 9233、R07 11353、R08 10274、R09 6245、R10 6310、R11 8909、R12 6472、R15 7192 px 变化**；R01/R04/R06 不变（Label 显式槽优先，仍中文）；R05 不变（直接 fallback 仍是 Latin）；**R13/R14 不变（仍中文）** |
| p4b_defaultfont_latin_redraw | 手动 queue_redraw | 与 p4a **0 diff**（无需手动重绘） |
| p5a_defaultfont_cjk_noqueue | `dt.set_default_font(cjk_full)` | 与 p4a 相同的 9 行恢复中文（8233/8878/11165/10142/5973/6241/8881/5931/6939 px）；R01/R04/R06/R13/R14 不变（原本就中文） |
| p6_fallback_cjk | `ThemeDB.set_fallback_font(cjk_full)` + 重绘 | **仅 R05 变化（10045 px）**；其余 0 → 即使 default_font 已是 CJK，fallback_font 仍只影响直接读取者 |
| p7_null_defaultfont | `dt.set_default_font(null)` | 调用成功、`has_default_font=false`、无报错；**p6/p7 哈希相同（0 diff）**——因为此时所有行已是中文，该 phase 不能区分 fallback_font 是否接管；机制见 §3 |

- **p4a OCR 原文（缺字态）**：`R02 Button(no override): 国`、`R03 draw get_theme_font(): 圖国`、`R08 RichTextLabel(no override): [`、`R09 ItemList:[]`、`R10 TabBar:`、`R11 LineEdit:`、`R12 TextEdit: [`、`R15 PopupMenu: 国`；同时 R13 `...bold BBCode:中文测试吉`、R14 `...italics BBCode:中文测试吉` 仍正常。
- **p5a OCR 原文（恢复）**：上述 R02/R03/R08/R09/R10/R11/R12/R15 全部恢复 `中文测试吉`；R05 仍无中文（fallback_font 仍 Latin）。
- `dt.has_default_font()=true`，`dt.get_default_font()` 初始为 OpenSans `FontFile …153`；`set_default_font(latin_strict)` 后 readback same=true，`set_default_font(cjk_full)` 后 same=true。
- **R13/R14 的 bold_font/italics_font 是默认主题里显式 `FontVariation`（id `…3940`/`…9591`），`set_default_font` 不会替换它们**（对象 id 在 p3a/p4a/p5a 全程不变）。它们在本项目仍显示中文，是因为其 base 仍是初始 default_font（OpenSans，`allow_system_fallback=true`）；若项目自定义字体关闭系统 fallback，这两个槽位会成为缺口（源码+对象 id 推断，未单独构造该场景）。`RichTextLabel` 的 `normal_font/mono_font` 是空槽→受 default_font 控制，`bold_italics_font` 同理为显式 FontVariation。
- 结论：**默认主题可写；`set_font` 只改指定 type/name；`set_default_font` 是覆盖“所有空字体槽/未定义 type”的单一全局开关，且自动重绘；`fallback_font` 不参与已被 default_font 满足的查找。**

### 2.4 D：显式 Latin-only 字体 vs 全局主题（`r200-explicit`）

- 脚本：`scripts/explicit.gd`；日志：`logs/r200-explicit.gd.log`、`.stdout.log`、`.analysis.json`；OCR/截图同名 phase。
- 行与结果：

| 行 | 字体来源 | p1（fallback=cjk） | p2（fallback=latin + dt.default_font=latin） | p3（fallback=cjk + dt.default_font=cjk + dt Label=cjk） | p1→p2 / p2→p3 diff |
|---|---|---|---|---|---|
| R01 Label 无 override | 默认主题 | 中文 | **缺字** | 中文 | 8160 / 8062 |
| R02 Label `add_theme_font_override("font", latin_strict)` | 显式 Barlow | 缺字 | 缺字 | **仍缺字** | **0 / 0** |
| R03 Button override latin_strict | 显式 Barlow | 缺字 | 缺字 | **仍缺字** | **0 / 0** |
| R04 RichTextLabel override normal_font latin_strict | 显式 Barlow | 缺字 | 缺字 | **仍缺字** | **0 / 0** |
| R05 Label + 自定义 Theme `set_font("font","Label",latin_strict)` | 控件级 Theme | 缺字 | 缺字 | **仍缺字** | **0 / 0** |
| R06 Label override cjk_full | 显式 cjk_full | 中文 | 中文 | 中文 | 0 / 0 |
| R07 Label override latin_after（Barlow+挂链） | 显式链 | 中文 | 中文 | 中文 | 0 / 0 |
| R08 RichTextLabel override normal_font latin_after | 显式链 | 中文 | 中文 | 中文 | 0 / 0 |
| R09 自绘 get_theme_font("font") | 默认主题 | 中文 | 缺字 | 中文 | 9255 / 8931 |
| R10 自绘 get_theme_font("font","Label") | 默认主题 | 中文 | 缺字 | 中文 | 10080 / 10141 |
| R11 Label `LabelSettings.font=latin_strict` | LabelSettings | 缺字 | 缺字 | **仍缺字** | **0 / 0** |
| R12 Label `LabelSettings.font=latin_after` | LabelSettings 链 | 中文 | 中文 | 中文 | 0 / 0 |
| R13 自绘直接 `ThemeDB.fallback_font` | fallback | 中文 | 缺字 | 中文 | 9985 / 9985 |
| R14 RichTextLabel + 自定义 Theme `normal_font=latin_strict` | 控件级 Theme | 缺字 | 缺字 | **仍缺字** | **0 / 0** |

- OCR（p1 与 p3 相同；缺字行 OCR 为占位）：R02 `...latin: 图国/圖国`、R03 `...latin: [/[国]`、R04 `...latin: 图国`、R05 `...latin: 圖国`、R11 `...latin: []/[国`、R14 `...latin: 圖国`；p3 未变。
- 正对照在 p1/p2/p3 全程中文：R01、R06、R07、R08、R09、R10、R12、R13。
- **结论：显式 Latin-only 字体不会被任何 ThemeDB/默认主题全局开关修复；只有字体自身 fallback 链（R07/R08/R12）或显式替换（R06）有效。** 缺字形态是占位/替代符，非“换了个中文字体”。

---

## 3. 机制解释（运行现象 + Godot 4.4.1 源码核对）

运行现象与 Godot 4.4.1-stable 源码一致（仅作机制解释，非替代实测）：

- `ThemeDB::initialize_theme()` 生成默认主题，`make_default_theme()` 把 `t->default_font` 设为内置 OpenSans `FontFile`（`allow_system_fallback=true`），各 type 的 `font` 槽多数只是 `set_font(..., Ref<Font>())` 空占位，随后 `ThemeDB.fallback_font = default_font`。
- `Theme::get_font()`：命中显式槽 → 返回；否则 **`has_default_font()` 时返回 `default_font`**；**都没有才返回 `ThemeDB.fallback_font`**。
- `ThemeOwner::get_theme_item_in_types()`：沿控件/祖先 theme → 全局 theme context（project theme、default theme）查找；最终以 `global_context->get_fallback_theme()->get_theme_item(type, name, StringName())` 收尾。默认主题有 `default_font`，所以 `get_theme_font()` 永远先拿到它，**`fallback_font` 只是“主题连 default_font 都没有”时的最后兜底**。这解释了 B 中 R03/R07（未知 type）也返回默认 OpenSans 而不是 fallback。
- 默认主题的 `RichTextLabel.bold_font/italics_font/bold_italics_font` 被显式设置为 `FontVariation(base=default_font)`，因此改 `default_font` 不会改它们；`normal_font/mono_font` 是空槽。
- `ThemeDB::set_fallback_font()` 是普通 setter（发出 `fallback_changed`），不触发 `Theme` 的 changed/主题上下文通知；`Theme::set_font/set_default_font` 会触发 `changed`，经 `ThemeContext::_emit_changed()` 让控件收到 `NOTIFICATION_THEME_CHANGED` 并重绘。与 C 中 p2a/p4a/p5a 无需手动重绘、B 中 p2a 需手动重绘吻合。

源码位置（4.4.1-stable）：
`scene/theme/theme_db.cpp`、`scene/theme/theme_owner.cpp`、`scene/resources/theme.cpp`、`scene/theme/default_theme.cpp`（`https://github.com/godotengine/godot/tree/4.4.1-stable/scene/...`）。

---

## 4. 对 5 个问题的直接回答

**1) `ThemeDB.fallback_font` 能否运行时赋值？对无显式字体 Label/Button/自绘 `_draw()` 是否生效？前后赋值时机？**
- 能赋值，无报错，readback 一致；`set_fallback_font()` 也存在（A）。
- 对无显式字体的 Label/Button/RichTextLabel/非白名单控件：**不生效**（B 中 14 行除 R05 外全 0 diff；有效字体是默认主题 default_font，不是 fallback）。
- 自绘 `Control._draw()`：`get_theme_font("font")`（隐式 Control）、`get_theme_font("font","Label")`、`get_theme_font("font","不存在的type")` 都**不**取 fallback_font；只有**直接读 `ThemeDB.fallback_font`** 的绘制才随它变化（R05）。
- 时机：创建前赋值立即生效于直接读取者；创建后赋值**不会自动重绘**，必须 `queue_redraw()` 才看到变化（p1==p2a，p2b 变化）。对 `get_theme_font` 路线，前/后赋值无差别（都不走 fallback）。
- 唯一“能让 fallback_font 接管”的方式是默认主题没有 `default_font`（源码路径；p7 实测 `set_default_font(null)` 可调用且 `has_default_font=false`，但当时画面已全中文，未能视觉区分，需专门补测）。

**2) `get_default_theme()` / `get_project_theme()` 能否 `set_font`/改默认主题？只读/报错？效果？**
- `get_default_theme()`：**可写、非只读、无报错**；`set_font("font","Label",…)` 成功且 readback=true；只影响匹配 type/name 的控件（R01/R04/R06），主题变更自动重绘；其它行 0 diff。
- `set_default_font()` 更进一步：替换所有空字体槽/未定义 type 的默认字体（Button、自绘 auto/ghost、RichTextLabel 普通、ItemList、TabBar、LineEdit、TextEdit、PopupMenu 等全部随动），自动重绘；但**不替换 RichTextLabel 的显式 bold/italics/bold_italics FontVariation 槽**。
- `get_project_theme()`：本游戏返回 **null**，无法调用 `set_font`（不适用、无报错）；`ThemeDB` 未绑定 `set_project_theme` 给脚本。**非空 project theme 的 set_font/set_default_font 行为未实测（待后续）**。按查找顺序，控件级 theme > 项目主题显式字体 > 默认主题 > fallback。

**3) 显式 Latin-only 字体的 Label/RichTextLabel，ThemeDB fallback 能否修复？**
- **不能。** 无论 `fallback_font=cjk`、`fallback_font=latin`、`default_theme.set_default_font(cjk)`、`default_theme.set_font("Label", cjk)`，显式 Barlow 的 R02/R03/R04/R05/R11/R14 逐行 diff 均为 **0**，OCR 持续缺字占位；正对照 R06/R07/R08/R12 正常中文。修复必须落在字体本身（追加 fallback 链/允许系统 fallback/替换字体）——即 `--fallback-all` 这类逐字体处理仍是必需。

**4) 非白名单控件（PopupMenu/ItemList/TabBar/LineEdit/TextEdit 等）受 ThemeDB fallback 影响吗？**
- **不受 `ThemeDB.fallback_font` 影响**：B 中切换 Latin↔CJK 时这些行 diff 全 0；它们解析默认主题 default_font（或游戏显式字体/主题）。在默认 OpenSans 下它们本来就显示中文；换成显式 default_font=latin 后会缺字（C 的 p4a：ItemList 6245、TabBar 6310、LineEdit 8909、TextEdit 6472、PopupMenu 7192 px 变化），恢复 default_font=cjk 后恢复（p5a）。ActionButton/CheckBox 同样。
- RichTextLabel 普通字体随 default_font，但 BBCode bold/italics 走显式 FontVariation 槽，不随 default_font（R13/R14 不变）。
- 因此：**非白名单控件可由“默认主题 default_font 替换”覆盖，而不是 `fallback_font`。**

**5) 结论：ThemeDB 路线能补什么/不能补什么/是否产品化 `--theme-fallback`/4.6.3 验证？**
- 能补：① 对“完全没有显式字体、走默认主题”的控件（不限白名单），用 `default_theme.set_default_font(带 CJK/extB/emoji fallback 的复合字体)` 一次覆盖，并自动重绘；② 直接读 `ThemeDB.fallback_font` 的自绘代码可用 fallback_font（需重绘）；③ 可枚举默认主题 22 type/28 槽做逐槽补齐（含 RichTextLabel bold/italics/bold_italics 这类显式 FontVariation）。
- 不能补：所有显式字体来源——`add_theme_font_override`、控件 `theme` 资源、`LabelSettings.font`、游戏内嵌/项目主题显式字体、RichTextLabel 显式 bold/italics 槽；这些占实际游戏字体的大头，仍是 `--fallback-all`（逐字体追加）的目标。
- 是否产品化 `--theme-fallback`：**不建议按“只设 `ThemeDB.fallback_font`”实现**（4.4.1 上对普通控件近乎无效，会误导）。若做，建议命名为主题级默认字体修复：设置 `default_theme.set_default_font(composite)`，如 project theme 非空则同样处理，补 RichTextLabel 显式槽，fallback_font 仅作兜底；**作为 `--fallback-all` 的补充**（先做主题级默认字体，再逐字体补齐显式字体），并保留原始 default_font 供还原/按游戏开关。风险：全局替换会改变所有默认控件的字形/度量/布局，且每个游戏的 project theme/显式字体结构不同，必须灰度验证。
- **4.6.3 待后续**（本轮未运行、不在此下结论）：ThemeDB/ThemeContext API 与默认主题结构是否仍同；非空 project theme 的 `set_font`/`set_default_font`；真实游戏 UI（而非合成控件）；`gui/theme/custom_font` 非空的默认字体；RichTextLabel bold/italics 在项目字体关闭系统 fallback 时的表现；LabelSettings/控件级 Theme/rid override 的覆盖；PopupMenu/子窗口；字体度量变化对布局的影响；重绘与信号行为；以及是否影响 GTBox 现有 `--fallback-all` 白名单逻辑。

---

## 5. 局限与诚信标注

- **仅 4.4.1-stable 的 GoingFlat 导出工程引擎**，用 `--script` 合成 `SceneTree` 场景；**未进入真实游戏 UI、未运行“魔女”/“温柔妹妹”等其它游戏**。
- **未测 Godot 4.6.3**；全部 4.6.3 项目只列“待后续”。
- **未测非空 project theme**：本游戏 `gui/theme/custom` 为空、`get_project_theme()==null`；非空场景仅由源码推断。
- **未人工目视截图**（本会话无视觉模型）；依赖 OCR + 逐行像素统计 + 截图哈希。OCR 会把 `𠮷` 读成“吉”、不读 emoji；缺字占位 OCR 为 `国/圖/[/[]/:` 等，故以像素 diff 和跨度为硬证据。
- `has_char()` 对 `allow_system_fallback=true` 的字体会报 false 但实际能系统 fallback 显示，本报告未把它当作“能否显示”的唯一依据。
- `p7`（set_default_font(null)）因画面已全中文，**未能视觉区分 fallback_font 接管**；仅证实调用成功与 `has_default_font=false`。
- 颜色 emoji（😀）在全部行中未做独立 OCR 识别/专门色彩验证；像素统计含彩色像素但不单独下结论。
- 外部窗口截图 23 张均已保存；像素统计使用引擎内截图（1:1 像素），外部图用于佐证窗口真实呈现。

---

## 6. 文件索引

相对 `H:\File\DeepSeek\gtbox-audit-20261224\r200-themedb-probe\`：

- 脚本：`scripts/explore.gd`、`scripts/fallback.gd`、`scripts/default_theme.gd`、`scripts/explicit.gd`、`scripts/resize_test.gd`（窗口尺寸预备试验）、`scripts/run_probe.py`、`scripts/analyze.py`、`scripts/ocr_check.py`
- 引擎/运行证据：`logs/<exp>.stdout.log`（Godot 完整 stdout+stderr）、`logs/<exp>.godot.log`（引擎 user log）、`logs/<exp>.gd.log`（探针逐行日志，含每次赋值的 readback 与每行有效字体）、`logs/<exp>.run.json`（PID/参数/env/exitCode）
- 分析与 OCR：`logs/<exp>.analysis.json`（逐行像素/diff/OCR 归并）、`logs/<exp>.analyze.out`、`logs/<exp>.<phase>.ocr.json`、`logs/<exp>.layout.json`
- 截图：`shots/<exp>_<phase>.png`（引擎内 1400x900）、`shots/<exp>_<phase>.window.png`（外部窗口，含 `.meta.json`）
- 主要 phase 截图：
  - fallback：`r200-fallback_p1.png`、`_p2a_noqueue.png`、`_p2b_redraw.png`、`_p3_chain.png`、`_p4_popup.png`
  - defaulttheme：`r200-defaulttheme_p1_baseline.png`、`_p2a_setfont_latin_noqueue.png`、`_p3a_setfont_cjk_noqueue.png`、`_p4a_defaultfont_latin_noqueue.png`、`_p5a_defaultfont_cjk_noqueue.png`、`_p6_fallback_cjk.png`、`_p7_null_defaultfont.png`
  - explicit：`r200-explicit_p1_fallback_cjk.png`、`_p2_latin.png`、`_p3_cjk_everywhere.png`

### 进程清理

- 5 次运行均 `exitCode=0`、`timedOut=false`；PID 15808/9492/4040/22656/26936 已退出。
- 报告收口时 `Get-Process GoingFlat` 返回空；**已释放 GoingFlat**，未再启动任何引擎实例。
