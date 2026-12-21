# Electron Sunmeadow DOM 翻译补齐与硬编码 UI 提取（2026-12-22，task-109 / 1.87.26）

承接 `electron-sunmeadow-translate-2026-12-21.md`（H1.87.25 已证 DOM 注入生效；遗留段落第2/3句漏译、extract 漏欢迎页硬编码 UI、Continue 后未验）。**改代码前已调用 `skill ponytail`（full）并遵循**：最小完整改动、先读 `RuntimeInjection` 全部调用方与 `ElectronAdapter`/相关自测、不新增无关抽象/选项、必要自测不省、已知限制写 `shortcut:` 注释。

## 1. 结论速览

- **段落第2句漏译已修**（`RuntimeInjection.sentenceParts/bySentences`）：根因是 `sentenceParts` 把节点内 `\n` 当硬句界，而欢迎页节点原文为 `…Every update, every scene and every new feature\n        is built in my spare time.`，被拆成两段都不在词典。现在句末空白（含换行/缩进）归分隔符、句内换行不拆句；无标点/句内换行仍未命中整句时逐行回退并保留换行。真机旧逐句词典下第2句已译为 `【GT测试】每次更新、每个场景、每个新功能都在业余时间完成。`
- **内联 `<b>Patreon</b>` 拆句漏译已修**（新增 `walkInline` 兜底）：DOM 实为 `<div>Follow the development on <b>Patreon</b> to see …</div>`，逐文本节点永远匹配不到整句键。现在仅对“单个简单内联子元素”的宿主块，整段 `textContent` 精确命中词典且译文仍包含该内联文字（锚点）时，按锚点把译文前后段写回两侧原文本节点；**`<b>`/链接节点、文字、属性、事件均不动**；保留 `orig` 原文映射可随 `__gtboxSetEnabled` 还原；`hits/enNodes/enHits` 按实际改动节点计数；脚本/样式/输入/可编辑区与多内联/复杂结构跳过。真机旧词典下第3句整句译出、`<b>Patreon</b>` 保留：`【GT测试】在 Patreon 关注开发，第一时间看到更新，并帮助改善制作游戏的硬件。`
- **提取器已补硬编码欢迎页/UI**（`ElectronAdapter.ExtractTemplateUiTexts`）：根因是 `JsLiterals.Scan` 为防误伤**整体跳过反引号模板字符串**，欢迎页 `r.innerHTML=\`…\`` 与按钮标签 `` a(`Support on Patreon`) ``/`` a(`Continue`) `` 全被漏掉。现在对 `game/**/*.js` 的模板字符串：含真实 HTML 标签的按块/`<br>`拆句、去标签、内联标签并入整句；仅有 HTML 模板的同文件里的纯文案短标签（首字母大写、非驼峰/缩写标识符、无日志/CSS 符号）也收为 `Kind=runtime` 只读条目。**真实 `extract --engine electron`：12,991 → 15,677 条（JS 文案 34 → 2,720；新增模板 2,686）**；`Thank you for playing!`、`Support on Patreon`、`Continue`、两段完整欢迎页句子、`SUNMEADOW RANCH` 均已进入真实项目（核心 6 条新增；`A GAME BY … v${xn}` 因带 JS 插值跳过，保持英文）。
- **真实 CDP DOM + OCR 回归通过**（隔离 `app-r4` Debug，H1.87.26 源码 + 本轮改动；两轮种子）：
  - 真实 extract 种子（不再手写映射，62 条已译片段）：标题/按钮/整段两句/含 `Patreon` 整句全部带标记中文；仅 `A GAME BY CHUNCHUNMARU DEV · v0.38.2` 留英文；`WM_CLOSE`：`gameGone=1475ms/overlayGone=1475ms/mainForeground=1475ms/residual=[]`，**PASS**。
  - 旧逐句种子（专门压 bySentences+inline）：`__gtboxStats`: `installed:true enabled:true scriptVersion:"p0-3" hits:19 sentenceHits:6 uiHits:11 enNodes:123 enHits:14 nodes:962`，9 个可见节点带标记中文；console 2（游戏侧 Luminati/THREE 信息警告）exception=0；真实鼠标点「结束游戏」→确认：`gameGone=931ms overlayGone=0 mainForeground=0 residual=[]`，**PASS**；覆盖层 UIA `运行时翻译：开（点击关闭）`。
  - `zh-Hans-CN` OCR 从 `PrintWindow` 与 `CopyFromScreen` 1600×900 像素实际识别出“阳光牧场标题/感谢游玩/由独立开发者制作/每一次更新/每一次…新功能…业余时间完成/在 p•tr•on 关注开发进展…/赞助开发者/继续游戏/春春丸开发”等（OCR 对 `【GT测试】` 括号/GT 标记固有误读，DOM 精确文本为准）。
