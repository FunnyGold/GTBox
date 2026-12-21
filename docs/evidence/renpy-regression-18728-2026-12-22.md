# Ren'Py screen/input 新改动回归（H 1.87.28）：BrokenSky / TheHeroine / Wife

> 状态：**回归通过，不改产品代码**。本轮先调用 ponytail（优先验证、不改代码），实际只读/复测，未发现新 `ScreenTextLine`/`_gtbox_rt_translations`/`Text.__init__`/`input_prompt` 字体对旧游戏造成回归。BrokenSky、TheHeroine 用**已安装 H 1.87.28** 真机注入通过；Wife 因 H GUI 被其它 agent 占用改用**最新 HEAD 38cf2a3 隔离 Debug 宿主**复验通过（明确非 H 安装版）。只新增 Debug 验收脚本一份与本报告；未改任何 `Renpy*.cs`、`SelfTest*.cs`、其它引擎/版本文件；未 commit/push/Release/签名；未联网/未接真实 Provider/未改原件/H 真实数据。测试均为隔离副本/独立 data/APPDATA/TEMP。

## 1. 环境与构建
- 工作树 HEAD `38cf2a3`（1.87.28 交付收尾，clean 起点；本轮未改产品代码）。
- H 安装版：`H:\Game\Other\GTBox\GTBox.exe` ProductVersion **`1.87.28+c29058252e3548ef65d8be89671ed64e8eaf56af`**，SHA256 `517C7BB23595121E41013685FE26DC6D920FDD09AACA4658D617BFD0C482DAFA`。BrokenSky/TheHeroine 的 host `result.json` 中 `runtimeProcess.path=H:\Game\Other\GTBox\GTBox.exe`、`runtimeProcess.sha256` 与上一致、`hBefore.productVersion=1.87.28+c290582…`。
- 隔离 Debug（仅 Wife）：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug -p:ArtifactsPath=fix\artifacts6 --disable-build-servers` 0 错误；`fix\artifacts6\bin\GTBox.App\debug\GTBox.exe` SHA256 `AE5F2852523B784DC0F06297FD4BC80161DB7D6F7805F2C56CDD2E838C285F19`，由 `tools\compat-renpy-verify\host-run-debug6.ps1`（复制 host-run.ps1，仅改 hExe 为该 Debug exe、隔离目录 `*-body6-dbg`、guard 只比较同 exe）启动；`result.json` runtime path/sha 对应。**不冒充 H 安装版真机**。
- H CLI `H:\Game\Other\GTBox\gtbox-cli.exe` 1.87.28 用于 extract/apply/renpyoverlay --remove。

## 2. TheHeroine 回归（H 1.87.28 真机）✅
### 2.1 副本/提取/apply
- `vn-custom\games\heroine\game\archive.rpa` 仍是上轮发现的尾部清零损坏副本（不使用）；按上轮做法从原件 `E:\Other\Game\F95Zon\未玩\TheHeroine-0.1.6.5-pc` 只读 robocopy /MIR 到 `fix\games\heroine`，并删副本 `game\saves`。原件/干净副本 `archive.rpa` SHA256 `7522699026C0F5387601DEEA65A07431096244C05A03171E4C54BCEC5A267F0C`（见 `body6-verify\heroine-before.sha256`）。
- H1.87.28 CLI extract rc=0：**1261 条**（message=1135 / ui=126），与 1.87.25 完全相同；**runtime=0**（该游戏 rpyc-only，无新增 ScreenTextLine/input 误报）。日志 `fix\evidence\body6-verify\extract-heroine.txt`。
- 测试译文：非 UI `【实测】`+原中文，UI `【实测】`+原文 → apply rc=0：对白/选项 **1135**、界面字符串 **112**（跳过自带 tl 14 条）；`gtbox_translations.rpy` **193,300 字节**（无 runtime 字典、仍含原 say filter + FontGroup 字体回退）+ `gtbox_cjk_font.ttf` 9,753,388 字节。日志 `body6-verify\apply-heroine.txt`。
### 2.2 H 1.87.28 真实注入 OCR（`fix\evidence\body-heroine-driver\`、`fix\evidence\heroine-body-h\`）
- `runtime=H:\Game\Other\GTBox\GTBox.exe sha=517C7BB…C482DAFA status=observed hostVer=1.87.28+c290582…`。
- 标题/主菜单（帧 `006-heroine-game.png`，05:01:19）：OCR `（实氵贝 开始游戏 （实氵贝 读取游戏 （实氵贝 画廊 （实氵贝 设置 （实氵贝 关于 （实氵贝 帮助 退出 SUBSCRIBESTAR … itch.io Discord … The Hel…`；真实鼠标点击「开始游戏」（box(57,227,158,20) → screen(464,432)）。
- 正文首屏（帧 `007-heroine-game.png`，05:01:23）：OCR `（实〗苏二 智慧:0 口才:0 魅力:0 盗才:0 专精 无 GT 〔整理行〕 （实测〗雨点落在青石街面上，发出了清脆悦耳的声响 〔实〕回退 〔沉]历史 〔沉]自动 〔沉〕保存 〔沉]快存 〔实〕快读`。属性栏/正文/快捷栏全部带标记且**原中文字形正常无方框**。
- **H 宿主最终 observed**（`heroine-body-h\03-observed.png`、`03-observed.zh.ocr.txt`）：`（实测〗岁月荏苒，流年在指尖匆匆滑落。` + 快捷栏 `〔实到〕回退 … 保存 … 快存` + 属性栏 `（实〗苏二 智慧：0 口才：0 魅力：0 盗才：0 专精 无`。原 `SourceHanSansLite.ttf` 未被修改；新 FontGroup 不破坏原中文。
- 无 `traceback.txt`/`errors.txt`（`games\heroine` 递归查找为空）；`log.txt` 正常 gl2/resize。关闭：`gameGoneMs=2934`、`residualGameProcesses=0`、`returnedToMain=True`、`foregroundAfter=GTBox`。

## 3. BrokenSky 回归（H 1.87.28 真机）✅
### 3.1 副本/提取/apply
- 从 `vn-custom\games\brokensky` robocopy /MIR 重置 `fix\games\brokensky`（无 gtbox）→ 新数据 `fix\data\body6-brokensky`。
- H1.87.28 CLI extract rc=0：**21841 条**：message 20709 / choice 755 / ui 121 / **runtime 256**（新增 ScreenTextLine 抓到 BrokenSky 自定义 screen 的显示文本，如角色属性面板 `{size=*0.7}Strength: [strength]\nDexterity: ...`、`Name: Oliver...` 等；无 `= / ==` 调试噪声 0、纯路径/扩展名噪声 0）。对照 1.87.25 为 21585（+256 runtime）；原有 say/菜单/UI 条数完全不变。日志 `body6-verify\extract-brokensky.txt`。
- 填测试译文：非 UI 全部 `【实测】`+原文（保留 `{size=*0.7}`/`{color}`/换行/`[var]` 占位）；UI 前缀 `【实测】`，`Start`→`【实测】开始游戏`。apply rc=0：对白/选项 **15498**、界面字符串 **113**、**屏幕常量 255 条（运行时，256 提取中 1 条原文重复去重）**；`gtbox_translations.rpy` **3,209,861 字节**（含原 say filter + FontGroup + 新 `_gtbox_rt_translations`/Text/input 钩子）+ `gtbox_cjk_font.ttf` 9,753,388 字节。日志 `body6-verify\apply-brokensky.txt`。
### 3.2 H 1.87.28 真机注入 OCR（`fix\evidence\body-brokensky-driver\`、`fix\evidence\brokensky-body-h\`）
- `runtime=H:\Game\Other\GTBox\GTBox.exe sha=517C7BB…C482DAFA status=observed hostVer=1.87.28+c290582…`。
- NOTICE/Intro（中文前缀正常、无方框）：帧 `006-bs-game.png` `（头测〗If you are currently trying to play this game in a browser…`；`007-bs-game.png` `（头测〗While the game will not be unplayable, I recommend…`；`008-bs-game.png` `实测〗Hi! My name is Lilly…`；`009-bs-game.png` `实测〗All events, characters and places…`；`010/012/013-bs-game.png` `（实测〗In addition…` 等。OCR 把“实测”艺术字读成“头测/实测”是字形识别噪声，前缀中文可见非方框。
- 年龄确认真实点击（05:04:02.728 / 05:04:13.592 日志 `判定：年龄确认选项 → 点选第一项`）→ 通过；05:04:31.358 `判定：主菜单标题画面（titleOnly=True）→ 开始悬停扫描 Start 热区`；05:04:51.191 `HOVER hit rel=(0.29,0.47) screen=(695,529) diff=74.53` → 真实点击 Start；05:04:55.284 `悬停点击 Start 成功`。
- **Start 后正常带角色名 say**：帧 `021-bs-game.png`（05:04:57）：`Wistala 〖实测〗Hi! I'm Wistala, your game dev and one of the characters featured in Broken Sky. Before we get started I wanted to go over a couple of things with you!`；`022-bs-game.png`（05:05:00）：`Wistala 〖实测〗This is a very early version of the game with many incomplete features, potential grammatical erros and bugs. Just like that one!`；`023/024…` 后续 `Wistala 〖实测〗All of the current music…` / `You should take the time now to open the preferences menu…`。
- **H 宿主最终 observed**（`brokensky-body-h\03-observed.png`、`.zh.ocr.txt`）：`Wistala 〖实测〗My personal recommendation is to leave them turned on as almost all content is avoidable through your actions, but if you'd like certain content to not even be mentioned then turn them off!`（BOX 三行 y=648/674/699，中文前缀与英文都清晰）。新 runtime 字典（255 条）不干扰 say filter/旧 UI/字体回退；正常 say 仍带中文前缀无方框。
- 无 `traceback.txt`/`errors.txt`；H 关闭 `gameGoneMs=3057`、`residualGameProcesses=0`、`returnedToMain=True`、`fg=GTBox`。驱动在宿主已关闭后 `Get-Process … Sort StartTime` 遇到已退出进程记了一条驱动侧异常（`05:06:08 Exception getting "StartTime"`），发生在 H observed 完成/宿主关闭之后，非游戏/产品异常；证据帧与 observed 均完整。
- 说明：BrokenSky 256 条 runtime 主要是后期属性/资料面板，UI 主菜单/标题/正文早期仍由原 say/字符串路径显示；本轮验证新钩子不破坏这些路径，未逐个打开后期资料面板做 OCR（边界见 §6）。

