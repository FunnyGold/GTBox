# Round104 H1.87.72 Sunmeadow 全量DeepSeek(15689/15689)验收：真实app.asar JSON写回生效（标题/农场等JSON消息中文，JS硬编码仍英文）；H注入运行把多数JS UI文案运行时译中文（hits66/dict4136，但Run/Talk / Confirm项目有译文却DOM仍英文=部分未替换）；H1.87.72导出汉化补丁默认名保存真实游戏RootDir成功376,583B

## 0. 结论摘要（三部分均真实证据；不改源码/未commit/push/Release；当前GTBox=0/Sunmeadow=0）

- 被测H1.87.72：FileVersion1.87.72.0 / Product **1.87.72+8888ddc1d797918858e924f8cda4317f1bc1ffad** / SHA256 `05E789E1617CEEE6D901B68E2991325FF32FAA7AEDC2262C1FD9103DEFAA1370`；真实安装H+真实已写回Sunmeadow；audit独立GTBOX data=`r104-sunmeadow-full\data`（含project15689/15689已译0失败；缺library，已从H真实library只读复制过滤为仅Sunmeadow真实条目`b07ed42e…`写入audit data；未用H真实data/APPDATA）；APPDATA/HOME/TEMP audit隔离；未改H真实data/project/产品。
- **1）直接启动真实游戏（无H/无注入）：app.asar JSON写回已生效，但只覆盖JSON消息，JS硬编码仍英文（如实）**
  - 清理继承ELECTRON_RUN_AS_NODE（`envRUNASNODE=[]`）；隔离APPDATA=`r104...\work\direct-gf-env`+`--remote-debugging-port=9444 --user-data-dir=audit direct-userdata`；PID20052→window hwnd0x580DFC title`Sunmeadow Ranch` at308ms。
  - CDP实际DOM（只读）：
    - 加载期 t≈2.7s: title **`暖阳草甸牧场`**；body=`暖阳草甸牧场\nRaising the land\n17:12\nGolden Hour\nCONTROLS\nWASD Move Shift Run Space Talk / Confirm F Enter Choose an answer Q E Rotate camera Z X Zoom (or wheel) N Tab World map T Time of day R Weather P Photo mode M Music Debug panel H Hide controls`（chineseCount6；JSON标题已是中文，JS文案仍英文）。
    - 最终title屏 t≈14.1s: `暖阳草甸牧场\nReady\n暖阳草甸牧场\n你的农场\n08:00\nMorning\nN\nA GAME BY CHUNCHUNMARU DEV · v0.38.2\nSUNMEADOW RANCH\nThank you for playing!\nSunmeadow Ranch is made by a solo developer. Every update…\nFollow the development on Patreon…\nSupport on Patreon\nContinue\nwww.patreon.com/c/ChunchunmaruDev`（**chineseCount16，hasFarm=true，hasContinue=false，hasEnglishSunmeadow=true**）→JSON里的标题`暖阳草甸牧场`、菜单`你的农场`等已是中文；**JS硬编码的 Ready/Morning/A GAME BY/SUNMEADOW RANCH/Thank you for playing/Support on Patreon/Continue 等仍英文**。
  - 截图OCR zh读到`暖阳草甸牧场`/`Ready`；外部audit保留direct-desktop.png 433,230B。结论：JSON写回有效但不覆盖JS硬编码，这正是需要H运行时注入补充的缺口。
