# Luminati 逐字 SPAN 世界旁白：只读叠加字幕层实验与真机验证（2026-12-22，task-122 / 1.87.28）

承接 `electron-sunmeadow-world-2026-12-22.md`：世界 intro 旁白由每字符一个 `SPAN.lu-c.is-on` 组成，当前 `RuntimeInjection.applyNode` 逐文本节点永远只看到 1 个字符而漏译（整句在词典也不命中）。**改代码前已加载 `skill ponytail`（full）并遵循**：先读调用方/游戏隔离资源→最小改动→新增断言→真实回归；已知限制写 `shortcut:`；未硬改 canvas/游戏 JS。

## 1. 结论

- **可行且已实现的最小非破坏方案：只读字幕覆盖层（Shadow DOM），不改任何游戏字符 span / 类 / 事件 / 推进逻辑。**
  - 仅针对 Luminati 已打开的对话框正文 `#luminati-ui .lu-dialog.is-open .lu-dialog__text`：一次性建好的逐字符 span 的 `innerText` 是完整句子（含空格），按 `norm(innerText)` 精确查现有 `dict`；命中则在**自己的 Shadow DOM 覆盖层** `#__gtbox_type_overlay`（挂在 `document.documentElement` 下、`pointer-events:none`、独立深色底金字样式）显示整句译文，按原 `_textEl` 的 `getBoundingClientRect()` 覆盖到原文字区域（自动夹在视口内）。
  - 原字符 span/`is-on` 打字机类变化完全不动；覆盖层不进入 `document.body`（`body.innerText`/`TreeWalker` 都看不到它），`overlayInBody=False` 实测。
  - 随 `_setLine` 清空重建 `_textEl`（childList mutation）自动按新句更新；无词典命中/对话关闭（`.is-open` 消失或文本清空）自动隐藏；`__gtboxSetEnabled(false/true)` 隐藏/恢复且不重复计数；`__gtboxDispose` 移除 host。
  - `__gtboxStats` 新增 `typewriterHits`（每新句命中 +1）、`typewriterOverlay`（当前是否显示）；`hits` 每新句 +1（不按字符灌水），原有逐节点 `looked/misses/enNodes` 语义不动。
- **真机验证通过（Debug `new-electron\app-r6` + 21 键标记中文种子 `seed-r6-typerwriter.project.json`，隔离 data）**：
  - 标题欢迎页/开局选择：全中文、无 overlay、`typewriterHits=0`；标题 hits=19、选择 hits=26（回归正常）。
  - 真实 Space→世界 intro：原 DOM `_textEl.innerText` 仍为英文原句、首个 span 仍 `<span class="lu-c is-on">T</span>`、`.lu-c` 数 68/88/86 未被修改/包裹；`.is-on` 逐字增加（line2：4→28→70；line3：74→86；line1 稳定态 37→后续全量），打字机/跳过/推进完全正常。
  - 世界旁白 1/2/3 的 `PrintWindow` 与 `CopyFromScreen` 1600×900 `zh-Hans-CN` OCR 均读出完整可读中文；en-US OCR 仅剩 `Sunmeadow Ranch`（无英文旁白）——覆盖层实际绘制在屏幕并遮住原文区域。
  - 连续真实 Space 推进完整个 intro 7 句：line1/2/3/4/5/7（词典有键）overlay 依次中文更新，`twHits` 1→2→3→4→5→6；line6（`...The farm looks just like I remember.`，种子无键/提取未命中）**overlay 自动隐藏、保持英文原文**，不误译；第 10 次 Space 后对话自然关闭（`luRoot=lu-root lu-root--story`、spans=0、`dlgClass` 无 `is-open`、`overlayDisplay=none`、`typewriterOverlay=false`），世界 HUD 正常出现，overlay 不阻挡/不残留。
  - `__gtboxSetEnabled(false)` → overlay `display:none`、`typewriterOverlay=false`，原文仍正常；再 `true` → `display:block`、`typewriterOverlay=true`，hits=31/twHits=3 不重复增加。
  - DeepProbe line2：`Runtime.consoleAPICalled=2`（游戏侧 Luminati zh index info + THREE X3557 warning）、`exceptionThrown=0`、`Log.entryAdded=0`；`__gtboxStats` installed:true/enabled:true/hits:30/twHits:2/twOverlay:true/nodes:1120。
  - 关闭回主窗：`round6-overlay` WM_CLOSE **PASS**（`gameGone=1805ms / overlayGone=1805 / mainForeground=1163 / alive=[] / residual=[]`）；`round6-advance` 在自由 HUD 后 WM_CLOSE：`gameGone=1653 / overlayGone=1653 / mainForeground=1071 / residual=[]`，但 `t+9073ms` 被其他 agent 的游戏窗 `B.0.10.4.1` 抢前台致 harness 末检 `OBSERVED`（after extra2s 主窗恢复前台）；非回主窗逻辑失败（前轮纯 overlay PASS 为准）。
  - **selftest：隔离完整 Debug 实际 1455 / 1455 全过 exit=0**（任务基线 1452；本任务新增 1 条 Check，其余 +2 为共享工作树其他并行改动；见 §5 说明）。
