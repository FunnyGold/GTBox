# G3.2 MZ CDP 作弊面板：真实 GUI 工具栏 + F8/CDP 复测（2026-12-27）

## 结论（先看版本边界）

- **目标 H1.87.93 真实 GUI 运行（06:14:32–06:15:08，UTC+8）通过**：真实启动已安装 `H:\Game\Other\GTBox\GTBox.exe`（`1.87.93+57efa924883ff92511fb9aa0173e262ad516037e`，界面 `v1.87.93`），走 `RunModeButton → RunModeDialog → LaunchAttach → Confirm`，出现审计副本 `kingdom\Game.exe`（root pid 23844，`--remote-debugging-port=64313`，user-data-dir 在 `r129-gui-mz\data\nw-cdp`）。约 12s 后 Game root alive/responding，窗口 `Kingdom of Collars`。
- **工具栏“修改”页文案正确**：真实点击 GT 展开覆盖层（430×560）后，默认“运行”页 UIA 未出现字面量“作弊面板 ✓（F8）”，只见页脚“快速修改器”；真实点击“修改”后出现标题 **“修改器状态（只读摘要）”** 以及 **“按 F8 打开/关闭 GTBox 修改器面板（无敌/穿墙/不遇敌/始终冲刺/移速等）。作弊面板由 GTBox 运行时注入，不写 plugins.js/游戏文件；仅限单机离线自有游戏，实际效果随游戏/版本而异。”**，不再是旧的“未接入修改器”。标题旁并注明实时地图尚未接入 MZ 原窗口实验路径。
- **CDP 注入与 F8 开合通过**：目标页 `document.title=Kingdom of Collars`，初始 `__gtboxCheatInstalled === true`、`__gtboxCheatPanelOpen === false`、`#gtb-panel display:none`；CDP `Input.dispatchKeyEvent` 发送 `F8 rawKeyDown/keyUp` 后 `__gtboxCheatPanelOpen === true`、display=`block`、rect `(496,18,302,482)`、`innerText` 为真实“GTBox 修改器”面板（含金钱、全员恢复、物品、无敌、穿墙、不遇敌、始终冲刺、移速等控件）；`__gtboxStats()` 的 `cheatInstalled=true, cheatPanelOpened=true`。再按一次 F8：`false / none / false`，可反复开合。初始 `cheatPanelOpened=false`。
- **未实玩**：只验证面板可见、实际注入、F8 开关与只读 DOM/统计；没有点击任何作弊按钮，没有进地图/战斗/遇敌/存档，也没有验证每个作弊项的实际游戏效果。未测魔女、未用 cavesntr。

> **关键版本事故（必须随证据一起读）**：目标 .93 运行结束后，并行发布流程把已安装 H 更新为 **1.87.94+3355a0c7392cb580bb18a235d58cbc95b749c6f1**。之后为修复探针“汇总字段读取层级”而做的复跑落在真实 H1.87.94 上，并覆盖了 .93 的原始落盘文件。**当前原始截图/UIA/CDP JSON 是 .94 补充复跑，已明确归档在 `r129-gui-mz\evidence\h18794-inadvertent-rerun\`；不是 .93 原件。** `.93 的真实运行结果以本轮执行回执整理稿 `cheat-h18793-run2-session-receipt.txt` 留痕（二次整理，不是原始 JSON）。仓库轻量证据中的 `.94` 文件均带 `h18794` 标识，摘要 JSON 同时记录二者。

## 证据地图

