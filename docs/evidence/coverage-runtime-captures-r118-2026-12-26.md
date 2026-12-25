# R118 运行时捕获值递归模板 + 保守复合分段翻译报告（2026-12-26）

范围：仅改 `src\GTBox.Core\Runtime\RuntimeInjection.cs`、`tools\runtime-injection-p0-tests\run-injection-js-tests.mjs`；报告与 `tools\compat-electron-sunmeadow\evidence\r118-runtime-captures\`。未改 JsTemplateExtractor/ElectronAdapter/真实 `.gtbproj`，未碰 UI/ProjectSave，未 bump/commit/push。基线 H `9b9ae887`（1.87.84）；工作树中 JsTemplateExtractor/Program 的修改为并行代理，非本轮。

## 1. 运行时捕获值：有界递归模板翻译
原状（HEAD）：`matchTemplate` 捕获占位后只做整句 dict/weakDict + lookupWord 一次；像 `Now: ⟦0⟧` 的捕获 `Tools −0% stamina · double harvest 2%` 本身是另一条模板，但不会递归，仍英文。

实现（RuntimeInjection.cs）：
- 新增共用 `translateDirectOrTemplate(text, depth)`（只供捕获回填与复合分段；**不调用 translateText / 不进入 R110 片段兜底 / 不触发 DOM 或 Canvas**）：
  1. 归一化整句 `dict[sk]`；
  2. `weakDict[sk.toLowerCase()]`，及尾部标点去后的 weak 匹配；
  3. `lookupWord(text)`（完整词形/首字母大小写/HUD词表/单词查词；如 `MAX` 直接词典命中）；
  4. 若 `depth < MAX_TEMPLATE_DEPTH(=3)` 且有模板规则，调用 `matchTemplate(sk, depth+1)` 递归。
- `translateCaptureValue(val, depth)`：仅对含≥2拉丁字母且未含中文的捕获值尝试 `translateDirectOrTemplate`；命中且与原文不同才回填，否则保持捕获原文（数字/符号/单字母原样保留）。
- `matchTemplate(key, depth=0)` 改为有界递归：
  - **活动栈** `templateActive: Set<normalizedKey>`：进入匹配前若 key 已在活动栈立即返回 null；`try/finally` 移除；防自匹配/互相循环（例如模板 `⟦0⟧→甲⟦0⟧` 对 `Loop` 只回填一层 `甲Loop`，不会无限）。
  - 深度 `depth > MAX_TEMPLATE_DEPTH` 直接返回 null；递归捕获最深3层（外层0→内层1→…→3）；缓存按 `depth+'|'+key` 分开（`templateCache` 上限500），不会把深度截断结果污染浅层。
  - **统计不重复**：递归在 `matchTemplate` 内部完成，不调用 `translateText`；`stats.templateHits` 仍仅外层 `translateText` 命中时 +1（测试断言外层 Now 后 templateHits=1，不因内层工具模板增加）。
  - 回填仍按编号映射捕获组，不残留 `⟦⟧`；禁用还原/重开/重注入沿用 R107 ownership；重注入空模板清空规则/缓存闭包。

验证示例（Node vm，测试模板译文仅为夹具）：
- 模板 `Now: ⟦0⟧` → `现在：⟦0⟧`；`Tools −⟦0⟧% stamina · double harvest ⟦1⟧%` → `工具 −⟦0⟧% 体力 · 双倍收获 ⟦1⟧%`：
  - `Now: Tools −0% stamina · double harvest 2%` → **`现在：工具 −0% 体力 · 双倍收获 2%`**；
  - `At Lv 2: Tools −0% stamina · double harvest 2%`（模板 `At Lv ⟦0⟧: ⟦1⟧`→`在 ⟦0⟧ 级：⟦1⟧`）→ **`在 2 级：工具 −0% 体力 · 双倍收获 2%`**；
  - `Now: MAX`（dict `MAX→最大`）→ **`现在：最大`**。
- 循环：模板 `⟦0⟧→甲⟦0⟧`、输入 `Loop` → `甲Loop`、无 marker、templateHits=1、无栈溢出。

## 2. 保守复合分段翻译（` · ` 分隔）
位置：`translateText` 在普通整句/弱/UI/rules/前导装饰/模板/逐句/CJK子串之后、R110 `translateFragments` 之前调用 `translateCompositeSegments(t)`；前导 `▶` 等由既有装饰递归剥离并保留前缀。

规则（保守）：
- 仅处理长度≤1200、含≥2拉丁字母且 **包含精确 `" · "`** 的文本；用 `split(/(\s+·\s+)/)` 保留每个原始分隔符（空白/中点样式），段数≥2且≤8。
- 每段 trim 非空；**实质段**定义含≥2拉丁字母：
  - 实质段用 `translateDirectOrTemplate(seg, 0)`（整句 dict→weak/尾部标点→lookupWord→有界模板；不调用 translateText/fragments）；
  - 纯数字/符号/单字母等非实质段原样保留（如 `100%`）；
  - 任一实质段返回 null → **整段复合放弃 return null**，不采用部分译文，继续走后续原有兜底（R110 fragment 等）；未知段不会进入“复合成功”计数；
  - 所有实质段有译文且至少一段实际变化才采用；否则 null。
- 采用时拼接译文段+原分隔符，保留原外层空白；新增 `stats.compositeHits`（在 `__gtboxStats` 输出），并将复合缓存 `compositeCache`（rawTrim→result/null，上限500）；内部模板命中不计入 `templateHits`（测试断言复合成功 templateHits=0）。
- 说明：只按 `" · "` 分段（按需求先只处理 ` · `）；不按 ` | ` 切分，保留后续扩展空间。

验证示例：
- 模板 `eat: +⟦0⟧ stamina`→`吃：+⟦0⟧ 体力`，词典 `cooking ingredient→烹饪食材`、`cook, gift or sell→可烹饪、赠送或出售`：
  - `eat: +20 stamina · cooking ingredient · cook, gift or sell` → **`吃：+20 体力 · 烹饪食材 · 可烹饪、赠送或出售`**；
  - `▶ eat: +20 stamina · cooking ingredient · cook, gift or sell` → **`▶ 吃：+20 体力 · 烹饪食材 · 可烹饪、赠送或出售`**；
  - `eat: +20 stamina · 100% · cook, gift or sell` → **`吃：+20 体力 · 100% · 可烹饪、赠送或出售`**（纯数字符号保留）；
  - `eat: +20 stamina · mystery phrase · cook, gift or sell` → **原文保持**（未知实质段使复合放弃；未误用部分译文/compositeHits 不增）。
- 禁用/重开：递归结果 `现在：工具…` 禁用恢复原动态串，重开恢复中文；重注入空模板还原原文，templateHits/compositeHits=0、无 marker 残留。

## 3. Node vm 回归结果
- 命令：`& 'C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe' tools\runtime-injection-p0-tests\run-injection-js-tests.mjs`
- 结果：**36/36 passed**（原32 + R118新增4组）；日志：`tools\compat-electron-sunmeadow\evidence\r118-runtime-captures\node-vm-r118.txt`。
- 原32回归（含 M1/M2 Canvas2D/M3 miss诊断、旧动态复用/R110 HUD/模板/禁用恢复/重注入/enginePatch）全部通过；新增4：
  1. 递归外层 Now/At Lv + 内层工具模板、MAX 直查词典、templateHits 仅外层计数；
  2. 自匹配模板 `⟦0⟧→甲⟦0⟧` 有界循环防护；
  3. 复合三段模板/词典混合全译、未知段拒绝、纯数字符号保留、▶前缀、compositeHits；
  4. 递归/复合结果禁用/重开/重注入空模板无残留 marker。
- `dotnet build src\GTBox.Core\GTBox.Core.csproj -c Debug --no-restore`：**0错误**。

## 4. 限制/边界（如实）
- 未改真实 `.gtbproj`/app.asar/提取器；实际技能/perk/物品描述仍需 R118 extractor/DeepSeek 补齐相应模板原文译文（如 `Now: ⟦0⟧`、`Tools −⟦0⟧%...`、`eat: +⟦0⟧ stamina` 等），本轮 Node 测试用夹具模板；未在真实 Sunmeadow H 里验证，待 lead合并/真机。
- 递归深度3/占位上限8/每次模板尝试300/缓存500；复合最多8段/1200字符；避免性能爆炸。若捕获含中文或纯数字/符号不递归（保持原样）；嵌套模板仍找不到时保留捕获原文，不会乱译。
- 复合分段仅精确 `" · "`；不使用 ` | `、逗号等其它分隔符；每段为整段直接词典/单词/lookupWord/有界模板，不做段内 R110 词级片段兜底（防乱译）；未知段整句不采用，可能随后由 R110 片段兜底处理纯词级组合。
- 本轮未改 RuntimeDictionary/提取/翻译管线/ProjectStore，未 commit/push/bump；轻证据仅 Node 日志与本报告（无产品工程改动）。

## 5. R118b 真机小修（H1.87.85 技能标题/大写详情）

仅改 `RuntimeInjection.cs` 与 Node 回归；Node vm 最新 **37/37 PASS**（原36+R118b新增1组），日志已刷新 `evidence\r118-runtime-captures\node-vm-r118.txt`；Core Debug build **0错误**。

- **相邻占位非空**：模板编译时按 original 的占位顺序检测“当前占位后紧邻下一占位且两者之间无任何 literal”（`nextPos - (om.index + om[0].length) === 0`），此当前占位捕获正则用 `(.{1,120}?)`；最后一个/普通/后跟 literal 的占位仍 `(.{0,120}?)`（保留 HUD `Feed` 末尾 `${u}` 空捕获）。
  - 模板 `⟦0⟧ — Lv ⟦1⟧⟦2⟧` → `⟦0⟧ — ⟦1⟧ 级⟦2⟧`：`Farming — Lv 1` → `耕种 — 1 级`（不再 `耕种 — 级1`）；`Farming — Lv 5 MAX` → `耕种 — 5 级满级`；`Feed 6 Bag 3/10` 空尾捕获仍正常（旧测试通过）。
- **literal 大小写不敏感**：模板 `new RegExp(re, 'i')`；中文/原外部文本不变；捕获保留原始输入大小写。
- **捕获词形回退**：`translateDirectOrTemplate` 直接用 caseForms 顺序 `[原文规整, 全小写, 首字母大写, 全大写, 每词TitleCase]` 查 `dict[form]` 与 `weakDict[form.toLowerCase()]`（再 lookupWord），支持 `FARMING→Farming→耕种`、`MAX→满级`；不命中保持原捕获大小写（`UNKNOWN — LV 1`→`UNKNOWN — 1 级` 测试）。
- 新增 Node `R118b` 测试（实际夹具）：`Farming — Lv 1`→`耕种 — 1 级`；`Farming — Lv 5 MAX`→`耕种 — 5 级满级`；`FARMING — LV 1`→`耕种 — 1 级`；`FARMING — LV 5 MAX`→`耕种 — 5 级满级`；未知捕获 `UNKNOWN — LV 1`→`UNKNOWN — 1 级`；无 `⟦⟧` 残留；原36项全部仍过。

## 6. R119 逐字多行快速背包 overlay + “名称 ×数量”列表捕获（H1.87.86 新发现）

范围：仅改 `RuntimeInjection.cs`、`run-injection-js-tests.mjs`；Core Debug 构建 **0错误**；Node vm **41/41 PASS**（原37+R119新增4组，日志 `tools\compat-electron-sunmeadow\evidence\r118-runtime-captures\node-vm-r119.txt`）。未改提取/真实工程，未 bump/commit/push。

### 6.1 逐字/多行 `.lu-dialog__text` overlay 走统一翻译链
- 旧 `updateTypeOverlay` 仅 `dict[norm(raw整段)]`，多行 `_bag()` 的逐字 span（每字 `span.lu-c`）整段不是词典键→overlay 不创建、`typewriterHits=0`。
- 新逻辑（`updateTypeOverlay` + `translateTypewriterRaw/Whole`）：
  - **单行 raw**：直接调用现有 `translateText(raw)`（整句/模板/复合/逐句/CJK/fragment/前导装饰完整链）；保留原有单行字幕行为。
  - **多行 raw**：先整段尝试 **whole-only**（整句 dict/weak/尾弱、锚定模板、保守 ` · ` 复合；计数 templateHits/compositeHits）；未命中则按原换行 `split(/(\r?\n)/)` 逐行处理：
    - 空行/纯空白、无≥2拉丁字母的纯数字符号/已中文行保留原样；
    - 含≥2拉丁字母的实质行调用同一 `translateText(line.trim())`（整句/模板/复合/逐句/CJK/片段/前导▶）；
    - **所有实质行必须命中且与原文不同**、且至少一行实际变化才组成 overlay 文本；任一未知实质行→整段返回 null、隐藏 overlay（不显示半译/部分行）；保留原始 `\r\n`/`\n` 分隔与行序、前导 `▶`。
  - **不重复计 hits**：`translateText` 不增加 `stats.hits`；overlay 仅在 `typeKey` 变化且新文本成功显示时 `stats.hits++` 一次、`typewriterHits++` 一次（每整段新文本+1）；内部模板/复合/片段统计由 translateText 正常累计（多行 Bag/Seeds 各模板计 templateHits，不因 overlay 额外重复）。
  - 结果缓存 `typeOverlayCache`（raw→译文/null，上限200）避免同一 raw 每次 catchTimer 重复翻译/重复模板计数；类型更新/隐藏沿用原 `typeKey`/Shadow host；`__gtboxSetEnabled(false)` 仍仅隐藏，重开同文本恢复且不重复 typewriterHits/hits；`__gtboxDispose` remove typeHost → 重注入空词典/模板后不残留旧中文 overlay/host。
  - 原 span/推进/类/事件不动；overlay 写入自身 Shadow DOM，不参与 body observer/walk（测试 mock 逐字 spans+空格，shadow root 独立）。
- Node vm 新 mock `makeLuminatiEnv()`：`.lu-dialog` 内 `lu-c` 每字 span + 空格文本节点；`document.querySelector('#luminati-ui .lu-dialog.is-open .lu-dialog__text')` 返回该元素；mock createElement/attachShadow/documentElement/remove/分带 rect；触发 `1500ms` catchTimer 的 `updateTypeOverlay`。
  - 夹具（实际模板译文）：`Bag (⟦0⟧/10 kinds) · Windmill feed: ⟦1⟧ sacks, ⟦2⟧ bales`→`背包（⟦0⟧/10 种）· 风车饲料：⟦1⟧ 袋，⟦2⟧ 捆`；`Seeds: ⟦0⟧`→`种子：⟦0⟧`；词典 `Your bag is empty.→你的背包是空的。`、`Turnip→芜菁`、`Potato→土豆`、`Egg→鸡蛋`。
  - 输入 `Bag (0/10 kinds) · Windmill feed: 5 sacks, 0 bales\nSeeds: Turnip ×6, Potato ×4\nYour bag is empty.` → overlay 文本：
    ```
    背包（0/10 种）· 风车饲料：5 袋，0 捆
    种子：芜菁 ×6, 土豆 ×4
    你的背包是空的。
    ```
    断言 `typewriterHits=1`、`hits=1`、`templateHits=2`、无英文模板关键/无 marker。

### 6.2 模板捕获“名称 ×数量”列表
- `translateDirectOrTemplate` 在整句/弱/词形/嵌套模板之前优先检查含 `×` 的捕获值：按 `", "` 分片（单段 `Name ×N` 也支持；否则普通逗号句不处理），每片必须完全匹配 `^(.+?)\s*×\s*(\d+)$`（整段锚定，仅数字数量、名称含≥2拉丁字母）；名称逐个走同一有界直接查词/词典/模板流程（不再进入列表递归，深度保护）。
  - 所有名称必须命中且译文与原名不同才采用；任一名未知/未变化→整个列表值返回 null（捕获保持原文，不部分乱译）。
  - 输出保留 ` ×数字` 与 `", "` 分隔（名称译文按词典/模板；`Turnip ×6, Potato ×4`→`芜菁 ×6, 土豆 ×4`；单段 `Egg ×2`→`鸡蛋 ×2`）。
  - 普通句无 `×` 不触达；有逗号但某段非严格 `Name ×数字` 形状则返回 null（如 `Seeds: Turnip, Potato` 捕获保持 `Turnip, Potato`）。
- Node 断言：多段全命中；单段 Egg×2；含未知名 `Turnip ×6, Mystery ×2` 整值原样；普通非列表 `Turnip, Potato` 不被改写；模板命中计数不因名称查词重复。

### 6.3 R119 新测试（4 组，全过）
1. 逐字多行 Bag overlay：三行全中文、`typewriterHits=1/hits=1/templateHits=2`、无残留英文。
2. 列表捕获：多段/单段 Egg/未知名称整值保持/普通非列表不误伤。
3. overlay 换句更新、关闭隐藏（新文本重开 typewriterHits+1）、禁用隐藏/重开恢复不重复计数、未知多行整段拒绝隐藏、`▶` 前导与多行排版保留。
4. 重注入空词典/模板：旧 `__gtbox_type_overlay` host `remove`、新脚本不创建残留中文 overlay、`typewriterHits=0`。

### 6.4 边界（如实）
- 测试为 Node vm mock DOM/逐字 span，不是真实 Sunmeadow H 运行；真实 H 复测由 lead 随后进行；真实工程仍需 R119 extractor 补齐的 `Bag`/`Seeds` 模板译文（本轮仅运行时匹配/回填/overlay）。
- 多行覆盖仅对 `.lu-dialog.is-open .lu-dialog__text`（Luminati shortcut 沿用）；ask文本/选项/其它类型逐字组件不在本轮；` · ` 复合和“名称×数量”列表仅严格形状，不扩其它分隔符。
- 可选 HUD 截断 `…`/objective truncated 模板匹配未实现（按 lead 建议先不做），列入后续边界。
