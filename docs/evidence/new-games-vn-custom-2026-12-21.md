# 新导入 VN / Kirikiri / Ren'Py / 自定义引擎真机兼容性 Triage（2026-12-21）

> 范围：本轮用户新导入样本的**只读结构查明、GTBox CLI 隔离实测、尽可能的真实启动/嵌入/OCR/关闭验证**。本轮不改产品、不改版本、不 commit/push、不联网、不碰游戏原件与 H 真实数据。
> 接手 `task-88`（前任 `new-vn-custom-triage` 失联，仅留下 `tools/compat-new-vn-custom/_paths.py` 与 `_paths.json.txt`，无实测产物）。
> H 安装版：`H:\Game\Other\GTBox\GTBox.exe`，SHA256 `C1F7AB8FD79CF983AE9ADF43D1445FAABE19C643D1A34BEDC2E33C7A04F64DDF`，ProductVersion `1.87.22+b6991bd6d949c358149ad663421358d80890a123`。真实 H 数据目录未被启动或写入；所有 CLI/真机运行均用独立 `GTBOX_DATA_DIR`、`APPDATA`、`LOCALAPPDATA`、`TEMP`、`USERPROFILE`。

## 0. 结论摘要

| 样本（`E:\Other\Game\F95Zon\...`） | 真实引擎与识别依据 | GTBox `info` | CLI extract（隔离） | 本轮真机结果 | 判定 |
|---|---|---|---|---|---|
| `VN\[VN] BrokenSky-V0.7.1-win` | Ren'Py **8.4.1.25071908+nightly**（`renpy\vc_version.py`、`log.txt`、`gui.init(1920,1080)`） | `renpy` | 29 脚本 **22032** 条（ui 122） | **H 1.87.22 真实注入运行完成**：嵌入成功、Ren'Py 换窗后自动重嵌、关闭无残留；最终标题画面 OCR 未取到（采样撞上启动换窗）。**apply 测试后裸启动 26.9s 无可视窗口、日志停住** | **P0 候选：翻译回写可污染颜色/资源路径导致打不开**；H 嵌入/关闭本身 PASS |
| `VN\[VN] FromWifetoWench-Ch.9.2-pc` | Ren'Py **8.3.4.24120703**；脚本全在 `game\scripts.rpa`（35MB） | `renpy` | 归档内 339 脚本 **74478** 条（ui 98） | **隔离 apply 已证：只写 98 条 UI，对白 74380 条未落盘**；H 1.87.22 启动补丁副本 → **Ren'Py 异常界面：`A translation for "Quit" already exists at game/tl/None/common.rpym:1114`**；**移除 overlay .rpy+.rpyc 的干净副本 H 注入无异常**：正常启动/重嵌/关闭回主窗无残留，但 t+19s 截图仍在 Ren'Py 加载白屏（log 已到 1264×711 重初始化），标题菜单 OCR 未取到 | **P0：overlay 与自带 `tl\None\common.rpym` 重复键导致启动异常**；**P1：归档对白翻译不生效/提示误导**；H 嵌入/关闭本身 PASS |
| `未玩\TheHeroine-0.1.6.5-pc` | Ren'Py **8.5.2.26010301**（`log.txt`、`vc_version.py`） | `renpy` | 本轮只 `info`；前轮已有 1137 条证据（`docs\evidence\other-engines-compat-2026-12-21.md`） | 本轮未重新真机/未重跑 extract | 未验（不重复宣称前轮结果） |
| `VN\[VN] Kagachi-Sama, I Will Comfort You - Remaster\kagachikai.exe` | **Kirikiri 1.3.3.710 / KAG 3.32 stable rev.2**（游戏自身 stdout）；`data/events/voice/patch.xp3`（4302 文件）、`plugin\KAGParser.dll/extrans.dll/menu.dll` 等、`.tpm` | `kirikiri` | 未运行 | **H 1.87.22 真实注入 PASS**：3.44s 内嵌为子窗 `TVPMainWindow`，客户区 1096×822=4:3 在宿主 1264×822 中水平居中（x=412）；关闭 gameGone/hostGone/mainFg=3296ms、无残留；OCR 采到 IPPA 启动标识，菜单/正文尚未出现 | 已验证嵌入/4:3居中/关闭返回；标题菜单/正文 OCR 未及（启动 logo 阶段） |
| `RPG\[RPG.AI汉化] 黄泉归来的索瓦蕾 黄泉下りのソワレ` | **RPG Developer Bakin 2.6.0.5**：启动器 `BAKIN Game Launcher` → `data\bakinplayer.exe` + `bakinengine.dll` + `data.rbpack`（`BKNPAK`，1.945GB） | `generic` | 5 文件 **23857** 条（19953 条已是中文的 `翻译文件.json` + 3628 条运行日志 + 说明） | 未裸启/未 H（未复制到隔离副本） | 不支持：无专用适配器；generic 提取的是日志/现成译文，非实时游戏文本 |
| `未玩\HoleDweller44` | **GameMaker (GEN8)**：`data.win` 头 `FORM…GEN8`，29.66MB | `generic` | 10 个文本文件 **242** 条，全部来自 `modingstarterpack` 模板/说明 | 未裸启/未 H | 不支持：真实对白/UI 在 `data.win`，提取不到 |
| `未玩\wifes_bedroom_v1.5_win` | **GameMaker (GEN8)** `data.win` 23.41MB + 外部明文 `dialogue\*.json`、`language\lang_english.txt` | `generic` | 11 文件 **1483** 条（含 `names.json` 1000 条；2 个 JSON 解析失败） | 未裸启/未 H | 部分纯文本旁路；UI 在 `data.win`，非完整支持 |
| `RPG\[RPG] The Ruins of Mist and a Lone Swordsman` | **WOLF RPG Editor**：`Data\BasicData\*.dat`、`CommonEvent.dat`、`Game.dat`、`*.project`、`DataTL\dump` | `generic`（**漏识别**） | `DataTL\dump\common\*.json` **58600** 条（翻译工作 dump，不是运行数据） | 未裸启/未 H | **P1：WOLF 检测缺口 + 译文改 dump 不生效** |
| `玩一半\Club Bifrost` | 自研 C/C++ + **AHFS** 封包：`archive` 1.633GB / `archive_uncensored` 0.804GB；`Vox.dll` 是音频库；`SYSTEM.INI` 1024×768 | `generic` | 扫描 1 个文本文件，**0 条**，rc=2 | 未复制/未启动 | 不支持：无可提取文本、无适配器 |
| `完结\Millhaven-v0.10.23-windows` | **Nuitka 编译 Python + pygame/pygame_gui/pygame_menu + python313.dll**；`assets` 47089 个 `.enc` 密文 + 71 ogg | `generic` | **747** 条，主要是 `theme.json` 颜色值（`#FFFFFF`/`#00CED1`）与 pygame_gui 自带多语言库 | 只对原目录只读 info/extract；未复制/未启动 | 不支持：generic“可提取”严重失真 |
| `未玩\Netoria Tactics Revolution Femboy Carwyn Patch 2\game.exe` | **SRPG Studio**：`data.dts` 467.76MB、`runtime.rts` 63.65MB、`game.ini` | `srpg` | 未运行 | 未真机 | 未验 |
| `RPG\[RPG.汉化] 鲁克斯利亚遗迹\Game.exe` | **RPG Maker VX Ace**：`Data\*.rvdata2`（Actors/Animations…）、`Game.rvproj2`、`Game.ini` | `vxace` | 未运行 | 未真机 | 未验 |
| `RPG\[RPG] HeNTeRia Chronicles Chap.1\Game.exe` | **RPG Maker VX Ace**：`Game.rgss3a` 26.99MB + 额外资源目录 | `vxace` | 未运行 | 未真机 | 未验 |

