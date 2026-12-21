# 新导入 Godot 游戏真机兼容性 triage — 证据报告（2026-12-21，task-87）

范围：对用户新导入的 7 个 Godot 样本，在 **H 安装版 1.87.22+b6991bd6** 下核对 `info`/`extract`/PCK 头/安全文本条目/`godotoverlay --run-copy` 安全副本生成与真实启动。只写 `tools\compat-new-godot\` 与本报告；隔离根为仓库外 `E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-triage\`（下称 `TRIAGE`）。未改产品源码/版本，未 commit/push/Release/签名，未联网/未接 Provider，未写 H 真实数据/原件；按 lead 16:40 指示未新启 `H:\Game\Other\GTBox\GTBox.exe` 做 GUI 矩阵（本轮仅直接启动隔离运行副本和完整目录对照）。本文所有“译文”均为确定性测试标记 `【中】汉化测试文本：<原文前40字符>`，**不是真实翻译质量或真实中文画面验收**。

## 0. 结论速览

| # | 样本（实际 exe） | PCK / Godot | 提取条目 | 真正可安全写回 | 旧版 `--run-copy` | 真实启动结论 |
|---|---|---|---|---|---:|---|---|
| ① | `agent_feminine_0.5.0.exe` | 内嵌 pck v2 / 4.4.1，**flags=0x3 目录加密** | **失败 exit2，0 项目** | 不可行 | 未执行（无项目） | 未启动；安全副本不可行 |
| ② | `BDCC.exe` | 外置 `BDCC.pck` v1 / 3.6.2 | 46,801 | **仅 210**（`DonationInfo.json`） | ✅ exit0 41.3s / 210 处 / 1 文件 | **未启动（时间不足，未验）** |
| ③ | `JustanNPC_0.2.exe` | 外置 `JustanNPC_0.2.pck` v4 / 4.7.0 | 975（全二进制） | **0** | ✅ 正确拒绝 exit1 / 0s / **无残留目录** | 无可用副本 |
| ④ | `GoingFlat.exe` | 内嵌 682 MB exe，pck v2 / 4.4.1 | 23,451 | 21,924（i18n 21,357 + JSON 567） | ✅ exit0 62.2s / 21,920 处 / 3 文件 | ✅ 启动、窗口/OCR/关闭通过；**但 OCR 全英文，i18n 中文标记未在画面生效（见 §4.1，待定位）** |
| ⑤ | `Byte.exe` | 外置 `Byte.pck`（555 MB）v4 / 4.7.1 **mono** | 4,622 | **仅 4**（`Properties/launchSettings.json`，非正文） | ✅ exit0 161.5s / 4 处 / 1 文件 | ❌ **P0：旧 run-copy 启动即 `.NET assemblies not found` 错误框（486×233），WM_CLOSE 无效；完整目录对照正常（`DesktopPets` 1152×648）** |
| ⑥ | `Mobhent.exe` | 内嵌 477 MB exe，pck v4 / 4.7.2 | 8,849 | 8,693（JSON） | ✅ exit0 73.6s / 7,987 处 / 46 文件 | ✅ 启动 `Mobhent` 1616×939、年龄门槛画面 OCR/像素与 pristine 一致、WM_CLOSE exit0；门槛仍英文（在 .gdc，预期） |
| ⑦ | `THE PERFECT PAIR shall rise.exe` | 外置 735 MB `.pck` v3 / 4.6.0 | 590 | **仅 4**（CREDITS/template_save） | ✅ exit0 106.5s / 3 处 / 2 文件 | **未启动**；安全副本对正文无实际意义 |

原件保护：13 个原始 exe/pck/旁置 DLL 的前后 SHA-256、大小全部一致（`TRIAGE\logs\originals-before.json`；`originals_checked=13 changed=0`）；结束时无残留游戏/CLI 进程；各原始目录文件数与开始时一致。

## 1. 环境与 H 版本核实

- 安装版目录 `H:\Game\Other\GTBox`：`build-info.json` = 1.87.22 / sourceCommit `b6991bd6d949c358149ad663421358d80890a123` / builtAtUtc 2026-12-21T02:57:33Z / Release win-x64。
- `H:\Game\Other\GTBox\gtbox-cli.exe` SHA-256 `2E450245A10093B9D50121AA5ED613BBCCE42293DF33FED20AB26B415FE9472D`，与 `dist\GTBox-1.87.22-win-x64\gtbox-cli.exe` 一致；`GTBox.exe` `C1F7AB8F…F64DDF` 一致。
- `H:\Game\Other\GTBox\data\library.json` 只读核对 **73 条**；7 样本均在库且 Engine=Godot，ExePath 分别为实际主 exe（未把“启动游戏一键汉化工具.exe”或 `.x86_64`/nw 壳选入）。Byte 的 Title=**`0.7.0 LIVE`**、Perfect Pair 的 Title=**`build`**（均为当前目录名；ExePath/RootDir 正确，非 Godot 误判；属 task-89 标题启发式问题）。
- 每个样本独立 `GTBOX_DATA_DIR=$TRIAGE\data\<slug>`、`APPDATA/LOCALAPPDATA/TEMP=$TRIAGE\runtime\<slug>-*`；运行副本的 appdata 另建 `runtime\*-run*`。只读调用安装版 CLI。
- 样本 `info --game <实际exe>`：7/7 exit0，均 `引擎：Godot（godot） 可提取=True 可回写=True`、`项目：尚未提取`、`存档目录：未找到`；版本/加密/包结构只能从 `extract` 与独立头解析得到。注：agent_feminine 加密包 info 仍称“可提取=True”，提示偏乐观（见 §4）。
- 独立头解析（`tools\compat-new-godot\analyze_headers.py`，输出 `logs\header-analysis.json/.txt`）：
  - agent_feminine：exe 191,630,208 B，`Godot Engine v4.4.1.stable.custom_build`；尾部 trailer 指向 pckOffset=67,875,840、pckSize=123,754,356；头 pck v2 / 4.4.1，flags=0x3（bit0 目录加密 + bit1 相对偏移），file_base=832,272。
  - bdcc：exe 34,263,552 B；外置 BDCC.pck 121,481,760 B，头 `GDPC` v1 / 3.6.2，flags=0。
  - justannpc：exe 109,387,776 B，`Godot Engine v4.7.stable.official`；外置 JustanNPC_0.2.pck 89,233,092 B，v4 / 4.7.0，flags=0x2。
  - goingflat：exe 682,295,936 B，`Godot Engine v4.4.1.stable.official`；内嵌 pckOffset=97,528,320、pckSize=584,767,604；v2 / 4.4.1，flags=0x2。
  - byte：exe 109,462,736 B，`Godot Engine v4.7.1.stable.mono.official`；外置 Byte.pck 555,537,936 B，v4 / 4.7.1，flags=0x2；旁置 `geqo.windows.template_release.x86_64.dll` 1,044,688 B + `data_DesktopPets_windows_x86_64\` + `Mods\`、`Wallpapers\`、`Licenses\`。
  - mobhent：exe 477,538,104 B，`Godot Engine v4.7.2.stable.official`；内嵌 pckOffset=109,268,480、pckSize=368,269,612；v4 / 4.7.2，flags=0x2。
  - perfectpair：exe 104,578,048 B，`Godot Engine v4.6.stable.official`；外置 `THE PERFECT PAIR shall rise.pck` 734,989,904 B，v3 / 4.6.0，flags=0x2；同目录另有 `.x86_64` 71,047,224 B、`settings.json` 132 B、`CANT RUN README.txt` 470 B、`saves\`。

## 2. CLI 提取与安全文本统计（静态/提取）

机器可读：`TRIAGE\logs\project-summary.json`（按扩展名的全部提取条目）、`TRIAGE\logs\kind-stats.json`（Kind=message/other）、各 `logs\*-extract.log`。安全文本规则来自 `GodotAdapter.SafeTextExt={.json,.csv,.txt,.tsv,.po,.pot}` + `i18n/`；`.tscn/.tres` 虽被提取却**不在**安全写回集合；`Kind=="other"` 的文本行在 `ApplyCore` 中不作为译文写入。

### ① agent_feminine（`GoDot\agent_feminine_0.5.0\agent_feminine_0.5.0.exe`）
- 目录另有 `启动游戏一键汉化工具.exe`(8.5 MB)、`RenpyTrans.db`、`translate_cache.db`、`renpythiefconfig.ini`、`.GodotInitMode`；H 扫描正确选中了 191 MB 的主 exe，未误选工具 exe。
- `extract --game <exe> --from en`（`logs\agent_feminine-extract.log`）：0.5s exit2，`没有可读的 Godot 数据包`；警告明确：`这个 pck 的文件表是加密的（导出时用了加密密钥）。GTBox 没有密钥…这不是格式版本问题`；`没有提取到文本：未写入项目文件`。隔离 `data\agent_feminine\projects\` 无项目。
- 判定：Godot 4.4.1 / 内嵌加密目录 flags=0x3，与历史 ZombieSurvivalGame 类似；**安全副本不可行，不尝试硬改/破解**。

### ② Broken Dreams（`未玩\Broken_Dreams_CorrectionalC-v0.4.2-windows\BDCC.exe`）
- `extract` 16.6s exit0：`pck 来源：BDCC.pck，Godot 3.6.2，pck v1；扫了 15 个二进制资源 + 752 个文本文件`；`扫描 766 个资源（pck 内共 6670 个文件），提取 46801 条`。
- 组成：`.tscn` 40,840 条/655 文件；`.tres` 1,217/84；`.json` 210/1（`DonationInfo.json`）；`.txt` 4,534/2（`Fonts/LICENSE.DroidSans.txt` 9 条 + `Game\SexEngine\Util\SexReactionEditor\DefaultReactions.txt` 4,525 条）。所有 `.txt` 条目的 `Kind=other`（`ScanLines` 均标 other），`ApplyCore` 跳过；`.tscn/.tres` 被 SafeTextExt 排除。**实际有译文且可安全写回 = DonationInfo.json 210 条**。
- 若项目全量翻译，安全文本警告会把 42,057 条 `.tscn/.tres` 计入“已跳过二进制资源(.gdc/.scn/.res)”（措辞不准确，见 §4-P2）；本游戏包内实际没有 `.gdc/.scn/.res`。
- `run-copy`（`logs\bdcc-run-copy.log`）：`项目 46801 条，已翻译 210` → `res://DonationInfo.json：210 处` → `已重打包 BDCC.pck，改了 1 个文本文件`；exit0，总 41.3s，Build 35.9s；副本 `BDCC.exe` 34,263,552 B + `BDCC.pck` 121,488,064 B（原 +6,304 B）+ meta。`ChangedPaths=[BDCC.pck]`。
- **未启动真实副本**（时间不足），所以其 3.6.2 实际启动/字体/UI 兼容性未验证；安全文本量也仅能覆盖 DonationInfo 非核心画面。