- **2）H1.87.72 注入运行验证JS运行时文案：多数JS UI文案真实译成中文；仍有部分项目已有译文却DOM未替换（遇到的问题/缺斤少两），title屏JS文案本轮未验**
  - H PID42172 main0x2270D04，audit data library仅Sunmeadow；主窗UIA含`Sunmeadow Ranch-win32-x64`/`可运行`/`注入运行` enabledTrue→RealClick；H自启Sunmeadow PID42368 `--remote-debugging-port=50805`（无预启动）；overlay出现compact`[GT]`（脚本展开未成功，未读完整overlay names/统计/日志；**不把脚本label缺失当产品bug**；核心以CDP实际为准）。
  - CDP（port50805）t=1806ms→4314ms：**installed=true enabled=true hits52→66 looked678 dictType=object dictSize=4136**；`__gtbox`对象/`__gtboxStats`函数存在。
  - **实际DOM after（ready complete，bodyLen144，chineseCount59）**：`暖阳草甸牧场\n正在唤醒村民\n17:12\n黄金时刻\n操作\nWASD\n移动\nShift\nRun\nSpace\nTalk / Confirm\nF\n进入\n选择答案\nQ\nE\n旋转视角\nZ\nX\n缩放（或滚轮）\nN\nTab\n世界地图\nT\n时段\nR\n天气\nP\n拍照模式\nM\n音乐\n调试面板\nH\n隐藏操作提示`
    - **成功变中文的JS硬编码UI文案**：`Waking the villagers`→`正在唤醒村民`、`Golden Hour`→`黄金时刻`、`CONTROLS/Controls`→`操作`、`Move`→`移动`、`Enter`→`进入`、`Choose an answer`→`选择答案`、`Rotate camera`→`旋转视角`、`Zoom (or wheel)`→`缩放（或滚轮）`、`World map`→`世界地图`、`Time of day`→`时段`、`Weather`→`天气`、`Photo mode`→`拍照模式`、`Music`→`音乐`、`Debug panel`→`调试面板`、`Hide controls`→`隐藏操作提示`；标题`暖阳草甸牧场`中文。对比直接启动同加载期纯英文 controls（chineseCount6），注入后chineseCount59，运行时JS翻译确实生效。
    - **仍英文/未替换（如实“遇到的问题”）**：DOM仍`Shift`、`Run`、`Space`、`Talk / Confirm`以及键名`WASD/F/Q/E/Z/X/N/Tab/T/R/P/M/H`。读取audit全量DeepSeek项目译文对照：**项目中`Run`→`奔跑`、`Talk / Confirm`→`交谈 / 确认`已有中文译文，但DOM仍显示英文**；`Shift`→`Shift`、`Space`→`Space`本身译文即原键名；键字母/键名属正常保留。故运行时注入在此ready界面**至少对Run、Talk / Confirm两条项目已有译文的短UI标签未替换（部分未生效/缺斤少两）**；其余长JS UI文案已中文。可能原因（词典4136 vs项目15689、短词/含斜杠/UI白名单过滤/需交互后再注入）未定论，如实记录实际DOM与项目译文对照。
    - 未验证title屏`Continue/Thank you for playing/A GAME BY.../Support on Patreon`在H注入后的显示：首次H注入脚本在ready界面（body含正在唤醒村民）提前结束，未等到title屏；项目里这些均有中文译文（Continue→继续、Thank you for playing!→感谢游玩！、Support on Patreon→在Patreon上支持、A GAME BY...→CHUNCHUNMARU DEV出品），但H注入后title屏是否替换**本轮未验**，不冒充。
  - 截图hinject-desktop.png 130,400B+OCR；DOM原文`HInjectRuntime\dom-after-inject.txt`；overlay compact仅`[GT]`，未取得完整overlay统计/状态/日志；后续注入清理自有H/Sunmeadow当前0。