## 4. Wife 复验（最新 HEAD 38cf2a3 隔离 Debug 宿主；H 1.87.28 GUI 被并发占用）
- 05:07:32 起 H 安装版 GUI 被其它 agent 的 `GTBox.exe`(PID 39992) 占用，未强行结束/串扰；按 task 允许用最新 HEAD 隔离构建 `artifacts6` Debug 宿主，结果明确标注**非 H 安装版真机**。
- 副本从 `vn-custom\games\wife2wench` 干净重置，复用上轮带纯中文测试译文的 `data\body5-wife2wench`，H1.87.28 CLI apply rc=0：对白/选项 62570、UI 86、屏幕/输入常量 165；overlay 8,472,931 字节 + 字体 9,753,388 字节（`body6-verify\apply-wife-wife5data.txt`）。
- Debug 宿主 `runtime=…artifacts6\bin\GTBox.App\debug\GTBox.exe sha=AE5F285…C285F19 status=observed gameGoneMs=3070 residual=0 returnedToMain=True`。
- **主菜单 Chapter 9.2 Beta 中文前缀**：帧 `010-wife-game.png`（05:10:39）OCR `...PATREON patreon.com/FromWifeToWench 〖实测〗ChaptCl' 9·CBct ...`（原文 `text "Chapter 9.2 Beta"`，显式字体 blackchancery；中文前缀可读，非方框）。
- **名称屏中文提示**：帧 `030/031-wife-game.png`（05:11:??）与 **Debug 宿主 observed** `wife2wench-body6-dbg\03-observed.png`、`03-observed.zh.ocr.txt`：`〖实测〗请输入那位闻名遐迩的翡翠少女（也就是你的妻子）的名` + `Cassandra`（BOX y=664/719；整屏中文无方框）。
- **正常 say 仍中文**：05:11:12 `判定：正文画面已出现带「实测」的中文 OCR…：〖实测〗三名冒险者穿过茂密的森林时隐约可以听到他们热烈的交谈声…`；后续 `〖实测〗你认真的吗？！翡翠少女居然离开了冒险者之路？！` 等；`body-wife2wench-driver\timeline.txt`。
- 无 `traceback.txt`/`errors.txt`；`feishu` 无；`game\saves` 仅隔离副本。Debug 宿主与 H 共用同 Ren'Py 8.3.4 与同一 overlay 生成器，但仍建议 lead 在 H1.87.28 安装版空闲时抽验 Wife 一次。

