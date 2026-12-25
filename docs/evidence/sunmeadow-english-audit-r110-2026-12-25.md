# Round110 H1.87.77真实Sunmeadow英文残留审计（部分完成/BLOCKED）：title字典4924、全中文（仅专名/URL/数字）；未能进入玩法采集英文残留——timebox内CDP/游戏退出，玩法英文审计未完成，不冒充结论

## 0. 结论（必须先看限制）

- **本轮只完成 title/新运行方式/新项目核对；没有获得任何进入玩法后的DOM、#gtbox_type_overlay shadow文本或菜单/背包/设置等英文残留实例。** 用户“仍有部分英文”的问题**本轮未定位到具体新文本**（既不能确认全部中文，也不能给出新英文证据）。
- timebox到点，游戏在浏览器级单socket CDP脚本点击`继续`后退出/崩溃；后续只用H主窗可见。以下如实记录成功证据、失败路径和可复现步骤；不把专名/URL/数字当漏译，也不虚报英文残留。

## 1. 环境/被测（真实安装H+真实游戏只读）

| 项 | 实际值 |
|---|---|
| H | `H:\Game\Other\GTBox\GTBox.exe`，Product **1.87.77+1af695816d41a2b9eb79ddfe94a180ad281b7a8a**，File1.87.77.0，SHA256 `FBCCCD35399F73FBF1222E8BFB36BA68A9C6FD9EBB983C3E390834502C536EC6` |
| 真实`.gtbproj` | `…\Sunmeadow Ranch-win32-x64.zh-CN.gtbproj`：9,769,228B，mtime2026-12-25 13:19:48，SHA256 `B845640B78D88995A3A8EA5B04E9A45A92CC8E7FC3107E336F8F3B2D9AE7C95D`，Format=gtbox-translation V1，GameId=b07ed42e…，en→zh-CN，**16477/16477全译0失败；kind message=12957、runtime=3520** |
| audit隔离 | `H:\File\DeepSeek\gtbox-audit-20261224\r110-sunmeadow-english\`：`data\library.json`从真实H库只读过滤仅Sunmeadow真实条目；**data无project副本**；settings（audit副本）Cache/Tm=appdata、Backup=off防写真实目录；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE=`home`；未用H真实data/APPDATA；无魔女 |
| 状态 | 真实游戏目录只读；测试后应核对`.gtbproj`SHA不变/无新建`.gtbox`（报告时已清理自有H；游戏已退，Sunmeadow=0） |

## 2. H1.87.77新UI操作（实际成功启动注入）

- H1.87.77游戏库卡片不再有旧`注入运行`按钮（旧脚本events报`未找到enabled注入运行`，H停在选中未启动；非产品bug）。
- 按新UI：
  1. 点选`Sunmeadow Ranch-win32-x64`；主状态UIA **`自动读取：Sunmeadow Ranch-win32-x64.zh-CN.gtbproj · 16477/16477`**；
  2. 真实点卡片 `运行方式…`（Button aid `RunModeButton`）→弹窗title `选择运行方式 · Sunmeadow Ranch-win32-x64`；
  3. 弹窗UIA实际原文：
     - `RUN MODE · 运行方式`
     - RadioButton aid `RunModeLaunchAttachButton` enabled=True name **`启动游戏后附加运行`**，说明`由 GTBox 启动独立游戏窗口，再通过 CDP/运行时附加注入；Electron 会显示始终置顶的 [GT] 工具栏。`
     - RadioButton `RunModeEmbedButton` 禁用（Electron不支持嵌入）；`RunModeLaunchOnlyButton` 仅打开无注入；`RunModeAttachExistingButton` 附加到已打开的游戏…
     - Button aid `RunModeConfirmButton` name `以所选方式运行`；
  4. 真实点选 `启动游戏后附加运行`→点`以所选方式运行`；H自启：
     `"E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe" --remote-debugging-port=49926`，**game PID5112**；overlay `[GT]`出现（约1s）；随后游戏窗口 `暖阳草甸牧场`。

## 3. Title屏真实CDP（成功）——新字典4924、正文全中文

- **普通页面WebSocket CDP**（原ElectronProbe.Cdp2 8s/30s审计副本）在H1.87.77运行态多次 `WebSocket … 'Aborted'`；改用**浏览器级单socket CDP**：连接`/json/version` webSocketDebuggerUrl→`Target.attachToTarget {targetId,flatten:true}`取sessionId→同一WebSocket发 `Runtime.evaluate`（不新开socket）后**title成功**。
- CDP实际返回（`title-dom.json`）：
  - `title=暖阳草甸牧场`，`ready=complete`（实测时）
  - **`installed=true enabled=true hits=148 sentenceHits=0 uiHits=2 looked=1752`**
  - **`Object.keys(window.__gtboxDict).length=4924`**（旧记录：R107 H1.87.75 title为4617、旧H1.87.74为4142；本次新H/新项目+307；`window.__gtbox.dictSize`字段仍undefined/空，字典键数用Object.keys实测）
  - **`chineseCount=128`，`bodyLen=235`**
  - **`#gtbox_type_overlay` exists=false（title屏无此浮层）**