- **3）H1.87.72导出汉化补丁到真实游戏目录：PASS（默认名保存成功，初始地址=真实RootDir）**
  - 使用既有E2E脚本副本`r104...\run-r104-export.ps1`+`E2eUiHelpers.ps1`（只读产品，audit data+H真实安装）；H PID39828 main0x3D0EC6；**真实点`ExportTranslationButton`（导出译文）**→格式弹窗`GTBox 译文交换`→选项`ExportFormatGamePatch` `汉化补丁 .gtboxpatch`（当前格式列表第2；脚本按精确AutomationId命中）→原生保存框#32770 title`导出可分享汉化补丁包`。
  - **原生存盘UIA初始状态（`native-dialog-uia.txt`）**：文件名Edit aid1001 name=**`Sunmeadow Ranch-win32-x64`**（默认名，不含扩展名）；地址ToolbarWindow32 aid1001 name=**`地址: E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64`**=真实游戏RootDir；保存按钮`保存(S)`/`取消`。**直接ENTER接受默认名**（不手动输入中文路径，避免SendKeys中文乱码）。
  - 结果信息弹窗原文：`已导出可分享汉化补丁包：E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch-win32-x64.gtboxpatch 含 15691 条已译文本（只导出原文/译文与定位元数据，376,583 字节）。语言对：en → zh-CN；引擎：electron …导出不会修改游戏文件…`。
  - **实际文件保留真实游戏目录**：`E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch-win32-x64.gtboxpatch`，**376,583字节，mtime2026-12-25 02:19:55，SHA256 `5188E6D7AA524BFD4A6AD14F8B77163C70939E6072C0A6B5953AE5DF6E5F81CD`**；副本复制轻证据library-r104。导出消耗4.85s；H已退出当前0。注：信息dialog报15691条已译文本，project统计15689段全译；数字差异按UI原文如实记录，未深究（可能导出统计口径/附加条目）。
  - 过程如实：首次导出尝试用SendKeys键入含中文全路径，文件名Edit回显乱码（`玩一半E:\Other\Game\F95Zon\\Sunmeadow`），保存框未关闭/超时FAIL；改用**接受默认文件名ENTER**后PASS（native初始UIA已显示正确默认名与RootDir地址）；失败log保留`export-e2e-20261225-021817.log`。

## 1. 证据/脚本