- **未改游戏 JS/canvas/ElectronAdapter**；本轮生产代码只改 `src\GTBox.Core\Runtime\RuntimeInjection.cs`（+69 行）与 `src\GTBox.App\SelfTest.Injection.cs`（+9 行）。未 commit/push/改版本/Release/签名/未触碰 H 真实数据或原件。

## 2. 只读分析：Luminati typewriter 如何更新（隔离 asar 副本 `work-asar\r6\engine-BEE8ngog.js`）

只读提取 / 搜索隔离副本 `resources\app.asar`（原样 243MB；Python 只读解析，未改游戏文件/JS/canvas）。`engine-BEE8ngog.js` 中 `lu-dialog` 实现关键点：
- `_buildInto(e,t)`：`e.textContent=''` 后一次性构造 `DocumentFragment`：普通非 CJK 字符创建 `span.lu-c`，先归入词容器 `span.lu-w`（`a.appendChild(r); a.appendChild(...)`）；CJK 字符直接 append 到 fragment；`' '`/tab 创建**文本节点 `' '`**（不是 span）；` / ` 创建 `<br>`；`{}` 高亮标记被跳过/用于 class `lu-hl kw`；最后 `e.appendChild(i)` 一次挂上。因此完整 `textContent/innerText` 在打字开始前已是整句。
- `_revealNext()`：取 `this._glyphs[this._revealed++]`，**仅** `e.el.classList.add('is-on')`（可选的 `onChar` 回调）；`_completeLine()` 给剩余 `glyphs` 也加 `is-on`；`_finishLine()` 设置 `_typing=false`、处理 choices/显示 next 指示。**不改文本、不重建节点**。
- `_handleInput`：`_typing` 时 confirm/cancel 调 `_completeLine()`；非 typing 时 confirm 且 `_choiceDelay<0` 调 `_advance()` → `_setLine(index+1)`。
- `_setLine(e)` → `_buildText` → `_buildInto(this._textEl, text)`：每次换句 **清空 `_textEl.textContent` 并整体重建新字符 span**（旧节点销毁，新节点 `is-on` 从 0 开始）；`_carry` 仅同文本连播时直接全亮。
- `_finishClose()`：清空 `_textEl.textContent`/`_askEl.textContent`、`_glyphs.length=0`；`close()` 先移除 `is-open` 加 `is-closing`，320ms 后 `_finishClose(false)`。`.lu-dialog` 是 `role=dialog` 全屏 stage；`.lu-dialog__text` 是正文元素，`.lu-dialog__ask-text` 是选项问题（本轮只覆盖正文）。
- 真机只读观测（`round6-observe`，H1.87.28 Release `app-1.87.28`，`round6-observe.ps1` 装页面 `MutationObserver` 仅观察）：Continue→Space 后 `t+180ms`: spans=68、on=0、`textRect=68,761,896,32`、innerText 已完整英文句；`t+1100ms`: on=68/68、`textRect=68,753,896,32`；t+2200/4000/6000 稳定。`.lu-dialog` rect `0,0,1584,861`、`.lu-dialog__panel` rect `20,713,992,124`、`.lu-dialog__text` computed `display:block;position:absolute;fontSize:22px;lineHeight:32px;color:rgb(243,234,215);overflow:visible;whiteSpace:normal`；观测到 `childList added:33` 到 `lu-dialog__text`（`.lu-w`/空格/字符）与大量 `attributes class` mutation（`is-on` 在子 span 上，observer 的 target 受属性过滤限制显示为文本容器/类，结合 JS 源码可确认加在 `span.lu-c`）。
- **结论**：字符 span 在一次对话行内稳定存在，安全捕获整句（`innerText`）可行；唯一生命周期变化是整行重建/关闭清空（childList）。原地改写 span 文本会破坏打字机预计算/揭示节奏/可能影响 line wrap，本方案完全避开。