### ③ JustanNPC（`未玩\JustanNPC0.2\JustanNPC_0.2.exe`）
- `extract` 5.6s exit0：`pck 来源：JustanNPC_0.2.pck，Godot 4.7.0，pck v4；扫了 794 个二进制资源 + 0 个文本文件`；`扫描 794 个资源（pck 内共 3356 个文件），提取 975 条`。
- 975 条全在二进制资源：`.scn` 174（37 文件）、`.res` 71（11 文件）、`.gdc` 730（163 文件）。**安全文本 = 0**。
- 为验证“项目全译但全二进制”的拒绝路径，用 `tools\compat-godot\patch_project.py … all` 填 975 条（`logs\justannpc-patch-all.log`）；`godotoverlay --run-copy`（`logs\justannpc-run-copy.log`）：0s exit1，`没有可写入的纯文本译文（.json/.csv/.txt/.po 等或 i18n）：这个游戏的译文都在 .gdc/.scn/.res 等二进制资源里…未创建副本`；`data\justannpc\godot-run\` **不存在**，无 `.gtbox-new`，`--check` 显示 `安全运行副本：未生成`。**确认 1.87.22 的“失败清理/不先复制大文件”修复生效**。
- 判定：安全副本不可行（需原生桥/专用方案）；未启动。

### ④ Going Flat（`完结\Going Flat\GoingFlat.exe`）
- `extract` 9.3s exit0：`pck 来源：GoingFlat.exe（exe 内嵌），Godot 4.4.1，pck v2；扫了 134 个二进制资源 + 8 个文本文件，其中 i18n 译文表单独处理（收下 21357 条）`；`扫描 143 个资源（pck 内共 11663 个文件），提取 23451 条`。
- 组成：`i18n/en.json` 21,357 条（包内共 10 个语言表：ar/de/en/es/fr/ja/pt_BR/ru/tr/zh_CN）；`.json` 567（`assets/audio/music/tracks.json` 26、`assets/audio/voice/captions.json` 541）；`.txt` 280（4 个 OFL 许可文件，全 other，不可写）；`.gdc` 1,247（84 文件）。**安全可写 = 21,924**（i18n 21,357 + JSON message 567）。
- `run-copy`（`logs\goingflat-run-copy.log`）：`项目 23451 条，已翻译 21924` → `i18n/en.json：就地替换 21357 条译文`、`tracks.json：25 处`、`captions.json：538 处` → `已重打包 GoingFlat.exe，改了 3 个文本文件`；exit0 总 62.2s，Build 59.7s；`ValuesChanged=21920, FilesChanged=3, ChangedPaths=[GoingFlat.exe]`。副本仅 `GoingFlat.exe` 682,697,404 B（原 +401,468 B）+ meta（`data\goingflat\godot-run\2666…\`）。
- 真实启动与 i18n 未生效问题见 §4.1。

### ⑤ Byte - Desktop Pet（`未玩\Byte - Desktop Pet\0.7.0 LIVE\Byte.exe`）
- 目录：`Byte.exe`、`Byte.pck`、`geqo.windows.template_release.x86_64.dll`、`data_DesktopPets_windows_x86_64\`（.NET 运行时：coreclr.dll、DesktopPets.dll、DesktopPets.deps.json 等）、`Mods\`、`Wallpapers\`、`Licenses\`。H 库 Title 取成 `0.7.0 LIVE`（目录名）。
- `extract` 7.9s exit0：`pck 来源：Byte.pck，Godot 4.7.1，pck v4；扫了 1163 个二进制资源 + 1 个文本文件`；`扫描 1164 个资源（pck 内共 6557 个文件），提取 4622 条`。
- 组成：`.res` 4,471（401 文件）、`.scn` 145（24 文件）、`.gdc` 1（1 文件）、`.json` 5（`Properties/launchSettings.json`：4 message+1 other）。**安全可写仅 4 条，且是开发机 launchSettings，不是游戏正文**；4,617 条全在 `.res/.scn/.gdc`。i18n 表 0。
- `run-copy`（`logs\byte-run-copy.log`）：`项目 4622 条，已翻译 4` → `Properties/launchSettings.json：4 处` → `已重打包 Byte.pck，改了 1 个文本文件`；exit0 总 161.5s，Build 160.2s；`ValuesChanged=4, FilesChanged=1, ChangedPaths=[Byte.pck]`。副本目录仅有 `Byte.exe` 109,462,736 B、`Byte.pck` 555,538,032 B、meta。**未复制 geqo DLL、data_DesktopPets_windows_x86_64、Mods 等旁置** → 实测 P0，见 §3.3。

### ⑥ Mobhent（`未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4\Mobhent.exe`）
- `extract` 4.2s exit0：`pck 来源：Mobhent.exe（exe 内嵌），Godot 4.7.2，pck v4；扫了 86 个二进制资源 + 48 个文本文件，其中 i18n 译文表单独处理（收下 0 条）`；`扫描 134 个资源（pck 内共 1782 个文件），提取 8849 条`。
- 组成：`.json` 8,693（46 文件：`data/chats/emily.json` 2,284、`tyler.json` 693、`niki.json` 462、`kayla.json` 341、`data/photos.json` 942、`dashbox.json` 382 等）；`.gdc` 156（32 文件）。**安全可写 = 8,693**。
- `run-copy`（`logs\mobhent-run-copy.log`）：`项目 8849 条，已翻译 8693` → 多个 JSON；`已重打包 Mobhent.exe，改了 46 个文本文件`；exit0 总 73.6s，Build 72.0s；**实际 `ValuesChanged=7987`、FilesChanged=46**（比已译文 8,693 少 706 条；如 `data/photos.json` patch 中 942 条而日志写 676 处，见 §4-P2）。副本仅 `Mobhent.exe` 477,664,920 B（原 +126,816 B）+ meta。

### ⑦ The Perfect Pair Shall Rise!（`未玩\The Perfect Pair Shall Rise!\build\THE PERFECT PAIR shall rise.exe`）
- 外层 `The Perfect Pair Shall Rise!\` 仅一个 `build\` 子目录；build 内含 exe、pck、`.x86_64` 71 MB、`settings.json`、`CANT RUN README.txt`、`saves\`。H 库 Title=`build` 是取了 exe 所在目录名；`info`/`extract` 均识别 Godot，ExePath 正确指向 104 MB 主 exe（不是 `.x86_64`）。
- `extract` 9.9s exit0：`pck 来源：THE PERFECT PAIR shall rise.pck，Godot 4.6.0，pck v3；扫了 1143 个二进制资源 + 3 个文本文件，其中 i18n 译文表单独处理（收下 0 条）`；`扫描 1146 个资源（pck 内共 3288 个文件），提取 590 条`。
- 组成：`.res` 190（160 文件）、`.scn` 64（21）、`.gdc` 328（122）、`.tscn` 3（1，`components/test/cave_tile.tscn`，Kind=message 但不在安全集合）、`.json` 5（`data/misc/CREDITS.json` 3 条[2 message+1 other]、`template_save.json` 2 条[2 message]）。**安全可写 = 4**（CREDITS 2 + template_save 2）；582 条在 `.gdc/.scn/.res`，3 条 `.tscn` 也被排除。实际剧情/UI在二进制。
- `run-copy`（`logs\perfectpair-run-copy.log`）：`项目 590 条，已翻译 4` → `CREDITS.json：2 处`、`template_save.json：1 处` → `已重打包 …pck，改了 2 个文本文件`；exit0 总 106.5s，Build 105.6s；`ValuesChanged=3, FilesChanged=2, ChangedPaths=[THE PERFECT PAIR shall rise.pck]`（可写/已填 4，实写 3；`template_save.json` 有 1 条 message 未匹配到原文而静默未写，见 §4-P2）。副本仅 exe 104,578,048 B、pck 734,990,032 B（原 +128 B）、meta；**未复制 `settings.json`/`saves\`/`.x86_64`**（是否运行必需未验证）。判定：安全副本技术上能生成，但仅改 CREDITS/template_save，**对本作正文翻译无实际意义**；未启动。

## 3. 真实启动观察（直接运行隔离副本；真实截图+像素+Windows OCR+WM_CLOSE）

工具：`tools\compat-new-godot\observe.py`（仅操作自启 PID，APPDATA/LOCALAPPDATA/TEMP 全隔离，ImageGrab+PrintWindow 不参与，OCR=`OcrRead.exe`）。每轮原始文件在 `TRIAGE\screenshots\<run>\`：`shot-t*.png`、`shot-t*.ocr-zh-Hans-CN.txt`/`ocr-en-US.txt`、`stdout.txt`、`stderr.txt`、`observe-summary.json`。

### 3.1 GoingFlat 安全副本（`goingflat-run2` 默认 + `goingflat-run3 --language en`）
- 命令参数：`--windowed --resolution 1024x576`（run3 追加 `--language en`）；工作目录=副本目录；appdata 全新隔离。
- `goingflat-run2`：Popen 0.15s；t=8 存活，仅有可见 `Engine` 窗口且 title 为空（未截图）；**t=15 可见 `Engine` title=`Going Flat`，rect=(440,221,1003,1232)=563×1011（竖屏手机比例，非黑屏）**，foreground=True；OCR zh `Going Flat GOING FLAT SiX months. One phone.`，cjk=0。t=25/t=40 同一 563×1011 窗口，像素 meanLuma 16.65/15.56、std 26.78/24.01、nonBlackRatio≈0.32，OCR zh=`Going Flat BEFORE WE START Are YO u 18 or older? Going Flat is a n adult stO ry with explicit content. 0 0 0…`（`shot-t25.png`/`shot-t40.png`），**cjk=0、markerHits 全 false**。
- 关闭：t=40 后 PostMessage WM_CLOSE → **0.5s 内自然 exit0、final alive=false**；无残留进程。stdout：`Godot Engine v4.4.1.stable.official.49a5bc7b6` / `OpenGL API 3.3.0 NVIDIA 539.56 - Compatibility - Using Device: NVIDIA - Tesla P4`；stderr 0 B；隔离 `Godot\app_userdata\Going Flat\logs\godot.log` 仅启动头两行（同 stdout）。
- `goingflat-run3 --language en`：Popen 0.1s；t=10 先出现 1040×615 窗口（title `Going Flat`，OCR 仅 `COINC`，启动 splash/logo 阶段）；t=18/t=28 回到 563×1011 年龄门槛，OCR 仍为英文原文，**cjk=0**；WM_CLOSE 0.5s exit0。
- 第一次尝试 `goingflat-run1`：进程存活 40s 但无可枚举可见窗口（stdout/stderr 0 B；见 §4-P1 冷启动/首次扫描），随后强杀；原始 pristine 副本首启 `goingflat-pristine1`：Popen 自身耗时 36.59s，之后 35s 内未出现可见窗口（stdout 仅 Godot 版本行），被 harness 强杀。说明大 exe 首次出现可见窗口可能远慢于 15s；run2/run3 为同一副本第二次及以后启动。

### 3.2 Mobhent 安全副本（`mobhent-run2`）与 pristine 对照（`mobhent-pristine1`）
- 运行参数 `--windowed --resolution 1024x576`（实际窗口仍为 Godot 默认 1600×900 客户端+边框）。
- `mobhent-pristine1`（把原始 `Mobhent.exe` 477 MB 单独复制到 `TRIAGE\work\mobhent-pristine\`，未动原目录）：**Popen 30.48s**；t=5/10/20/30 存活无可见窗口；t=40 出现 `Engine` title=`Mobhent`，rect=(152,59,1768,998)=**1616×939**，foreground=True；像素 meanLuma=111.41/std=61.56/nonBlackRatio≈0.9837/brightRatio=0.5062/quantColors=513；OCR en=`Mobhent English Руссκ'…This game contains sexual content… I am 18 or older … continue Exit`；stderr=`ERROR: Couldn't open directory at path "user://saves/". at: get_files_at`（pristine 已有，非致命）；WM_CLOSE → **0.75s 自然 exit0**。stdout Godot 4.7.2 stable.official.ed1daf0bf / Vulkan Forward Mobile NVIDIA Tesla P4。
- `mobhent-run1`（旧 run-copy 首启）：Popen 约 35s，之后观察 40s 内无可见窗口，被 harness 强杀（首次新 exe 扫描/加载，不据此判失败）。
- `mobhent-run2`（同一 run-copy 第二次启动）：**Popen 0.08s；t=10 已见 `Engine` title=`Mobhent`，rect=(152,59,1768,998)=1616×939，foreground=True**；t=10/20/30/40/55 画面稳定：meanLuma=111.41/std=61.56/nonBlackRatio≈0.9837/brightRatio=0.5062/quantColors=513→521，OCR 与 pristine 一致（英文年龄门槛页），cjk=1（OCR 把西里尔/符号误计 1，无中文标记）；stderr 同样仅 `user://saves/` 警告；**WM_CLOSE 0.75s 自然 exit0**，无残留。
- 结论：Mobhent 内嵌 4.7.2 pck 重打包副本可正常启动并加载到年龄门槛；门槛文案在 `.gdc`（二进制），安全副本不改，所以仍英文符合预期。**尚未点击进入正文验证 JSON 聊天中文**（未验）。

