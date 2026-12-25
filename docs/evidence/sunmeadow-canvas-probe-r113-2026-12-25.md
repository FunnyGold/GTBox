# Round113 Sunmeadow Canvas文本来源探测实验（direct launch 无H注入；fillText/strokeText=0，所有可见对白/HUD均为DOM；measureText仅被用于同名文本测量；CDP addScriptToEvaluateOnNewDocument在本机Electron直接启动中未生效）

## 0. 关键结论（先看）

1. **Sunmeadow 真实游戏在标题重绘、序章对白、`...The farm looks...` 对白、HUD (`Mon · Spring 1` / `Feed 6/0 Bag 0/10` / `Water 0/12 ...` / `▶ Go inside the house and meet Claire.`) 等界面，安装探针后 Canvas2D `fillText = 0`、`strokeText = 0`（零调用）**；`OffscreenCanvas.getContext = 0`。→ **hook `CanvasRenderingContext2D.prototype.fillText/strokeText` 对Sunmeadow这些可见文字没有用处（没有文本通过Canvas2D绘制）**。
2. **这些对白/HUD/控制提示全部实际存在于 `document.body.innerText`（DOM文本）**；同时游戏调用 `CanvasRenderingContext2D.measureText` 测量同一批字符串（`measureText=11→26`，17个去重字符串，字体 `149.333px "Jersey 10","Lu Glyph 10",monospace` / `216px "Jersey 15","Lu Glyph 15",monospace`），但随后**没有任何fillText/strokeText**——说明是**DOM/CSS文字渲染（measureText用于测量/布局）**，不是Canvas2D文字绘制。
3. `HTMLCanvasElement.getContext('2d')` 被调用 **133次**（`getContext2d=133`，`getContext=133`，Offscreen=0），创建的是许多小2D canvas（176×74、24×24、532×98、49×49、70×70、11×11、9×9、256×50、208×1等，getContext时class/id为空）；**大量2D canvas用于像素/UI图形，但没有fillText/strokeText文本绘制**。未发现WebGL纹理文字的直接证据；文本已在DOM中可见，无需用WebGL推断。
4. **document-start hook可行性（技术观测，非GTBox本身结论）**：本次direct启动的Electron中，通过CDP `Page.addScriptToEvaluateOnNewDocument`（浏览器级session和page级WS都试过）返回identifier成功，但 `Page.reload` / 强制 `Page.navigate(app://...)` 后 `window.__canvasProbe` 仍为false；失败地未能在文档开始执行（同一hook用 `Runtime.evaluate` 在加载后手动注入立即成功并记录到上述计数）。因此**本次实验无法证明GTBox自己的document-start/preload式注入是否能hook fillText**；但即便GTBox的hook装得上，**fillText对这些文字不被调用→hook也捕获不到**；measureText hook能拿到字符串清单，但DOM已有相同文本。
5. **限制**：本轮为direct launch（无H注入，`hasGtbox=undefined`）；未在H1.87.80注入的页面同时保留__gtbox与探针采集（timebox）；因此不能直接给出GTBox运行中 `__gtbox` stats与canvas计数同屏结果。direct DOM是**未注入渲染**（app.asar旧JSON写回+JS硬编码英文），用于判定文字来源；非对用户可见最终译文的判定。

## 1. 实验环境/只读隔离

- 审计根：`H:\File\DeepSeek\gtbox-audit-20261224\r113-canvas-probe\`；`library\`为证据输出；`data\library.json`仅复制真实H库Sunmeadow真实条目（Id `b07ed42e…`）；settings Cache/Tm=appdata、Backup=off；`home\`/`userdata\`隔离，APPDATA/LOCALAPPDATA/TEMP/USERPROFILE指向audit；未用H真实data/APPDATA、未碰魔女、未改源码/真实游戏文件。
- 直接启动真实 `E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe --remote-debugging-port=9444 --user-data-dir=…\userdata`（无H；清除ELECTRON_RUN_AS_NODE）；PID20464，窗口`暖阳草甸牧场`；CDP `/json/list` page `app://game/game.html?campaign=sunmeadow-ranch`。
- 探针源码audit独立文件 `probe-hook.js`（未改产品）：hook `CanvasRenderingContext2D.prototype.fillText/strokeText/measureText`、`OffscreenCanvasRenderingContext2D`（如有）、`HTMLCanvasElement.prototype.getContext`、`OffscreenCanvas.prototype.getContext`；记录counts、去重texts（fill/stroke only）、measure text汇总、context创建、samples、errors，设上限防膨胀；`window.__canvasProbe`。

## 2. 实测数据（`direct-hud-final-state.json` + `observed-hook-summary.txt` + `direct-probe-advance-steps.jsonl`）

