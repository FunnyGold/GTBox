# Round98 H1.87.69 真机：Godot 4.4.1(Going Flat) 无 `--main-pack` 直接启动原版→H显式附加—确认框诚实提示“单纯附加不会注入译文”精确命中；同PID/HWND被嵌入，overlay无运行时翻译声称/页面仍英文；断开脚本点击未触发确认（如实未验）

## 0. 结论（诚实提示/同实例嵌入/无注入声称/英文原文均PASS；断开保活本轮脚本未验；当前GTBox=0/GoingFlat=0）

- **被测H1.87.69**：FileVersion **1.87.69.0**，Product **1.87.69+fb2a9fd1ed81ec4167949f7f3c50b838da24f99a**，SHA `92F0E7E360FEB51D2098C434696AEE405D33EBE93E8EE33D5147D25D6EB0D1B5`；真实安装H+真实GoingFlat原exe；不改源码/未commit/push；仅audit data/APPDATA；H真实data未动。
- **目标翻译缺失边界已验证**：直接启动英文原版Going Flat（无`--main-pack`）→H显式`附加运行…`→**确认框真实UIA原文明确告知Godot运行时译文依赖启动前准备/写回、单纯附加不会注入译文、不保证注入**；点确定后仅接管现有窗口（同PID且同HWND成为子窗），**overlay为原生嵌入Godot；无任何`运行时翻译：正在注入/开/尚未就绪`状态或运行时翻译开关声称**；窗口/页面OCR仍是英文原版年龄门；未应用/注入任何译文。**不冒充运行时译文生效**，这正是诚实边界预期。
- **断开附加本轮未验（脚本UI点击问题，不判产品bug）**：两轮脚本`about to click 断开附加`时取到的UIA元素`enabled/rect`为空（脚本FindEl/元素选择问题，点击未触发确认弹框，`disconnect-confirm.txt`空/overlay未关）；未冒充断开成功；随后正常关闭/强制H并精确清自有GoingFlat root→当前全0。R44/R60旧版本已验证Godot显式附加断开（本轮不借旧验冒称）。
- **核心实测（第二轮22:02:06–22:03:11为最终证据；第一轮21:59:15–22:00:20一致保留Attempt1）**：
  - **原版直接启动**：`GoingFlat.exe` cmd=`"E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe"`（**无`--main-pack`**，`hasMainPack=False`）；PID**26324**，HWND**0x2C708AE**，title`Going Flat`，rect682,29,556×999；Godot Engine v4.4.1.stable.official.49a5bc7b6/OpenGL NVIDIA P4；APPDATA/LOCALAPPDATA/TEMP隔离到audit `work\gf-env` fresh；原游戏目录虽有先前保留的`gtbox_overlay.pck`（584,895,520B SHA636645…3C47），但**命令行未传、未使用**；前后hash不变。
  - **H audit data**：`r98-godot-explicit-attach-honesty\data` library仅Going Flat真实条目Id2666…，无project；H PID33016 main0x13E09F0，隔离GTBOX_DATA_DIR/APPDATA/HOME/TEMP。
  - **主窗UIA**：`Going Flat`、`可运行`、`附加运行…`（2个）/`注入运行`；**`附加运行…` enabled=True rect614,574,75×36→RealClick成功**。
  - **确认框真实UIA原文（title GTBox，ThemedDialog）**：`检测到正在运行的游戏（将附加第一个候选，其余保持运行）： 1. PID 26324 · Going Flat · 启动于 22:02:16 … 提示：若游戏仍停在启动/Loading/黑屏阶段… 只会接管现有窗口和悬浮工具栏，不会重写游戏文件； **该引擎的运行时译文通常依赖启动前准备/写回；单纯附加不会注入译文。** **运行时翻译仅在游戏已写回译文 / 已由 GTBox 启动前准备时生效，单纯附加不保证注入译文。** 取消或关闭只解除附加，不结束你已经打开的游戏。 …继续附加…？`；按钮`取消`/`确定`。
    - 自动断言：**hasExactRuntimeNote=True、hasNoGuarantee=True、hasTakeover=True、hasNoKill=True、hasPid=True、hasGoingFlat=True**；完整原文`confirm-honesty.txt`。
  - **点确定→仅接管现有实例**：t≈3s内 host window **0xB70BF2** title`GTBox · Going Flat` rect320,110,1280×860；**GoingFlat仍同PID26324、全系统GoingFlat进程仅`[26324]`（无新进程）**；**原HWND0x2C708AE变为host子窗（top=False）rect328,195,1264×711，pid=26324**——同PID/同HWND嵌入成功；第一轮PID34608/hwnd0x13809F0同样嵌入host0x300C9C，仅PID34608。
  - **overlay adopted真实UIA names**：`GTBOX · 运行覆盖层 | Going Flat | 原生嵌入 · Godot | 关闭 × | 运行 | 状态 | 修改 | 日志 | 应用译文 | 还原最近备份 | 重新嵌入 | 对齐游戏分辨率 | 跟随宿主面板 | 脱离窗口 | 强制重排 | 截图 | 断开附加 | 关闭宿主 | 新覆盖层…`。
    - **无`运行时翻译：尚未就绪/正在注入/开（点击关闭）`任何状态，也无`运行时翻译`开关/命中声称**；有`应用译文`（Godot覆盖包/回写入口）与`还原最近备份`、`重新嵌入`等原生宿主工具；日志tab relevant=`原生嵌入 · Godot || 应用译文 || 断开附加`；本轮未点`应用译文`（无--main-pack、任务只验单纯附加不会注入）。工具可点不等于运行时翻译已生效，实际画面仍英文。
  - **截图/OCR：附加后原版页面仍英文原文**：桌面截图`desktop-gf-adopted.png`（454,153B）+Windows OCR en/zh——英文OCR：`Going Flat / No game running / Are you 18 or older? / Going Flat is an adult story with content. / Yes, I'm 18 or older`；zh OCR同样读出这些英文原句（仅混入右侧overlay中文日志），无中文译文/无【GT测试】/无运行时翻译生效文字；附加前`desktop-gf-english-before.png`（203,488B）OCR同为英文年龄门。**→单纯附加未改变游戏页面语言，仍英文原版；符合确认提示。**
  - **断开脚本未触发**：日志`about to click 断开附加 enabled= rect=,,x`（UIA元素字段取空，脚本点击无效），`mbYes=False mbText=[] overlayGone=-1 hostGone=-1`；原实例仍alive同PID/window child；随后关闭H/精确taskkill自有root→`final GTBox=0 GoingFlat=0`；当前0。