> 结论口径：本轮**未发现 Kirikiri / VX Ace / SRPG / TheHeroine 新增 P0**，但这些样本本轮未做真实 H 启动，不能把“未发现”当“通过”。确凿的新 P0/P1 在 Ren'Py 提取/回写与 generic 引擎识别/提取上（见 §1）。

## 1. 缺陷/风险清单（按严重度）

### P0-1（Ren'Py 松散 `.rpy`）：提取把颜色值、图片/音频路径、格式占位符当译文；apply 直接改写脚本，补丁副本无法启动

- **样本**：BrokenSky（原作者目录只读；所有操作仅对隔离副本 `E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\games\brokensky`）。
- **提取证据**（`GTBOX_DATA_DIR=...\vn-custom\data\extract-brokensky`，完整输出 `...\vn-custom\evidence\extract-brokensky.txt`）：
  - `扫描 29 个脚本，提取 22032 条对白/选项`，合并 83 重复；项目内 Kind 分布 `message=21286, choice=624, ui=122`。
  - 22032 条 Original 中：**699 条以图片/音频/字体/视频扩展名结尾；510 条是 `gui/...png` 类资源路径；30 条是 `#rrggbb` 颜色字面量；94 条含 `%s`/`%(...)`/`[prefix_]` 格式占位符**（统计脚本见 `tools\compat-new-vn-custom\_static_renpy.py` 附带分析）。
  - 实际被当译文收集并回写的例子：
    - `gui/slider/horizontal_[prefix_]thumb.png`
    - `gui/slider/vertical_[prefix_]thumb.png`
    - `#78ebff`
    - `l_bust_%s.png`
    - `call_idle.png`
  - UI 回收本身已生效：`Back / History / Skip / Auto / Save / Q.Save / Q.Load / Prefs / Start / Load / Preferences / Quit / About / Help / Return` 等均在项目里，`game/screens.rpy：352 条`(apply 时) 含 UI；说明 1.87.22 的界面 `_()/__()` 修复对 BrokenSky 有效，但**回收边界过宽**。
- **apply 实测**：用脚本给 22032 条全部填 `【GT译】+原文`（模拟任何逐条翻译器；`apply-brokensky.txt`）：
  - `gtbox-cli.exe --cli apply --game <副本> --no-backup` rc=0、2.8s；生成 `game\gtbox_translations.rpy`（122 条 UI，8991 字符）；**直接改写了 27 个 `.rpy` 源文件**（总 22032 处；连 `options.rpy` 以外几乎所有脚本都被改，原 `.rpyc` 数量不变仍 31 个）。
  - 改写后实际内容：`screens.rpy:25: color "【GT译】#78ebff"`、`screens.rpy:70: thumb "【GT译】gui/slider/horizontal_[prefix_]thumb.png"`、`script.rpy:1448` 等对白行被前缀；共 `script.rpy` 4543 处、`screens.rpy` 352 处……
- **裸启动补丁副本**（`bare-launch.ps1 -Key brokensky`，证据 `...\vn-custom\evidence\bare-brokensky\{timeline.txt,game-tail.txt}`，运行日志 `...\evidence\bare-brokensky.log`）：
  - 启动 26.86s 内**没有出现任何 ≥200×100 的可视顶层窗口**（`timeline.txt` 只有 BARE/PID/END/`file log.txt length=201`，零 WIN 记录）；进程仍存活被隔离清理。
  - 副本 `log.txt` 仅 201 字节，停在 `Early init took 180 ms` / `Loading error handling took 182 ms`，未进入 `Initializing gl2 renderer`。
  - 对照：同一台机、同一副本的**未打补丁**版本在 H 1.87.22 下 16:35:22 起进程、约 5.4s 出现 `SDL_app` 窗口并继续初始化（见 §2.1），说明 26.9s 无窗不是样本正常慢启动的时长。
- **根因候选（未改产品，待修复确认）**：`RenpyAdapter` 的松散 `.rpy` 提取把 `image/thumb`、`color`、transform/attribute 等字符串字面量当译文；apply 对松散脚本做逐字符串替换，把译文写进颜色、资源路径、格式占位符/属性片段。真实翻译器会把这些条目替换成中文（即使不丢 `#`/扩展名也会让颜色非法或资源名不存在），导致 Ren'Py 初始化/界面编译异常或挂起。
- **修复建议**：
  1. 提取只保留 say/menu/`_()`/`__()` 屏幕文本及安全标签；对 `color`、`image/thumb/idle/hover` 资源路径、以 `#` 开头的颜色、含 `%s/%()/[prefix_]` 的格式串、纯标识符/属性做硬拒绝（或标 Kind=non_text 永不送翻译/回写）。
  2. 回写不要直接改写原 `.rpy` 中的任意字面量；对松散脚本也优先走 `translate None strings`/安全 AST 级替换，失败时不生成半成品。
  3. 回归门禁：BrokenSky 翻译后必须真机启动到标题并 OCR 出标题/菜单；另外覆盖至少 1 个 Ren'Py 松散源码游戏 + 1 个全归档游戏。