| 内容 | 位置 |
|---|---|
| 目标 .93 运行回执摘录（含版本、PID/端口、UIA 原文、CDP 关键值、清理） | `H:\File\DeepSeek\gtbox-audit-20261224\r129-gui-mz\evidence\cheat-h18793-run2-session-receipt.txt` |
| .94 补充复跑原始证据（meta、UIA、CDP、截图、清理） | `H:\File\DeepSeek\gtbox-audit-20261224\r129-gui-mz\evidence\h18794-inadvertent-rerun\`（16 文件） |
| .94 复跑日志 | `r129-gui-mz\logs\lead-gui-cheat-h18794-inadvertent.txt` |
| 可复跑脚本 | `r129-gui-mz\scripts\lead-gui-cheat.ps1`（UTF-8 BOM；只清理本次记录的精确 PID）、`cdp-cheat-gui.mjs`（仅回环 CDP，修订版汇总字段已修正） |
| 仓库轻量证据 | `tools/compat-other-games-r127/evidence/mz-gui-cheat-*` |
| 仓库摘要 JSON | `tools/compat-other-games-r127/evidence/mz-gui-cheat-key-results-2026-12-27.json`（派生摘要，非 raw） |

仓库轻量文件（5 个）：`mz-gui-cheat-h18793-session-receipt.txt`、`mz-gui-cheat-h18794-tab-modify.png`、`mz-gui-cheat-h18794-cdp-panel.png`、`mz-gui-cheat-h18794-tab-modify-uia.json`、`mz-gui-cheat-key-results-2026-12-27.json`。未 commit。

## 1. 目标 H1.87.93（run2）实读

- 启动前独立读取 VersionInfo：product `1.87.93+57efa924883ff92511fb9aa0173e262ad516037e`，file `1.87.93.0`，exe 72,291,042 字节；08:17 复看 H 已是 .94（exe 72,291,549 字节，`build-info.json` version 1.87.94 / commit 3355a0c…）。`.93` 发布目录随后被并行流程清掉，无法重放 .93。
- env：`GTBOX_DATA_DIR=r129-gui-mz\data`，USERPROFILE/APPDATA/LOCALAPPDATA/TEMP/TMP 在 `r129-gui-mz\home`；`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`。启动前无其他 Game/GTBox。数据 `library.json` 仅 kingdom（RPG Maker MZ，原审计副本路径），未新增复制游戏。
- 06:14:38 主窗 `GTBox — 游戏翻译工作台`，06:14:40 主界面标签 **v1.87.93**、GTBox pid 23308；RealClick RunModeButton → 运行对话框 → RealClick LaunchAttach → Confirm。
- 06:14:44 Game root 23844 命令行带端口 64313 和 `--user-data-dir=...\r129-gui-mz\data\nw-cdp\f848ca…`；子进程集合按 root 后代捕获。06:14:56 alive=True responding=True；06:14:56.963 游戏窗 `Kingdom of Collars`，rect 544,208,832,663。

### 工具栏 UIA（真实鼠标点击）

- 折叠覆盖层 rect 1290,262,64,44；RealClick `GT`（rect 1309,274,26×20）后 rect **924,262,430×560**；窗口列表 GTBox 覆盖层 | GTBox — 游戏翻译工作台。
- **展开后默认“运行”页**：15 个 UIA 元素，全部为 Text。原文：`GTBOX · 运行覆盖层` / `kingdom` / `MV/MZ 原窗口 · CDP 注入（实验）` / `关闭 ×` / `运行` `状态` `修改` `日志` / `运行时翻译：开（点击关闭）` / `运行时统计` / `截图` / `结束游戏` / `关闭工具栏` / 页脚 `新覆盖层 · 实时状态/动作/日志 · 地图网格/事件筛选/传送 · 快速修改器 · 小地图与首次引导已接`。
  - 在已采样“运行”页未观察到字面量 **“作弊面板 ✓（F8）”**（也没有“未接入修改器”）；只有页脚泛称“快速修改器”。本轮未点开“状态/日志”等其余标签，故不断言其它页不含该能力行。
- **06:15:03.645 RealClick “修改”标签（rect 1062,340,22×14）**；06:15:05.357 UIA 12 个元素：
  - 标题 `修改器状态（只读摘要）`（rect 936,379,406×12）。
  - 正文（rect 936,397,406×133）：`MV/MZ 原窗口 · CDP 注入（实验）：按 F8 打开/关闭 GTBox 修改器面板（无敌/穿墙/不遇敌/始终冲刺/移速等）。作弊面板由 GTBox 运行时注入，不写 plugins.js/游戏文件；仅限单机离线自有游戏，实际效果随游戏/版本而异。` 后接 `这里的翻译/作弊面板通过 CDP 注入到由 GTBox 启动的原窗口，不改写游戏文件；关闭工具栏只断开 CDP，游戏继续运行。实时地图尚未接入 MZ 原窗口实验路径。`
  - 这是实际 UIA 文本，不是凭印象拼写；与需求中期望的新说明一致。

## 2. 目标 H1.87.93 的 CDP 实读（run2，回环 127.0.0.1:64313）

- `/json/list`：`page` target title `rmmz-game`，url `chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html`；连上 page WebSocket 后 `Runtime.evaluate`：`document.title='Kingdom of Collars'`, readyState complete, 1 canvas, active BODY。
- `window` 匹配 gtbox/cheat：`__gtbox, __gtboxCheatInstalled, __gtboxCheatPanelOpen, __gtboxCheatSrc, __gtboxDict, __gtboxDispose, __gtboxNorm, __gtboxSetEnabled, __gtboxStats`。
- **初始（F8 前）**：`__gtboxCheatInstalled=true`（boolean）、`__gtboxCheatPanelOpen=false`；`#gtb-panel` 存在，display none，rect 0×0，innerText 以 `GTBox 修改器` 开头；stats：installed=true, enabled=true, enginePatchRequested=true, scriptVersion `p0-3`, enginePatched=true, windowBasePatched=true, bitmapPatched=true, messageWrapped=true, engineHits=3, hits=1, **cheatInstalled=true, cheatPanelOpened=false**。
- **F8 开**：`Input.dispatchKeyEvent` → `rawKeyDown` F8 + `keyUp` F8（key/code=F8，windowsVirtualKeyCode=119，nativeVirtualKeyCode=119）。900ms 后：`__gtboxCheatPanelOpen=true`，`#gtb-panel display=block`, visibility visible, rect **x=496,y=18,w=302,h=482**；innerText 为真正面板：`GTBox 修改器\n✕\n金钱\n设置\n+1000\n全员恢复\n补满 HP/MP\n物品\n道具\n武器\n防具\n1：…`，后面还有物品/技能条目（审计原件完整保留，本报告不展开），控制区含 `战斗胜利`、`逃跑`、`无敌`、`穿墙`、`不遇敌`、`始终冲刺`、`移速`、`原速`、`×2`、`×3`、`开关`、`开/关`、`变量`、`设置`、`传送`。innerText 采样上限 6000 字符，htmlLength=31415。只读 DOM 检查确认 `#gtb-god,#gtb-noclip,#gtb-noEncounter,#gtb-alwaysDash`（checkbox，未勾选）及 `#gtb-speed`(select)，还有 gtb-close、gtb-setgold、gtb-addgold、gtb-recover、gtb-battlewin、gtb-battleescape、gtb-battlestate、gtb-swid/varid/map 等节点。stats：installed=true, enabled=true, enginePatched=true, nodes=755, engineHits=3, **cheatInstalled=true, cheatPanelOpened=true**；enNodes 0→2。
- **F8 关**：第二组 rawKeyDown/keyUp 后 `__gtboxCheatPanelOpen=false`，display none，rect 0×0，stats `cheatInstalled=true, cheatInstalled... cheatPanelOpened=false`。
- 未调用任何作弊执行函数/未触发按钮提交，只读属性、派发 F8、读取 DOM 与统计，并抓 CDP 截图。
- **退出码说明**：run2 探针 exit=3 仅因为当时汇总代码误读 `report.evals.initial.installed`（实际嵌套在 `.state.installed`），导致派生的 `result.installedTrue/ok` 误汇总为 false；同次 `Runtime.evaluate` 原始结果、上列各项均为 true/block。该汇总 bug 已修正；但修正后的成功运行落在自动更新后的 .94。

