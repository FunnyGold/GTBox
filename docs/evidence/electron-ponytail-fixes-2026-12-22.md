# Ponytail-review P1/P2 修复（Electron RuntimeInjection 内联拆译 / ElectronAdapter 模板常量折叠）2026-12-22

task-124。**已重新加载并遵循 `skill ponytail`（full）**：先读 review 证据与当前调用方，最小修复、新增最小断言、Node 假 DOM 复现 FAIL→PASS、真实 Electron DOM 回归；保留 task-122 typewriter overlay（`RuntimeInjection.cs` 原 +69 行未被覆盖）。未改其它引擎/版本、未 commit/push/Release/签名、未碰原件/H 数据、不联网。

## 1. 结论

- **P1 已修**：`walkInline` 拆译的文本节点被 `inlineOwned`（WeakSet）接管，`applyNode` 同步/后续调用发现归属标记时**不再用片段原文 `translateText` 覆盖**整句拆译；关闭时按 `orig` 还原、重开由 `walkInline` 重新拆译。`walkInline` 同时支持“译文把内联锚点词也译了”的情况（用锚点词自己的 `dict[norm(token)]` 译文定位并把锚点文字译出、保留 `<b>` 标签），修订 `shortcut:` 注释。
- **P2 已修**：`ElectronAdapter.ExtractTemplateUiTexts` 的 `${ident}` 常量折叠只在 **JS 代码区** 找 `ident =`，搜索前把模板字面量与普通引号字符串整体抹成等长空格，再从原文读取 `=` 后紧跟的字符串字面量；HTML 属性 `id="app"` / 字符串内属性不再被当 JS 常量。有效的 `xn=\`0.38.2\`` → 版本行行为保留。
- **验证**：Node 假 DOM（真实生成的注入脚本）`ALL_PASS` 16/16 断言；同一脚本对 review 旧脚本跑出 6 个 FAIL（T1/T2 初始/observer/重开）；真实 Electron 标题页 DOM 在 app-r7 + 冲突种子下 `before/on` 整句中文 + `<b>` 锚点中文、无 `【P1冲突】`、off 完整还原原文；提取条数 15,698→15,689（-9 条旧误折动态残句），版本行/旁白仍在；完整 Debug selftest **1468 / 1468 全部通过 exit=0**（共享树当前实际数，含我们 +2 Check）。
- 未改 `ElectronAdapter` 之外的提取逻辑；未改 task122 的 typewriter overlay 代码（随后已通过真实回归与 selftest；真实回归证据见 §4）。

## 2. 代码改动（最小）

### 2.1 `src\GTBox.Core\Runtime\RuntimeInjection.cs`（相对 task-122 版本仅 +28 行左右，overlay 保持）
- `const inlineOwned = new WeakSet();`（inline 区块内）。
- `applyNode(n)` 在 `stats.looked++` 后：
  ```js
  if (inlineOwned.has(n)) {
    if (!stats.enabled) { const back = orig.get(n); if (back !== undefined && n.nodeValue !== back) n.nodeValue = back; }
    return;
  }
  ```
  位于 `orig.has(n)` 之前：启用时保持 walkInline 结果（同一同步 `walk`/后续 MutationObserver characterData 都不再覆盖）；关闭时还原原文。
- `walkInline`：
  - 锚点译文：`let tokenOut = token; let pos = h.indexOf(token); if (pos < 0) { const th = dict[norm(token)]; if (!th) continue; tokenOut = th; pos = h.indexOf(tokenOut); if (pos < 0) continue; }`，前后片段按 `tokenOut` 切分。
  - `setNodes` 中对每个受控节点 `inlineOwned.add(n)`；`setNodes(beforeNodes, before); setNodes(afterNodes, after);` 后 `for (const n of inside) inlineOwned.add(n); if (tokenOut !== token) setNodes(Array.from(inside), tokenOut);`
  - 注释更新为 `// shortcut: 只支持单层单内联片段且译文保留锚点原文或其词典译文；多链接/复杂改写先跳过…`。
- 保留 task-122 的 Luminati 只读字幕层（`ensureTypeOverlay/updateTypeOverlay/placeTypeOverlay/typewriterHits/typewriterOverlay`）逐字未删；只在其上方/下方插入 P1 逻辑。

### 2.2 `src\GTBox.Core\Engines\ElectronAdapter.cs`
- 新增 `TemplateQuotedRx`（单/双引号普通字符串，含转义处理）。
- 常量解析前：
  ```csharp
  var jsCode = TemplateLiteralRx.Replace(js, m => new string(' ', m.Length));
  jsCode = TemplateQuotedRx.Replace(jsCode, m => new string(' ', m.Length));
  ```