- **状态**：测试副本已用原目录 `robocopy /MIR` 恢复干净（`restore-brokensky.log` rc=3 表示有差异已修正）；原件未改。

### P0-2（Ren'Py 自带 `tl\None\common.rpym`）：GTBox 生成的 `gtbox_translations.rpy` 重复定义已有字符串，Ren'Py 启动即抛异常

- **样本**：FromWifetoWench（Ren'Py 8.3.4）；由 P1-1 的隔离 apply 生成 `game\gtbox_translations.rpy`（98 条 UI）。该游戏原本自带 `game\tl\None\common.rpym`（Ren'Py 常用界面字符串的无译文 “None” 语言文件）。
- **异常**：H 1.87.22 真机注入运行（`run-host-test.ps1 -Key wife2wench`，H 隔离 `data\wife2wench-h18722` 内无项目/无译文，仅副本自带 apply 产物）→ Ren'Py 在加载脚本阶段抛：
  ```
  While running game code:
    File "game/gtbox_translations.rpy", line 35, in script
      old "Quit"
  Exception: A translation for "Quit" already exists at game/tl/None/common.rpym:1114.
  ```
  完整 traceback 见 `...\vn-custom\evidence\wife2wench-P0-traceback.txt` 与 H 日志 `run-wife2wench.log`。`gtbox_translations.rpy` 第 21/23/25/35 行分别是 `old "Start"/"Load"/"Preferences"/"Quit"`；`game\tl\None\common.rpym` 1114 行 (`# renpy/common/00gltest.rpy:215 old "Quit" new "Quit"`) 已在同一 `None` 语言注册过。
- **真机表现**：H 宿主照常嵌入、Ren'Py 弹全屏异常界面（`An exception has occurred. While running game code: Exception: A translation for "Quit" already exists…`），OCR 可识别异常/路径/`Ignore / Open / Copy BBCode / Copy Markdown / Quit` 等按钮；**看不到游戏标题/正文**（P0 打不开）。H 期间 Ren'Py 启动加载窗自换 HWND：`17:12:48 INFO 游戏窗口句柄失效：已重找 HWND=0x150CA0 并重新嵌入 → 已嵌入游戏窗口`（自动重嵌正常）。关闭：`gameGoneMs=3179 / hostGoneMs=3179 / mainForegroundMs=3179 / residualGamePids=[] / mainAfter.visible=True / mainFg=True`（`run-wife2wench-clean.log`，该次是尝试只删 `.rpy` 后复跑，见下）。
- **附加发现（卸载不完整候选）**：首次运行 Ren'Py 已把 `gtbox_translations.rpy` 编成 `game\gtbox_translations.rpyc`（9924 字节）。第二次为取干净基线**只删除副本里的 `game\gtbox_translations.rpy`** 后重跑，Ren'Py 仍加载残留 `game/gtbox_translations.rpyc` 并报完全相同的 “Quit already exists”；但文件头注释声称“删除本文件即可卸载”。因此：`clean` 基线未取得；若官方 `restore` 只删 `.rpy` 而不删 `.rpyc`，卸载同样不完整（需核对 `RenpyTranslationOverlay.Remove`/CLI restore 是否同时清 `.rpyc`）。
- **根因候选**：`RenpyTranslationOverlay.Build/Write` 把全部已译 `Kind=ui` 字符串放进 `translate None strings:`，未扣除游戏已有 `game/tl/None/common.rpym`（及同名 `*.rpyc`）中已经注册的 old 字符串；Ren'Py `add_string_translation` 对同语言重复 `old` 直接 `raise Exception`。本样本的 `common.rpym` 已将 Ren'Py 自带通用串（Quit/Preferences 等）声明在 `None` 语言下。
- **修复建议**：
  1. 生成 overlay 前扫描 `game\tl\<lang>\**\*.rpy|*.rpym`（含 `.rpyc` 可读的）收集已存在 old 字符串，从 `translate None strings` 中剔除重复项（或对已有条目生成差异补丁）；
  2. 或改用游戏未占用的独立语言层/运行时 API 注入，避免与 `None` 冲突；对已存在 `tl\<lang>` 的游戏不要盲目 `translate None strings`；
  3. `Remove`/restore 同时清理 `gtbox_translations.rpy` 与其编译产物 `.rpyc`（及可能残留的 `.rpyc` 缓存），卸载后真机启动验证；
  4. 启动后检测 Ren'Py `traceback.txt`/异常窗口并给用户明确失败提示，而不是停在白底启动窗。
- **状态**：原件未动；测试副本保留 `gtbox_translations.rpyc` 与复现 traceback。该 P0 与 P1-1 同一样本，但是两个独立缺陷（重复 key 崩溃 vs 归档正文未写）。

### P1-1（Ren'Py `.rpa` 归档）：FromWifetoWench 对白全部未写入，CLI 仍 rc=0 并提示“已更新 1 个文件、98 处文本”

