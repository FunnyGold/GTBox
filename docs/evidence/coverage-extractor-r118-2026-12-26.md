# R118 / M1：上下文感知的玩家文案恢复（coverage-extractor）报告（2026-12-26）

**范围/边界**：只修改 `src/GTBox.Core/Engines/JsTemplateExtractor.cs` 与 `tools/electron-template-extractor/Program.cs`；新增本报告及 `tools/compat-electron-sunmeadow/evidence/r118-extractor/` 轻证据；真实 Sunmeadow 68 JS 只读重扫描，输出到 `H:\File\DeepSeek\gtbox-audit-20261224\r118-extractor\`；未改 ElectronAdapter/Runtime/真实 `.gtbproj`/UI；未 commit/push/bump。

## 1. 现状/漏项根因（只读定位）
| 漏项 | 原 R115 行为/根因 |
|---|---|
| 技能标题 `${r.name} — Lv ${i}${i>=qc?` MAX`:``}` | 嵌套外层、literal 骨架仅 `Lv` 1 个自然词（`CountTemplateWords<2`）→ `RejectedNested`；` MAX` 内层又因 identifier 被拒 |
| `Now: ${r.perk(i)}` | 顶层动态；`LooksCodeLike` 的 labelkey/无空白 identifier 规则（`Now:` 去标记后无空白且以冒号结尾）→ `RejectedCodeLike`；且 `letterCount=3<4` 也过不了散文门槛 |
| `At Lv ${i+1}: ${r.perk(i+1)}` | 顶层动态；`plain.Trim()` 以 `:` 结尾 → labelkey 拒绝 |
| `eat: +${t.energy} stamina` | 位于 `pi(e)` 的 `n.push(`；`DiagnosticContextRx` 把所有 `.push(` 当诊断收集器整条拒绝 |
| `cooking ingredient` / `cook, gift or sell` / `dress it at the butcher's table` / `cook it · keep it in the cold cellar` / `gone off: not for eating or cooking` | 顶层纯 static 模板一律 `PureStaticLiteralsSkipped`（旧静态提取负责）；旧 `ExtractTemplateUiTexts` 只收首字母大写散文/标题（`char.IsUpper(proseCandidate[0])`），小写物品短语被跳过；`JsLiterals` 跳过模板。另它们在 `n.push(` 里，旧的 `.push` 诊断规则也会拦动态项 |
| `Go to ${t.where.place}.` | R115 实际已在 dynamic 338 中（`Go to ⟦0⟧.`）；R118 保持并新增自测锁定 |
| 人物对话/短句动态片段 | 一部分在 `_say/_toast/text:` 里因短骨架/散文门槛被拒；R118 只对明确玩家字段/push 放宽，不宽放 `_say(Hello ${...}!)` 这类既有测试 5 场景 |

## 2. 算法：上下文感知 + 缺省保守
保留全部旧全局规则不作为的路径，只在**紧邻玩家文案字段/收集器**时放宽；任何放宽仍先经过既有 HTML、代码关键字、CSS/GLSL、路径、符号、标识符、占位符上限检查。

1. **玩家字段上下文 `PlayerFieldContextRx`**（`contextBefore` 最后 105 字符，必须紧邻）：
   - `{title:` / `,title:` / `{text:` / `[{text:` / `note:` / `label:` / `objective:` / `subtitle:` / `hint:` / `description:` / `caption:` / `message:` / `prompt:` / `question:` / `tip:` / `journal:` / `entry:` / `summary:` / `speaker:`（可带 `x =>` 箭头）或 `.title =` / `.textContent =` / `.innerText =` / `.label =` / `.placeholder =`。
   - 仅在该上下文且 `NestingDepth==0` 时：① 嵌套外层忽略“literal 骨架≥2词”门槛（技能标题 `⟦0⟧ — Lv ⟦1⟧⟦2⟧` 恢复）；② `LooksCodeLike` 放行 `label：+占位符`（plain 以 `:` 结束/无空白的 `Now: ⟦0⟧`）；③ 散文门槛放宽为“有占位符 + ≥1 个 ≥2 字母的自然词 + 结构标点/破折号”（`⟦0⟧ — Lv ⟦1⟧⟦2⟧`、`Now: ⟦0⟧`）。`_say/_toast` 调用上下文不享受短骨架放宽（旧测试 5 仍排除）。
2. **玩家收集器 push 上下文 `IsInsidePushArgument`**：`contextBefore` 最近一次 `.push(` 之后未被 `)` 闭合（支持 `cond ? \`A\` : \`B\`` 分支）。仅当模板文本不含 `NonPlayerPushTextRx` 诊断词（malformed/invalid/ignored/expected/declared/twice/unknown/must be/is not/… 及本轮针对警告补的 used twice/newer than/line longer than/both called/outside the map 等）时视为玩家上下文：
   - 解除 `DiagnosticContextRx` 对 `.push(` 的一刀切 → `eat: +⟦0⟧ stamina` 恢复；
   - 纯 static 顶层短语若位于 push 且**首字符为小写**（`StartsLowercasePhrase`）→ 新 `Kind="static-template"`（pi 物品说明等）；大写句/标题仍交旧静态提取，避免重复（探针证实旧静态提取已含 `Claire loves home cooking`）。
3. **新 Kind/字段**：`static-template`（顶层、纯静态、玩家 push 内小写短语，`PlaceholderCount=0`、`Expressions=[]`）；候选既有字段全部不变；`JsTemplateCandidate.Kind` 注释更新；新增 `JsTemplateStats.StaticTemplateCandidates`，runner JSON 新增顶层数组 `staticTemplateCandidates`。旧 `dynamic-template/static-folded/nested-static` 语义与数组不变。
4. **去重**：`static-template` 延后合并，若同文本已是 `nested-static` 或 `static-folded` 则丢弃；runner 仍按 `Kind+Template` 跨文件去重。旧 `static-folded`/`nested-static` 文本优先保留。
5. **未改**：解析器的 `ScanTemplates/ParseTemplate/ParseExpression` 递归收集/深度上限 32 保持不变；未改 ElectronAdapter/Runtime。

## 3. 自测/编译
- 官方构建：`dotnet build tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-restore` → **0 错误**（22 个 Core 既有 warning）；Core 编译通过。
- `--self-test` → **21/21 PASS**（旧 16 条断言全部未改、保持通过；新增 5 条）：
  - 17 玩家字段：`⟦0⟧ — Lv ⟦1⟧⟦2⟧`（`Expressions[2]=="i>=qc?` MAX`:``"`、`PlaceholderCount=3`）、`Now: ⟦0⟧`、`At Lv ⟦0⟧: ⟦1⟧` 三条恢复；` MAX`/空分支不产噪音；
  - 18 `pi(e)` push：`eat: +⟦0⟧ stamina`（`Expressions=["t.energy"]`）恢复，Context 含 `n.push(`；
  - 19 物品静态短语：`cooking ingredient`、`dress it at the butcher's table`、`cook it · keep it in the cold cellar`、`gone off: not for eating or cooking` → `static-template`；大写 `Claire loves home cooking` 与上下文外 `not in player context` 不产出；
  - 20 任务目标字段：`Go to ⟦0⟧.` 保留、`Expressions=["t.where.place"]`；
  - 21 上下文外不放宽：`const a=\`${r.name} — Lv ...\``、`const b=\`Now: ...\``、`const c=\`At Lv ...\``、`const d=\`cooking ingredient\``、`const e=\`Claire loves home cooking\``、`r.push(\`campaign ${id} is malformed — ignored\`)` 全部拒绝（Candidates=0；RejectedNested=1、RejectedCodeLike≥2、RejectedDiagnostic≥1）。
- 自测日志：`tools/compat-electron-sunmeadow/evidence/r118-extractor/self-test.txt`。

## 4. 真实 Sunmeadow 重扫描（68 JS 只读）
- 候选 JSON：`H:\File\DeepSeek\gtbox-audit-20261224\r118-extractor\m1-dynamic-template-candidates.json`（SHA256 `8204f55c…`）；轻副本 `tools/compat-electron-sunmeadow/evidence/r118-extractor/m1-dynamic-template-candidates.json`。
- 统计（R115 → R118）：

| 统计项 | R115 | R118 | 变化 |
|---|---:|---:|---:|
| files | 68 | 68 | 0 |
| TemplateLiterals | 44,861 | 44,861 | 0 |
| NestedTemplateLiterals | 556 | 556 | 0 |
| dynamicCandidates | 338 | **368** | **+30** |
| staticFoldedCandidates | 16 | 17 | +1（见下，与旧静态提取重叠） |
| nestedStaticCandidates | 50 | 50 | 0 |
| staticTemplateCandidates（新） | — | **7** | **+7** |
| pureStaticLiteralsSkipped | 42,332 | 42,084 | -248（push 内静态被单独评估/旧静态已覆盖者仍跳过） |
| rejectedNested / nestedTemplateExpressionsSkipped | 138 | 132 | -6（技能标题及 push 内嵌套外层恢复） |
| rejectedHtml | 43 | 44 | +1 |
| rejectedCodeLike | 1,135 | 1,375 | +240（更多 static/push 模板进入评估；含旧静态覆盖项与大写项跳过不在此计） |
| rejectedTooShort | 122 | 129 | +7 |
| rejectedNotProse | 90 | 96 | +6 |
| rejectedDiagnostic | 416 | 346 | -70（push 文案恢复；诊断词过滤仍拦日志） |
| foldedExpressionCount | 62 | 64 | +2 |
| nestedOuterRetained | 57 | 66 | +9（含统计口径；列表见下） |

- **旧候选零丢失**：按 `Kind+File+Start+Length+Template` 比对，R115 的 404 条（dynamic 338 + staticFolded 16 + nestedStatic 50）在 R118 JSON 中 **404/404 全部存在**。新 `nestedStatic` 0 条新增。
- **新增候选清单**：
  - **新增 dynamic-template：30 条**，全部 `RanchSystem-DEdHLsp6.js`，全部玩家可见（人工逐条审阅模板+上下文，0 噪声）：
    - 技能：`⟦0⟧ — Lv ⟦1⟧⟦2⟧`、`Now: ⟦0⟧`、`At Lv ⟦0⟧: ⟦1⟧`；
    - 物品：`eat: +⟦0⟧ stamina`；
    - 农事/动物/晨报日志与提示：`milked ⟦0⟧ cow⟦1⟧`、`sheared ⟦0⟧ sheep (wool in the stash)`、`gathered ⟦0⟧ egg⟦1⟧`、`watered ⟦0⟧ plot⟦1⟧`、`harvested ⟦0⟧ crop⟦1⟧ (kept in the storage at home)`、`Its wool will be ready in ⟦0⟧ day(s) of feeding.`、`It has gone hungry for ⟦0⟧ day(s)...`、`Cup ⟦0⟧: an egg — hatches in ⟦1⟧ day⟦2⟧`、`(⟦0⟧ more cup⟦1⟧: upgrade the incubator at the builder's sign)`、`Today: the ⟦0⟧! ⟦1⟧`、`⟦0⟧ crop(s) withered: the season changed.`、`You slept well: +⟦0⟧% stamina (now ⟦1⟧%).`、`You slept late and still feel drained: ⟦0⟧% stamina.`、`⟦0⟧ has arrived! Today: ⟦1⟧.`、`⟦0⟧ went unfed yesterday and made nothing.`、`⟦0⟧ animal good(s) spoiled because nobody collected them.`、`⟦0⟧ crop(s) in the field are ripe!`、`⟦0⟧ died — no food for more than four days. Feed your animals every day!`、`Claire brought home her hospital pay: +⟦0⟧ G.`、`The sprinklers watered ⟦0⟧ plot(s).`、`Weeds crept back over ⟦0⟧ empty plot(s) in the night.`、`Yesterday's earnings: ⟦0⟧ G (courier ⟦1⟧, sold ⟦2⟧).`、`⟦0⟧ item(s) wait in the stash — the courier comes at 17:00.`、`⟦0⟧ animal good(s) are waiting: eggs in the nest box, milk and wool on the animals.`、`Forecast for tomorrow: ⟦0⟧.`、`🏹 ⟦0⟧/15 · ⟦1⟧ · Hold mouse / G to draw, release to shoot · V: ⟦2⟧`；
    - 对话/叙事类：`Ethan fell asleep before reaching the bed... Claire tucked him in quietly.`（static-folded，见下）、`Today: the ⟦0⟧! ⟦1⟧`、`Cup ...`、`Today`/`Claire brought home...` 等 toast/journal 叙事句。
  - **新增 static-template：7 条**，全部 RanchSystem、全部玩家可见：
    - `cooking ingredient`、`cook, gift or sell`、`dress it at the butcher's table`、`cook it · keep it in the cold cellar`、`gone off: not for eating or cooking`（pi 物品说明 5 条）；
    - `fed the animals`、`petted the animals`（动物日志摘要 2 条，同 `zh(e)` 收集器）。
  - **新增 static-folded：1 条** `Ethan fell asleep before reaching the bed... Claire tucked him in quietly.`（RanchSystem，玩家叙事句）；**探针显示旧静态提取已含该句**（`legacyHasFallingAsleep=True`），属于旧静态路径已覆盖项，不应重复翻译。
- **真正新增且不重叠的可译候选 = 37 条**（30 dynamic + 7 static-template），全部玩家可读；另有 1 条 static-folded 与旧静态提取重叠（建议忽略，保持旧行为）。
- **噪声评估**：最终 37 条新增可译候选人工逐条抽验 **37/37（100%）为玩家文案**；新增 dynamic/static-template/staticFolded 中 0 条 CSS/GLSL/路径/类名/诊断/内部 key。迭代中曾试出并已拦下的噪声：push 警告（`chapter id "…" is used twice`、`vars: "…" must start…`、`textKeys: …`、`tiles row … has length`、`Exit "…" leads nowhere`、`Entrances … both called`、`line longer than … characters`、`… bar line at beat …` 等）与旧静态已覆盖的大写 `label:/title:` 数据（ObjectCatalog 家具名 236 条、音频曲名、按键提示等）——通过扩展 `NonPlayerPushTextRx` 与 static-template 仅收 push 内小写玩家短语全部排除；`Claire loves home cooking` 探针证实旧静态提取已有（`True`），因此不重复产出。
- **旧静态提取重叠探针**（`legacy-overlap.txt`，反射调用 `ElectronAdapter.ExtractTemplateUiTexts` 跑 68 JS）：旧静态模板文本 3,502 条；与新增 7 条 static-template 交集 **0**；7 条 pi/日志短语在旧静态中均 `False`；`Claire loves home cooking` 在旧静态中 `True`；`Ethan fell asleep...` 在旧静态中 `True`。

## 5. 目标样本回填对照（Lead 提供的 H1.87.84 实机基线）
- 技能页：`Farming — Lv 1`、`Ranching — Lv 1`、… → 现可匹配 `⟦0⟧ — Lv ⟦1⟧⟦2⟧`（`⟦0⟧` 捕获技能名、`⟦1⟧` 等级、`⟦2⟧` 为 ` MAX` 或空）；`Now: Tools −0% stamina · double harvest 2%` → `Now: ⟦0⟧`；`At Lv 2: Tools −3% stamina · double harvest 4%` → `At Lv ⟦0⟧: ⟦1⟧`。
- 物品：`eat: +N stamina` → `eat: +⟦0⟧ stamina`；`cooking ingredient` 等 static-template 独立成条。
- 任务/日志：`Go to ⟦0⟧.` 已保留；日结/晨报完整句 20+ 条纳入 dynamic。
- **重要残余（M2/运行时，非提取可解）**：上述 `⟦0⟧/⟦1⟧` 捕获的是运行时值（技能名、`r.perk(i)` 生成的 `Tools −0% stamina · double harvest 2%` 数值串等）。R114 运行时注释“捕获值仅查词一次”，若捕获值本身是动态拼接或词典未单列，回填后仍可能是英文。提取侧已把结构/模板补回；技能名/捕获词及 perk 描述串需要 M2 在运行时对捕获值二次翻译或预先抽取 perk 动态模板，不能靠本次提取单独解决。

## 6. 风险与接入建议
1. **接入**：本轮未改 ElectronAdapter。按现适配器逻辑，`Kind=="dynamic-template"` 的 30 条新增会自动进入 `runtime-template`（若重新提取/导入）；`static-template` 是新 Kind，当前适配器不消费（类似 R115 的 nested-static 需接入）。建议适配器增加与 nested-static 同类的 `static-template` 分支（用同一 `seen` 对旧静态文本去重；探针已证明 7 条与旧静态 0 重叠）；`static-folded` 继续按旧行为忽略（新增的 1 条已由旧静态覆盖）。真实 `.gtbproj` 本轮未动，由 lead 决定合并/补译。
2. **翻译占位**：`⟦0⟧ — Lv ⟦1⟧⟦2⟧` 的 `⟦2⟧` 可为 ` MAX` 或空串；R114 运行时已支持空捕获 `.{0,120}?`，但译文需保留全部占位一次；建议给 DeepSeek 提示“⟦2⟧ 可为空/MAX，按中文语序保留”。`Now: ⟦0⟧`、`At Lv ⟦0⟧: ⟦1⟧` 译文保留占位即可。`eat: +⟦0⟧ stamina` 保留 `+` 和占位。
3. **上下文规则泛化**：本轮上下文许可（字段名/push 诊断词表）在 Sunmeadow 68 JS 上验证 100% 精确；换其它 Electron 游戏时可能出现新警告措辞或同名数据字段，建议新增游戏前重跑本 runner 抽验，必要时扩充 `NonPlayerPushTextRx`。`_say/_toast` 短骨架未放开，部分 HUD/提示句（如 `Water ${...}` 之类由画布 `C(` 调用的短骨架外层）仍是已知残留，本轮以精确率优先未收。
4. **捕获词**：任务日志 `Collection: ⟦0⟧ ⟦1⟧/⟦2⟧` 的类别词 `Forage/Minerals/Crops` 属运行时捕获词（lead/M2 另行处理）；本轮未硬塞进候选。

## 7. 复现
```powershell
cd H:\File\DeepSeek\GTBox
dotnet build tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-restore
dotnet run --project tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-build -- --self-test
dotnet run --project tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-build -- `
  "H:\File\DeepSeek\gtbox-audit-20261224\r113-template-extractor\js" `
  "H:\File\DeepSeek\gtbox-audit-20261224\r118-extractor\m1-dynamic-template-candidates.json"
```
旧静态重叠探针：`H:\File\DeepSeek\gtbox-audit-20261224\r118-extractor\legacy-probe\`（引用 GTBox.Core，反射调用 `ExtractTemplateUiTexts`；输出见 `legacy-overlap.txt`）。

## 8. 改动文件与证据
- `src/GTBox.Core/Engines/JsTemplateExtractor.cs`（R118 上下文许可/静态短语 Kind/护栏/stats）
- `tools/electron-template-extractor/Program.cs`（自测 16→21 条、累计新 stats、输出 `staticTemplateCandidates`）
- 报告：`docs/evidence/coverage-extractor-r118-2026-12-26.md`
- 轻证据：`tools/compat-electron-sunmeadow/evidence/r118-extractor/`：`m1-dynamic-template-candidates.json`、`self-test.txt`、`run.log`、`new-candidates-final.txt`、`new-dynamic.csv`、`new-static-template.csv`、`legacy-overlap.txt`
- Audit：`H:\File\DeepSeek\gtbox-audit-20261224\r118-extractor\`（含全量模板分析 `all-templates.json`、`skipped-nested-outer.txt`、`ranch-skipped-context.txt`、probe 工程、候选 JSON）。