## 1. 环境/证据/脚本

| 项 | 实际值 |
|---|---|
| H | 1.87.69.0 / prod1.87.69+fb2a9fd1ed81ec4167949f7f3c50b838da24f99a / SHA92F0E7E360FEB51D2098C434696AEE405D33EBE93E8EE33D5147D25D6EB0D1B5 |
| 样本/隔离 | 真实GoingFlat.exe原版无overlay参数；APPDATA/TEMP/Ffresh audit `work\gf-env`；H独立data/library仅Going Flat真实条目无project，APPDATA/HOME/TEMP隔离；未改原游戏文件/overlay hash不变 |
| 脚本 | 外部`r98-godot-explicit-attach-honesty\run-r98-attach-honesty.ps1`（自写：original直接启动→H隔离→UIA主窗附加运行→确认原文断言→host/子窗同PID/HWND→overlay names/log→桌面截图OCR→尝试真实断开→清理）；repo副本`tools\compat-godot-translation\r98-run-attach-honesty.ps1` |
| 轻证据（repo，27文件/86,576B，无PNG/work） | `tools\compat-godot-translation\evidence\library-r98\`：`R98-Final\`（confirm-honesty.txt、gf-original-before.txt、summary.json、events.log、uia-main.txt、uia-overlay-adopted.txt、uia-overlay-log.txt、ocr-desktop-gf-adopted-en/zh、ocr-desktop-gf-english-before-en/zh、disconnect-confirm.txt空）；`R98-Attempt1\`同套；根2份console+脚本 |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r98-godot-explicit-attach-honesty\`（含desktop-gf-adopted.png 454,153B、before PNG、work隔离环境） |

## 2. 未验/限制（如实）

- **断开附加→是→原GoingFlat float恢复**本轮脚本两轮均未触发确认（UIA元素rect取空，脚本点击问题，非产品结论）；不冒充断开成功；旧R44/R60已验证原生显式附加断开成功，但本轮H1.87.69自身断开未验；H关闭后我只清自有root，当前全0。
- 原版GoingFlat页面为英文年龄门/No game running；未点确认进入后续页；`应用译文`按钮存在但未点击（保持“单纯附加”场景；H确认文案明确不会注入）；未验证Godot有写回/overlay时运行时翻译（R84/R87/R89另报告）；本轮无翻译文件需求，未新增/修改overlay。
- 第一轮GF枚举AllOfPid未显示子窗（gfWindows空），第二轮加host Descendants成功证实同PID/HWND child；两轮确认/overlay/OCR一致；未改产品/未commit/push/Release。