- 每个 `${name}` 在 `jsCode` 中用 `(?:^|[;,{(\s])name\s*=` 找**标识符赋值**（末尾不吃空白，保持位置可读原文）；`p=am.Index+am.Length`，在原文 `js` 跳过空格/tab 后要求紧跟 `` ` ``/`'`/`"`，取同引号结束的 1–80 字符字面量，拒绝 `$`、`\`、换行/CR；有效才 `consts[name]=value`。
- HTML 属性（位于模板字面量内）在 `jsCode` 被抹为空格，`id="app"` 不再命中；`xn=\`0.38.2\``（代码区 `xn=`）仍正常折叠。

### 2.3 自测（`SelfTest.Injection.cs` / `SelfTest.Electron.cs` 各 +1 Check）
- 注入：断言脚本含 `const inlineOwned = new WeakSet();`、`if (inlineOwned.has(n)) {`、`inlineOwned.add(n);`、`const th = dict[norm(token)];`、`setNodes(Array.from(inside), tokenOut);`。
- 提取：新增样本 `const h=\`<div id="app">Welcome</div>\`;const t=\`Player ${id} joined\`;const who="Guest";const u=\`Hello ${who}\`;`，断言输出含 `Welcome`、`Hello Guest`，不含 `Player app`/`${id}`（旧代码输出 `Welcome | Player app joined | Hello Guest` → FAIL；修复后 `Welcome | Hello Guest` → PASS）。

## 3. 验证证据

### 3.1 Node 假 DOM（真实注入脚本；`tools\compat-electron-sunmeadow\r7_node_check.js`）
- 脚本由 `r7-scriptgen` 调用真实 `RuntimeInjection.BuildScript` 生成（新 Core.dll，28,747 字符）。
- 用 review 同款最小 fake DOM（TextNode/Element/Body、TreeWalker、MutationObserver），追加断言、toggle、observer 及 `<b>` 保留检查：
  - 对 **fix 后脚本**：`ALL_PASS`，exit=0，16/16 PASS：
    - T1 `Play now <b>Patreon</b>`（词典 whole `Play now Patreon→现在开始支持 Patreon` + 前缀 `Play now→立即`）→ **`现在开始支持 Patreon`**（旧为 `立即 Patreon`）。
    - T2 `Click <b>here</b> to continue`（whole `→点击这里继续` + `here→这里`）→ **`点击这里继续`**（旧为 `Click 这里 to continue`）。
    - T3 `Line one.\nLine two.` → `第一行。\n第二行。`；T4 `Continue\n` → `继续\n`。
    - 模拟 MutationObserver `characterData` 后 T1/T2 仍整句译文；`__gtboxSetEnabled(false)` → T1 `Play now Patreon`、T2 `Click here to continue`、T3/T4 原文；`true` → 全部重新译回；`<b>` 标签均保留。
    - stats: `installed:true,enabled:true,hits:6,sentenceHits:2,enNodes:6,enHits:6,typewriterHits:0,typewriterOverlay:false`。
  - 用同一 harness 跑 review 旧 `tools\ponytail-review-round6\bin\head_injection.js`：6 个 FAIL（T1/T2 初始、observer 后、重开后）、与 review 报告一致；证明测试能复现 FAIL→PASS。
  - 输出保存：`tools\compat-electron-sunmeadow\r7_node_check.out.txt`。

### 3.2 P2 直接 harness 与真实 extract
- `r7-p2check`（直接调用 internal `ElectronAdapter.ExtractTemplateUiTexts`）：`OUT: Welcome | Hello Guest`（旧 DLL 时为 `Welcome | Player app joined | Hello Guest`）；`id match in masked: False`；同时 `TemplateQuotedRx` 正常工作，`who="Guest"` → `Hello Guest` 仍可折。
- 注意：本轮首次默认增量构建后曾误读到旧 Core.dll（并发构建覆盖产物导致 P2 旧行为/单测1失败）；执行 `dotnet build -t:Rebuild` 后 Core.dll 时间 05:51:18，`r7-p2check` 输出正确，完整 selftest 全过。**最终有效性以 fresh rebuild 产物为准**；app-r7 也已用 fresh 产物覆盖（GTBox.Core.dll 2037760 B 05:51:18 / GTBox.dll 2353664 B 05:51:31）。
- 真实 `extract --engine electron`（fresh CLI + fresh Core，隔离 `data\cli-extract-r7b`）：**15,689 条**（JS 文案 2,732；模板 `el-js-tpl-*` 2,698），较修复前 15,698 少 9 条。9 条均为旧常量误折产生的残缺/错误模板句：`Harvest warm`、`Cut down warm`、`Slot warm — empty`、`Good morning, sleepyhead! Up you get — I made sick. Let's eat together?`、`I saw down ripe crop(s) in the field! Don't let them go to waste.`、`THREE. is compared to a word, not a number`、`Mouseground`、`Unable to preload CSS for THREE.`、`Unable to determine texture byte length for centripetal format.`（旧把无关字面量/属性值折进 `${…}`）。**有效键保留**：`A GAME BY CHUNCHUNMARU DEV · v0.38.2` 1 条、`For five years, Ethan worked in the city — …` 1 条、`They married just before he left…` 等旁白仍在；未解析动态模板仍跳过。

