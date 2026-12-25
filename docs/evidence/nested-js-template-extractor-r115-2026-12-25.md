# R115 / M1：嵌套反引号模板提取收尾报告（2026-12-25/26）

**范围/边界**：仅改 `src/GTBox.Core/Engines/JsTemplateExtractor.cs` 与 `tools/electron-template-extractor/Program.cs`；新增本报告及 `tools/compat-electron-sunmeadow/evidence/r115-nested-template/` 证据；真实 Sunmeadow JS 只读（`gtbox-audit-20261224/r113-template-extractor/js` 68 个 JS），新候选 JSON 只写 `gtbox-audit-20261224/r115-nested-template/`。未改 Runtime/UI/ElectronAdapter/真实 `.gtbproj`，未 commit/push/bump。

## 1. 现状与根因
- R113 基线（`tools/compat-electron-sunmeadow/evidence/r113-template-extractor/m1-dynamic-template-candidates.json`，SHA256 `8f110d74…`）：44,305 个顶层模板；`dynamicCandidates=268`、`staticFoldedCandidates=16`；`rejectedNested=274`（`nestedTemplateExpressionsSkipped=274`）。
- 根因：`ParseExpression` 遇到表达式内的反引号模板时只调用 `ParseTemplate` 跳过其范围并置 `HasNestedTemplateInExpression=true`，内层模板从未进入候选；`Extract` 对带该标记的外层整条 `continue`，所以外层/内层文案一起丢失。
- 274 条外层里既有纯代码/诊断/CSS，也有大量真实玩家文案（如 `Planted ${l} ${E[o].label}. Water them every day!${n.weather===\`rain\`?\` (The rain waters them today.)\`:\`\`}`、`Cut the weeds off ${r.length} plot${r.length>1?\`s\`:\`\`}.${a===\`grass\`?\` Now till it with the hoe (1).\`:\`\`}`）。

## 2. 算法（最小安全增强）
- **递归收集**：`ParseTemplate` / `ParseExpression` 增加深度与嵌套收集参数；`ScanTemplates` 先列外层，再按出现顺序递归列出表达式内的嵌套反引号模板（深度 1..32）。每个 `JsTemplateLiteral` 的 `Start/Length` 始终是**整份 JS 的绝对偏移**，新增 `NestingDepth`；`LiteralChunks/Expressions/RawBody` 只属各自模板，不把外层表达式拼接进内层。
- **有限深度**：`MaxNestedTemplateDepth = 32`；超过上限时 `ParseExpression` 返回 -1 放弃该外层，递归栈固定有界（约 33 层）；顶层扫描继续向后推进，最坏仍是带小常数的线性扫描，不会死循环/栈溢出。
- **独立过滤与产出**：
  - 嵌套内层纯静态模板：顶层纯静态仍按旧行为跳过（由旧静态提取负责）；嵌套内层改为产出 `Kind="nested-static"`（`PlaceholderCount=0`、`Expressions=[]`），字段契约不变。
  - 嵌套内层动态模板：走原过滤/常量折叠，产出 `Kind="dynamic-template"`，继续用 `⟦n⟧` 占位并保留 `Expressions`。
  - 外层含嵌套模板：仅当去掉占位符后 literal 骨架本身仍有 **≥2 个自然词**才保留为普通 `dynamic-template`（嵌套表达式整体占一个 `⟦k⟧`，原始表达式仍写入 `Expressions[k]`）；骨架不足（如 `Hello ${cond?\`dear\`:...}!`、纯符号/纯占位）仍按旧行为跳过并计入 `RejectedNested`。这样既有 9 条自测（含第 5 条“嵌套反引号表达式排除”）无需改断言全部保持。
  - 嵌套外层额外护栏（只作用于新放行的外层，旧顶层 268 条判定不变）：拒绝 `__`/`--` 的 CSS 类名拼接、正则源串（`\s`、`(?:`、`.*` 等）、literal 无自然空白的 i18n 点路径（如 `game.toast.⟦0⟧.⟦1⟧`）、紧邻 `_warn(` 的诊断句。