## 3. H1.87.94 补充复跑（原始证据现存，身份明确为 .94）

- 06:17:27.432 起，`meta.productVersion=1.87.94+3355a0c7392cb580bb18a235d58cbc95b749c6f1`，主界面 `v1.87.94`，exe 72,291,549 字节；GTBox pid 19244；Game root 12608，CDP 端口 49282；root 12s 后 alive/responding；窗口 `Kingdom of Collars`。
- 展开前隔离 data 已记住上次选中“修改”页，所以本次展开直接显示修改摘要；随后仍真实点击“修改”标签。UIA 文本与 .93 回执一致，标题/正文/页脚同上。
- 修订版探针 `cdp-cheat-gui.mjs` 输出 `stage=done ok=true exit=0`：initial `installedTrue=true`、`panelOpen=false`、display none、stats.cheatPanelOpened=false；F8 rawKeyDown+keyUp 后 `panelOpen=true`、display block、rect 496,18,302,482、stats.cheatInstalled=true、cheatPanelOpened=true；第二次 F8 后 `panelOpen=false`、display none、stats.cheatPanelOpened=false。真实面板文本与只读控件 ID 同上。原始截图 `cheat-cdp-before-f8.png`（37,381 B）、`cheat-cdp-panel.png`（73,221 B）及完整 `cheat-cdp-result.json` 在归档目录。
- 归档 meta 可核对：`product=1.87.94…`、`startedAt=06:17:27`、`cdp.exitCode=0`。**不要把归档中的这些原始文件标为 .93。**
- 视觉边界：本代理模型不支持图像输入，modlens 未配置 provider（无 OCR）；截图已落盘但未做人工目视/OCR 转录。结论由真实 UIA 文本、CDP `innerText`、DOM display/rect、布尔全局与 stats 支撑；不声称目视核验过截图。

## 4. 清理、隔离与未做项

- run2（.93）finally：只按本次记录的精确 PID 执行 `taskkill /PID <pid> /T /F`，attempted `12140,23844,23308`（GTBox 23308、Game root 23844 及记入的本次后代），`aliveAfter=[]`、`residualOwnGames=[]`、`gtboxAliveAfter=False`。
- .94 复跑 cleanup 归档：attempted `12140..` 实际见 JSON `cleanup.attempted`（pid 12140,23844,23308 为 .93；.94 为对应本次新 PID，见 `h18794-inadvertent-rerun\cheat-gui-meta.json`），`aliveAfter=[]`、`residualOwnGames=[]`、`gtboxAliveAfter=false`。未按名字杀其他代理进程；测试前后观察到另一并行 `gtbox-cli.exe`/GTBox 属其他流程，未触碰。
- 未修改产品源码、未改游戏原件/真实 H 数据或 APPDATA、未新复制游戏到 H/audit（只读已有 `r127-mz-cdp\copies\kingdom`）、未用 cavesntr/魔女、未 push/Release/签名、未 commit。
- 仍属标题画面阶段；不证明各作弊项实际生效、不证明进入地图/战斗/存档、也不证明“状态”等其他标签的 UI。