## 3. 实现（最小改动；未加引擎/选项/抽象）

`src\GTBox.Core\Runtime\RuntimeInjection.cs`（在现有注入脚本内追加只读字幕部分，+69 行）：
- `ensureTypeOverlay()`：首次命中才惰性创建 `div#__gtbox_type_overlay`（inline style fixed 0×0，pointer-events none，z-index 2147483646），`attachShadow({mode:'open'})` 内放 `div` 字幕框（`position:fixed;display:none;box-sizing:border-box;pointer-events:none;user-select:none;font-family:"Microsoft YaHei","Noto Sans SC",sans-serif;font-weight:600;font-size:21px;line-height:1.45;color:#ffe9b0;background:rgba(22,16,28,0.97);border:1px solid rgba(201,162,74,0.85);border-radius:4px;padding:3px 10px;text-align:left;white-space:normal;word-break:break-word;text-shadow:0 1px 0 #000;box-shadow:...`）；host 挂 `document.documentElement`（不在 body 内，body 文本遍历/统计不受污染）。
- `placeTypeOverlay(box, el)`：取 `el.getBoundingClientRect()` 作 `minWidth/minHeight`（≥原文字区域、自动换行），先放 0,0 测尺寸再夹到视口 `8px` 内，保持覆盖原文区域。
- `updateTypeOverlay()`：`if (!stats.enabled) hide box; return`；查 `#luminati-ui .lu-dialog.is-open .lu-dialog__text`；无元素 → `hideTypeOverlay()` 重置 key；`raw=(el.innerText||el.textContent||'').trim()`、`key=norm(raw)`、`h=key?dict[key]:undefined`；无命中 → 隐藏；命中 → 首次/换句设置 `box.textContent=h; display:block; place...`，若 `typeKey!==key` 则 `typeKey=key; stats.typewriterHits++; stats.hits++`；同句仅重定位不重复计数。所有分支 try/catch 吞咽，不抛异常。
- `hideTypeOverlay()`：`display:none`、`typeKey=''`。`__gtboxDispose` 移除 host 并清类型变量。
- 调用点（最小）：`startDom()` 初次 `updateTypeOverlay()`；现有 `domObserver` callback 末尾 `try { updateTypeOverlay(); } catch(e){}`；`catchTimer` 兜底扫描末尾同样调用；`__gtboxSetEnabled(on)` 中 `walk/walkAttrs` 后调用（关闭隐藏/开启恢复）；`__gtboxStats()` 追加 `typewriterHits: stats.typewriterHits || 0`、`typewriterOverlay: !!(typeBox && typeBox.style.display !== 'none' && typeBox.textContent)`。
- 明确注释 `// shortcut: 只覆盖 Luminati 已打开对话框正文 .lu-dialog__text 的整句（不做 ask 文本/选项/动态未收录台词），需要时再扩展。`
- `src\GTBox.App\SelfTest.Injection.cs`：新增 1 条 Check 断言脚本含 `updateTypeOverlay`、Luminati 选择器、`attachShadow`、`el.innerText || el.textContent`、`typewriterHits`/`typewriterOverlay` 字段、observer/setEnabled 调用（共 4 个匹配点）。

**取舍**：未选择原地改 `span.lu-c`（去重分配译文/清空/改字符）——会与 `_glyphs` 索引、`_revealed` 计时、`is-on` 逐字动画、word wrapper 换行、翻译长度变化耦合，风险大且非“只读”。只读 overlay 不碰任何游戏节点状态；代价是覆盖原文区域（非双语并排），且只处理已收录整句。

## 4. 真机证据（隔离 Debug `app-r6`、21 键 `seed-r6-typerwriter.project.json`）