- **Stats 增量字段**（原有字段语义保留）：`NestedTemplateLiterals`、`NestedOuterRetained`、`NestedInnerDynamicCandidates`、`NestedStaticCandidates`。`TemplateLiterals` 现在统计全部解析到的模板（顶层+嵌套）；`RejectedNested`/`NestedTemplateExpressionsSkipped` 仅统计被跳过的含嵌套外层。runner JSON 新增 `nestedStaticCandidates` 数组；`dynamicCandidates`/`staticFoldedCandidates` 数组含义不变，计数按跨文件 `Kind+Template` 去重后的实际条数统计。
- **接口**：`JsTemplateCandidate` 全部旧字段未改；`Kind` 仅新增取值 `nested-static`；`ElectronAdapter` 未改，仍只消费 `Kind=="dynamic-template"`（即 70 条新增 dynamic 会在下次适配器提取时按现有 `IsSafeRuntimeTemplate` 过滤；`nested-static` 目前不进 `runtime-template`，需 lead 决定是否接入）。

## 3. 自测与编译
- 官方 runner：`dotnet build tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-restore` → **0 警告 0 错误**；`dotnet build src\GTBox.Core\GTBox.Core.csproj -c Debug --no-restore` → **0 警告 0 错误**。
- `--self-test` → **16/16 PASS**（原 9 条全部保持原断言通过；新增 7 条）：
  10. 三元双内层静态文案（`Yes, please.` / `No, thanks.`）各自成为 `nested-static`，`Start/Length` 精确指向内层反引号片段、`Context` 指向内层；
  11. `` `${`★`.repeat(n)}` ``：外层纯占位骨架跳过，`★` 因过短不产候选、无噪声；
  12. 嵌套动态内层 `You have ${n} apples.` → `dynamic-template` 保留 `You have ⟦0⟧ apples.`/`Expressions=["n"]`，同层静态分支独立 `nested-static`；
  13. `_toast(\`Planted ${n} seed${n > 1 ? \`s\` : \`\`}. Water them every day!${rain ? \` (The rain waters them today.)\` : \`\`}\`)` → 外层保留 `Planted ⟦0⟧ seed⟦1⟧. Water them every day!⟦2⟧`（`Expressions[1..2]` 保留原始嵌套表达式），内层 `(The rain waters them today.)` 独立提取，`s`/空分支不产噪声；
  14. 8 层嵌套：最深层 `Deep text` 可提取且偏移正确；
  15. 2000 层超深嵌套：有界深度快速返回（实测约 45ms Debug），无栈溢出/死循环，不产出半成品模板（仅可能从后续反引号重新起步恢复真实最内层 `Deep text`，偏移正确）；
  16. 嵌套内层/外层 GLSL/CSS/class/i18n key 全部拒绝、无候选泄漏。
- 官方 runner 自测日志：`tools/compat-electron-sunmeadow/evidence/r115-nested-template/self-test.txt`。

## 4. 真实 Sunmeadow 重扫描（68 JS，只读）
- 输出：`H:\File\DeepSeek\gtbox-audit-20261224\r115-nested-template\m1-dynamic-template-candidates.json`；repo 证据副本 `tools/compat-electron-sunmeadow/evidence/r115-nested-template/m1-dynamic-template-candidates.json`（SHA256 `29c716f64a1b0e714f7fb732bea46173ef887cc5f04b8a5a66bdef8b95cf93b5`）。
- 扫描日志：`tools/compat-electron-sunmeadow/evidence/r115-nested-template/run.log` 与 `.../outer-retained-final.txt`、`.../nested-static-final.txt`、`.../new-dynamic-by-category.csv`。

| 统计项 | R113 旧 | R115 新 | 变化 |
|---|---:|---:|---:|
| 文件数 | 68 | 68 | 0 |
| TemplateLiterals（顶层；R115 含嵌套） | 44,305 | 44,861 | +556（恰为嵌套模板数） |
| NestedTemplateLiterals | — | 556 | 新增统计 |
| dynamicCandidates | 268 | 338 | +70 |
| staticFoldedCandidates | 16 | 16 | 0 |
| nestedStaticCandidates（新数组） | — | 50 | +50 |
| rejectedNested / nestedTemplateExpressionsSkipped | 274 | 138 | -136 |
| pureStaticLiteralsSkipped | 42,332 | 42,332 | 0 |
| rejectedHtml | 40 | 43 | +3 |
| rejectedCodeLike | 905 | 1,135 | +230 |
| rejectedTooShort | 0 | 122 | +122 |
| rejectedNotProse | 74 | 90 | +16 |
| rejectedDiagnostic | 377 | 416 | +39 |
| foldedExpressionCount | 62 | 62 | 0 |

