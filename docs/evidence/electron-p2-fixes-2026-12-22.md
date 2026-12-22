# Ponytail-review P2 修复：inlineOwned 写入值归属 / ElectronAdapter 注释、跨行、HTML 实体（2026-12-22，task-150 / 1.87.33）

**已重新加载并遵循 `skill ponytail`（full）。** 本轮只改 4 个文件：`RuntimeInjection.cs`、`ElectronAdapter.cs`、`SelfTest.Injection.cs`、`SelfTest.Electron.cs`（+51/−15）；未改 ask 新功能，保留 task-122 只读字幕层、task-124 P1 inline/常量化修复与旧行为。H1.87.33/HEAD `9b7fe990`；隔离调试/副本/数据；未 commit/push/Release/签名、未碰原件/H 真实数据/未联网；结束无我方残留进程。

## 1. 改动

### 1.1 `RuntimeInjection.cs`：`inlineOwned` 由 WeakSet 改为 WeakMap（node → 上次写入值）
- 声明：`const inlineOwned = new WeakMap();`
- `applyNode(n)` 开头先判 owned（放在空值 early-return 之前，保证被清空的 owned 节点禁用时也能还原）：
  ```js
  if (inlineOwned.has(n)) {
    if (n.nodeValue === inlineOwned.get(n)) {
      if (n.nodeValue && n.nodeValue.trim()) stats.looked++;
      if (!stats.enabled) { const back = orig.get(n); if (back !== undefined && n.nodeValue !== back) n.nodeValue = back; }
      return;
    }
    inlineOwned.delete(n);
    orig.delete(n);
  }
  const t = n.nodeValue; if (!t || !t.trim()) return; stats.looked++;
  ```
  - 仅当节点当前值仍等于 walkInline 写入值 → 保持 owned 跳过（避免 T1 被片段原文覆盖；禁用时按 `orig` 还原，仅限当前仍是写入值）。
  - 外部改写使当前值 ≠ 写入值 → 删除 owned 与旧 orig，回落普通 `applyNode` 按新文本翻译并建立新 orig；禁用时不还原旧原文、不覆盖外部新文本（未观察的改写同样在 `__gtboxSetEnabled(false)` 的 walk 中走此分支）。
- `walkInline`：`setNodes` 中 `inlineOwned.set(n, next)`（即使在值未变化时也记录写入值）；inside 锚点节点 `inlineOwned.set(n, n.nodeValue)`（token 被译时随后的 `setNodes(insideNodes, tokenOut)` 会覆盖为各自写入值）。
- `SelfTest.Injection.cs` 原 1 条 source Check 更新为新标记（WeakMap、get 值比较、delete owned/orig、set 写入值），Check 条数未增。

### 1.2 `ElectronAdapter.cs`
- 新增 `using System.Net;` 与 `TemplateCommentRx = new(@"/\*[\s\S]*?\*/|//[^\r\n]*", Compiled|CultureInvariant)`；在模板/引号字符串 mask 之后再 `jsCode = TemplateCommentRx.Replace(jsCode, m => new string(' ', m.Length));`（等长空格、保持索引；块注释与行注释一次组合扫描）。注释内旧 `xn=` 不再进入 consts。
- 读取 `name=` 之后字面量跳空白由 `' '/'\t'` 改为 `char.IsWhiteSpace(js[p])`，支持跨行赋值（`const xn =\n "0.38.2"`）。
- HTML 实体一次 `WebUtility.HtmlDecode(html).Replace('\u00A0', ' ')`，移除原来的 `&amp;→&` 后再 `&lt;→<` 的多轮 Replace 链；`&amp;lt;` → `&lt;`（单次，与浏览器 textContent 匹配），`&lt;` → `<` 仍正常；`&nbsp;` 仍转普通空格。
- `SelfTest.Electron.cs` 在原 attrTpl/版本行检查后新增 4 条 Check：行注释旧赋值、块注释旧赋值、跨行赋值、HTML 实体单次解码（同时验证 `&lt;b&gt;`→`<b>`）。

## 2. 验证

### 2.1 Node 假 DOM（真实生成注入脚本；`r10_node_check.js`）
- `r7-scriptgen/Program.cs` 词典增加 `Next label→下一标签`、`Third label→第三标签`、`Hello there, traveler. Welcome to the town!→你好，旅行者。欢迎来到小镇！`；用修复后的 Debug `GTBox.Core.dll` 调真实 `RuntimeInjection.BuildScript` 生成 `r18_injection.js`（29,365 字符）。
- **旧脚本失败复现**：用同一 `r10_node_check.js` 跑 review 归档旧脚本 `tools\ponytail-review-round10\bin\injection_head.js` → **PASS 21 / FAIL 13**（exit=1；其中旧脚本固有不含新测试词典的 T3 等额外失败不计，T5/T5b 失败完整复现）：
  - `T5 external rewrite is translated => "Next label这里继续"`（应 `下一标签这里继续`；新文本未译）；
  - `T5 disable does not clobber external update with old Click => "Click "`（应 `"Next label"`）；`disable host => "Click here to continue"`（应 `"Next labelhere to continue"`）；
  - `T5b disable leaves unobserved external text => "Play now "`（应 `"Third label"`）、host1 还原为 `Play now Patreon`。