环境：共享工作树 HEAD `38cf2a3` + 本轮 2 文件改动，`dotnet build -c Debug --no-restore` 0 error；`new-electron\app-r6` 为 Debug 输出副本（不含 data/selftest-work）；游戏隔离副本 `new-electron\games\electron-sunmeadow`；每轮独立 data/runtime home；无 Provider/无外网请求由本任务发起。种子基于真实 extract-r5 15,698 段项目，映射 title/choice/欢迎段落/含 Patreon 句/版本行 + 世界旁白 line1-5/7 + 其它 UI 共 21 个原文键（`seed-r6-typerwriter.map.json`）；旁白 line6 未在词典→用于验证无命中安全隐藏。

### 4.1 `round6-overlay`（`round6-overlay-verify.ps1`；`docs\evidence\electron-sunmeadow\round6-overlay\`）
- `title-before`：body 全部标记中文（`【GT测试】阳光牧场/你的农场/08:00/清晨/N/春春丸开发 · v0.38.2版/阳光牧场标题/感谢游玩/整段两句/含 Patreon 句/赞助开发者/继续游戏`）；`overlayHost=false; typewriterOverlay=false; typewriterHits=0; hits=19`。
- `choice-after-continue`：body=`【GT测试】阳光牧场标题 | 【GT测试】回到农场，回到她的身边 | 继续游戏 | Sunmeadow Ranch · 0:03:07 | 新的旅程 | 选择 | Space | 开始 | 【GT测试】春春丸开发 · patreon.com/c/ChunchunmaruDev | L | 【GT测试】开发者工具 …`；overlay 无（`overlayDisplay` 空/false）、`typewriterHits=0; hits=26`。
- 按 Space→世界旁白：
  - line1（`r6-line1-*.png/.ocr.*`）：OCR zh=`Sunmeadow Ranch 〖测试〗阳光牧场 〖GT测试〗五年来，伊森在城市工作一一远离家乡，远离妻子克莱尔。`（BOX 98,793,637×21；上方 `〖测试〗阳光牧场` 为 HUD 标记译文）；OCR en 仅 `Sunmeadow Ranch (GTilJEtl`，无英文旁白。PrintWindow `meanLuma=100.41 std=52.36 colors=2649`；screen `100.51/52.92/2719`。
  - line2（`r6-line2-*`）：DOM `overlayText=【GT测试】他们在他离开前不久结了婚。从那以后，他们的婚姻只存在于电话屏幕和每月一次的探望里。`、`overlayDisplay=block`、`overlayRect=68,737,996,64`（textRect `68,737,896,64`）；原 `text` 仍英文 `They married just before he left. Since then, …`；spans=88，on=4（early）→28（mid）→70（stable）；`firstSpan=<span class="lu-c is-on">T</span>`；stats `hits=30, typewriterHits=2, typewriterOverlay=true`。OCR zh 整句中文（BOX 98,777,949×21），OCR en 仅 `Sunmeadow Ranch`；pw `101.17/53.58/2740`、screen `101.14/53.28/2734`。
  - line3（`r6-line3-*`）：overlay=`【GT测试】克莱尔留了下来，独自经营阳光牧场——他已故父亲留给他们的小农场。`、display=block；原 text 英文 `Claire stayed behind and ran Sunmeadow Ranch —…`；spans=86、on=74（随后 toggle-off 时 86/86）；hits=31/twHits=3/twOverlay=true；OCR zh 整句中文（BOX 98,777,763×21），OCR en 仅 `Sunmeadow Ranch`。
  - 开关：`window.__gtboxSetEnabled(false)` → `overlayDisplay=none, typewriterOverlay=false`，hits=31/twHits=3、spans86/on86 原样；`true` → `overlayDisplay=block, typewriterOverlay=true`，hits仍31/twHits仍3（不重复计数）、overlayText 仍第3句中文。`toggleReturn={off:true,on:true}`。
  - DeepProbe（line2 稳定后 `r6-deep-line2.json`）：`installed:true enabled:true hits:30 twHits:2 twOverlay:true nodes:1120 enNodes:166 enHits:23 uiHits:11 looked:2690 misses:2581`；events `Runtime.consoleAPICalled/info` `[Luminati] content text: zh/campaigns/sunmeadow-ranch: not in the index — stays English` + `warning THREE.WebGLProgram … X3557 …`；`exceptionThrown=0; Log.entryAdded=0`；`summary` 见文件。
  - Harness（`result.json`）：**PASS** `gameGone=1805ms, overlayGone=1805ms, mainForeground=1163ms, aliveGame=[], residualAfterExtra2s=[], mainAfter.isForeground=True`，`appExe=…\new-electron\app-r6\GTBox.exe`。
  - 注：本脚本 line1-early/mid/stable 三个短超时(180ms)采样返回空（首次进入重负载时 CDP evaluate 回复慢于 180ms），故 line1 DOM 状态改用下方 `round6-advance` 的 line1-dom 采样；line1 的中文像素/OCR/统计已由此处截图与 line2 early 的 twHits=2 证明。