### 3.3 Byte：旧 run-copy vs 完整目录对照（P0 证据）
- 完整目录对照组：`robocopy "E:\Other\Game\F95Zon\未玩\Byte - Desktop Pet\0.7.0 LIVE" "TRIAGE\work\byte-baseline-full" /E`（60.3s，exit1=robocopy 正常成功码；源只读；复制内容 exe、pck、geqo DLL、data_DesktopPets_windows_x86_64、Mods、Wallpapers、Licenses）。无参数启动 `work\byte-baseline-full\Byte.exe`，APPDATA=`TRIAGE\runtime\byte-baseline1`：
  - Popen 0.11s；t=8 存活无可见窗口；**t=15 出现 `Engine` title=`DesktopPets`，rect=(384,216,1536,864)=1152×648，foreground=True**；像素 meanLuma=64.41/std=66.26/nonBlackRatio=0.9924/brightRatio=0.206/quantColors=437；OCR en=`(1/24) (2/24) (1/24) (1/24) • 4s Tip: Loading Press Tab phone`（加载提示阶段）；
  - **t=25**：同一 1152×648 窗口，像素 meanLuma=189.63/std=75.1/nonBlackRatio=0.9994/brightRatio=0.8284/quantColors=249（亮色主界面出现）；OCR en=`1 1 Game.exe RPG Maker o o The Garden.. RPG Maker Tip: Loading BYTE Press Tab to use phone!`（可见 `BYTE` 与 `Press Tab to use phone!` 提示，说明 .NET/GDExtension 扩展与数据目录正常加载）；
  - stdout=`Godot Engine v4.7.1.stable.mono.official.a13da4feb` / `OpenGL API 3.3.0 NVIDIA 539.56 - Compatibility`；stderr 仅有若干非致命资源警告（如 `invalid UID … using text path instead`），无 `.NET`/GDExtension 致命错误；**WM_CLOSE → 约 3.0s 内自然 exit0、无残留**。证据 `TRIAGE\screenshots\byte-baseline1\`（`shot-t15.png`、`shot-t25.png`、`shot-t25.png.ocr-en-US.txt`、`stdout.txt`、`stderr.txt`、`observe-summary.json`）。
- 旧版 run-copy：`TRIAGE\data\byte\godot-run\25bc010825d5568b62d1dfb67adacddf\` 仅 `Byte.exe`、`Byte.pck`、`gtbox-run-copy.json`；无参数启动（APPDATA=`runtime\byte-runcopy1`，全新隔离）：
  - Popen 1.55s；**t=8/15/25/35 始终为 486×233 的 `#32770` 对话框，title=`.NET assemblies not found`**，rect=(719,450,1205,683)，foreground=True；像素 meanLuma=230.09/std=47.05/nonBlackRatio=1.0/brightRatio=0.9077/quantColors=72（白底错误框），画面无任何游戏内容、无进度；
  - 对话框 OCR（`shot-t35.ocr-en.txt`）：`.NET assernblies not found` / `Unable tc find the NET assemblies directory` / `Make sure the …\godot-run\25bc…\data_DesktopPets_windows_x86_64 directory exists and contains the .NET…`（OCR 把 assemblies 等误字，但语义/路径清楚）；
  - stderr（`screenshots\byte-runcopy1\stderr.txt`）：`ERROR: Condition "!FileAccess::exists(path)" is true. Returning: ERR_FILE_NOT_FOUND at: open_dynamic_library (platform/windows/os_windows.cpp:483)`；`ERROR: GDExtension dynamic library not found: 'res://addons/geqo/geqo.gdextension'.` / `Error loading extension: 'res://addons/geqo/geqo.gdextension'.`；`ERROR: .NET: Assemblies not found at: initialize (modules/mono/mono_gd/gd_mono.cpp:650)`；
  - **WM_CLOSE 发出后等待 4s 仍存活**（错误模态框不响应关闭），harness `taskkill /T /F` 结束（exit1 为强杀，非游戏自然退出）；无残留进程。