## 5. 卸载清理与原文件哈希 ✅
- 三游戏 `gtbox-cli.exe --cli renpyoverlay --game <隔离副本> --remove` 均 rc=0：删除前各有 `gtbox_translations.rpy`、`gtbox_translations.rpyc`、`gtbox_cjk_font.ttf`；删除后 `gtbox*` 文件数均 **0**；输出 `✓ 已删除 gtbox_translations.rpy、gtbox_translations.rpyc、gtbox_cjk_font.ttf`（`body6-verify\remove-{brokensky,heroine,wife2wench}.txt`）。
- **BrokenSky**：`game\*.rpy` 29 个（apply 前记录 in `brokensky-before.sha256`）与 remove 后 29 个逐个 SHA256 一致，`Compare-Object` 差异 **0**（`brokensky-after.sha256`）。
- **TheHeroine**：`archive.rpa`=`75226990…A267F0C`、`SourceHanSansLite.ttf`=`B2AAF73B…591B2A7`、`script_version.txt`=`EA78A2DB…F964186`、`TheHeroine.exe`=`D028AF14…F964186`；before/after（extract/apply/H运行/remove 后）`Compare-Object` 差异 **0**（`heroine-before.sha256`、`heroine-after.sha256`）。原中文字体未被覆盖。
- **Wife**：`scripts.rpa` 隔离副本与干净源 SHA256 均 `50AC80D6DFD22E630EAEA6D3A14BB4AFFCECF88519B358D1855105659941A049` 一致；兼容原 rpa 只读。