- **旧候选无回归**：旧 268 条 `dynamicCandidates` 与 16 条 `staticFoldedCandidates` 的 `Template` 在 R115 JSON 中 100% 仍存在。新 `dynamicCandidates` 相对旧 268 新增 70 条（`55` 条保留外层 + `15` 条嵌套内层动态）。`stats.nestedOuterRetained=57` 是单文件内产出数；其中 2 条因归一化模板与已有模板完全相同被文件内/全局 `Kind+Template` 去重，最终列表为 55 条。
- 保留外层用例：274 条旧跳过外层中，`138` 条仍因 literal 骨架不足被跳过；其余外层经通用过滤后保留 57 条（去重后 55 条），其余因 HTML/代码/过短/非散文/诊断被拒绝。嵌套内层共解析 556 条（含空/短/代码分支），产出 `nested-static=50`、内层 `dynamic-template=15`。

### 4.1 新增候选分类（按 file/模板/上下文人工审阅）
| 类别 | 条数 | 玩家可见文案 | 非玩家/诊断残留 | 说明 |
|---|---:|---:|---:|---|
| 保留外层 `dynamic-template`（去重后） | 55 | 53（全在 RanchSystem） | 2（ContentText `…: not read — tables are version 3`；Travel `unknown kind "⟦0⟧:" (use ⟦1⟧)`） | 外层完整句/UI/任务/对白，占位保留嵌套表达式 |
| 嵌套内层 `dynamic-template` | 15 | 11（RanchSystem 片段） | 4（全在 StoryScript 解析诊断） | 如 `watered today. Ripe in ⟦0⟧ day(s).`、`(⟦0⟧ left in the can)`、`· +⟦0⟧ stamina`、`Bag full — ⟦0⟧ egg(s) left in the nest.` |
| `nested-static` | 50 | 44（全在 RanchSystem） | 6（CampaignStart/ContentText/StoryFormat/StoryRunner×2/StoryScript 诊断） | 如 `(It would fruit again.)`、`Now till it with the hoe (1).`、`The can is empty — back to the well!`、`(The rain waters them today.)`、`(Your bag is full.)`、`The forest's trees grow back every night — take what you need.`、`Treat it well.`、`Something bites!`、`It fights!`、`a sack of Chicken Feed`、`Chicken Feed` 等 |
| **合计** | **120**（70 dynamic + 50 nested-static） | **108** | **12** | 旧 268/16 不计入新增 |

- 文件分布（新增）：保留外层 RanchSystem 53、ContentText 1、Travel 1；内层动态 RanchSystem 11、StoryScript 4；nested-static RanchSystem 44、StoryRunner 2、StoryScript/StoryFormat/ContentText/CampaignStart 各 1。
- **玩家文案样例（保留外层）**：`Cut down the ⟦0⟧? It will be gone for good.⟦1⟧`、`Tilled ⟦0⟧ plot⟦1⟧. Ready for seeds!`、`Watered ⟦0⟧ plot⟦1⟧.⟦2⟧`、`Planted ⟦0⟧ ⟦1⟧. Water them every day!⟦2⟧`、`You have ⟦0⟧ G. A better tool works more ground in one swing…`、`Cup/incubator` 之外还有 `The coop is full (⟦0⟧/⟦1⟧ hens, chicks on the way counted)…`、`QUEST LOG — ⟦0⟧ ⟦1⟧`、`You won the ⟦0⟧ round! +⟦1⟧ G`、`Bram gave her to me — … Claire, meet ⟦0⟧.` 等。
- **噪声结论**：最终 120 条新增候选中**无 CSS/GLSL/regex 源串/类名拼接/i18n 点路径泄漏**（`outer-retained-final.txt`、`nested-static-final.txt`、`new-dynamic-by-category.csv` 可逐条核对）；前两轮曾试出并已加护栏拦下的噪声包括 `g lu-worldmap__label⟦0⟧`、`lu-party__class lu-party__wrap⟦0⟧`、`g tx fx-… lu-endcard__title`、`game.toast.⟦0⟧.⟦1⟧`、`^\s*(?:\*\s+)?party\s+join…` 正则源串与 `_warn` pose 诊断句（Guard 回归见自测 16）。剩余 12 条为开发/解析诊断文案，不是 CSS/GLSL/代码噪声，但**不建议发给 DeepSeek**。