### 4.2 `round6-advance`（`round6-advance-verify.ps1`；`docs\evidence\electron-sunmeadow\round6-advance\`）
- `line1-dom`（Space 后 1.9s）：`luRoot=lu-root lu-root--story lu-root--nohud lu-root--dialog`、`dlgClass=lu-dialog lu-stage is-open`、spans=68、on=37（仍在打字中，后续完成）、`innerText`=英文原句；**overlayDisplay=block、overlayText=`【GT测试】五年来，伊森在城市工作——远离家乡，远离妻子克莱尔。`、overlayTextInBody=false、hits=29、twHits=1、twOverlay=true**；body 含 HUD `【GT测试】阳光牧场|【GT测试】你的农场` + 英文原句。`r6adv-line1-*.png/.ocr.*`：OCR zh=`Sunmeadow Ranch 〖GT测试〗五年来，伊森在城市工作一一远离家乡，远离妻子克莱尔。`（BOX 98,793,637×21）；OCR en 仅 `Sun meadow Ranch`；pw `100.16/52.95/2704`、screen `101.35/52.96/2710`。
- 持续真实 Space（每次间隔约 1.25s，模拟 skip/next）：共 10 次后停止，`dialogClosedDetected=true`、errors=0：
  - `press-1`: line2 spans=88 on=40 overlay line2 中文 twHits=2 hits=30；`press-2`: on=88（打完后按 Space 仍是/推进过程）twHits2；`press-3`: line3 spans86 on53 overlay line3 中文 twHits=3 hits=31；`press-4`: on=86 twHits3；`press-5`: line4 spans75 on55 overlay `【GT测试】就在昨天，伊森所在的公司宣布裁员，他的名字在名单上。` twHits=4 hits=32；`press-6`: line5 spans91 on52 overlay `【GT测试】带着一个包和遣散费，伊森坐上夜班车回家。现在是早晨，他还没告诉克莱尔。` twHits=5 hits=33；`press-7`: on=91 twHits5；`press-8`: line6 spans33 on33，overlay=`display=none`、twOverlay=false、twHits仍5、原英文 `...The farm looks just like I remember. | Ethan`（**无词典安全回退，无覆盖**）；`press-9`: line7 spans50 on48 overlay `【GT测试】也许失去那份工作并不是终点，也许这正是回家的路。` twHits=6 hits=34；`press-10`: `luRoot=lu-root lu-root--story`（**无 `--dialog`/无 `--nohud`**）、`dlg='lu-dialog lu-stage'` 无 `is-open`、spans=0、overlayDisplay=none、overlayText 保留上次文本但隐藏、twOverlay=false、twHits6 hits34；`final` 同稳定。**说明：原 typewriter 的 typing→complete→advance 交替（on 数递增/完成）与对话结束生命周期完全正常，overlay 随之换句/隐藏。**
  - 对话关闭后自由 HUD 出现：body=`【GT测试】阳光牧场 | 【GT测试】你的农场 | 08:00 | 清晨 | 操作 | WASD | 移动 | Shift (tap) | 奔跑 | Space | 交谈／查看 | F | Enter | 选择回答 | Q | E | 旋转镜头 | Z | X | 缩放（或滚轮） | N | Tab | 世界地图 | B | 日志 | I | 背包 | O …`（其余见 `r6-advance-result.json`）。`r6adv-final-*.png/.ocr.*`：OCR zh 识别 `测试〗阳光牧场`、`〔釘试〕你的农场`、`旋转镜头`、`缩放（或滚轮）`、`日志`、`存档/读档`、`日历`、`狩猎图鉴`、`拍照模式`、`音乐`、`隐藏操作说明`、`08:00 清晨`；OCR en 仍识别 `Mon • Spring 1`、`Stamina`、`Feed`、`Water 0/12`、`Go inside…Claire` 等 HUD 数值/目标英文（该轮种子未映射这些 HUD 键；DOM 可译性存在，后续扩充词典即可，不属于逐字对话问题）。pw `98.98/54.63/2655`、screen `100.25/54.71/2669`。
  - Harness（`result.json`）：`status=OBSERVED`；`gameGone=1653ms, overlayGone=1653ms, mainForeground=1071ms, alive=[], residual=[]`；`foregroundSeq`: t+2 覆盖层 → t+1071 我方主窗 `0x3B0378` → t+9073 被 `B.0.10.4.1`(Game) 抢前台（其他并行 agent 游戏窗口）故末检 `mainAfter.isForeground=False`；`foregroundAfterExtra2s='GTBox — 游戏翻译工作台'` 且 `mainAfterExtraFg=True`（after extra2s 恢复/为主窗）。**非回主窗失败**；`round6-overlay` 无抢焦 PASS 轮为准。