- **Continue 已真实点击**：标题页翻译后的按钮 `【GT测试】继续游戏`（viewport `662,576,261×52`）被系统鼠标点击后进入 **下一个开局/剧本选择画面**（非世界场景）：DOM 变为 `【GT测试】阳光牧场标题 / Coming home to the farm, and to her / 继续游戏 / 【GT测试】阳光牧场 / 新的旅程 / 选择 / Space / 开始 / A game by Chunchunmaru Dev · patreon.com/c/ChunchunmaruDev / L / Dev Tools / Graphics`；`__gtboxStats` `hits:21, enNodes:158, enHits:16, nodes:994`；OCR 同样识别到新画面（`继续游戏/阳光牧场/新的旅程/Space 开始`）。`Coming home to the farm, and to her` 是 DOM 可见文本、位于已提取的 `campaign.json#1/#3`，因测试种子只标了标题10键而未译，证明 DOM 翻译仍工作、后续剧情文本可走同一通道；**未继续按 Space 进入世界场景，游戏内对话/WebGL 画布文字覆盖边界未验**（见 §4）。
- **selftest**：新增 4 条断言（2 条模板提取、2 条注入脚本兜底）；隔离 `GTBox_DATA_DIR` 完整 Debug `--selftest` 实际 **1450 / 1450 全部通过**，exit=0（任务基线 1443；共享工作树有其他并行改动，本任务仅改下列 4 个源文件并新增 4 Check）。
- 未 commit/push、未改版本号/Release/签名，未触碰原件/H 真实数据；所有真机运行使用 `new-electron\app-r4`（Debug 构建副本）与独立 `data\runtime`。

## 2. 代码改动（仅约定写作用域）

| 文件 | 改动 |
|---|---|
| `src\GTBox.Core\Runtime\RuntimeInjection.cs` | `sentenceParts`：句末标点后的空白（含 `\n/\r/缩进`）全部并入 `sep`，删除把 `\r/\n` 硬切句的分支；`bySentences`：单句无换行仍直接返回 null，含换行的未命中段按 `/(\r?\n)/` 逐行回退（未命中的换行/缩进原样保留）；新增 `INLINE_HOSTS/INLINE_TAGS/textNodesOf/walkInline` 兜底，`walk(root)` 对 Element 先 `walkInline(root)` 再逐文本节点 `applyNode`。含 `shortcut: 只支持单层单内联片段且译文保留锚点字样；多链接或被改写的锚点先跳过，需要时再做跨节点对齐。` |
| `src\GTBox.Core\Engines\ElectronAdapter.cs` | 新增 `ExtractTemplateUiTexts(string js, ExtractionOptions options)`（`internal` 供自测）：`TemplateLiteralRx` 扫反引号模板；`TemplateHtmlTagRx` 严格判真实 HTML 标签（避免 GLSL `<`/`>`）；HTML 分支用 `\u0001` 作块/`<br>`/样式脚本分隔哨兵、去标签、解码基本实体后按块折空白；纯文案分支仅同文件存在 HTML 模板时启用，要求首字母大写、长度4–120、非驼峰/缩写标识符、无 `[]{}=;<>:/\\` 与数字，且 `LooksProse` 或 `^[A-Z][A-Za-z]{3,39}$`。带 `${…}`/`{{` 行跳过。`ScanJsUi` 在原有普通引号字面量之后追加 `el-js-tpl-*`、Locator `js-tpl:*`、Kind=`runtime`（只读）分段。含 `shortcut: 反引号用正则扫描（不解嵌套模板插值），只覆盖硬编码 HTML/纯文案标签；复杂 JSX/拼接 UI 需另做解析。` |
| `src\GTBox.App\SelfTest.Electron.cs` | 新增 2 条 Check：模板 UI 提取（`Thank you for playing!`/`Continue`/`Support on Patreon`/`Follow…Patreon…` 整句）；跳 `${xn}`/CSS/内联标签。 |
| `src\GTBox.App\SelfTest.Injection.cs` | 新增 2 条 Check：bySentences 句内换行归一分隔符 + 无标点多行回退；单内联锚点拆译只改文本节点/保留原标签/原文映射。 |