### 3.3 真实 Electron DOM 回归（`round7-dom` / `round7-dom2`；`docs\evidence\electron-sunmeadow\round7-dom*\`）
- 环境：Debug `app-r7`（fresh）复制隔离；`seed-r7-p1.project.json`（以 seed-r6 为基底，改动实际标题页内联句：whole→`【GT测试】在 【测试】赞助平台 关注开发进展，第一时间看到最新更新，并帮助改善制作这款游戏的硬件。`，另追加 `Follow the development on`→`【P1冲突】立即`、`Patreon`→`【测试】赞助平台`，用于真实游戏标题页 `<div>Follow the development on <b>Patreon</b> to see…</div>`）。
- `round7-dom2\r7-dom-result.json`（实际 Chromium DOM）：
  - `before`: 内联 `<div>` outerHTML=`<div style="font-size:19px;…">【GT测试】在 <b style="color:#ff7a5c">【测试】赞助平台</b> 关注开发进展，第一时间看到最新更新，并帮助改善制作这款游戏的硬件。</div>`；`bolds=[【测试】赞助平台]`；**无 `【P1冲突】`**（旧代码此处会被覆写为 `【P1冲突】立即…`）；`stats.enabled=true, hits=20`。
  - `__gtboxSetEnabled(false)`：返回 false（禁用态），body 完整还原英文原句 `Follow the development on Patreon to see…`、`bolds=[Patreon]`、`enabled=false`、hits=20。
  - `__gtboxSetEnabled(true)`：返回 true，内联 div 再次为整句中文 + `<b>` 内 `【测试】赞助平台`、`bolds` 同前、enabled=true、hits=20（不重复计数）。
  - 标题页全页依然中文（含整段 `【GT测试】Sunmeadow Ranch 由独立开发者制作…`、`【GT测试】感谢游玩`、版本行 `【GT测试】春春丸开发 · v0.38.2版` 等），无回归。
- `round7-dom\r7-title-printwindow.ocr.zh.txt`（首轮标题渲染稳定时的 PrintWindow OCR）：识别 `（测试〕在 〖测试〗赞助平台 关注开发进展，第一时间看到最新更新，并帮助改善制作这款游戏的硬件。`（像素 meanLuma=28.03/std=29.26/colors=142）→ 真实屏幕像素确认整句/锚点中文；`round7-dom2` OCR 抓在加载页（准备就绪）不用于标题证据。
- 关闭回主窗：`round7-dom` **PASS**（`gameGone=1458/overlayGone=1458/mainForeground=1458/residual=[]/mainAfter.isForeground=True`）；`round7-dom2` **PASS**（`gameGone=1586/overlayGone=1586/mainForeground=1586/residual=[]/mainAfter.isForeground=True`）。
- `round7-dom` 首轮 off/on 读取 500ms 超时导致 `on` 快照为空（非功能失败）；将超时增大到 1.8–2.2s 的 `round7-dom2` 得到完整 off/on 证据，以上为准。