- Title正文（实际DOM）：
  ```
  暖阳草甸牧场
  你的农场
  08:00
  早晨
  N
  CHUNCHUNMARU DEV 出品 · v0.38.2
  暖阳草甸牧场
  感谢游玩！
  《阳光草甸牧场》由一位独立开发者制作。每一次更新、每一个场景和每一项新功能，都是我在业余时间里亲手打造的。
  欢迎在 Patreon 上关注开发进度，第一时间了解最新更新，并帮助筹集资金购置更好的硬件，用来制作这款游戏以及之后的更多作品。
  在 Patreon 上支持
  继续
  www.patreon.com/c/ChunchunmaruDev
  ```
  - **无普通英文句/菜单词残留**；剩余拉丁字符仅为**专有名称/URL/键位/数字**：`CHUNCHUNMARU DEV`（品牌名）、`Patreon`（平台名）、`www.patreon.com/c/ChunchunmaruDev`（URL）、`08:00`、`N`、`v0.38.2`。这些是否应翻译属产品策略，本轮不将其判漏译。
  - 截图 `screenshot-initial.png`（17:31 OCR中文title）保存在外部audit `r110-sunmeadow-english\library\`。
- 注：`OverlayExists=false`是title屏；进入玩法的 `#gtbox_type_overlay` 本轮未取得。

## 4. 尝试进入玩法及失败（如实，不冒充）

- 在成功的浏览器级单socket CDP会话中，向 Runtime.evaluate发送DOM点击可见`继续`按钮；随后该socket断开；此后桌面截图OCR仅见H主窗（游戏窗口已退出，Sunmeadow=0），**未读到开场/旁白/DOM/#gtbox_type_overlay**。
- 随后曾用PowerShell原生WebSocket尝试多步快照（点击+Input.dispatchKeyEvent+多次Snapshot），遇到脚本局部函数/连接生命周期错误（`未连接WebSocket`循环），已停止该背景job；未得到任何玩法快照。
- 因此下列R110目标均**未完成/未验**：
  - 序章旁白/选项/HUD中具体仍英文文本；
  - 菜单/背包/任务日志/技能/设置/商店/对话选项/教程/通知/角色面板/存档界面英文残留；
  - DOM text/属性/Shadow/Canvas差异、visible英文节点差集/OCR差集、数量/文本例子与界面；
  - 动态`${}`/拼接句、逐字span、aria-label/placeholder、Canvas fillText、OldOriginal、短词过滤、中英混排等具体根因核实；
  - `#gtbox_type_overlay` shadow box显示/文本。
- 本轮**没有具体新英文残留证据**；请勿将本报告部分结果理解为“全中文PASS”。已确认仅：新H/新运行方式title正常、字典4924、title无普通英文句；R107此前已列出的英文旁白`The farm looks just like I remember.`在新工程16477中已新增译文（Original=`...The farm looks just like I remember.`→`……农场看起来和我记忆中一模一样。`），但本轮未再进入玩法确认其实际显示，也未确认其他英文残留。

## 5. 证据/脚本/清理

- 外部audit（含PNG）：`H:\File\DeepSeek\gtbox-audit-20261224\r110-sunmeadow-english\`：`library\title-dom.json`、`events.log`、`screenshot-initial.png`、`ocr-initial-zh.txt`、`console-launch.txt`、`state.json`、`run-r110-launch.ps1`、`CdpProbe30.cs`；data/home隔离环境。
- repo轻证据：`tools\compat-ui\evidence\library-r110\`（title-dom.json、events、OCR、run脚本、console等文本，无PNG/work）。
- 保留运行：按lead后续指示，复用真实H PID32712（main0x980AEE，同audit world r110-sunmeadow-english）经运行方式…→启动游戏后附加运行→以所选方式运行重新启动**Sunmeadow game PID29668，CDP端口64481**（overlay[GT]出现ms892，当前H覆盖层/游戏窗口暖阳草甸牧场保留运行，未关闭；state.json已更新）；未再用旧CdpProbe点击；玩法推进由lead直接CDP Input进行。此前会话的title统计同上；真实游戏目录只读（`.gtbproj`SHA B845…C95D未变、无.gtbox）；未改源码/未commit/push/Release。
- **后续建议**：用真正可稳定读玩法DOM的方式（浏览器级单socket但要处理点击继续导致的页面导航/socket断开，或读取H Runtime注入overlay日志/使用截图OCR逐屏）补做英文残留审计；重点先定位序章/HUD/菜单实际英文，再按a–g逐项归类。