### 4.3 其他回归
- 标题/欢迎页/整段/含 Patreon/Continue：`title-before`、`choice-after-continue` body 均带标记中文；OCR choice zh（`r6-choice*.ocr.zh.txt`）读到 `试回到农场，回到她的身边 / 继续游戏 / 新的旅程 / [测试]春春丸开发 · patreon… / 画面设 / 开发者工具`；overlay 不出现于标题/选择。
- 关闭：本轮 WM_CLOSE 在 overlay 活跃的世界 intro（`round6-overlay`）和推进后自由 HUD（`round6-advance`）都完成游戏/覆盖层退出+主窗回前；`endgame` 按钮路径本轮未重跑（上一轮已验；本轮改动不触及 ElectronHostController/进程树），如实列未验。
- selftest：Debug 隔离运行 1455/1455 全过 exit=0（`tools\compat-electron-sunmeadow\selftest-r6.log`；日志 `new-electron\data\selftest-r6\logs\selftest-20261222-051624.log`）；任务基线 1452，本轮仅新增 1 条 Check，总计数 +3 中其余 +2 来自共享工作树并行改动（未触碰）。

## 5. 未验 / 已知限制 / 风险

1. **只覆盖 Luminati 对话框正文 `.lu-dialog__text` 的整句精确词典命中**：`.lu-dialog__ask-text`（选项/提问区）未覆盖；角色名/说话人 name、toast、emote/bark、标题、journal/inventory 等其他 UI 仍走原逐节点翻译；动态未收录台词（如 line6 `...The farm looks just like I remember.` 本轮种子无键）没有 overlay，保持英文原文（已验证安全回退、无乱码/无残留）。若词典只有片段或大小写/标点不同，`dict[norm(raw)]` 不中；不做模糊/句子拼接，避免误覆盖。
2. **覆盖而非并排双语**：overlay 深色底覆盖原文文字矩形，英文原句在下面继续正常打字但被视觉遮挡；若产品希望双语同时可见，需要改成旁边/上方字幕布局（placement 可调，本轮未做）。overlay 字号固定 21px/固定样式，未针对 4K/不同 DPI/窗口缩放做外观调优；`placeTypeOverlay` 仅在 mutation/兜底 timer/开关时重新定位，窗口大小变化且对话静止的极短动画期间可能未即时重排（catchTimer 仅 8×1.5s 后停止）。
3. **关闭动画 320ms**：Luminati `close()` 先移除 `is-open` 再 320ms 后清空文本；DOM observer 不监听 class 属性，overlay 在点击关闭后的这 ~320ms 还可能显示，直到文本清空 mutation 触发隐藏（实测第10次 Space 后立即采样已 hidden；未测逐帧）。可以后续加属性观察但会增加每字符 mutation 成本，本轮按最小改动不做。
4. **stats 语义变化**：新增 `typewriterHits`（每新句整句 overlay 命中次数）、`typewriterOverlay`（当前显示 bool）；`hits` 每新句 +1，不按 68/88 字符重复计数；原有逐节点 `looked/misses` 仍把这些单字符算 miss（所以 `looked` 仍会增加）。旧消费者若严格校验 `__gtboxStats` JSON 字段集合可能需知悉新增字段（主机解析为 JsonNode/字符串，无影响）。`nodes` 因 host 挂在 documentElement 下动态 +1（如 1119→1120），只是计数包含 overlay host，不影响游戏 DOM。
5. **仅 Luminati 适用**：选择器 `#luminati-ui .lu-dialog.is-open .lu-dialog__text` 为该游戏 UI 专用；其他 Electron/Twine/WebView2 游戏不会命中（若某游戏恰好有同 id/class 才会执行，概率极低）；`RuntimeInjection` 共享 WebView2/MV/MZ，本改动不改变它们已有行为（MV/MZ canvas 不会出现该 DOM；selftest 旧断言全过）。未对其余 Luminati 游戏（若有）做回归。
6. **DeepProbe 窗口限制**：console 结论来自 line2 稳定后 `Runtime.enable/Log.enable/Page.enable` 的 1.5s 窗口（2 条游戏侧 info/warning、exception 0）；未捕获 overlay 首次安装/前几毫秒的瞬时 exception（代码全程 try/catch，且真机 3 句/7 句流程正常）；未独立持续 console 流。多轮真实运行 `errors=0`（脚本侧）与 `exception=0`（deep）。
7. **外部并发**：`round6-advance` 在 WM_CLOSE 后 9s 被并行 `B.0.10.4.1` 游戏窗抢前台（harness OBSERVED），前 1.07s 主窗已回前、residual=[]、after extra2s 主窗前台；`round6-overlay` PASS 为无干扰主证据；`round6-observe` 同 OBSERVED 因并发，仅作只读 DOM 时序证据。
8. **未验**：`endgame`（覆盖层「结束游戏」按钮）本轮未重跑（上轮已 PASS）；不同窗口尺寸/分辨率下 overlay 布局、真实翻译质量（本轮均 `【GT测试】` 标记）、真实玩家存档/关闭后重开（本轮未操作存档；脚本只读叠加不改存档/游戏状态字段）。未把试验代码以外的方案（原地 span 改写）合并。