### 3.4 回归 / selftest
- 完整 Debug `--selftest`（隔离 data `new-electron\data\selftest-r7b`，fresh rebuild）：**1468 / 1468 全部通过，exit=0**（日志 `tools\compat-electron-sunmeadow\selftest-r7.log`；共享树还含 Lona/RenPy 等并行改动，任务基线 1455；本任务新增 2 条 Check；首轮 1466/1468 的 2 个失败=①旧 DLL 导致的 P2 新断言 ②XUnity 并行检查；fresh rebuild 后均全过）。
- 关于 task-122 typewriter overlay：P1 修改只在 `applyNode` 增加 inlineOwned 分支、在 inline 区增加归属/锚点译文；overlay 的 69 行（`ensureTypeOverlay/updateTypeOverlay/placeTypeOverlay`、Luminati 选择器、`typewriterHits/typewriterOverlay`）逐字保留，selftest 旧的 overlay 断言仍 PASS，Node 假 DOM 脚本含新 overlay 代码运行无异常（stats typewriterHits:0/typewriterOverlay:false）；本轮**未重跑**完整世界旁白 OCR 可选验证（上次擦出的世界轮真机结果仍见 `round6-overlay`/`round6-advance`），selftest + DOM 已验证注入脚本正常/旧断言全过；此点如实未验。
- 提取条数回归：15,698 → 15,689（-9 误折残句；见 §3.2）；有效版本行/世界旁白/标题句均保留。

## 4. 未验 / 风险（如实）

1. **本轮未重跑**完整 Luminati 世界字幕 OCR/推进会话（task-122 已在上一轮通过；本轮只改了 inline 节点归属/锚点逻辑并新增 inlineOwned 分支，typewriter overlay 代码未动、selftest old 断言全过、Node 假 DOM 脚本含 overlay 初始化无异常）。如需绝对确认可再跑 `round6-overlay-verify`/`round6-advance-verify`（未跑因 lead 要求立即完成）；失败风险低但未实证。
2. T2 修复扩展为“锚点自身词典译文出现在整句译文时保留内联元素并替换其中文”；仍只在单内联子元素、译文保留锚点原文/或其直接词典译文时生效；多内联链接/片段不在词典/译文不保留锚点的情形仍按原逻辑跳过或仅逐节点译（`shortcut:` 已注）。
3. 常量折叠仍只在同文件、简单赋值、无转义/`$`/换行的字符串字面量；对象/解构/函数返回值/跨文件常量不解析；新的真实提取少了 9 条旧误折条目（其中若干旧条目本身是残缺错句），但也可能更保守地漏掉某些原可用的简单拼接（如 `Harvest ${quality}` 若变量来自非简单赋值则不再产出）；版本行/世界旁白等关键条目已确认保留。
4. 构建并发：最初增量 build 的 Core.dll 曾为旧产物（导致首次 selftest P2 断言失败）；已 `-t:Rebuild` 全量重编并更新 `app-r7` 副本。后续集成请以 fresh rebuild/干净构建为准，避免并行 build 覆盖 Debug 输出导致误判。
5. 未触碰 `ElectronAdapter` 其它提取分支（HTML 属性/实体/脚本样式）；P2 只修常量折叠来源误匹配。Node 假 DOM 是非浏览器最小桩，选择器/真实 DOM 行为由 `round7-dom2` 真实 Chromium 回归补足。未 commit/push/Release/签名/改版本；无我方残留进程。

## 5. 证据索引

- 报告：`docs\evidence\electron-ponytail-fixes-2026-12-22.md`。
- 代码 diff：`git diff -- src/GTBox.Core/Runtime/RuntimeInjection.cs src/GTBox.Core/Engines/ElectronAdapter.cs src/GTBox.App/SelfTest.Injection.cs src/GTBox.App/SelfTest.Electron.cs`（本轮相对 HEAD 包含 task-122 overlay 的 +69 行；本轮新增 P1/P2 的产品改动见 §2，未删除/覆盖 overlay）。
- Node 假 DOM：`tools\compat-electron-sunmeadow\r7_node_check.js`、`r7_injection.js`、`r7_node_check.out.txt`、`r7-scriptgen\`（脚本生成器）、`r7-p2check\`（P2 直接 harness）。
- 真实 DOM：`docs\evidence\electron-sunmeadow\round7-dom\`（`r7-dom-result.json`、`r7-title-printwindow.png/.ocr.zh.txt`、`result.json PASS`）、`round7-dom2\`（`r7-dom-result.json` 完整 before/off/on、`result.json PASS`）。
- 提取：`new-electron\data\cli-extract-r7b\projects\…project.json`（15,689 条）、`tools\compat-electron-sunmeadow\seed-r7-p1.project.json`。
- 构建/自测：`build-r7.log`、`build-r7-rebuild.log`、`build-r7-cli.log`、`build-r7-scriptgen.log`、`selftest-r7.log`（1468/1468，exit=0）。
- 工具脚本：`round7-dom-verify.ps1`、`r7-*`；review 证据：`tools\ponytail-review-round6\evidence.txt`、`bin\node_check.js`、`bin\head_injection.js`（只读引用）。