- **提取**（`extract-wife2wench.txt`）：`game` 内只有 `scripts.rpa / images.rpa / audio.rpa`、字体与 `tl\None\common.rpym`，无松散 `.rpy/.rpyc`。但提取器成功读归档内 339 个 `.rpy`：**74478 条**（message 73605 / choice 775 / ui 98），合并 32 重复；UI 也回收了 `Start/Load/Preferences/Quit/About/Help/Return/Back/History/Skip/Prefs/Q.Save/Q.Load/Save/Auto`。
- CLI 明确警告：`有 339 个 .rpy 在 .rpa 归档里，已提取可翻译文本；译文不会写回归档（回写会被跳过），请解包后手动替换再打包。`
- **apply 实测**（全部 74478 条填入 `【GT译】+原文`，`apply-wife2wench.txt`）：rc=0、4.6s；**只新增 1 个文件 `game\gtbox_translations.rpy`，只含 98 条 UI（`【GT译】` 计数=98）**；没有删除/改写任何归档或脚本。`scripts.rpa` 原件与副本 SHA256 完全一致：`50ac80d6dfd22e630eaea6d3a14bb4affcecf88519b358d1855105659941a049`（34,959,800 字节）。
- **影响**：剩余 **74380 条对白/选项（99.87%）**的译文不生效；用户看到菜单会变中文、正文仍英文。根因候选：归档内 `.rpy` 走“原样文本提取”，apply 认为归档不可写而全部跳过；overlay 构建只收 UI/字符串类条目，未把归档对白纳入 `translate None strings` 或 `translate` 块。
- **修复建议**：归档内对白的译文写入独立 overlay（`translate None strings` 已验证在 TheHeroine 能翻正文；或生成 `translate <lang>` 块）而不是依赖写回 `.rpa`；若必须回写，先备份再透明解包/替换/重打包。UI 提示不能以 rc=0 + “已更新 1 个文件”掩盖 74380 条被跳过。
- **真机补充（P0-2）**：apply 生成的 overlay 在 H 1.87.22 下启动直接因重复 `Quit` 抛异常（详见 P0-2），未到达正常标题；但“归档未改且 overlay 仅 98 条、74380 条对白仍未写入”是文件级确凿证据。干净基线（移除 `.rpy` 与 `.rpyc`）因时间/桌面协调未重跑。

### P1-2（Ruins of Mist）：WOLF RPG Editor 漏识别为 `generic`，且只提取翻译工作 dump，实际游戏数据未触及

- 引擎依据：`Data\BasicData\CDataBase.dat`(467KB)、`CommonEvent.dat`(4.14MB)、`DataBase.dat`(328KB)、`Game.dat`(29KB)、`*.project`、`Data\` 下 4677 文件/757.6MB（CharaChip/MapChip/BasicData 等 WOLF 目录形态）；根 `DataTL\dump\` 1080 个 JSON/47.8MB；README 是日文 WOLF 游戏发布/更新说明，`patch-config.txt` 指向 `dazed-translations/the-mist-ruins-and-the-lone-swordsman`。
- `EngineDetector.cs:128-130` 仅认根 `Data.wolf` 或根 `BasicData`（或 `Data.wolf` 路径）；本样本是 **`Data\BasicData\*.dat`**（新结构/解包结构），因此落到 generic。建议：增加 `Data\BasicData\*.dat`/`Data\*.dat` 的 WOLF 探测（复用既有 `wolf` 只读 `BinaryTextAdapter`，CanPatch=false）。
- CLI extract：从 `DataTL\dump\common\*.json` 提取 **58600 条**（含日文脚本文本与脚本内注释，如 `○アイテム増減`、`アイテムを増減させます。…`、`Comment`）。但 `DataTL` 是翻译项目 dump，游戏运行读取的是 `Data\*.dat`/其它 Data 资源；generic apply 只会改 dump 文本，游戏画面/对白不会变。属于“看起来提取了两万/五万条、实际不生效”。
- 真实启动/H：未验（未复制副本，桌面占用）。

### P1-3（generic 引擎）：“通用文本 / 可提取=True 可回写=True”在多个样本上严重高估支持度

CLI `info` 对下列引擎均报 `通用文本（generic） 可提取=True 可回写=True`，但隔离实测：

| 样本 | generic 实际提取 | 真实文本位置 | 结论 |
|---|---|---|---|
| HoleDweller44 | **242 条**，仅来自 `CONTROLS CHEATCODE…txt`、`modingstarterpack\*.txt` 模板说明（“How to mod dialogue in”等） | GameMaker `data.win`（29.66MB，无外部脚本） | 提取的是 mod 说明，不是游戏对白/UI；应用译文对游戏无影响 |
| wifes_bedroom | **1483 条**：`dialogue\*.json`（10 个角色/直播文件）+ `language\lang_english.txt` 210 条 + `templates\dialogue.json` 21 + `names.json` 1000；**`dialogue\dialogue_priestess.json`（5 行）与 `dialogue\livestream.json`（8 行）因尾随逗号 JSON 解析失败被跳过** | 部分明文 JSON/语言文件；UI 与大量内容在 `data.win` | 仅覆盖部分外部文本；是否被 GameMaker 运行时读取需真机验证（未验）；库/UI 不能标完整支持 |
| Bakin 黄泉归来的索瓦蕾 | **23857 条**：`data\翻译文件.json` 19953 条（已是中文的 MTool 映射，如 `ボス用_1 フレーム 0 => 头目用_1 帧 0`）+ `data\bakinplayer_log.txt` 3628 条（运行日志）+ 说明/许可 276 条 | `data.rbpack`（1.945GB BKNPAK）内游戏数据；专用运行时 `bakinplayer.exe`/`bakinengine.dll` | 拿日志、手册、现成中文映射当待译文本，噪声明细；对游戏无效 |
| Club Bifrost | 扫描 1 个文本文件，**0 条**，`没有提取到文本：未写入项目文件`，rc=2 | AHFS 封包 `archive`/`archive_uncensored` | 0 提取；info 的 `可提取=True` 不实 |
| Millhaven | **747 条**：`assets\ui\theme.json` 144 + `pygame_gui\data\default_theme.json` 77 + pygame_gui 的多国语言库；样例 Original 是 `#FFFFFF`、`#00CED1` 等颜色值 | 47089 个 `.enc` 密文资源（Nuitka/pygame 编译产物） | 提取的是主题颜色和第三方库翻译；对游戏剧情无效，且有把颜色当译文的风险 |
| Ruins of Mist | 58600 条 dump（见 P1-2） | WOLF `Data\*.dat` | 改动 dump 不生效 |

- **建议**：对没有专用适配器的引擎，`EngineId/EngineName` 与实际 `CanExtract/可注入` 能力分离展示；generic 提取需过滤日志/说明/库/颜色/现成译文（至少对 `.log`、`bakinplayer_log.txt`、颜色值、pygame_gui 第三方目录降权/拒绝）；游戏库不应把 generic 展示为“支持”，已入库的 `ruins` 应改回 `wolf`（只读）；6 个未入 H 库的自定义引擎维持不入库/标不支持更诚实。
### P1-4（wifes_bedroom JSON 容错）：两个明文明文对白文件因尾随逗号解析失败