## 6. 证据/工具索引

- 报告：`docs\evidence\electron-typerwriter-2026-12-22.md`（本文件）。
- 只读 JS 提取/脚本：`new-electron\work-asar\r6\engine-BEE8ngog.js`（及 `RanchSystem-DEdHLsp6.js` 等），分析脚本 `new-electron\work-asar\r6_search.py`、`r6_inspect.py`、`r6_dialog.py`、`r6_dialog2.py`、`r6_intro.py`（只读隔离副本）。
- 只读 DOM 时序：`docs\evidence\electron-sunmeadow\round6-observe\observe-result.json`（H1.87.28 Release `app-1.87.28`，180/500/1100/2200/4000/6000ms 采样；`round6-observe.ps1`）。
- 字幕层真机验证：`docs\evidence\electron-sunmeadow\round6-overlay\`（`result.json PASS`、`r6-verify-result.json`、`r6-deep-line2.json`、`r6-line1/2/3-printwindow.png`、`-screen.png`、`.ocr.zh.txt`/`.ocr.en.txt`、`r6-choice*`）。
- 完整推进/隐藏/自由 HUD：`docs\evidence\electron-sunmeadow\round6-advance\`（`result.json`、`r6-advance-result.json`、`r6adv-line1-*`、`r6adv-final-*`、`timeline.txt`）。
- 工具：`tools\compat-electron-sunmeadow\round6-observe.ps1`、`round6-overlay-verify.ps1`、`round6-advance-verify.ps1`、`seed-r6-typerwriter.project.json`/`.map.json`、`last-round6-*.log`、`round6-*-out.log`、`build-r6.log`、`selftest-r6.log`。
- 源码 diff：`git diff -- src/GTBox.Core/Runtime/RuntimeInjection.cs src/GTBox.App/SelfTest.Injection.cs`（仅此 2 文件 +78 行；未改 ElectronAdapter/ElectronHostController/版本/其它引擎）。