未改 `ElectronHostController`/`ElectronRuntimeSession`/`ReturnShellToFront`（关闭回主窗修复保留在 HEAD `22eb1d1/70a21a3` 系）；未写新选项/配置/抽象。

## 3. 提取器真机结果（真实 `extract`，隔离 `cli-extract-r4`）

命令：`src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe --cli extract --game new-electron\games\electron-sunmeadow --engine electron`（`GTBOX_DATA_DIR=new-electron\data\cli-extract-r4`，3s，exit0，不联网/不调用 Provider）。输出尾部：
`扫描 45 个 JSON（app.asar 内共 958 个文件），提取 15677 条（其中 JS 文案 2720 条，只读）`（改前 12991 条 / JS 34 条）。
- `game/assets/game-DadOw2v6.js` 新增模板条目（真实抽取，未手工追加）：`SUNMEADOW RANCH`、`Thank you for playing!`、`Sunmeadow Ranch is made by a solo developer. Every update, every scene and every new feature is built in my spare time.`、`Follow the development on Patreon to see the newest updates first, and to help fund better hardware for making this game — and the ones after it.`、`Support on Patreon`、`Continue`、以及开发者工具/设置标签（`Dev Tools`/`GRAPHICS`/`Render scale` 等）。
- 过渡版本曾把 GLSL 着色器行、`Dm/Am/Bb` 和弦、`[AudioSystem]` 日志、驼峰 three.js 名误收（19,830/16,350 条）；已用严格 HTML 标签判定、纯文案仅在含 HTML 模板文件+首字母大写+非驼峰/缩写标识符+无符号数字等过滤消除大部分；最终仍存在少量非欢迎页噪声（如 `ObjectCatalog` 的 `Linear/Reinhard/Cineon` 等 three.js 名、开发者工具标签），属 `shortcut:` 已知限制，不影响欢迎页核心条目；未做全文人工逐条审定。
- 仍未提取：`A GAME BY CHUNCHUNMARU DEV · v${xn}`（模板插值，实际 DOM 为 `v0.38.2`，静态键匹配不上；本轮刻意跳过）。真实用户仅靠 extract 时这一行仍英文；其余欢迎页核心句不再依赖手写映射。

## 4. 真机回归（CDP DOM/OCR/统计/关闭）

环境：`new-electron\app-r4\GTBox.exe`（共享工作树 Debug 构建 03:02 前，含本轮 4 文件改动；`build-r4.log`/`build-r4-cli.log` 0 error）；游戏隔离副本 `new-electron\games\electron-sunmeadow`；独立 data/runtime；`tools\compat-electron-sunmeadow\run-electron-sunmeadow.ps1`（H1.87.26 源码对应 `app-r4`，版本日志由 build-info 读取）。