- `extract-wifes.txt`：`! dialogue/dialogue_priestess.json：The JSON array contains a trailing comma at the end which is not supported in this mode. … LineNumber: 5`；`! dialogue/livestream.json：The JSON object contains a trailing comma at the end… LineNumber: 8`。文件可被允许尾逗号的解析器读取，但 GTBox 默认解析直接跳过整文件。建议启用 `AllowTrailingCommas`/`ReadCommentHandling=Skip` 或预清洗后重试。

### P2（观察项/未定为缺陷）：BrokenSky 在 H 嵌入期间 Ren'Py 自换 HWND（H 已自动恢复）；初始阶段截到加载白屏

- H 日志：`16:35:26 嵌入宽高比：客户区 4.000，窗口 4.000，启动 1.778 → 按原生比例等比`（Ren'Py 启动小窗 1600×400）；`16:35:39 客户区 1.778，窗口 1.726，启动 1.778 → 按设计比例等比处理`；`16:35:41 游戏窗口句柄失效：已重找 HWND=0x830ABE 并重新嵌入 → 已嵌入游戏窗口`。
- Ren'Py 自身 `log.txt`（H 注入那次）：`Screen sizes: virtual=(1920,1080) physical=(1755,1017) drawable=(1755,1017)` → `physical=(1264,316)` → `physical=(1264,711)`；最终 1264×711 = 16:9 正确比例。
- 观测阶段（t≈19s）截图落在旧 HWND 已失效、新 HWND 未出现之间：`03-observed.geometry.json` 中 `liveGamePids=[36404]` 但游戏窗口树只有 IME；截图 `03-observed.png` meanLuma=235.52/std=25.22，OCR 只有 `0 Br0kenSky … 0.00020` 加载小字；未取到最终标题/菜单/正文。**不是 P0 黑屏证据**，H 在 1 秒后重嵌成功；需在干净副本上延长观测（≥25–30s，并等重嵌后）重采最终标题与菜单 OCR。

## 2. Ren'Py 样本详情

### 2.1 BrokenSky-V0.7.1-win