## 5. 风险评估与建议
1. **值得补译**：53 条 RanchSystem 外层完整句 + 44 条 RanchSystem 内层静态 + 11 条 RanchSystem 内层动态片段，合计 108 条真实玩家文案，建议**优先补译外层 53 条完整句**（覆盖农田操作反馈、天气/施肥提示、任务目标、商店/孵化/鱼塘/纽扣 HUD 等）；这 53 条是 R113 此前完全漏掉的高价值句。
2. **占位符语义风险（外层）**：外层把嵌套表达式（含复数后缀 `${n>1?\`s\`:\`\`}`、可选短句 `${cond?\` (…)\`:\`\`}`、称呼分支 `${name??\`our new cow\`}`）整体当作一个 `⟦k⟧`。R114 `RuntimeInjection` 已允许空捕获（`.{0,120}?`），匹配可覆盖空分支；但翻译器必须保留每个 `⟦k⟧` 一次，若中文译文在名词后硬留复数后缀占位，可能回填出 `s`（如“块地⟦k⟧”）。建议：优先人工/DeepSeek 复核含“空/复数后缀”占位的 15 条左右；或后续允许嵌套分支占位的译文省略（需改 `TemplatePlaceholderGuard`/运行时规则，本轮未做）；也可在补译清单里把这类外层标为“需人工润色”。
3. **短片段风险**：`nested-static` 中约 20 条是带前导标点/依赖外层语境的片段（如 `, and it finds the good stuff more often`、`· not for this box`、`— 7 in the winter cold`、`Work in`、`the eight`、`The courier`、`our new cow`、`Neck and neck — but`），单独翻译易生硬；建议带 `Context` 成组给译者或仅保留整句外层、不单独翻这些片段。`Chicken Feed`/`Hay Bales` 等物品名可独立翻。
4. **非玩家残留**：12 条诊断（2 外层 dynamic + 4 内层 dynamic + 6 nested-static）建议在交 DeepSeek 前按 `file/template` 排除；其中 2 条外层 dynamic 在 ElectronAdapter 未改动的情况下会进入 `dynamic-template` 集合，若 R114 适配器重新提取真实工程，建议先用 `IsSafeRuntimeTemplate` 增补或人工剔除（本轮按边界未改适配器）。
5. **接入差异**：`nested-static` 是新 `Kind`，当前 `ElectronAdapter` 只收 `Kind=="dynamic-template"`，因此 50 条 nested-static 不会自动进 `runtime-template`；lead 若认可其价值，需在适配器/Runtime 层决定是以普通静态文本还是新规则消费（本轮只交候选 JSON，不改真实工程）。
6. **性能/稳定性**：深度上限 32，2000 层异常嵌套 45ms 内返回；68 个真实 JS 全量扫描正常完成；无死循环/栈溢出。极深输入超过上限时外层被放弃，后续顶层重启可能恢复真实存在的深层内层模板（偏移仍正确），不会返回截断/错位模板。
7. `TemplateLiterals` 口径由“顶层”变为“含嵌套”；旧 `dynamicCandidates`/`staticFoldedCandidates` 数组语义未变；reading 旧 JSON 的工具不受影响，新增数组 `nestedStaticCandidates` 可忽略。

## 6. 复现
```powershell
cd H:\File\DeepSeek\GTBox
dotnet build tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-restore
dotnet run --project tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-build -- --self-test
dotnet run --project tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-build -- `
  "H:\File\DeepSeek\gtbox-audit-20261224\r113-template-extractor\js" `
  "H:\File\DeepSeek\gtbox-audit-20261224\r115-nested-template\m1-dynamic-template-candidates.json"
```

## 7. 改动文件与证据
- `src/GTBox.Core/Engines/JsTemplateExtractor.cs`（递归收集 + 深度上限 + nested-static/外层骨架门槛 + 嵌套外层噪声护栏 + stats）
- `tools/electron-template-extractor/Program.cs`（新增 7 条自测、累计新 stats、JSON 输出 `nestedStaticCandidates`、日志）
- 报告：`docs/evidence/nested-js-template-extractor-r115-2026-12-25.md`
- 证据目录：`tools/compat-electron-sunmeadow/evidence/r115-nested-template/`
  - `m1-dynamic-template-candidates.json`（120 条新增候选与全部 338+16+50 条；SHA256 见上）
  - `self-test.txt`（16/16 PASS）
  - `run.log`
  - `outer-retained-final.txt`、`nested-static-final.txt`、`new-dynamic-by-category.csv`
- 新 audit 目录：`H:\File\DeepSeek\gtbox-audit-20261224\r115-nested-template\`（候选 JSON、旧 274 外层基线清单、分类/样例文本、`deep-2000.js` 压测输入、`scratch-extractor.csproj` 隔离复现工程）。