### 4.1 `round4-extract`（真实 extract 项目作种子：`seed-r4-extract.project.json`，无额外手写键）
- 真实项目 15,677 段，仅给其中 10 个真实提取原文赋 `【GT测试】` 译文（62 个片段：14×Sunmeadow Ranch、3×SUNMEADOW RANCH、2×Your farm、1×Loading、37×Chunchunmaru Dev、Thank you、Support、Continue、整段两句、含 `Patreon` 整句）。`seed-r4-extract.map.json` 记录 10 键。
- 注入后 `document.body.innerText`（`06-cdp.json`/`06-cdp-late.json` evaluate，t+6.9s 与 late）：
  `【GT测试】阳光牧场 / 准备就绪 / 【GT测试】阳光牧场 / 【GT测试】你的农场 / 08:00 / 清晨 / N / A GAME BY CHUNCHUNMARU DEV · v0.38.2 / 【GT测试】阳光牧场标题 / 【GT测试】感谢游玩 / 【GT测试】Sunmeadow Ranch 由独立开发者制作。每一次更新、每一个场景、每一项新功能，都是我在业余时间完成的。 / 【GT测试】在 Patreon 关注开发进展，第一时间看到最新更新，并帮助改善制作这款游戏的硬件。 / 【GT测试】赞助开发者 / 【GT测试】继续游戏 / www.patreon.com/c/ChunchunmaruDev`
  → 真实 extract 键已覆盖欢迎页全部核心文本（整段、含内联整句）；**仅 `A GAME BY…v${xn}`（插值行）保持英文**。
- `zh-Hans-CN` OCR（`03-game-t19-printwindow.ocr.zh.txt` 与 `03-game-t19-screen.ocr.zh.txt`，PrintWindow/CopyFromScreen 同）实际像素识别：
  `〖 测 试 〗 阳 光 牧 场 标 题`、`试 〗 感 谢 游 玩`、`〖 研 测 试 〕 Sunm•adow Ranch 由 独 立 开 发 者 制 作 。 每 一 次 更 新 、 每 一 个 场 景 、 每 一 项 新 功 能 ， 都 是 我 在 业 余 时 间 完 成 的 。`、`（ GT 测 试 〗 在 p•tr•on 关 注 开 发 进 展 ， 第 一 时 间 看 到 最 新 更 新 ， 并 帮 助 改 善 制 作 这 款 游 戏 的 硬 件 。`、`（ 测 试 〕 继 续 游 戏` 等；en-US OCR 只剩 `Sunmeadow Ranch / A GAME BY c HUNCHUNMRRU DEU VO. 38.2 / www.patrean.com` 等拉丁/URL 行（`OCR(len=102~103)`），与 DOM 中仅版本行+URL 留英文吻合。标题页 PrintWindow meanLuma≈26.47–27.94/std≈26–29/colors≈127–131；CopyFromScreen 28.27/29.44/139。
- 关闭：真实鼠标未用，`WM_CLOSE` 独立游戏窗后 `gameGoneMs=1475`、`overlayGoneMs=1475`、`mainForegroundMs=1475`、`aliveGame=[]`、`residual=[]`、主窗 `isForeground=True`，`status=PASS`（`round4-extract\result.json`）。