## 6. selftest（最新 HEAD 隔离构建）
- `artifacts6` 为最新 HEAD `38cf2a3` 当前工作树隔离构建（含本任务前已有代码；本轮未改产品文件）0 错误。
- 构建输出临时复制到仓库内 `tools\compat-renpy-verify\selftest-run\` 定位 `tests\fixtures`（运行后已删除），`GTBOX_DATA_DIR=fix\data\body6-selftest`，工作目录仓库根执行 `GTBox.exe --selftest`：**退出码 0，通过 1450 / 1450 ✔ 全部通过**，65.1s，无 `[FAIL]`；日志 `fix\evidence\body6-verify\selftest-full.log`。
- 注：lead 消息集成基线 1452/1452；本任务隔离构建工作树实际计数为 **1450/1450 全通过**（可能因构建时其它 agent 并行改动测试注册数；照实记录，不伪造 1452）。新增的 2 条 `Ren'Py screen/input` 断言 PASS（`runtime=Enabled! | Enter your name:`、`say=1 strings=0 runtime=2`）；原有 Ren'Py 归档/回写/新过滤等全部 PASS。

## 7. 本轮改动与未验边界
- 代码改动：**无产品代码改动**；`src\GTBox.Core\Engines\RenpyAdapter.cs` / `RenpyTranslationOverlay.cs` / `SelfTest.cs` 未动（HEAD clean 起点；本轮只验证）。仅新增 `tools\compat-renpy-verify\host-run-debug6.ps1`（最新 HEAD Debug 宿主隔离验收脚本）与本报告。`drive-game.ps1` 本轮未改（沿用上轮 `-HostExePath`）。
- 新 runtime 钩子的边界（上轮报告已列，本轮回归未变）：Wife `disclaimer1..6` 纯 PNG 烤字仍不可文本翻；BrokenSky 主菜单 imagebutton/hover 图仍纯图；动态拼接/f-string/变量值未提取；BrokenSky 256 条新 runtime 静态字面量已提取并写入 overlay，但本轮只验证其不破坏启动/say/UI/字体与卸载，未逐个打开 256 条对应的后期属性面板 OCR（早期主菜单/正文不依赖它们）。
- Wife 只用隔离 Debug 宿主（最新 HEAD）复验，未占 H1.87.28 安装版；其余两游戏均 H1.87.28 安装版真机。

## 8. 证据路径（仓库外根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\`）
- `evidence\body6-verify\{extract-brokensky,extract-heroine,apply-brokensky,apply-heroine,apply-wife-wife5data,remove-brokensky,remove-heroine,remove-wife2wench}.txt`、`brokensky-{before,after}.sha256`、`heroine-{before,after}.sha256`、`selftest-full.log`
- `evidence\body-heroine-driver\{timeline.txt,006-heroine-game.png,007-heroine-game.png,…}`、`heroine-body-h\{03-observed.png,03-observed.zh.ocr.txt,result.json,timeline.txt,gtbox-*.log}`、`body6-heroine-{hostrun,driver}-console.log`
- `evidence\body-brokensky-driver\{timeline.txt,006..013-bs-game.png,021/022-bs-game.png,…}`、`brokensky-body-h\{03-observed.png,03-observed.zh.ocr.txt,result.json,timeline.txt,gtbox-*.log}`、`body6-brokensky-{hostrun,driver}-console.log`
- `evidence\body-wife2wench-driver\{timeline.txt,010-wife-game.png,030/031-wife-game.png,…}`、`wife2wench-body6-dbg\{03-observed.png,03-observed.zh.ocr.txt,result.json,timeline.txt,gtbox-*.log}`、`body6-wife-dbg-{hostrun,driver}-console.log`
- 上轮证据备份：`*-prev`（`brokensky-body-h-prev`、`body-brokensky-driver-prev`、`heroine-body-h-prev`、`body-heroine-driver-prev`、`wife2wench-body5-dbg-prev`、`body-wife2wench-driver-prev`）。
- 构建/隔离数据：`fix\artifacts6\`、`fix\data\body6-{brokensky,heroine,selftest}`、`fix\data\body5-wife2wench`（Wife 测试译文项目）、`fix\games\{brokensky,heroine,wife2wench}`（已卸载 gtbox 文件）。