- **新脚本全部通过**：`r10_node_check.new.out.txt` → **PASS 34 / FAIL 0 / ALL_PASS**，关键输出：
  - T1 `现在开始支持 Patreon`、T2 `点击这里继续`（anchor=`这里`）、T3 换行保留、T4 typewriter overlay text/hits `1/true`；
  - toggle off 恢复原文、overlay display `none`；toggle on 恢复中文、overlay `block`；
  - **T5**：app 改 beforeNode 为 `Next label` + characterData → `下一标签这里继续`；disable → beforeNode=`Next label`、host=`Next labelhere to continue`（不覆盖新文本）；re-enable → beforeNode=`下一标签`、host 前缀 `下一标签`；
  - **T5b**：未触发 observer 把 host1 beforeNode 改 `Third label` 后直接 disable → `Third label` / `Third labelPatreon`（不恢复旧 `Play now `）；re-enable → `第三标签Patreon`；
  - **T6**：unknown text 隐藏 overlay、hits 不增；回已知 → 显示、hits 恰 +1；**T7** dispose 移除 overlay host/global 正常。
- **旧 16 项回归**：`r7_node_check.js` 跑新 `r18_injection.js` → **PASS 16 / FAIL 0 / ALL_PASS**（T1/T2/T3/T4/observer/`<b>` 保留/toggle off·on 全过）。
- 证据：`tools\compat-electron-sunmeadow\r10_node_check.js`、`r10_node_check.new.out.txt`、`r10_node_check.old.out.txt`、`r7_node_check.r18.out.txt`、`r18_injection.js`。

### 2.2 Electron 常量折叠/实体：旧失败 → 新 PASS + 真实 extract
- **旧 review `apiharness`（旧 GTBox.Core.dll）实测输出**（`r18_old_apiharness.out.txt`）：
  - `B commented assignment before real: A GAME v0.0.0`（旧误取注释 `0.0.0`）；
  - `C block comment stale assignment: Build v1.2.3`；
  - `D multiline assignment: `（空，漏折）；
  - `E amp-lt double decode: Use <b> to make bold`（双重解码）；
  - F `Build v0.38.2`、G `Build v0.38.2` 原本正常、A attr 已不折。
- **新 harness（`r7-p2check` 引用修复后 Debug Core.dll）9/9 PASS**（`r18_electron_check.out.txt`）：
  - B `A GAME v0.38.2`；C `Build v4.5.6`；D `Build v0.38.2`；E `Use &lt;b&gt; to make bold`；E2 单次实体 `Use <b> now`；F/G `Build v0.38.2`（G 字符串内 `xn = '9.9.9'` 不干扰）；H `Welcome | Hello Guest`（HTML `id="app"` 不误折、`who="Guest"` 仍折）；I quoted `A GAME BY DEV · v0.38.2`。
- **真实 CLI extract**（刚构建的 Debug Core/CLI，隔离 `new-electron\data\cli-extract-r18`，Sunmeadow app.asar 只读）：`扫描 45 个 JSON（app.asar 内共 958 个文件），提取 15689 条（其中 JS 文案 2732 条，只读）`；**segments=15689、templates=2698、版本行 `A GAME BY CHUNCHUNMARU DEV · v0.38.2`=1、旁白 `For five years, Ethan worked…`=1**，坏实体/误折项 `Player app joined|Use <b> to make bold`=0；与修复前 15,689 一致。证据 `tools\compat-electron-sunmeadow\build-r18-cli.log`、`r18_electron_check.out.txt`、`r18_old_apiharness.out.txt`。