### 4.2 `round4-sentences`（旧 `seed-title-translations.project.json`：逐句+整句混合，专门压 bySentences/inline）
- DeepProbe（t+19.77s，`06-cdp-deep.json`）：`statsRaw={"installed":true,"enabled":true,"enginePatchRequested":false,"scriptVersion":"p0-3","hits":19,"sentenceHits":6,"subHits":0,"attrHits":0,"enNodes":123,"enHits":14,"uiHits":11,"looked":2461,"misses":2369,"nodes":962,...,"enginePatched":false,"windowBasePatched":false,"bitmapPatched":false,"messageWrapped":false,"messageHits":0,"engineHits":0}`。
- 9 个可见带标记节点：`【GT测试】阳光牧场`、`【GT测试】你的农场`、`【GT测试】春春丸开发 · v0.38.2版`、`【GT测试】阳光牧场标题`、`【GT测试】感谢游玩`、**`【GT测试】Sunmeadow Ranch 由独立开发者制作。【GT测试】每次更新、每个场景、每个新功能都在业余时间完成。`**（第2句已译，旧轮只译首句）、**`【GT测试】在`**（内联锚点前文本节点；中间 `<b>Patreon</b>` 保留原文与节点）、`【GT测试】赞助开发者`、`【GT测试】继续游戏`。
- 完整 bodyText 中第3句为：`【GT测试】在 Patreon 关注开发，第一时间看到更新，并帮助改善制作游戏的硬件。`（旧轮为 `Follow the development on` + `Patreon` + 英文后半）；`<b>` 锚点保留、未破坏链接/标签（可在 `06-cdp-deep.json.structure.textNodes` 查 `B` 节点 `Patreon`）。
- Console：`Runtime.consoleAPICalled=2`（Luminati zh index missing info、THREE X3557 warning），`exceptionThrown=0`，`Log.entryAdded=0`；无异常。
- `zh-Hans-CN` OCR t19：`〖 测 试 〕 由 独 立 开 发 者 制 作 。 〖 研 测 试 ]` / `每 次 更 新 、 每 个 场 景 、 每 个 新 功 能 都 在 业 余 时 间 完 成 。` / `（ GT 测 试 〗 在 t，“n 关 注 廾 发 ， 第 一 时 间 看 到 更 新 …`（Patreon OCR 误读但中文整句已绘制）；标题页 PrintWindow meanLuma=28.48/std=30.56/colors=120（t+19）与 CopyFromScreen 28.85/30.98/136；t+12.9 PrintWindow 23.92/21.6/126（初渲染）。对比旧轮 H1.87.25 标题页 26.71/26.04/89、colors 89→120（新增第2句/内联句中文像素）。
- 覆盖层：真实鼠标点开面板，UIA 仍显示 `运行时翻译：开（点击关闭）`、`运行时统计`、`截图`、`结束游戏`、`关闭工具栏`（`round4-sentences` 日志；面板打开一次成功）。
- 结束游戏：真实鼠标点「结束游戏」→确认框 `结束游戏进程？`→WM_COMMAND IDYES（Pane 回退）→`gameGoneMs=931`、`overlayGoneMs=0`、`mainForegroundMs=0`、`aliveGame=[]`、`residual=[]`、主窗 `isForeground=True`，`status=PASS`。