### 2.1 Hook安装
- CDP attached browser-level `Target.attachToTarget`、发送`Page.addScriptToEvaluateOnNewDocument`（返回identifier=1）、随后`Page.reload`：15s后 `{"ready":"complete","probe":false,...}`。
- page级WS再次addScript（identifier=1）+`Page.reload`：`probe=false`；计时/界面未真正重置。
- `Page.navigate`到同 `app://game/game.html?campaign=sunmeadow-ranch` 强制实际重新加载（DOM回到Warming up lanterns控制说明页），**`probe=false`**。→ 本direct Electron环境CDP addScriptToEvaluateOnNewDocument未在目标页执行/不可见。
- 改在已加载页面用 `Runtime.evaluate(hook源码)`：立即 `probe=true`、counts全0、errors=[]；此手动post-load hook捕获了后续序章/HUD。
- 注：这仅说明CDP addScript方法在此direct启动中无效（可能app:///Electron版本/导航策略）；**不等于GTBox自身document-start脚本无效**（其可能通过其它注入通道，本轮未验证）。

### 2.2 从序章到HUD的真实CDP Input推进与计数（direct 无H注入；DOM为英文JS文案/部分中文JSON）

用真实 `Input.dispatchKeyEvent Enter`（非DOM `.click()`）推进，hook安装后各步骤（完整原始见`direct-probe-advance-steps.jsonl`/`observed-hook-summary.txt`）：

| 步骤 | 屏幕/DOM主要文本（实际 body.innerText） | fillText | strokeText | measureText | getContext/getContext2d | textCount(texts) |
|---|---|---|---|---|---|---|
| step1 | `暖阳草甸牧场/你的农场` + `For five years, Ethan worked in the city — far from home, far from Claire, his wife.` | **0** | **0** | 11 | 27/27 | 0 |
| step2 | `They married just before he left. Since then, their marriage lived on phone screens and one visit a month.` | **0** | **0** | 11 | 31/31 | 0 |
| step3 | `Claire stayed behind and ran Sunmeadow Ranch — the little farm his late father left them — all on her own.` | **0** | **0** | 11 | 36/36 | 0 |
| step4 | `Then yesterday, the company Ethan worked for announced layoffs. His name was on the list.` | **0** | **0** | 11 | 70/70 | 0 |
| step5 | `With one bag and his severance pay, Ethan rode the night bus home. It's morning now. He hasn't told Claire yet.` | **0** | **0** | 11 | 74/74 | 0 |
| step6 | `...The farm looks just like I remember.\nETHAN` | **0** | **0** | 13 | 86/86 | 0 |
| step7 | `Maybe losing that job isn't the end. Maybe it's the way home.\nETHAN` | **0** | **0** | 15 | 96/96 | 0 |
| step8 HUD | 见下HUD正文 | **0** | **0** | **26** | **133/133** | **0** |

- **全程 `fillText=0, strokeText=0, OffscreenCanvas.getContext=0, textCount(fill/stroke texts)=0, errors=[]`**。
- step6 目标句 `...The farm looks just like I remember.` 与说话人 `ETHAN` 都直接是DOM正文；**不存在Canvas2D fillText绘制**。
- **HUD step8 DOM正文**（原样）：
  ```
  暖阳草甸牧场
  你的农场
  08:00
  Morning
  CONTROLS
  WASD Move Shift (tap) Run Space Talk / Examine F Enter Choose an answer Q E Rotate camera Z X Zoom (or wheel) N Tab World map B Journal I Bag O Save / Load C Calendar K Hunting Book P Photo mode M Music Debug panel H Hide controls N
  Mon · Spring 1
  Sunny
  100 G
  Stamina
  100%
  Feed 6/0 Bag 0/10
  Water 0/12 I: bag · B: journal
  ▶ Go inside the house and meet Claire.
  1 2 3 4 5
  ```
  → `Mon · Spring 1`、`Stamina`、`100%`、`Feed 6/0 Bag 0/10`、`Water 0/12 I: bag · B: journal`、`▶ Go inside the house and meet Claire.` 全部是**DOM文本节点**（`document.body.innerText`），不是Canvas2D绘制。
