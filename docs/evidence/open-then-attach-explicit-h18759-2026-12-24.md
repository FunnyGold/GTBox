# Round44 需求②首版独立验证：H1.87.59 显式「附加运行中游戏…」Native Embed/仅接管

## 0. 结论（真实安装H1.87.59全模式通过；未发现产品P0/P1）

- **被测**：H安装版 FileVersion **1.87.59.0**，ProductVersion **1.87.59+d89496c2578fa0d28eb30410481158b63d59c3ec**，mtime 2026-12-24 03:49:52，SHA256 `57D750C4FBFB1F1EC3DC3BC1822CDC498209C8D58B94BCDAA4B6588EA5291E0E`。真实游戏exe直接启动/由H启动；独立GTBOX_DATA_DIR/TEMP/APPDATA外部audit；无副本/无额外备份/未改存档/未写真实库/模板/真实H data/无Steam；不改产品/源。
- **显式附加 WOLF2.23×2 + UTW库洛×2 全部13/13真实checks PASS（4轮共52/52）**：先直接打开真实游戏→H1.87.59点显式`附加运行…`（Aid `AttachRunningButton`）→能力确认原文含**仅接管/不保证运行时译文/取消不杀原游戏**→先点取消（原Game alive顶层、无host、无新Game）→再选确定→**AdoptedExisting同PID/同HWND立即嵌入（无新Game进程）**→悬浮GT/运行按钮含**`断开附加`**且**无`结束游戏`**→对齐1:1→重复点附加**host去重唯一host+Info已切到前台/不会重复附加**→点`断开附加`→**标准MessageBox(#32770/title GTBox)按钮`是(Y)`/`否(N)`**点**是(Y)**→原Game仍alive、恢复独立顶层可见窗口不孤儿、host消失/H回主窗/appAliveTrue/无新Game；测后仅清自有预启动Game/H，最终残0。
- **无运行游戏（NoGame WOLF+UTW）各3/3 PASS**：点附加→`未检测到正在运行的游戏…本次不会自动启动新游戏，也没有改动任何进程…`（仅知道了）→4.5s采样9点全部0进程、无host；关闭残0。
- **不支持引擎（Unsupported MV真实库条目）3/3 PASS**：选中MV条目`[RPG.AI汉化.NTR] 亨特里亚编年史3 v20 part 1 Henteria Chronicles 3`（EngineId mv）→`该引擎当前不支持「附加运行中游戏…」（首版仅支持原生窗口嵌入引擎）…请用「注入运行」…或先写回…`（仅知道了，无确认）→3s采样6点目标`Game`进程均0、无host；未启动任何进程。
- **现有注入运行回归（WOLF+UTW各1轮）4/4 PASS**：无预启动点`注入运行`→正常新起自有Game并嵌入→悬浮含`结束游戏`不含`断开附加`→对齐1:1→关闭宿主正常结束自有Game、gameGone680/2745ms、hostGone865/2926ms、mainForeground774/2832ms、appAliveTrue、残0；未破坏自启动/对齐/关闭。
- 脚本误报已修正并复跑干净：①重复附加只弹**一个**Info（`已有打开的宿主窗口，已切到前台，不会重复附加。`），脚本旧逻辑等两弹窗致第二次check假[FAIL]，已修并WOLF-r1/r2、UTW-r1/r2全部13/13；②Unsupported/NoGame旧`maxCount`用`Measure-Object count`取到PS属性冲突得2（实际counts数组全0），已按字典值重算并重跑，全0全PASS；**均非产品bug**。③断开确认为标准MessageBox `是(Y)/否(N)`（非ThemedDialog），已按lead提醒适配并实际点击`是(Y)`，非只读推断。

## 1. 版本/隔离/脚本

| 项 | 实际值 |
|---|---|
| H | 1.87.59.0 / prod1.87.59+d89496c2578fa0d28eb30410481158b63d59c3ec / SHA57D750C4…1E0E；构建于03:49:52；所有轮次summary.hMeta记录 |
| 游戏 | WOLF：`E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`；UTW：`E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe`；MV样本：`E:\Other\Game\RPG\[RPG.AI汉化.NTR] 亨特里亚编年史3 v20 part 1 Henteria Chronicles 3\Game.exe`（仅条目，不启动）。全部真实exe，无副本/无额外备份/未编辑存档；未启动Steam |
| 独立data/home | 外部 `r44-explicit-attach\work\<tag>\{data,home}`，每轮/每模式fresh，settings ProviderId=echo/不联网/UpdateAutoCheck=false/AutoBackupBeforePatch=false；library单条真实条目（Unsupported用模板库该MV条目复制到独立副本）；work轮末清；各轮真实关闭/测后清自有进程，最终GTBox=0/Game=0/UTW=0 |
| 脚本 | 外部 `r44-explicit-attach\run-explicit-attach-r44.ps1`（最终版PS解析0错；repo副本 `tools\compat-resolution-align\run-explicit-attach-r44.ps1`）；`ROUND44-PLAN.md`；手工依次调用`-Mode Attach -Engine WOLF/UTW -Round n -TestCancel`、`-Mode NoGame -Engine ...`、`-Mode Unsupported -SampleEngine mv`、`-Mode RegressInject -Engine WOLF/UTW`（每模式独立H/短生命周期，避免长链卡顿） |
| 证据（repo） | `tools\compat-open-attach\evidence\library-r44\`（**98文件/575,538B**：Attach-WOLF-r1/r2、Attach-UTW-r1/r2各16文件（summary/events/hostlog/UIAdialog/overlay/host states等）；NoGame-WOLF/UTW各3；Unsupported-mv 3；RegressInject-WOLF/UTW各8；9份console；无work/大图/PNG）；外部 `H:\File\DeepSeek\gtbox-audit-20261224\r44-explicit-attach\`保留完整 |

## 2. 显式附加 4轮核心实测（每轮13项checks全True/completed）

**共同能力确认原文（每轮确认/取消弹窗一致，摘要）**：`检测到正在运行的游戏（将附加第一个候选，其余保持运行）：\n1. PID … · … · 启动于 HH:mm:ss\n\n只会接管现有窗口和悬浮工具栏，不会重写游戏文件；\n如译文尚未写回，运行中的游戏不会因附加而自动出现译文。\n运行时翻译仅在游戏已写回译文 / 已由 GTBox 启动前准备时生效，单纯附加不保证注入译文。\n取消或关闭只解除附加，不结束你已经打开的游戏。\n\n继续附加…？`；按钮`取消`/`确定`。桶校验：onlyTakeover=true / noRuntimeGuarantee=true / noKillOriginal=true（四轮全真）。取消后：原Game alive=True、顶层窗口=1、hostSeen=False、新Game=0（四轮全PASS）。

| 轮次（开始时间） | 预启动真实游戏（直接exe） | 取消/确认→同PID/HWND嵌入 | 对齐1:1 | 重复附加/主机去重 | 断开附加→是(Y)后原游戏/宿主/主窗 |
|---|---|---|---|---|---|
| **Attach-WOLF-r1** 03:56:11–03:56:38 | Game **PID20400** hwnd`0x2B06A4` rect464,219,976×579 client960×540；取消后原PIDalive无host | 点`附加运行…`→确认；确定后 host`0x1106B4` **t+0.426s**出现、嵌入**t+0.444s**，child`0x2B06A4` **pid20400/同原hwnd** rect480,281,960×540；全程仅PID20400无新Game | host**976×578** / area**960×540** / game**960×540** inside/centered/samePx=True | hostsBefore=1→After=1、gamePids=[20400]；Info原文`已有打开的宿主窗口，已切到前台，不会重复附加。`（知道了） | 点悬浮`断开附加`→**标准MessageBox `#32770` rawTitle`GTBox`，按钮`是(Y)`,`否(N)`**，原文`只解除嵌入并关闭宿主，不会结束你已打开的游戏。继续断开附加吗？`→点`是(Y)`成功；**hostGone399ms/mainForeground399ms/visibleRestored188ms**；原Game20400 alive=True、顶层`0x2B06A4` visible=True/topLevel=True/iconic=False/rect[80,80,960,540]；appAliveTrue、无新Game、残0 |
| **Attach-WOLF-r2** 03:55:17–03:55:51 | Game **PID11552** hwnd`0xC01E8` rect464,219,976×579 client960×540；取消后alive无host | host`0xA0914` t+0.167s/嵌入t+0.183s child`0xC01E8` pid11552同原hwnd rect480,281,960×540；仅11552 | 976×578 / 960×540 / 960×540 1:1 True | hosts 1→1、gamePids=[11552]；Info已切前台不重复附加 | hostGone388/mainForeground388/visibleFound186ms；原Game11552 alive、顶层`0xC01E8` visible=True/topLevel=True/iconic=False/rect[80,80,960,540]；残0 |
| **Attach-UTW-r1** 03:56:39–03:57:18 | UTW **PID8552** hwnd`0x190674` rect0,0,1920×1080 client1920×1080；取消后alive无host | host`0x1E09F0` t+0.245s/嵌入t+0.537s child`0x190674` pid8552同原hwnd rect520,248,1536,864（接管时）→对齐后1520×825；仅8552 | host**1536×863**/area**1520×825**/game**1520×825** inside/centered/samePx=True | hosts 1→1、gamePids=[8552]；Info不重复附加 | hostGone243/mainForeground246/visibleFound309ms；原UTW8552 alive、顶层`0x190674` visible/topLevel/iconic=False/rect[80,80,1520,825]；残0 |
| **Attach-UTW-r2** 03:57:19–03:57:57 | UTW **PID1072** hwnd`0x450846` rect0,0,1920×1080 client1920×1080；取消后alive无host | host`0x1C092C` t+0.273s/嵌入t+0.558s child`0x450846` pid1072同原hwnd；仅1072 | host1536×863/area1520×825/game1520×825 1:1 True | hosts 1→1、gamePids=[1072]；Info不重复附加 | hostGone225/mainForeground227/visibleFound298ms；原UTW1072 alive、顶层`0x450846` visible/topLevel/iconic=False/rect[80,80,1520,825]；残0 |

- 每轮Attach 13 checks全True：能力确认文字三桶/确认有确定+取消/取消不杀原游戏无host无新Game/同PID无新Game/同PID同HWND嵌入/overlay可见展开含断开附加且无结束游戏/对齐1:1/重复附加host唯一/去重Info/断开后原Game存活顶层可见不孤儿/断开后host消失主窗前台appAlive/断开确认文案不杀。
- **overlay实际按钮names**（四轮均含）：`GTBOX · 运行覆盖层 | … | 重新嵌入 | 对齐游戏分辨率 | 跟随宿主面板 | 脱离窗口 | 强制重排 | 截图 | 断开附加 | 关闭宿主 | …`；**无`结束游戏`**（attached）；对齐/去重/断开均真实UIA物理点击，不是仅可见断言。
- MessageBox实证：`disconnect.dialogClass="#32770"`, `dialogRawTitle="GTBox"`, `dialogButtons=["是(Y)","否(N)"]`, `dialogAckClicked=True`；点`是(Y)`后原游戏可见顶层rect恢复80,80,native；`iconic=False`、`visible=True`、`topLevel=True`，非隐藏孤儿。
- 四轮cleanup.ownGtbox/ownGame/otherGtbox/otherGame均[]；每轮最后只清理本代理预启动的Game/H，无其它进程误杀。

## 3. 无运行游戏 / 不支持引擎 / 现有注入运行回归

### 3.1 NoGame WOLF & UTW（各1轮，各3/3 checks True/completed）
- 无预启动（before进程0），H独立data点显式`附加运行…`→**Info原文**：`未检测到正在运行的游戏。\n\n请先用 Steam / 启动器 / 双击打开游戏并保持运行，再点「附加运行…」。\n本次不会自动启动新游戏，也没有改动任何进程。\n若游戏确实已打开，可能是当前权限无法枚举进程/窗口。`；仅按钮`知道了`，非确认框。
- 关闭Info后每500ms采样9点（500…4500ms）Game进程数 **全部0**，`maxCount=0`，`hostSeen=False`，无新进程/无host；关闭H后最终0。
- **脚本旧误报说明**：首轮脚本用`Measure-Object count -Maximum`得到maxCount=2而counts明细全0，是PowerShell取到了Count属性而非字典键；已改为读取`.count`并重跑，NoGame WOLF/UTW均3/3 PASS、maxCount=0。非产品启动。

### 3.2 Unsupported MV（选中真实MV库条目，3/3 checks True/completed）
- 隔离副本library复制模板真实MV条目：**Title=`[RPG.AI汉化.NTR] 亨特里亚编年史3 v20 part 1 Henteria Chronicles 3`，EngineId=`mv`，ExePath=`E:\Other\Game\RPG\[RPG.AI汉化.NTR] 亨特里亚编年史3 v20 part 1 Henteria Chronicles 3\Game.exe`**（模板mv首条；未启动该游戏，仅H读条目）。
- 点`附加运行…`→**Info原文**：`该引擎当前不支持「附加运行中游戏…」（首版仅支持原生窗口嵌入引擎）。\n\n请用「注入运行」由 GTBox 内启动，或先写回译文再正常启动。\n普通双击的 Electron 没有调试端口，无法附加；MV/MZ/Twine 内置宿主不附加已打开的 exe。\n\n原因：MV/MZ 用本地静态服务加载`；仅`知道了`按钮，无确定/取消确认框；未出现host。
- 点知道了后每500ms采样6点（500…3000ms）目标`Game`进程（按该MV RootDir过滤）before=0、所有点0、maxCount=0、hostSeen=False；关闭后最终0。**目标进程从未被启动**。
- **脚本旧误报说明**：同NoGame，旧maxCount属性误取2但counts明细全0；修正读取字典键后重跑Unsupported-mv 3/3 PASS/maxCount=0。产品确认无启动。

### 3.3 RegressInject WOLF & UTW（现有`注入运行`回归，各1轮4/4 PASS/completed）
| 引擎 | 自启动/嵌入 | 悬浮按钮 | 对齐 | 关闭宿主回归 |
|---|---|---|---|---|
| WOLF | 无预启动before=0→点注入运行新起**Game PID11704**、host`0x2709C0`、embedded=True | names含`结束游戏`、不含`断开附加`（另有对齐/重排/脱离/重嵌/跟随） | 976×578/area960×540/game960×540 True | 真实WM_CLOSE后 **gameGone680ms/hostGone865ms/mainForeground774ms**、appAliveTrue、自有Game结束残0 |
| UTW | before=0→新起**UTW PID11760**、host`0xF0664`、embedded=True | names含`结束游戏`、不含`断开附加` | 1536×863/area1520×825/game1520×825 True | **gameGone2745ms/hostGone2926ms/mainForeground2832ms**、appAliveTrue、残0 |

- 证明显式附加/AdoptedExisting改动未破坏普通自启动注入、对齐、正常结束自有游戏与回主窗；正常模式`结束游戏`保留，附加模式正确切换`断开附加`。

## 4. 未验/限制（如实）

- 首版仅验证 **Native Embed**；**MZ/Twine/Electron未另行逐个真机验证**（只验证MV不支持提示与无启动；源码提示三者同一不支持入口）；未验证多候选选择（每轮只有1个候选，确认原文显示候选1/其余保持运行）；未验证附加工序失败/竞态（候选启动后窗口失效、附加超时、重复候选多PID、游戏在确认前退出）；未验证从主窗`更多操作`菜单（实际按钮直接可见`AttachRunningButton`，脚本直接命中）；未验证断开MessageBox点`否(N)`/Esc（只点`是(Y)`成功）；未验证按主窗关闭/普通宿主关闭在attached下的外部行为（本轮测试聚焦显式`断开附加`与关闭宿主不杀）；未验证跨多个不同游戏同时host去重/已有host激活前台可见（只测同游戏重复附加host唯一+Info）；未验证运行时译文是否生效/写回（首版adoptOnly不Prep不写回，确认文案已声明不保证；本代理未以注入译文为验收）；未测非100% DPI/多显示器/冷启动/游戏内交互/存档修改；无人工目视（结论来自真实UIA/窗口/进程/日志/状态）；无产品代码改动。
- 真实轮次：Attach WOLF2+UTW2；NoGame WOLF/UTW各1；Unsupported MV1；RegressInject WOLF/UTW各1。WOLF/UTW均warm（真实缓存），每次启动前空档/结束残0；期间H1.87.59安装前后与chona/lead构建窗口已按空档执行，未修改其文件。

## 5. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\open-then-attach-explicit-h18759-2026-12-24.md`；外部audit同副本 `...\r44-explicit-attach\open-then-attach-explicit-h18759-2026-12-24.md` |
| 轻量证据（repo，98文件/575,538B） | `tools\compat-open-attach\evidence\library-r44\`：`Attach-WOLF-r1/`,`Attach-WOLF-r2/`,`Attach-UTW-r1/`,`Attach-UTW-r2/`（各16文件：`summary.json`, `events.log`, `themed-*.json`确认/提示原文, `overlay-uia-open.json`, `state-pre/aligned.json`, `hostlog-*`）；`NoGame-WOLF/UTW`（summary/events/log）；`Unsupported-mv`（summary/events/log）；`RegressInject-WOLF/UTW`；根`run-*-console.txt`9份。**无work/大图** |
| 外部审计根 | `H:\File\DeepSeek\gtbox-audit-20261224\r44-explicit-attach\`：`run-explicit-attach-r44.ps1`, `ROUND44-PLAN.md`, `evidence\...`, `run-*-console.txt`（完整）；work轮末清 |
| 脚本（repo副本） | `tools\compat-resolution-align\run-explicit-attach-r44.ps1`、`ROUND44-PLAN.md`（外部最终版同；依赖`H:\File\DeepSeek\gtbox-audit-20261224\r42-follow-persist\v2-helpers.ps1`外部文件——如repo复跑需同时保留该helper或改路径） |
| 相关前序证据 | `docs\evidence\open-then-attach-baseline-h18757-2026-12-24.md`（H1.87.57隐式注入接管WOLF/UTW基线）；`docs\evidence\repeat-tests-r43-2026-12-24.md`（H1.87.58重复对齐/预启动/WOLF新data二遍）；`docs\evidence\resolution-align-follow-persist-library-2026-12-24.md`（R42持久化自动对齐第一遍） |
| H版本 | FileVersion1.87.59.0；ProductVersion1.87.59+d89496c2578fa0d28eb30410481158b63d59c3ec；SHA25657D750C4FBFB1F1EC3DC3BC1822CDC498209C8D58B94BCDAA4B6588EA5291E0E；mtime2026-12-24 03:49:52 |
