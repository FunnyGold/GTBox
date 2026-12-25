# R119 / M1：剩余嵌套外层（nested remnants）只读分类与玩家调用短骨架补提取报告（2026-12-26）

**范围/边界**：仅改 `src/GTBox.Core/Engines/JsTemplateExtractor.cs` 与 `tools/electron-template-extractor/Program.cs`；新增本报告与 `tools/compat-electron-sunmeadow/evidence/r119-nested-remnants/`；真实 Sunmeadow 68 JS 只读重扫描，输出到 `H:\File\DeepSeek\gtbox-audit-20261224\r119-nested-remnants\`；未改 ElectronAdapter/Runtime/真实 `.gtbproj`/UI；未 commit/push/bump。

## 1. 剩余 133 条嵌套外层分类（R118 基线，只读）
R118 `RejectedNested=132`（含 1 条更深层）；R118 已产候选之外、`depth=0 / hasNested / literal自然词<2` 的顶层嵌套外层共 **133 条**（`remaining-r118-classification.csv` 有逐条 file/start/raw）。人工逐条审阅分类：

| 类别 | 数量 | 文件分布 | 说明/样例 |
|---|---:|---|---|
| **P1 真玩家文案-可译自然语言** | **23** | 全部 RanchSystem | HUD 短句、toast/对话/选项、商店/箱子/任务行；如 `Water ${...}`、`Buy ‹ ${a} › = ${...} G`、`Missing: ${...}.`、`⟦0⟧ upgraded! ⟦1⟧⟦2⟧`、`+¼ heart · ⟦0⟧⟦1⟧`、`*Tok!* ⟦0⟧/⟦1⟧`、`⟦0⟧Found ⟦1⟧! · ⟦2⟧`、`Render scale: ⟦0⟧`、`Effects: ⟦0⟧`、`Collected ⟦0⟧.⟦1⟧`、`Cooked ⟦0⟧!⟦1⟧`、`⟦0⟧: ⟦1⟧ G (⟦2⟧ swings⟦3⟧)`、`Water`/`Buy`/`Missing` 等 |
| **P2 玩家可见-但只有符号/占位/数值骨架** | **33** | 全部 RanchSystem | 外层 literal 仅分隔符/单位/标点或纯占位（如 `⟦0⟧ G`、`⟦0⟧ · ⟦1⟧⟦2⟧`、`⟦0⟧: ⟦1⟧`、`${★}` 星级、`${label}: ${ripe!/watered...}`、`${Set a/Work in} ${name} (×n)`、`${name} — ${price} G`、`${a} · ${b} · ${c}`、`cast_${left/right}` 等）；多数内层静态/动态在 R115/R118 已单独入候选，外层本身可译价值低/纯排版，不建议进补译 |
| **技术/代码/CSS/GLSL/数据 key/路径/诊断** | **77** | minimap 9、Props 8、StoryRunner 7、core 7、ObjectCatalog 6、StoryScript 5、LevelFormat 4、CombatSystem 4、partyUI/Emotes/ScoreVoices/Travel 各3、engine/game/House/CampaignStart/WeatherLook 各2、其余各1 | 音频/Shader/hex/key 拼接、正则/诊断/格式校验、压缩代码分隔符、路径与内部 i18n 组合；全部非玩家文案，不建议恢复 |
| **合计** | **133** | 68 JS 中 23 文件 | 旧 `RejectedNested` 132 的口径略少 1（1 条进入其它拒绝桶） |

**建议**：只针对 P1 的 23 条做补提取（其中 6 条已由本轮规则自动恢复），其余 17 条形成受控候选清单交 lead 评估；P2/技术类 110 条不进补译队列，避免噪声。P1 并非“新对话长句”——对话整句/静态多数在 R115 已入候选，剩余 P1 多为 **toast/气泡/选项/商店行/角色事件短句**（人物动态对话多已由内层/外层既有规则覆盖）。

## 2. R119 最小规则（玩家调用内的短骨架，不宽放 `_say(Hello ${...})`）
1. 新增 `PlayerCallContextRx`（`_say/_toast/_ask/_announce/_bubble*\\.say/.toast/.announce` + 括号）与 `IsInsidePlayerCallArgument`：在模板前 320 字符窗口找**最近一次**玩家调用，按括号余额确认模板仍位于其参数内；调用已闭合或调用在窗口更早处不会放行（挡下 R119 初版误收的 21 条 `fish-start:⟦0⟧`/`heart:nell:⟦0⟧`/`likes:⟦0⟧` 等 flag key）。
2. `DevContextRx`（`\\bdev[A-Z]\\w*\\s*\\(`）：开发函数 `devSeason` 里的 `Season look: ⟦0⟧⟦1⟧` 不放宽。
3. `playerCall` 生效需同时满足：深度 0、位于玩家调用实参内、非 dev 函数、**不混用“嵌套反引号模板 + 普通字符串分支”**（`HasQuotedBranchWithNestedTemplate`；`name ? \\`dear ${name}\\` : "friend"` 继续走旧规则跳过 → 自测5保持）。
4. 在该上下文内：a) 有 ≥1 literal 自然词的短骨架嵌套外层解除“≥2词”门槛（纯占位外层仍按旧 `RejectedNested`，测试10/12口径不变）；b) `LooksCodeLike` 对 `label:`/单词+标点+占位符（`⟦0⟧ upgraded! ⟦1⟧⟦2⟧`）放行 labelkey/nospace；c) 散文门槛允许 1 个短词+结构标点（`Doubt: ⟦0⟧`、`⟦0⟧ upgraded! ...`）。
5. 其他：R118 的玩家字段上下文/push 静态短语规则原样保留；`non-mixed` 条件只限制调用上下文，不改变字段/push 行为；`static-template` 仍 7 条。

## 3. 自测/编译
- 官方 runner/Core：`dotnet build tools\\electron-template-extractor\\electron-template-extractor.csproj -c Debug --no-restore` → **0 错误**（22 个既有 warning）。
- `--self-test` → **23/23 PASS**（R118 原 21 条全部保持通过；新增 2 条）：
  - 22：`_toast(\\`${Ks[a].name} upgraded! ${o.text}${a===\\`field\\`?\\` The new plots are ready the next time you come to the farm.\\`:\\`\\`}\\`)` 恢复 `⟦0⟧ upgraded! ⟦1⟧⟦2⟧`（3 占位）且内层静态独立；`_say(\\`Missing: ${items.join(\\`, \\`)}.\\`)` 恢复 `Missing: ⟦0⟧.`；
  - 23：调用已闭合后的 `fish-start:${id}` 与 `devSeason` 内 `Season look: ⟦0⟧⟦1⟧` 均拒绝（无泄漏）。
- 自测日志：`tools/compat-electron-sunmeadow/evidence/r119-nested-remnants/self-test.txt`。

## 4. 真实 Sunmeadow 68 JS 重扫描（R118 → R119）
| 统计项 | R118 | R119 | 变化 |
|---|---:|---:|---:|
| TemplateLiterals | 44,861 | 44,861 | 0 |
| NestedTemplateLiterals | 556 | 556 | 0 |
| dynamicCandidates | 368 | **382** | **+14** |
| staticFoldedCandidates | 17 | 17 | 0 |
| nestedStaticCandidates | 50 | 50 | 0 |
| staticTemplateCandidates | 7 | 7 | 0 |
| rejectedNested / nestedTemplateExpressionsSkipped | 132 | 130 | -2 |
| rejectedCodeLike | 1,375 | 1,363 | -12 |
| rejectedNotProse | 96 | 92 | -4 |
| rejectedDiagnostic | 346 | 347 | +1 |
| rejectedHtml / rejectedShort | 44 / 129 | 44 / 129 | 0 |
| nestedOuterRetained | 66 | 73 | +7 |
| foldedExpressionCount | 64 | 64 | 0 |

- 旧候选零丢失：R118 全部 442 条（dynamic 368 + staticFolded 17 + nestedStatic 50 + staticTemplate 7）与 R119 按 `Kind+File+Start+Length+Template` 比对 **442/442 保留**。
- 新增 dynamic 14 条（全部 RanchSystem，人工审阅 **14/14 玩家可见**，0 代码/key/诊断/CSS/GLSL）：
  1. `No ⟦0⟧.`（`_toast(axe ? \`No axe yet...\` : \`No ${...}.\`)`，玩家缺工具提示）
  2. `New quest: ⟦0⟧`（`_toast`，任务提示）
  3. `Chapter 2 — New quest: ⟦0⟧`（`_toast`，章节任务提示）
  4. `⟦0⟧ upgraded! ⟦1⟧⟦2⟧`（`_toast`，农场升级；⟦2⟧ 为 ` The new plots are ready...`/空）
  5. `Doubt: ⟦0⟧`（`_toast`，关系/怀疑提示）
  6. `+⟦0⟧ devotion (⟦1⟧/20) · ⟦2⟧⟦3⟧`（`_toast`，角色好感）
  7. `+¼ heart · ⟦0⟧⟦1⟧`（`_toast`，角色好感）
  8. `*Tok!* ⟦0⟧/⟦1⟧`（`_toast`，挖矿 HUD 提示）
  9. `⟦0⟧Found ⟦1⟧! · ⟦2⟧`（`_toast`，采集提示；⟦0⟧ `Lucky! `/空）
  10. `⟦0⟧: ⟦1⟧ G (⟦2⟧ swings⟦3⟧)`（`_ask` 商店选项/工具说明）
  11. `Render scale: ⟦0⟧`（`_gfxMenu` 设置选项，`_ask` 参数内）
  12. `Effects: ⟦0⟧`（`_gfxMenu` 设置选项）
  13. `The incubator's lamp hums, warm on the straw. An egg hatches in 4 days⟦0⟧. ⟦1⟧ Your own eggs in the bag: ⟦2⟧`（孵蛋器对话/通知；⟦0⟧ 冬季提示/空）
  14. `Collected ⟦0⟧.⟦1⟧`（`_toast`，收蛋）
- 其中 6 条来自 R118 剩余 133 条 P1（`upgraded`、devotion、+¼ heart、Found、shop swings、Collected），另 8 条是 R118 被 labelkey/nospace/短散文等其它桶拒绝、但在玩家调用参数内的模板（`No ⟦0⟧.`、New quest×2、Doubt、*Tok!*、Render scale、Effects、incubator）；R119 没有恢复任何 P2/技术类。
- 说明：`Cooked ${D[t.dish].name}!${...}`（start 585561）仍未被 R119 自动恢复——其 `_toast(` 距模板超过 320 字符窗口，属受控清单；未为此扩大窗口以免误收。

## 5. 受控候选清单（R119 未自动恢复的 P1 共 17 条，供 lead 评估）
完整偏移/原文：`tools/compat-electron-sunmeadow/evidence/r119-nested-remnants/controlled-candidates-r119.txt`；上下文：`remaining-133-context.txt`、`remaining-ranch-56.txt`。归属/建议：
| # | start | 原文（模板） | 归属/上下文 | 建议 |
|---:|---:|---|---|---|
| 1 | 17235 | `${weekday} · ${season} ${day}${year>1?\` · Year ${year}\`:``}` | `rn(e)` 日期格式化（被 `Now:`/`_toast`/日志调用） | player HUD；仅 `Year` 可译，可选补 |
| 2 | 41663 | `Water ${can}/${max}${pick?\` Pick ${pickaxe}\`:``}${book?\`\`:\` I: bag · B: journal\`}` | HUD `_hudText` 内 `C(c,\`...\`)` canvas 文本 | **建议补**（HUD），需允许画布文本调用 `C(` 短骨架或单独白名单 |
| 3 | 176013 | `${crop}: ${ripe!\`/\`watered today...\`}` | `_toast` 农田状态 HUD；内层已 R115 提取 | 外层仅 `:`，低收益；可选 |
| 4 | 188680 | `${name} (${8/4} plots): ${gold} G + ${n} ${ore}` | 商店/矿机升级行（函数 `a=e=>...`） | **建议补**（含 `plots`）；需函数上下文/受控 |
| 5 | 204466 | `${title} ${count} item(s)${price}${page}` | 箱子标题 `C(n,\`...\`)` canvas | **建议补**（`item(s)`） |
| 6 | 205135 | `${name} ×${count} · ${price} G each${...}${notForBox}` | 箱子/商店物品行 `C(n,Ae(...))` | **建议补**（`each`）；内层 `not for this box` 已 R115 |
| 7 | 209423 | `Buy ‹ ${a} › = ${total} G` | 商店购买按钮 `C(t, cond?\`...\`)` | **建议补**（`Buy`） |
| 8 | 214319 | `Missing: ${list}.` | 厨房 `C(t,Ae(this.msg||(... cond?\`Missing: ...\`)))` 对话文本 | **建议补**（`Missing`）；`Ae(` 链距 > 窗口 |
| 9 | 224723 | `${cond?\`You spent the evening...\`:\`You never brought...\`:\`You brought...\`}...` | 任务 log 外层纯三元占位（内层 3 长叙事 R115 已 nested-static） | 外层无 literal，勿收；内层已覆盖 |
| 10 | 310578 | `${items.slice...join} or ${last}` | 列表连接器 `A, B or C`（`or` 1词） | **建议补**（或/和连接词对中文有用） |
| 11 | 318028 | `${✓/▶/空}${giver}: ${n}× ${item} — ${reward} G` | 任务板行 `_board`（`t.map(t=>...`） | P1 但骨架多为符号；可受控补 |
| 12 | 343639 | `${name} ${hearts}${liked?\` · likes ${list}\`:``}` | 角色喜好行 `goals:l.map(t=>({text:...}))` | P1；外层 literal 仅 `likes`，可受控 |
| 13 | 348692 | `${Today/Tomorrow/weekday} (${season} ${day}) ${weather} ${event}: ${list}` | 日历/预报行 `C(n,...)` canvas | P1；骨架纯占位/标点，可受控 |
| 14 | 536175 | `${crop.label} seeds${r?\` (for spring)\`:``}` | 种子商店 `name:` 字段（`_seedShop` map） | **建议补**（`seeds`）；内层 `(for spring)` 已 R115 |
| 15 | 575284 | `${Milked/Sheared} ${name}: +1 ${item}` | `_toast` 动物产出；内层单词未收 | **建议补**（toast 文本）；需内层 `Milked`/`Sheared` 一并提取以利捕获翻译 |
| 16 | 575753 | `${name} the ${species} ${hearts}${resting?\` (resting)\`:``}` | 动物状态 HUD 数组 | **建议补/受控**；`the` 等短词 |
| 17 | 585561 | `Cooked ${dish}!${storage?\` (Bag full: put on the storage shelf.)\`:``}` | 厨房 `cook:` 回调 `_toast`；内层长句 R115 已 nested-static | **建议补**（`Cooked!`）；`_toast(` 距 > 320 窗口，可加 450 窗口或白名单 |

**建议下一步（供 lead 决策）**：P1 剩余 17 条里真正影响玩家观感的优先序：#2 Water HUD、#7 Buy、#8 Missing、#5/#6/#14/#4 商店/箱子行、#15/#17 toasts、#10 `or` 连接词；其余为低收益/组合行。可在后续 R120 用“画布文本 `C(`/`Ae(` 参数内 + 玩家函数 `rn/_seedShop` 白名单”或受控候选表驱动补译；本轮不扩大规则以免破坏 100% 精确率。

## 6. 风险/限制
- `playerCall` 上下文依赖 320 字符窗口 + 括号平衡（未做 AST）：若 `_ask` 的提示文本含大量括号字符或长链，可能误判/漏收；本轮真实 68 JS 人工抽验新增 14 条全部玩家文案，无 flag key/诊断泄漏；`Season look`/`fish-start` 已由 `DevContextRx`/调用边界测试锁定。
- 调用边界对括号字符在字符串内的情形是启发式（未去字符串遮蔽）；当前 68 JS 无误收，换游戏建议重跑抽验。
- P1 受控清单 17 条未自动进 JSON 新增；如需补译可由 lead 按 `Start/Length` 取原文并归入补译队列（其中内层文本多已在既有 nested-static 候选，避免重复翻译）。
- 本轮未改 ElectronAdapter；新增 14 条 `dynamic-template` 会在下次 ElectronAdapter 提取时走现有 `runtime-template` 循环（R118b 已接入 static-template；nested-static 50 不变）；真实 `.gtbproj` 未动。

## 7. 复现
```powershell
cd H:\File\DeepSeek\GTBox
dotnet build tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-restore
dotnet run --project tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-build -- --self-test
dotnet run --project tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-build -- `
  "H:\File\DeepSeek\gtbox-audit-20261224\r113-template-extractor\js" `
  "H:\File\DeepSeek\gtbox-audit-20261224\r119-nested-remnants\m1-dynamic-template-candidates.json"
```

## 8. 改动文件与证据
- `src/GTBox.Core/Engines/JsTemplateExtractor.cs`：R119 `PlayerCallContextRx`/`IsInsidePlayerCallArgument`/`DevContextRx`/`HasQuotedBranchWithNestedTemplate` + 短骨架/单 token 放行（不动 R118 既有规则与 7 static-template）。
- `tools/electron-template-extractor/Program.cs`：自测 21→23（新增 22/23；旧 21 未改）。
- 报告：`docs/evidence/coverage-nested-remnants-r119-2026-12-26.md`。
- 轻证据：`tools/compat-electron-sunmeadow/evidence/r119-nested-remnants/`：`m1-dynamic-template-candidates.json`（SHA256 `28791733…`）、`self-test.txt`（23/23）、`run.log`、`new-dynamic-vs-r118.csv`、`remaining-r118-classification.csv`、`controlled-candidates-r119.txt`、`remaining-133-context.txt`、`remaining-ranch-56.txt`。
- Audit：`H:\File\DeepSeek\gtbox-audit-20261224\r119-nested-remnants\`（候选 JSON + 上述清单；R118 模板分析见 `r118-extractor\all-templates.json`）。