- 根因（已证实）：`GodotRunCopy.Build` 第 1–2 步仅复制 exe 与顶层 `*.pck`（以及 meta.Copied 仅列 exe/pck），未复制 Godot Mono/GDExtension 运行所需的旁置目录/DLL；`geqo.windows.template_release.x86_64.dll` 应对应 `res://addons/geqo/geqo.gdextension`，`data_DesktopPets_windows_x86_64\` 是 .NET 程序集目录。完整目录含这些文件故正常。修复建议（供 lead 正在做的修复对照）：复制整个游戏运行时目录（或至少：全部根目录 DLL/非 pck 配置 + `data_*` 运行时目录 + GDExtension 所需文件；排除 saves/用户数据以避免带入旧存档）；写入 meta.Copied 便于审计；用 Byte 做真实回归：重建后确认 geqo DLL 与 data_DesktopPets_windows_x86_64 存在 → 启动应出现 DesktopPets/Byte 画面而非错误框。注意旧 run-copy 的 meta `Copied` 已显示漏项，可在 Build 后增加自检：扫描 RootDir 顶层 `*.dll`/`data_*` 并纳入。

## 4. 发现（缺陷/根因候选/修复建议，按严重度）

### P0 — Byte 安全副本缺旁置 GDExtension DLL 与 .NET 程序集目录，旧 run-copy 实际启动失败
- 证据/根因/建议见 §3.3；实测旧版 1.87.22 `--run-copy` 生成副本必现 `.NET assemblies not found`，完整目录副本正常。影响：Byte 类 Godot Mono/.NET 或带 GDExtension/旁置数据的游戏“生成成功但完全打不开”。修复后需回归 Byte 并能看到 `DesktopPets` 游戏画面；本轮未重测修复版。

### P1（高优先待定位）— GoingFlat 安全副本成功写入 21,357 条 i18n，但真实画面仍显示英文原文
- 事实：run-copy exit0，meta `ValuesChanged=21920, FilesChanged=3, ChangedPaths=[GoingFlat.exe]`；独立二进制检查：原 exe 不含 `汉化测试文本`，副本 exe 含 **21,924** 次；重建后内嵌 PCK（pckOffset=97,528,320, pckSize=585,169,072, trailer 与新 exe 一致）用直接目录解析找到 `i18n/en.json`：offset=567,918,384、size=1,726,981、flags=0，解压/读取后 JSON 合法 21,388 keys，其中 **21,357** 个值以 `【中】汉化测试文本：` 开头（例 `148ff617e8fc` -> `【中】汉化测试文本：Going Flat is an adult story with explic…`）；`tools\compat-new-godot\inspect_i18n.py` 可复跑，输出见 `TRIAGE\logs\`（可运行命令重生成）。
- 但 `goingflat-run2` 默认与 `goingflat-run3 --language en` 的真实启动截图 OCR 在 t15/t25/t40 与 t18/t28 均为：`Going Flat` / `BEFORE WE START` / `Are you 18 or older?` / `Going Flat is an adult story with explicit content.`，cjk=0、无 `汉化`/`测试文本` 标记；窗口正常存活、像素非黑、WM_CLOSE exit0。另历史 `docs\evidence\godot-overlay-proof.txt` 记录 `godotoverlay --build`（`--main-pack`）曾让 `i18n/en.json` 的 13 条就地替换在门槛页出现中文；因此这是 **run-copy 路径 vs overlay 路径/实际加载表** 的差异候选，不是“PCK 没写进去”。
- 根因候选（未最终证实）：① 重建的内嵌 PCK 中 `i18n/en.json` 可被工具读取，但游戏运行时的翻译加载/缓存不读取/回退到这份表（如实际加载另一语言表或编译后的 translation 资源，或启动早期先读默认文本）；② `mergeI18nInPlace` 只改源语言表（en），在中文系统/游戏自动选择的 locale 下实际使用 `zh_CN.json`，尽管 `--language en` 也未变，需进一步核对引擎语言参数/游戏自己的语言选择；③ 与 `--main-pack` 覆盖包加载顺序或 in-place 修改源表对游戏翻译加载有差异。建议：对比 overlay（验证仍生效）与 run-copy 的加载路径；尝试同时生成/修改 `zh_CN.json` 或强制语言/资源加载；增加真实运行副本的“PCK 内含标记→画面/OCR 出现标记”回归；在未定位前，文案“启动运行副本 exe 即可生效”对 GoingFlat 这类 i18n 游戏过于肯定（至少应提示待验证）。本轮未修产品源码。

### P1（体验/性能）— `--run-copy` 生成耗时长（41–162s），首次大 exe 创建/启动可阻塞 30–37s，存在 UI“卡死/打不开”观感风险
- 实测 run-copy 生成耗时（CLI 总耗时/Build）：BDCC 41.3s/35.9s；GoingFlat 62.2s/59.7s；Mobhent 73.6s/72.0s；PerfectPair 106.5s/105.6s；Byte 161.5s/160.2s（测试时机器上其他 agent 并行占资源；仍反映重打包整个大 PCK 的成本，包含仅需写 3–4 条的小收益情况）。CLI 进程工作集曾见 2.6GB。
- 首次启动新复制的大 exe：Python `subprocess.Popen`（Windows CreateProcessW）对 pristine Mobhent 首次返回耗 **30.48s**、pristine GoingFlat 首次 **36.59s**；同一副本后续启动 Popen 0.08–0.15s、画面在 t≈10–15s 出现。疑似 OS Defender 首次扫描/大 exe 冷加载（未证实具体机制）。`GodotRunCopy.Launch` 目前同步调用 `Process.Start`；若 UI 线程直接调用，首次冷启动可能卡主线程。建议：run-copy 构建/启动均放后台线程并显示可取消的进度；首次启动提示“首次可能较慢”，避免用户误判死机；重打包优化（保留未改条目数据/仅重建必要目录/流式复制）。

### P2 / 信息 — 其他可改进点
1. **安全跳过计数与文案**：`ApplyCore` 的 `skippedUnsafeGroups/Segments` 统计所有非 SafeTextExt 的组（包括 `.tscn/.tres`），警告却写“已跳过 N 个二进制资源（.gdc/.scn/.res）”；对 BDCC（42,057 条 .tscn/.tres）措辞会让用户误以为这些文本受二进制保护/未提取，实际它们被提取但不在安全写回集合。建议分 ext 报告：`.gdc/.scn/.res` 与 `.tscn/.tres` 分开计数并说明原因。
2. **已翻译条数与实际写入条数不一致（静默丢译候选）**：Mobhent `已翻译 8693` → `ValuesChanged=7987`（少 706，如 photos.json 942→676、emails 等 46 文件均有现象）；GoingFlat 21924→21920（少 4）；PerfectPair 4→3；BDCC 210→210。`ApplyCore` 非 Preview 时对文本组 `updated.Contains(needle)` 不命中就静默 continue、不告警。建议非 Preview 也累计未匹配数并在结果/日志提示；排查 JSON 序列化转义差异/重复值/Kind=other 等。本轮未改产品，仅记录数据。
3. **agent_feminine `info` 仍报“可提取=True/可回写=True”**：实际 PCK 目录加密，extract 0.5s exit2。提示可在 info 阶段尝试 FindPack/读取头并显示“加密/不可读”，避免用户点提取后才发现；`--run-copy` 也不应尝试。同类历史 Zombie 亦有此现象。
4. **标题取目录名**：Byte Title=`0.7.0 LIVE`、PerfectPair Title=`build`（ExePath/RootDir 正确，非路径错选，可能是 EngineDetector/LibraryOps 标题启发式，由 task-89 处理）。另 `agent_feminine` 目录的工具 exe 未被误选、PerfectPair 的 `.x86_64` 未被误选，ExePath 选择 OK。
5. **多语言包/旁置文件未复制**：PerfectPair 的 `settings.json`、`saves\`、`.x86_64` 与 Byte 的 Mods/Wallpapers 未复制；除 Byte P0 外其它是否运行时必需未验证。建议通用旁置清单覆盖，至少不遗漏 DLL/数据目录。

## 5. 未验证 / 边界（不声称）
- **BDCC、PerfectPair 未实际启动运行副本**；仅完成提取、测试标记、run-copy 生成与静态/二进制核对。BDCC 是否能显示/写入后启动、DonationInfo 中文是否可见均未测；PerfectPair 正文全二进制，安全副本仅改 CREDITS/template_save，无中文画面证据。
- **JustanNPC / agent_feminine 无可用安全副本**：975 条全二进制、加密 PCK 不可提取；未尝试改 `.gdc`/破解加密。它们的原生桥/专用方案未评估。
- **Mobhent 只测到年龄门槛页**，未点击进入正文，因此 JSON 聊天 7,987 处中文标记是否在运行中显示未测（门槛页英文与 pristine 一致是符合预期的）。GoingFlat 也未进入正文/菜单，只验证门槛页英文原文未被 i18n 替换；i18n 运行时不生效的根因未最终定位。
- 按 lead 指示未新启 H `GTBox.exe` 做 GUI「注入运行」矩阵，因此 H 主窗嵌入/回主窗/宿主残留、UI 进度是否卡死均未测；只测了直接运行副本进程与 `WM_CLOSE`。
- Byte 完整目录对照只观察到初始加载/主界面提示，未试 Tab/Mods/桌面宠物实际交互；对修复版（补复制旁置）未重测。PerfectPair `.x86_64` 的角色未确认（可能是 Linux 模板/冗余导出产物）。
- 机器共享负载下计时（首次 Popen 30–37s、run-copy 41–162s）是一次性观测，不是稳定性能门槛；Defender/磁盘争用影响未隔离测量。截图尺寸是整窗含边框的 `GetWindowRect`；GOING FLAT 竖屏 563×1011 是游戏自行选择的窗口形状，不是 H 拉伸，但 H 嵌入时比例适配另需 H GUI 验证。
- 未修改任何产品/UI/共享源码；未 commit/push；未联网；未接真实 Provider；未写 H 真实 library/data。仅新增 `tools\compat-new-godot\` 与本报告；隔离目录 `TRIAGE` 保存证据与副本（约数 GB），可按需清理。

## 6. 证据与工具索引

- 隔离根 `TRIAGE=E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-triage\`：
  - `logs\{slug}-info.log`、`-extract.log`、`-patch.log`、`-run-copy.log`（slug=agent_feminine/bdcc/justannpc/goingflat/byte/mobhent/perfectpair；justannpc 含 `-patch-all.log`）；
  - `logs\originals-before.json`、`header-analysis.json/.txt`、`project-summary.json/.txt`、`kind-stats.json`、`goingflat-runcopy-pck-list.txt`；
  - `screenshots\goingflat-run2\`（成功启动、英文门槛页 `shot-t15/t25/t40.png` + OCR + stdout/stderr + observe-summary）、`goingflat-run3\`（`--language en`）、`goingflat-run1\`/`goingflat-pristine1\`（首次无窗口记录）；
  - `screenshots\mobhent-pristine1\`、`mobhent-run2\`（成功启动、1616×939、英文门槛、关闭 exit0；`shot-t10.png`/`shot-t55.png` + OCR + stdout/stderr）、`mobhent-run1\`（首启无窗口）；
  - `screenshots\byte-baseline1\`（完整目录对照，`shot-t15.png` 加载中 / `shot-t25.png` 正常 BYTE 提示 / OCR / stdout / stderr / summary）；`screenshots\byte-runcopy1\`（旧版失败：`shot-t8/t15/t25/t35.png`、`shot-t35.ocr-en.txt`、`stderr.txt`、`observe-summary.json`）；
  - 各安全副本目录 `data\<slug>\godot-run\<gameId>\`（含 `gtbox-run-copy.json`）；`work\byte-baseline-full\`（整目录对照）、`work\mobhent-pristine\`、`work\goingflat-pristine\`。
- 仓库内工具 `tools\compat-new-godot\`：
  - `analyze_headers.py`：只读解析 exe 尾 trailer/内嵌头/外置 pck 头 + 引擎版本串（不依赖 H 输出）；
  - `summarize_projects.py`、`kind_stats.py`：统计提取/安全文本/二进制/Kind；
  - `patch_safe.py`：只填安全文本+i18n 的确定性测试标记（不联网、不改原件）；
  - `inspect_i18n.py`：只读解析重建后 Going Flat 内嵌 PCK 的 `i18n/en.json` 内容与标记数；
  - `observe.py`：隔离启动样本/副本，记录存活、窗口类/标题/rect、像素统计、OCR 中英、stdout/stderr、WM_CLOSE 关闭与强杀结果；
  - 其余 CLI 日志可直接复跑：`$env:GTBOX_DATA_DIR="TRIAGE\data\<slug>"; & 'H:\Game\Other\GTBox\gtbox-cli.exe' info|extract|godotoverlay ...`。