### 2.3 自测 / 真实 Electron 快速回归
- **selftest**：fresh Debug `--selftest`（隔离 `data\selftest-r18b`，独立 APPDATA/TEMP）实际 **1484 / 1484 全部通过，exit=0**（日志 `tools\compat-electron-sunmeadow\selftest-r18.log`，data log `new-electron\data\selftest-r18b\logs`）。任务基线约 1476；本任务新增 4 条 Electron Check，其余计数变化来自共享树并行改动（非本任务）。首轮用 `selftest-r18` 数据目录在既有 `TestGlossaryTools` 第 15 行 `File.ReadAllBytes(glossary.json)` 遇到一次文件被占用的 `IOException`（398/399 处提前中止，与本次改动无关；换全新 data/home 重跑即全过），如实记录。
- **真实 Electron 页面快速回归**（fresh Debug `app-r18` + `seed-r10`，独立 Tag `round18-regress`）：真实标题 DOM body 含整句 `【GT测试】在 Patreon 关注开发进展，第一时间看到最新更新，并帮助改善制作这款游戏的硬件。`，`<b style="color:#ff7a5c">Patreon</b>` 原标签完整保留、无 `Player app`；`__gtboxStats` installed/enabled true、hits=19、enginePatched false（MV 补丁未错挂）。真实 CDP 鼠标点 `【GT测试】继续游戏` → 选择页 body 含 `【GT测试】继续游戏/新的旅程/选择/Space/开始/【GT测试】开发者工具/【GT测试】画面设置`；stats 更新 hits=28、enHits=24、nodes=994；**Runtime.exceptionThrown=0、Log.entryAdded error=0**（仅 Runtime.executionContextCreated/consoleAPICalled 普通事件）。harness `round18-regress\result.json`：**PASS**（`gameGone=1691ms, overlayGone=1112ms, mainForeground=1112ms, residual=[]`，无残留进程）。证据：`docs\evidence\electron-sunmeadow\round18-regress\r18-real-result.json`、`r18-title.png/.ocr.zh.txt`、`r18-choice.png/.ocr.zh.txt`、`result.json`。
- 说明：`r18-title` 截图抓在加载画面（OCR 只读到“准备就绪”），未作为完整标题 OCR；标题中文核对用真实 DOM/body；`r18-choice` OCR 仅部分识别，选择页以 DOM body 为准。typewriter 真实首见对白换句/中文 OCR 沿用上一轮 `docs\evidence\electron-sunmeadow\round10-claire\` 既有证据（本轮未重新进屋；未改 overlay 逻辑，Node T4/T6/T7 已回归）。

## 3. 未验 / 风险（如实）

1. 本轮未重新跑真实游戏内对话/首次见面流程（只做标题→Continue→choice+dashboard 快速回归与真实 extract）；真实对话 overlay 换句中文以 `round10-claire` 既有证据 + 新脚本 Node T4/T6/T7 为准；未重跑 intro 7 句。
2. T5 修复后的外部改写节点走**常规逐节点翻译**：如 `Next label` 被单独译成 `下一标签`（与仍 owned 的锚点/后缀拼成 `下一标签这里继续`），不会自动重新拆译整句；若外部改写后整句重新命中词典，下一次 `walkInline` 会接管。禁用/重开只处理 owned 节点；普通（非 inline）`orig` 节点维持原有行为（外部在禁用状态下改写普通已译节点仍可能被常规还原覆盖——非本次 inlineOwned 范围，未改）。
3. Node 假 DOM 是最小桩（非真实浏览器）；真实 Electron 快速回归只覆盖标题/选择/DOM 统计/console；`r18-title` OCR 因加载时机未读到完整标题；“真实提取”是 CLI 离线 extract 的 app.asar（15689 条），不是在线 Provider。
4. 注释 mask 为组合正则（块/行注释一次扫描，不含嵌套模板/正则字面量里 `//` 的完整 JS 语法分析）；跨行赋值支持 `char.IsWhiteSpace`，但 `=` 后若夹注释仍不解析（`const xn = /*c*/ "..."` 不折，属未要求边界）。HTML 实体单次 `WebUtility.HtmlDecode` 覆盖标准实体；非标准命名实体不处理（原实现也不处理）。
5. 共享工作树有其他并行代理未提交改动；本任务仅上述 4 文件 + tools/evidence/report。无新 ask 功能/未改 `RuntimeInjection` overlay 的 `ensure/update/typeBox` 逻辑。

## 4. 证据/工具索引

- 报告：`docs\evidence\electron-p2-fixes-2026-12-22.md`（本文件）。
- 源码 diff：`git diff -- src/GTBox.Core/Runtime/RuntimeInjection.cs src/GTBox.Core/Engines/ElectronAdapter.cs src/GTBox.App/SelfTest.Injection.cs src/GTBox.App/SelfTest.Electron.cs`（本轮 4 文件 +51/−15）。
- Node：`tools\compat-electron-sunmeadow\r10_node_check.js`、`r18_injection.js`、`r10_node_check.new.out.txt`（34 PASS）、`r10_node_check.old.out.txt`（旧脚本 T5/T5b FAIL）、`r7_node_check.r18.out.txt`（16 PASS）、`r7_node_check.js`/`r7-scriptgen\Program.cs`。
- Electron：`tools\compat-electron-sunmeadow\r7-p2check\Program.cs`、`r18_electron_check.out.txt`（9 PASS）、`r18_old_apiharness.out.txt`（旧 B/C/D/E 失败）、`build-r18.log`、`build-r18-cli.log`、`build-r18-scriptgen.log`。
- 自测：`tools\compat-electron-sunmeadow\selftest-r18.log`（1484/1484 exit=0，data `selftest-r18b`）；首轮偶发文件占用见 §2.3。
- 真实 Electron：`tools\compat-electron-sunmeadow\r18_real_regress.mjs`、`r18_real_regress.out.txt`、`docs\evidence\electron-sunmeadow\round18-regress\`（r18-real-result.json/r18-title.*/r18-choice.*/result.json PASS）、`app-r18` Debug 复制。