- 结构：`BrokenSky.exe`(285,696) + `BrokenSky.py` + `lib/` + `renpy/` + `game/`；`game` 内 29 个 `.rpy` + 31 个 `.rpyc`（松散源码，可修改），另有 `archive.rpa`、`images/`、Live2D `*.moc3`、字体；`gui.rpy: gui.init(1920,1080)`；`renpy\vc_version.py` 8.4.1.25071908 nightly。
- H 真实注入（`tools\compat-new-vn-custom\run-host-test.ps1 -Key brokensky -WaitSec 34`；证据 `...\vn-custom\evidence\brokensky-h18722\` 含 `result.json/timeline.txt/03-observed.png/03-observed.geometry.json/gtbox-final.log/05-after-close.png`）：
  - 隔离 GTBox 实际进程路径=H 安装 exe 且 SHA256 一致；启动 `GTBOX_DATA_DIR=...\data\brokensky-h18722`、APPDATA/TEMP 全部独立。
  - t+2.2s 主窗现（1280×860 @320,110）；UIA 按钮 `注入运行`=True；t+0.00s 宿主 `GTBox · BrokenSky` 出现；t+0.96s 启动 `BrokenSky.exe`（PID 36404，父=GTBox）；t+0.96s 出现 `GTBox 覆盖层` 小窗；t+5.39s Ren'Py `SDL_app` 窗口 1600×400（启动加载窗，标题 `…\BrokenSky.py`）；t+9.84s 已 reparent 为宿主子窗（`SUB hwnd=0x6408E8 … SDL_app …`）；随后 Ren'Py 自换窗，H 16:35:41 自动重找并重嵌。
  - 关闭：UIA `关闭` → `gameGoneMs=2215`（游戏进程退出）、`hostGoneMs=2990`（宿主消失）、`mainForegroundMs=2215`（主窗回前台）、`residualGamePids=[]`、`mainAfter.visible=True/isForeground=True`、`appAlive=True`；finally 清理本次 GTBox PID 36028。**嵌入/换窗恢复/关闭返回/无残留 PASS**；标题/菜单/快捷栏/正文 OCR 与最终比例画面因采样时点未取到（见 P2）。
- 提取/apply/裸启动：见 P0-1。

### 2.2 FromWifetoWench-Ch.9.2-pc

- 结构：`FromWifetoWench.exe` + `game\{scripts.rpa(34,959,800), images.rpa(552.9MB), audio.rpa(262.7MB), tl\None\common.rpym}`；Ren'Py 8.3.4；无松散脚本。
- 提取 339 归档脚本/74478 条（ui 98）；apply 仅 98 条 UI 落地、对白 74380 条未生效（见 P1-1）。`scripts.rpa` sha256 原件=副本，未改。
- **H 1.87.22 真实注入（补丁副本）**：`run-host-test.ps1 -Key wife2wench`（`run-wife2wench.log`、`evidence\wife2wench-h18722\`）。t+1.57s 启动 `FromWifetoWench.exe`；2.85s Ren'Py 加载小窗 `SDL_app` 1000×250；9.28s 重嵌为宿主子窗；t+18s 时 Ren'Py 自换 HWND（1755×1017）H 在 17:12:48 自动重找重嵌。画面为 Ren'Py 全屏异常界面（`A translation for "Quit" already exists at game/tl/None/common.rpym:1114`），OCR 取到完整异常文字/按钮；关闭 gameGone 3179ms、hostGone 3179ms、主窗回前台 3179ms、`residualGamePids=[]`。详见 P0-2。
- **H/裸启动干净基线（第三次运行，`run-wife2wench-clean2.log`、`evidence\wife2wench-h18722\` 为本次覆盖后的干净结果）**：移除副本 `gtbox_translations.rpy`、`gtbox_translations.rpyc`、`traceback.txt`、`log.txt` 后重跑 `run-host-test.ps1 -Key wife2wench -WaitSec 32 -ObserveAfterHostSec 14`：t+0.95s 起 `FromWifetoWench.exe`（PID 33736），t+0.95s 见加载窗 `SDL_app` 1000×250，t+2.82s 重嵌为子窗（rect=328,140,800,600 / client=1000×250）；H 日志 `嵌入宽高比：客户区 4.000…按原生比例等比` 后 `客户区 1.778，窗口 1.726，启动 1.778 → 按设计比例等比处理`；游戏 `log.txt` 无异常（无 traceback）：`Interface start took 0.77s`、`Initializing gl2 renderer`、`Screen sizes: virtual=(1920,1080) physical=(1755,1017)→(1264,316)→(1264,711)`；由于采样仍在 Ren'Py 换窗/加载期，t+19s 宿主截图 meanLuma=235.45/std=25.45，OCR 仅 `FromWifetoWench … 0 … 50` 加载小字，**标题菜单/正文 OCR 未取到**；关闭 `gameGoneMs=3134/hostGoneMs=3134/mainForegroundMs=3134/residual=[]/mainFg=True`。结论：**干净副本 H 嵌入/换窗恢复/关闭返回/无残留 PASS（与 BrokenSky 同路径）；只是 Ren'Py 启动慢，32s 窗口内未采到标题画面**。

### 2.3 TheHeroine-0.1.6.5-pc（移动后）

- 路径仍在原处 `E:\Other\Game\F95Zon\未玩\TheHeroine-0.1.6.5-pc`；`TheHeroine.exe`(104,448) + `game\archive.rpa` + `game\saves\*.save`（样本自带旧存档） + `log.txt` 显示 Ren'Py 8.5.2.26010301 / The Heroine's Vendetta 0.1.6.5。
- 本轮只做隔离副本 + CLI info=`renpy`；未重跑 extract/apply/H（前轮 1.87.20→修复验证见 `docs\evidence\other-engines-compat-2026-12-21.md` 与 `kiri-aspect-fix-2026-12-21.md` 等，非本轮实测）。样本副本含自带 `saves/`，若后续做 save 相关回归应使用无存档干净副本或清除副本 saves。

## 3. Kirikiri：Kagachi-Sama, I Will Comfort You - Remaster

- 结构（原目录只读 + CLI info `evidence\info-kagachi.txt`）：
  - `kagachikai.exe` 4,679,168 字节；`data.xp3` 370,753,083（`XP3..` 魔数）、`events.xp3` 504,761,307、`voice.xp3` 415,411,103、`patch.xp3` 119,667；配套 `.sig` 212 字节；`kagachikai.tpm` 61,440。
  - `plugin\`：`addFont.dll`、`extrans.dll`、`KAGParser.dll`、`layerExSave.dll`、`menu.dll`、`version.dll`、`wuvorbis.dll`（及 `.sig`）；`Readme.txt`、根 `version.dll`。
  - 引擎判定依据：XP3 封包 + KiriKiri 插件族 + 游戏自身 stdout：`OS : Windows NT 10.0.2141 (Win64)`、`KAG : 3.32 stable rev. 2`、`Kirikiri : 1.3.3.710`，`Total 4302 file(s) found, 4301 file(s) activated`；CLI 返回 `Kirikiri 2 / Z（kirikiri） 可提取=True 可回写=True`，与 H 库一致。
- **H 1.87.22 真实注入（`run-host-test.ps1 -Key kagachi -WaitSec 24 -ObserveAfterHostSec 8`，证据 `...\vn-custom\evidence\kagachi-h18722\` 与 `run-kagachi.log`）**：
  - 主窗/宿主正常出现，UIA `注入运行`=True；t+1.6s 起起 `kagachikai.exe` PID 43028；游戏加载 XP3 4302 文件；t+2.29s 游戏顶层窗 `cls='TVPMainWindow'`（不是 `TTVPWindowForm`）标题 `Kagachi-sama, I Will Comfort You　～An Erotic Story of a Netorare Village～`，初始 rect=317,29,1286,1022 client 1280×960（4:3）。
  - t+3.44s 已被宿主接管为跨进程子窗：`SUB hwnd=0xD0DA8 pid=43028 cls='TVPMainWindow' … top=False depth=2 rect=412,140,1096,822 client=1096×822`；宿主内容区 `SUB Static rect=328,140,1264,822 -> client 1264×822`。子窗在宿主内容区水平居中（左内边距 412-328=84，右内边距 (328+1264)-(412+1096)=84），**1096×822=4:3 等比、无拉伸**。H 日志：`嵌入宽高比：客户区 1.333，窗口 1.258，启动 1.778 → 按原生比例等比`。
  - 观测 t+12.75s：宿主截图 `meanLuma=233.67 std=62.26 darkRatio=0.047 nearWhite=0.7575 colors=77`；OCR 仅启动/厂商 logo 与 IPPA 标识：`Kagachi-Sama / IPPA No. 010136 / …審査済 成人指定 18歳 … 販売・貸出禁止`（`SysTitle.ks : *maker_logo/`，terop_a/b.png）；**尚未进入标题菜单/正文**，故菜单/快捷栏/正文 OCR 未取到（非黑屏）。
  - 关闭：UIA `关闭` → `gameGoneMs=3296 / hostGoneMs=3296 / mainForegroundMs=3296 / residualGamePids=[] / mainAfter.visible=True / mainFg=True / appAlive=True`；finally 清理本次 GTBox PID 37512。**嵌入、4:3 居中比例、关闭返回主窗与无残留 PASS；未发现新 P0**；流程类名 `TVPMainWindow` 已验，launcher/选窗新问题未出现。

## 4. Bakin：黄泉归来的索瓦蕾

- 根 `黄泉下りのソワレ.exe` 575,488 字节；PE 版本资源：`FileVersion=2.6.0.5`、`ProductName=RPG Developer Bakin`、`FileDescription=BAKIN Game Launcher`（启动器，不是游戏运行时本体）。
- `data\`：`bakinplayer.exe` 340,880、`bakinengine.dll` 4,209,040、`data.rbpack` **1,945,490,977** 字节（头 `42 4B 4E 50 41 4B 00` = `BKNPAK`）、`bakinplayer.pak`、`common.dll`、`kmyCore.dll`、`kmyOGL.dll`、`SBControl.dll`、`Microsoft.Web.WebView2.*`、`YamlDotNet.dll`、`翻译文件.json` 4,584,666 字节、`bakinplayer_log.txt` 265,035 字节、`settings.dat`、`en/ lib/ savedata/` 等。**不是 GameMaker**（无 data.win；.NET 启动器 + SmileBoom 运行时）。
- `翻译文件.json` 是单个顶层对象的键值映射（`ConvertFrom-Json` 属性数巨大；脚本/JSON 均可读），样例 `ボス用_1 フレーム 0 => 头目用_1 帧 0`、`From コールドストーン_炎上/3_真実の世界 => From 科尔德斯通_炎上/3_真实的世界`，是 MTool 风格汉化补丁；不属于游戏运行时文本接口。
- `bakinplayer_log.txt` 是原样本真实运行日志：`20:34:19 Find localization: ja / Supported languages: zh / Use fallback language / Applying localization`，含大量 `badpath texture …` 之后 `billboard remove …`、`DELETE m_dynamicsWorld…` 至 20:42:48（约 8.5 分钟游玩历史），说明该游戏在用户环境可运行；不代表 GTBox 可嵌入。
- GTBox：`info` → `generic 可提取=True 可回写=True`；`extract` → 23857 条，其中 19953 条来自已有中文 `翻译文件.json`、3628 条来自运行日志、其余为手册/许可；**没有专用 adapter，也没有从 `data.rbpack` 解出实时剧情**。因此本轮判定“不支持”，未裸启/未 H 注入真机；不能声称 GTBox 能翻译/嵌入 Bakin。

## 5. GameMaker（HoleDweller44 / wifes_bedroom_v1.5_win）

- **HoleDweller44**：`HoleDweller.exe` 8,054,272；`data.win` 29,662,096，头 `46 4F 52 4D … 47 45 4E 38`（`FORM…GEN8`）；`options.ini` 46 字节；`COMBAT MANUAL.png`、`CONTROLS…txt`、`Changelog/Credits`、`modingstarterpack/`（含 `mods/…/dialogue.txt` 等模板）。GameMaker 的剧情/UI 在 `data.win`，不在外部脚本；generic extract 只得到 mod 说明/模板 242 条（`extract-holedweller.txt`），不是实际游戏对白。无真实启动/H 验证。
- **wifes_bedroom_v1.5_win**：`wifes_bedroom.exe` 7,925,760；`data.win` 23,414,370（同 GEN8）；`options.ini` 53；`dialogue\` 10 个 JSON（`dialogue_alien/android/bratty/bunny/clown/priestess/slime/submissive/tomboy/livestream`）+ `names.json` + `templates\` + `language\lang_english.txt`（5226 字节，含 UI 按钮 `NEW LOVER / CUSTOM / Fullscreen / BGM / Volume / …`；另一份 `language` 只有英文）——这些外置文件是可读明文。generic extract 1483 条，`names.json` 1000 条占多数，`dialogues` 真实对语样例 `Greetings, human! I cum in peace!` 等；2 个 JSON 尾逗号解析失败（P1-4）。即使翻译这些 JSON，GameMaker `data.win` 里的 UI/其它文本与注入仍无支持；未做裸启/H 验证（无法确认外置 JSON 改动是否被运行时读取、是否校验）。

## 6. 其它自定义/新引擎

### 6.1 Club Bifrost

- 目录大小 2.46GB/52 文件：`Bifrost.exe` 838,656（PE 内有 `Master of Club Bifrost`、`Bifrost.pdb` 等字符串，无版本资源）；`Vox.dll` 290,816（导出 `VoxLoad/VoxPlay/VoxGetStatus/...` 是 OGG 音频播放库，不是引擎）；`archive` 1,633,173,472、`archive_uncensored` 803,831,248，两者头为 `AHFS`（`41 48 46 53`），随后可读路径 `APPEND/IMG/3PCHAR/3pchar01a.tga`、`APPEND/IMG/CHARACTER/play_01_01g.tga`（自研 AHFS 资源包）；`SYSTEM.INI`：`BASE_WIDTH=1024 / BASE_HEIGHT=768`、`CONFIG.INI WINDOW=1`（4:3 窗口）；`BGM/` 41 个 ogg、`SAVE_STEAM/GLOVAL.dat`、`PATCH/patch001`。
- GTBox：`info` generic；对原目录只读 `extract` → 扫描 1 文本文件、0 条、rc=2（`extract-club.txt`）。无可提取文本/无适配器。未复制/未裸启（2.4GB 且 H 桌面占用）→ 运行/嵌入/比例/关闭未验。

### 6.2 Millhaven-v0.10.23-windows

- 5.45GB/47334 文件；`Millhaven.exe` 79,176,704，版本 `0.10.23.0`、Product `Millhaven`、Company `Sukulent Games`；同目录 `python313.dll`、`pygame/`、`pygame_gui/`、`pygame_menu/`、`cryptography/`、`pydantic_core/`、`numpy*` 等；exe 内检出 `Nuitka` 17 次/`nuitka` 26 次（含 `nuitka.net/info/segfault` 字符串）、`pygame` 3133 次，未检出 PyInstaller 运行标记（`PYZ` 0）→ **Nuitka 编译 Python + pygame**。`assets/` 含 `animations/audio/backgrounds/characters/phone/scenes/ui/` 与 47,089 个 `.enc` 密文（如 `event_placeholder.png.enc` 为随机高熵字节）、71 个 `.ogg`、1 个 `assets\ui\theme.json`。
- GTBox：`info` generic；对原目录只读 extract → 747 条（`assets\ui\theme.json` 144、`pygame_gui\data\default_theme.json` 77、pygame_gui 自带各语言翻译 JSON 约 500+；前三条 Original 为 `#FFFFFF`、`#00CED1`、`#00CED1`），没有任何剧情/UI 主文本（`extract-millhaven.txt`）。未复制/未裸启 → 运行未验；不建议把 generic 当支持。