- **measureText hook捕获的17个去重字符串**（`direct-hud-final-state.json.measure`，count总和26）：`1`,`2`,`3`,`4`,`5`,`暖阳草甸牧场`,`你的农场`,`ETHAN`,`Go inside the house — Claire is there.`,`Mon · Spring 1`,`Sunny`,`100 G`,`Stamina`,`100%`,`Feed 6/0   Bag 0/10`,`Water 0/12   I: bag · B: journal`,`▶ Go inside the house and meet Claire.`；字体 `149.333px "Jersey 10", "Lu Glyph 10", monospace` 或 `216px "Jersey 15", "Lu Glyph 15", monospace`。这些字符串同时全在DOM正文中；measureText只测量没有绘制文本。
- **getContext 2D创建记录**（hook最多记60条，总133）：全部 `HTMLCanvasElement.getContext('2d')`，类型2d，class/id在getContext时为空，尺寸多样：176×74（4次）、24×24（≥5）、532×98（多）、49×49、70×70、11×11、9×9、256×50、208×1等；没有OffscreenCanvas调用。用途从hook不能确定，但**未在这些2D上下文上调用fillText/strokeText**。
- 截图/OCR：`screenshot-HUD.png`+`ocr-HUD-en-US.txt`/`ocr-HUD-zh-Hans-CN.txt`（外部audit library）；OCR en读到HUD碎片`Stamina/Feed/Water...`，zh/桌面OCR包含游戏窗口；截图含H主窗/游戏前景（由PowerShell屏幕截图）。

### 2.3 哪些文字由什么绘制（就本轮证据）

- **DOM文本（明确）**：序章旁白整段、`...The farm looks just like I remember.`、`ETHAN`、HUD `Mon · Spring 1`/`Sunny`/`100 G`/`Stamina`/`100%`/`Feed ...`/`Water ...`/`▶ Go inside...`、控制说明与按键提示、标题/菜单 `暖阳草甸牧场/你的农场/... Continue/Start/New journey/Choose/Space`等；均直接存在于`document.body.innerText`；且许多被measureText测量（DOM/CSS布局文字）。
- **Canvas2D文本（fillText/strokeText）**：**0次调用**（title重绘/序章/对白/HUD观察窗口内）。
- **纯WebGL/纹理字形**：本轮未找到必须依赖WebGL纹理渲染的可见文字证据；主要可见文本已由DOM提供。需后续对canvas像素/GL纹理做进一步离屏转储才能完全排除少量图标内字形；但用户关心的HUD/对白明确是DOM。
- **属性/aria-label/placeholder/其他动态口播/未来句子**：本轮未逐一审计；但文本来源结论（DOM）意味着它们可由DOM/运行时字典覆盖，不应依赖Canvas fillText hook。
- **GTBox document-start hook**：本轮未能在direct环境让CDP addScript在document-start生效；GTBox H1.87.80自身注入机制/是否被游戏覆盖未同屏验证；然而即使GTBox在document-start hook fillText，Sunmeadow没有调用fillText→**hook文本输出为0，无用**。measureText hook可以列出字符串，但只是重复DOM已有内容，不是绘制来源。

## 3. 证据/报告/清理

- 外部audit：`H:\File\DeepSeek\gtbox-audit-20261224\r113-canvas-probe\`：`probe-hook.js`、`run-r113-probe.ps1`、`library\`（`direct-hud-final-state.json`、`direct-probe-advance-steps.jsonl`、`observed-hook-summary.txt`、`probe-title*.json/txt`、`probe-after-enter-*`、`screenshot-HUD.png`、`ocr-HUD-en/zh.txt`、`events.log`、`console-probe.txt`）、data/home/userdata隔离。
- 轻证据repo：`tools\compat-electron-sunmeadow\evidence\canvas-probe-r113\`（**21文件/41,950B，无PNG/work**：direct-hud-final-state.json、direct-probe-advance-steps.jsonl、observed-hook-summary.txt、probe-hook.js、run-r113-probe.ps1、console-probe.txt、events.log、probe-*.json/dom、ocr-HUD en/zh等）。
- 报告：`docs\evidence\sunmeadow-canvas-probe-r113-2026-12-25.md`；外部audit同副本。
- 清理：direct游戏PID20464及其子进程已taskkill/清理；当前**GTBox=0、Sunmeadow=0**；未改产品源码/未commit/push；真实游戏目录/H真实data/APPDATA未写（direct用audit userdata/home）。

## 4. 对“Electron完整提取+完整注入”的启示（基于本轮事实）

- Sunmeadow可见对白/HUD/控制提示不是Canvas2D `fillText` 文字；**不要投入fillText/strokeText hook作为文本来源**；它们已在DOM innerText中（运行时注入可通过DOM文本替换，与R107/之前H实测一致）。
- `measureText`确实被调用且列出全部HUD/对白字符串——可用于**无侵入文本清单旁证/提取验证**，但不能替代DOM可见性；且它不是绘制（无fillText）。
- 若要保证完整提取：优先抓DOM可见文本节点（含菜单/对白/HUD），并注意字体（Jersey/Lu Glyph）只影响渲染样式；本轮direct的英文是未注入原版JS字符串，非H1.87.80注入后英文；后续可在H注入+CDP新方式下再做同一hook用于确证GTBox是否覆盖了所有DOM文本（但本实验证明fillText hook对Sunmeadow没有文本产出）。