### 4.3 Continue 实际点击（`round4-continue`，真实 extract 种子）
- 工具：后台运行 `run-electron-sunmeadow.ps1`（`app-r4` + `seed-r4-extract.project.json`），`round4-continue-probe.ps1` 通过 CDP 只读找到可见按钮 `{"t":"【GT测试】继续游戏","x":662,"y":576,"w":261,"h":52}`，Activate 我方游戏窗后 `WinProbe::RealClick` 屏幕坐标（clientScreen+中心）；5s 后重新读取 DOM、`Get-DeepProbe`、PrintWindow+CopyFromScreen+OCR（`06-after-continue-*`、`result-continue.json`）。
- 点击前 body：4.1 的已翻译欢迎页。点击后（`after.body`）：`【GT测试】阳光牧场标题 / Coming home to the farm, and to her / 继续游戏 / 【GT测试】阳光牧场 / 新的旅程 / 选择 / Space / 开始 / A game by Chunchunmaru Dev · patreon.com/c/ChunchunmaruDev / L / Dev Tools / Graphics`；可见按钮 `[Dev Tools] @(1466,770,100×33)`、`[Graphics] @(1471,728,95×33)`；`__gtboxStats` `installed:true, hits:21, sentenceHits:0, uiHits:11, enNodes:158, enHits:16, looked:2526, nodes:994`；console/exception 未另取（沿用同页面开启前证据）→ 页面确已切换到 **开局/剧本选择画面**，不是世界场景。
- `zh-Hans-CN` OCR 点击后（`06-after-continue-screen.ocr.zh.txt`）：`… Continuing home…` 英文段仍见，另识别到 `继 续 游 戏`、`… 酊 试 》 阳 光 牧 场`、`新 的 旅 程`、`Space 开 始`、`… Dev 。 patreon.com/…`、`Graphics Dev Tools` 等；与 DOM 变化吻合。
- 观察边界：`Coming home to the farm, and to her` 在 `campaign.json#1/#3` 是真实提取条目，但本轮种子只映射标题 10 键未映射它，所以留英文——说明进入后续画面后 DOM 文本仍可被 GTBox 替换，只要项目已翻译对应键。`新的旅程/选择/开始/继续游戏` 已是中文（游戏自带中文或 uiDict `next/continue` 等，不全是 GT 标记译文）。**未再按 Space/开始进入实际世界场景**；世界画面主要为 WebGL canvas（`#app` 仅一个 `canvas.luminati-canvas 1584×861 data-engine="three.js r186"`），DOM 替换不会改变 canvas 上绘制的地图/精灵/像素字；游戏内对话若在 `#luminati-ui` DOM 中理论上可走同一机制，但本轮未实际进入验证。**不宣称“游戏内全部翻译完成”**。
- 后台 harness 在本轮点击 Continue、进入下一画面后到点发 WM_CLOSE：`round4-continue\result.json` `status=PASS`（`gameGone=1221ms`、`overlayGone=1607ms`、`mainForeground=1607ms`、`residual=[]`）——新画面下关闭回主窗/无残留仍保持。

## 5. 未验 / 已知限制 / 风险

1. **仅到开局选择画面**：Continue 点击后未继续进入世界场景/对话；游戏内剧情文本、对话选项、canvas 覆盖边界未实证。需在下一轮用已翻译的 `campaign.json#1`（`Coming home to the farm, and to her`）及其后续条目再进入验证。
2. **句切分修复范围**：修复只影响 `bySentences`（整节点 `dict[norm(t)]` 命中优先不变、弱匹配顺序不变、未命中内容原样保留、换行在分隔符/未命中行中保留）。句内换行现视为软空白，若未来有原文故意用换行分隔两个无标点短句且整句未命中，会先整句不中再逐行回退（已保留旧逐行能力）；若整句词典键恰跨行则会按整句替换（预期）。自测仅源码标记断言，真实行为由两轮 Electron 真机 CDP/OCR 验证；未跑 Node 单测（环境无 node）。
3. **内联兜底范围（`shortcut:`）**：只处理宿主块恰有 1 个简单内联子元素（A/B/STRONG/EM/SPAN/BUTTON 等）且译文原样包含该子元素文字（锚点）的情况；译文把 `Patreon` 改写/删除、多内联链接（如两个 `<b>`/`<a>`）、内联子元素内还有块结构时**跳过不译**，不会破坏标签但会漏译此类结构。仅精确 `dict[norm(full)]` 命中，不走句子/子串/弱匹配；不覆盖整段被多个内联标签拆分的多句段落。
4. **提取器精度（`shortcut:`）**：模板字面量用正则扫（不解嵌套模板/转义反引号/JS 注释中假模板）；HTML 分支只看块级/`<br>` 边界与去标签文本，纯文案标签只在含 HTML 模板的同文件里识别，带 `${…}` 插值行跳过（欢迎页 `A GAME BY … v${xn}` 仍未提取，留英文）；多行模板中内联标签合并为整句，但若原 DOM 因动态拼接/条件渲染与静态句不同则可能不命中。仍有少量引擎/开发者工具/目录标签噪声（如 `Linear/Reinhard/Cineon`、`Dev Tools`、家具名）；本轮 15,677 条未逐条人工审核。抽取到非法/仅代码的误报风险已大幅收窄，但不能保证零噪声。
5. **测试译文非真实翻译**：全部 `【GT测试】` 标记，仅验证管线；`A GAME BY...` 版本行真实 extract 仍英文（可用手写键或后续支持插值）。不涉及真实 Provider/网络/翻译质量。
6. **OCR 局限**：`zh-Hans-CN` 对 `【GT测试】` 的方括号/`GT` 标记识别为 `（6T测试]`、`〖測試〗`、`釘测試`、`研测试` 等，中文正文可读；`Patreon` 在部分行被误读为 `t，“n`/`p•tr•on`。严格文本以 CDP DOM 为准，OCR+像素变化证明实际渲染。
7. **selftest 计数**：任务给基线 1443；本轮新增 4 条 Check（全部过）；共享工作树有其他 agent 并行改动，完整 Debug 自测实际 1450/1450 全过、exit=0；不能把 +7 全归本轮。未新增 C# 断言覆盖 JS 行为（Node 不可用）；真实 Electron 两轮 + Continue 探测为行为证据。
8. **隔离/清理**：Electron 仍自用 `%APPDATA%\Sunmeadow Ranch`（旧已知），未手动清该目录；未触碰原件/H 真实数据；本轮真机进程均退出/清理，`leftGamePids=[]`；后台任务已完成。工作树仅改/加本任务作用域内 4 个源文件、工具/种子/报告/证据；未 commit/push/Release/签名/改版本。