| 项 | 实际值 |
|---|---|
| H | 1.87.72.0 / prod1.87.72+8888ddc1d797918858e924f8cda4317f1bc1ffad / SHA05E789E1617CEEE6D901B68E2991325FF32FAA7AEDC2262C1FD9103DEFAA1370 |
| audit data | `r104-sunmeadow-full\data`：project15689/15689全译0失败；library由H真实library只读过滤仅Sunmeadow真实条目`b07ed42e…`；未用H真实data/APPDATA |
| 脚本 | `r104-sunmeadow-full\run-r104-direct.ps1`（直接启动CDP）、`run-r104-hinject.ps1`（H注入运行+CDP）、`run-r104-export.ps1`+`E2eUiHelpers.ps1`（复制既有导出E2E，小改抓native UIA+接受默认名） |
| 轻证据（repo，20+文件/约424KB含patch副本，无PNG/work） | `tools\compat-electron-sunmeadow\evidence\library-r104\`：`R104-DirectLaunch\`（direct-dom/events/OCR/console）、`R104-HInjectRuntime\`（dom-after-inject/events/summary/OCR/project-key-translations.txt）、`R104-ExportE2E\`（native-dialog-uia.txt、export-summary.json、2份log）、补丁副本`Sunmeadow Ranch-win32-x64.gtboxpatch`、3份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r104-sunmeadow-full\`（含PNG直/注入截图、ExportE2E、work隔离环境） |

## 2. 未验/限制（如实）

- 直接启动最终title屏已确认JSON消息中文（暖阳草甸牧场/你的农场）但JS硬编码英文；H注入只在ready界面（正在唤醒村民）读取DOM，未等到H注入后的title屏验证Continue/Thank you/A GAME BY/Support等JS硬编码标题屏文案，不能声称title屏JS已全部中文；已有项目译文与直接对比列明。
- H注入后仍有项目已有译文的`Run`→奔跑、`Talk / Confirm`→交谈/确认在DOM保持英文（部分未替换/缺斤少两）；`Shift`/`Space`项目译文就是原键名；键名/短标签可能被运行时过滤，未定论原因。
- H注入overlay compact仅`[GT]`，脚本未能展开读overlay统计/状态/日志；核心以CDP `__gtbox`统计+实际DOM为准；未重试H注入。
- 导出补丁仅验证成功导出并保留在真实游戏目录；未导入补丁/写回验证；导出dialog报15691条 vs project15689段，按实际记录；未导出.gtbpack资产包（可选未做）。
- 不改源码/未commit/push/Release；清理自有H/Sunmeadow当前0。

---

## 追加：更新audit项目15691补验（2026-12-25 02:27–02:29，H1.87.72，未改源码）

lead随后为audit项目补入2条runtime词（`Run→奔跑`、`Talk / Confirm→交谈 / 确认`，File=app.asar|game/assets/engine-BEE8ngog.js，Kind=runtime）；项目现**15691/15691全译0失败**（亦解释导出dialog报15691条）。用更新后audit data复跑H注入两次（Title屏长等待+ready屏短等待），同H1.87.72/audit APPDATA，未改H真实data：

- **字典确实更新**：旧审计轮 `dictSize=4136` → 两轮新审计均 **`dictSize=4138`（+2，正好新增两条runtime词）**；installed=true enabled=true，hits随加载增长（Title轮59→71→129→139，ready轮59→72→130）。
- **Run修复已在真实DOM确认**：ready屏 `Shift (tap) / 奔跑 / Space / Talk / Examine…`——旧轮英文`Run`现为**`奔跑`**；项目`Run→奔跑`已应用。
- **title屏JS硬编码文案已全部中文（此前未验→现PASS）**：Title轮最终DOM（`bodyLen247`,`chineseCount138`,`hits139`,`dict4138`）：`暖阳草甸牧场 / 准备就绪 / 你的农场 / 08:00 / 早晨 / CHUNCHUNMARU DEV 出品 · v0.38.2 / 暖阳草甸牧场 / 感谢游玩！ / 《阳光草甸牧场》由一位独立开发者制作。每一次更新、每一个场景和每一项新功能，都是我在业余时间里亲手打造的。 / 欢迎在 Patreon 上关注开发进度… / 在 Patreon 上支持 / 继续 / www.patreon.com/c/ChunchunmaruDev`。即：**Ready→准备就绪、Morning→早晨、A GAME BY…→CHUNCHUNMARU DEV出品、SUNMEADOW RANCH→暖阳草甸牧场、Thank you for playing!→感谢游玩！、Support on Patreon→在Patreon上支持、Continue→继续、以及长段介绍全部中文**，不再有旧直接启动title屏的英文JS文案。
- **Talk/Confirm与剩余英文核实（如实）**：本轮ready屏实际显示的是 **`Talk / Examine`**（不是`Talk / Confirm`），更新后项目精确搜索 `Talk / Examine` **0命中**（`Talk / Confirm`→`交谈 / 确认`在项目里，但此上下文游戏显示的是Talk/Examine）→仍英文属**项目缺少该原文变体条目**；同样ready屏仍英文`Shift (tap)`、`Space`、`Bag`、`Save / Load`及键名字母，项目精确搜索：`Talk / Examine` 0命中、`Bag` 0命中、`Save / Load` 0命中、`Shift (tap)` 0命中、`Space→Space`（译文即原键名）、`Shift→Shift`；因此这些剩余英文是**项目词条覆盖缺口/键名保留**，不是新增2词未进字典（dict已4138且Run已中文）。`Talk / Confirm→交谈/确认`本轮上下文未出现，是否在其它对话上下文替换未直接验证（项目有译、字典包含）。
- **证据**：repo `tools\compat-electron-sunmeadow\evidence\library-r104\R104b-HInjectTitle15691\`（dom-after-inject.txt/summary/events/OCR）与`R104c-HInjectReady15691\`（dom-after-inject.txt/events/OCR/project-key-translations-15691.txt）；外部audit `evidence\HInjectRuntime-Title15691`、`HInjectRuntime-Ready15691`含PNG；当前清理后GTBox=0/Sunmeadow=0。
- **修正后的验收结论**：更新15691项目后，H1.87.72运行时注入在title屏对JS硬编码文案**全部中文PASS**；ready屏Run已中文；剩余英文均为项目缺失原文变体（Talk / Examine/Bag/Save / Load/Shift (tap)）或键名（Space/Shift/字母），非注入机制失效；此前R104首轮记录的Run/Talk英文问题在15691更新后Run已解决、Talk/Confirm未被当前上下文触发。