### 6.3 The Ruins of Mist and a Lone Swordsman

见 P1-2。另：根 `Game.exe` 3,702,784 字节、`Config.exe` 172,032、`GuruguruSMF4.dll` 147,456、`Game.ini`（`Start/SoftModeFlag/WindowModeFlag/SEandBGM/...` WOLF 配置风格）、`GameUpdate.bat/patch.bat` 自动更新脚本、`DataTL\dump`。未复制/未裸启/H → 运行未验。

### 6.4 Netoria Tactics Revolution…（SRPG Studio）

- `game.exe` 1,558,600；`data.dts` 467,760,972、`runtime.rts` 63,646,111、`language.dat` 101,728、`game.ini` 1,524、`system.dat`、`Video\test.mp4`、`Walkthrough.rtf`。CLI info `srpg（SRPG Studio）可提取=True 可回写=True`（`evidence\info-netoria.txt`）。未真机；无新问题证据。

### 6.5 VX Ace：鲁克斯利亚遗迹 / HeNTeRia Chronicles Chap.1

- 鲁克斯利亚遗迹：目录 494.7MB/1965 文件；`Game.exe` 140,800；`Data\*.rvdata2`（Actors 112,610、Animations 240,981、Armors 34,620…）；`Audio/Graphics/Movies/System/Fonts`；`Game.rvproj2` 13 字节；根有 `Save09.rvdata2` 自带存档、`SourceHanSerifCN-Medium.otf`、发布页图片/URL。CLI info `vxace`（`evidence\info-rux.txt`）。
- HeNTeRia Chronicles Chap.1：262.1MB/292 文件；`Game.exe` 140,800；`Game.rgss3a` 26,989,119（归档，非明文 Data）；`Game.ini`、`Audio/Movies/System`、`11000010713a9c4_lunarea's resources/`、`Save Files Update6 20$+/`、攻略 PDF；CLI info `vxace`（`evidence\info-hent.txt`）。
- 均未真机（未复制后裸启/未 H 嵌入）→ 仅识别结果与结构，不报通过。