## 6. 证据索引

- 报告：`docs\evidence\electron-sunmeadow-translate-followup-2026-12-22.md`（本文件）。
- 真机 A（真实 extract 种子）：`docs\evidence\electron-sunmeadow\round4-extract\`（`result.json status=PASS`、`timeline.txt`、`06-cdp.json`、`06-cdp-late.json`、`03-game-t19-printwindow.ocr.zh.txt`、`03-game-t19-screen.ocr.zh.txt`、`03-game-t19-printwindow.png`、`03-game-t19-screen.png`）。
- 真机 B（旧逐句种子，bySentences+inline）：`docs\evidence\electron-sunmeadow\round4-sentences\`（`result.json status=PASS`、`06-cdp-deep.json`、`timeline.txt`、`03-game-t19-printwindow.ocr.zh.txt`、`03-game-t19-printwindow.png`、`05-overlay-panel.uia.json`、`05-confirm-dialog.json`）。
- Continue 实际点击：`docs\evidence\electron-sunmeadow\round4-continue\`（`result-continue.json`、`06-after-continue-deep.json`、`06-after-continue-printwindow.png/.ocr.en.txt/.ocr.zh.txt`、`06-after-continue-screen.png/.ocr.en.txt/.ocr.zh.txt`、`timeline.txt`）。
- 真实 extract 项目：`new-electron\data\cli-extract-r4\projects\b4c6a973c4d3b1de6d884b4e5ff12497.project.json`（15,677 段；含 `el-js-tpl-*` 2,686 条）；种子 `tools\compat-electron-sunmeadow\seed-r4-extract.project.json` + `seed-r4-extract.map.json`。
- 工具：`tools\compat-electron-sunmeadow\run-electron-sunmeadow.ps1`（版本日志读 build-info）、`CdpProbe.cs`、`CdpDeepProbe.ps1`、`round4-continue-probe.ps1`、日志 `last-round4-extract.log`、`last-round4-sentences.log`、`last-round4-continue.log`、`continue-probe-out.log`、`build-r4.log`、`build-r4-cli.log`。
- 自测：`tools\compat-electron-sunmeadow\selftest-r4.log`（完整 Debug 1450/1450，exit=0；隔离 data `new-electron\data\selftest-r4b`）；首轮 1449/1450 仅因新增断言写错 `if (!firstTime)`→实际代码 `if (firstTime)`，修正后全过。
- 源码 diff：`git diff -- src/GTBox.Core/Runtime/RuntimeInjection.cs src/GTBox.Core/Engines/ElectronAdapter.cs src/GTBox.App/SelfTest.Injection.cs src/GTBox.App/SelfTest.Electron.cs`。