## 7. 未验清单（如实）

1. BrokenSky 干净副本在 H 1.87.22 下**延长观测后的最终标题/主菜单/快捷栏/正文 OCR 与最终比例画面**（本轮 H 真机只到重嵌后即进入关闭，观测采到启动白屏加载窗）。
2. FromWifetoWench 干净副本的**最终标题菜单/正文 OCR**（第三次干净运行已确认无 traceback、嵌入/重嵌/关闭正常，但 t+19s 截图仍是 Ren'Py 加载白屏；`log.txt` 已到 1264×711）；以及官方 `restore` 是否清 `.rpyc`。
3. TheHeroine 在本轮 1.87.22 的复测（前轮证据不计本轮）。
4. Kagachi 的**标题菜单/快捷栏/正文** OCR（t+12.75s 仍在 maker/logo 启动图）、以及更长时长的比例稳定性/残留；嵌入、4:3 居中、关闭返回已验。
5. Bakin、HoleDweller、wifes_bedroom、Ruins of Mist 的裸启动/窗口/报错截图 OCR/H 注入；Club Bifrost、Millhaven 的裸启动与 H。
6. Netoria(SRPG)、鲁克斯利亚(rux)、HeNTeRia(hent) 的 H 真实启动/嵌入/OCR/关闭返回与比例/残留。
7. FromWifetoWench .rpa 内译文若走运行时 overlay 是否可补全（本轮 apply 文件证据已确凿；未做改产品方案验证）。
8. 所有样本的完整游戏流程（进入正文、存读档、长时间稳定性）均未验。

## 8. 工具、隔离环境与证据索引

- 本轮新增/整理工具（仅本任务作用域）：
  - `tools\compat-new-vn-custom\run-host-test.ps1`：从已验证的 `verify-gui.ps1` 适配的 H 1.87.22 隔离真机脚本（参数化样本、可指定 Observe/Wait；输出窗口几何/进程/截图/OCR/关闭返回证据）。
  - `tools\compat-new-vn-custom\bare-launch.ps1`：不经 GTBox 的隔离裸启动（独立 APPDATA/TEMP、窗口/截图/OCR/OCR 定位点击/exitcode/游戏日志尾部）。
  - `tools\compat-new-vn-custom\_static_renpy.py`、`static-renpy.txt`：Ren'Py 脚本数量/版本/`gui.init` 静态统计。
  - 前任遗留 `_paths.py`、`_paths.json.txt` 原样保留。
- 隔离根目录（scratch，不属于仓库交付）：`E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\`
  - `games\<key>`（BrokenSky/Wife2Wench/Heroine/Kagachi/Bakin/HoleDweller/wifes/Ruins/Netoria/rux/hent 的隔离副本；Club/Millhaven 未复制，仅只读原目录 info/extract）。
  - `data\<key>-h18722`、`home\<key>-h18722`：H 隔离数据/用户目录；`data\info`、`data\extract-*`：CLI 隔离数据。
  - `evidence\`：`info-*.txt`（全部12样本）、`extract-*.txt`、`apply-brokensky.txt`、`apply-wife2wench.txt`、`wife2wench-P0-traceback.txt`、`run-brokensky.log`、`run-kagachi.log`、`run-wife2wench.log`、`run-wife2wench-clean.log`、`run-wife2wench-clean2.log`、`brokensky-h18722\{result.json,timeline.txt,03-observed.png,03-observed.geometry.json,03-observed.zh.ocr.txt,03-observed.en.ocr.txt,05-after-close.png,gtbox-final.log}`、`kagachi-h18722\{result.json,timeline.txt,03-observed.png,03-observed.geometry.json,03-observed.*.ocr.txt,05-after-close.png,gtbox-final.log}`、`wife2wench-h18722\{...同上...}`、`bare-brokensky\{timeline.txt,game-tail.txt}`、`copy-*.log`、`restore-brokensky.log`。
- 复核时间线：BrokenSky 干净 H 16:35:12–16:35:48；Kagachi H 17:08:41–17:09:02；FromWifetoWench H 补丁副本 17:10:22–17:10:54、遗留 `.rpyc` 复跑 17:12:32–17:13:00（均在 new-unity 矩阵空闲窗口 17:07–17:13 内完成，H 单独实例，未并行冲突）。
- 隔离方式复核：`run-host-test.ps1` 记录实际运行 GTBox 路径=H 安装 exe 且 SHA256 一致，`GTBOX_DATA_DIR/APPDATA/TEMP/USERPROFILE` 全在 scratch；未启动过 `H:\Game\Other\GTBox\data` 的真实数据。裸启动副本在独立 APPDATA/TEMP 下运行，仅写副本目录（如 `log.txt`/cache）。
- 未做产品修改、未 commit/push、未联网。
