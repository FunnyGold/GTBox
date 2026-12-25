# R110 Sunmeadow 残余提取/注入缺口只读审计（2026-12-25）

- 仓库 `H:\File\DeepSeek\GTBox`，审计基点 `e9822734`（1.87.77；期间他人另改 `RunModeDialog`/Shell UI，本审计未触碰）。
- 真实只读对象：`E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64` 的 `Sunmeadow Ranch-win32-x64.zh-CN.gtbproj`（审计时 9,769,228 B，16477 段全译，message 12957/runtime 3520）与 `resources\app.asar`（243,306,654 B，只读解析；68 个 `game/**/*.js` 临时解到 `%TEMP%\sun-asar-r110`，未写游戏目录）。
- 轻证据（本次只读脚本/统计）：`tools\compat-electron-sunmeadow\evidence\r110-audit\`（project-stats.py/.txt、dynamic-short-scan.py/.txt、html-css-scan.py/.txt）。**未改任何产品代码/测试/版本，未 commit/push；未运行 GUI/游戏**（library 正在真实 H 1.87.77 玩法抓取，审计时仅拿到 title-dom/初始 OCR，尚无玩法残余具体句）。

## 一、结论（先看）

1. **当前确定的最大残漏是动态 JS 模板**：`_say`/`_toast` 等运行时事件文案含 `${...}` 表达式、嵌套三元/链式 `.repeat(...)`/`toLocaleString()`，`ElectronAdapter.ExtractTemplateUiTexts` 现有逻辑最多只会折叠“同文件简单 `标识符` 常量 `${name}`”；任何未解析 `${}` 都在 `Add` 被丢弃。只读扫描真实关键 UI bundle 得到 **606 个“散文样动态模板”（589 个唯一原文）**候选（启发式初筛，含少量代码/路径需人工剔），其中 RanchSystem 的 `_say/_toast` 有大量真实对白/系统提示，例如：
   - `You need an axe to ${t}. Bram the blacksmith in Willowbrook forges one.`
   - `Cut down the ${i.toLowerCase()}. The soil is ready for new seeds.`
   - `${E[r.crop].label}: watered today. Ripe in ${E[r.crop].days-r.days} day(s).${r.fert===...}`
   - `No ${rt[r].toLowerCase()} seeds! Tom sells what grows this season.`
   - `I'll need ${t.n} ${D[t.ore].name} for the fittings. The mine's got it.`
   - `Clang... clang... There. A ${sl[gl(t,s)]} ${ol[s].name}. ...`、`... plot${r.length>1?...}`、`${'\n'.repeat(...)}` 等（完整列表见 `dynamic-short-template-scan.txt`，启发式需再按 UI/代码分类）。
   - 这类文本运行时 DOM 是**包含动态变量的最终整句**，静态词典没有该整句 → `translateText` 无命中 → DOM 保持英文；这是“工程16477/16477全译但仍见英文”的直接可解释缺口之一（R107/R108 已分别修纯静态引语/省略号/引号等；剩余动态模板为此前报告已如实列，R110 量化）。
2. **短 UI 模板被过滤**：纯文本 backtick 分支要求 `s.Length>=4` 且 `LooksProse` 或 `^[A-Z][A-Za-z]{3,39}$`，并拒 `{ } = ; < > [ ] \`；真实 JS 中 `Cow`、`Egg`、`Yam`、`Koi`、`Elk`、`Pip`、`» RUN`、`rain`、`sunny`、`egg` 等短词/短语不在工程 Originals（精确比较）；部分是可见物品/动物/天气/状态标签（如 `Cow/Yam/Koi/Elk` 在物品/牧场逻辑），部分为内部 key（`ok`/`done`/`div`）。需按“实际显示位置”白名单/候选池处理，不能全收（会把 id/枚举当文案）。
3. **HTML/静态入口当前基本无漏**：app.asar 仅 2 个 HTML（`game/game.html` 15,967B、`game/index.html` 145B）；game.html 3 个文本节点（Sunmeadow Ranch×2、Loading）全部在工程；HTML 无 title/placeholder/aria-label/alt 文本；CSS `content:` 无含字母可见文案。prompt/settings/存档/角色面板菜单由 JS 模板/动态数据生成，不是漏扫独立 HTML；其静态部分大多已被 R107/R108 收，动态/短标签仍有上述残漏。
4. **字典构建不是本轮 Sunmeadow 半译的根因（有数据）**：工程 16477 段，`Excluded=0`、`Failed=0`、Kind 仅 message/runtime；NFKC+空白折叠后唯一原文 **4924** 个，**不同译文冲突=0**（原始精确原文冲突仅 1 个极小项）；R107 title-dom 的 `dictKeys=4924` 与唯一原文数完全一致。重复段主要是 JSON 消息同一句多次出现且译文一致，**first-wins 在 Sunmeadow 当前工程没有造成错译/冲突**。仍需作为通用健壮性修：`FromSegments` 未过滤 `Excluded`/未按 Kind 优先级、同原文不同译文 first-wins、零宽/软连字符/弯引号 NFKC 未清（见后）。
5. **注入侧（当前 HEAD 已含 R107/R108）**：`translatedOwned`/`attrOwned`+attributes observer 已修，title/placeholder/aria-label/alt 动态复用不再粘旧；但仍有：
   - `.lu-dialog__text` 专属逐字 span overlay，其它逐字/多节点文本无通用聚合；`walkInline` 仅单层单 inline 子，hosts 不含 `button/a/option/summary` 等，多 inline（kbd+span、图标+文字、多链接）或每字 span 仍只能逐节点匹配，整句键失效 → 半中半英；
   - 只覆盖 DOM 文本+4属性；无 Shadow DOM/open roots、iframe/webview、document.title、`aria-description`/`aria-valuetext`/input `value`；Canvas/WebGL 自绘（Sunmeadow three.js 渲染场景+DOM对白/HUD；纯 canvas 文字）不在 DOM 注入范围，R107/R108 已证实当前序章对白/HUD/标题在 DOM 可译；若 library 后续抓到 canvas 自绘文字则是能力边界，不是字典问题；
   - `enginePatch` 仅 MV/MZ；Electron 注入 `BuildScript(dict)` enginePatch=false，无 Canvas/three.js 文本钩子。
6. **library R110 实时证据（审计时）**：`r110-sunmeadow-english\library\title-dom.json`：title `installed=true enabled=true hits=148 dictKeys=4924 bodyLen=235 cn=128`，标题/说明/按钮全中文；OCR 初始/当前仅抓到 GTBox 主窗/标题阶段，玩法具体英文句尚未落到 audit（OCR 把 GTBox 自身界面英文也识别进文本，不能当游戏残留）。因此本报告**不冒充已定位用户玩法残句**；上面动态模板/短标签是确定代码覆盖缺口，具体某句仍需 library 或 lead 的玩法截图/DOM 对照确认。

## 二、逐项核查结果

### 1) ElectronAdapter 提取残漏
- **纯文本 backtick 分支**：仍 `s.Length 4..600`，拒 `{ } = ; < > [ ] \`（R108 已放开 `:`、`/`、`*`、引号/括号、`${}` 外的普通文本）；只把**同文件、纯标识符且值无 `$ \ 换行`、长度≤80 的常量**折进 `${name}`；表达式/成员/函数调用/三元/nested template/`.repeat`/`toLocaleString` 一律保留 `${` → `Add` 因 `s.Contains("${")` 丢弃。
- **动态模板量化**：RanchSystem/CombatSystem/CampaignStart/CampaignStorage/StoryRunner/storyUI/game/Travel/partyUI/strings/ContentText/WeatherLook/evermere/Party 扫描得到 606 个 prose-ish 动态模板（589 唯一）；RanchSystem `_say/_toast` 第一模板就有 123 个以动态/`.repeat` 开头（脚本采样，未去重上下文）。这些是真实 UI/对白输出模板，不是渲染无关代码；需与 library 具体残句对应后做模式方案。
- **短标签**：`TemplateTitleLabelRx=^[A-Z][A-Za-z]{3,39}$`（≥4 字母）且长度<4直接跳过，因此 `Cow/Egg/Yam/Koi/Elk/Pip` 等不在工程；`rain/sunny/egg` 小写也因首字母/Gating 丢弃。注意 `Cow/Yam/Koi/Elk/Egg/Pip` 可能由 JSON/JS 数据数组驱动显示（如果实际 DOM 显示即残漏）；建议抽取为候选、人工/实机确认后再翻译，不直接无脑加入。
- **其它 bundle**：真实只有 2 个 HTML，其它页面都是 JS 字符串/模板（RanchSystem 612KB、CombatSystem 532KB、Travel 425KB、evermere 271KB、CampaignStart 33KB、CampaignStorage 8.6KB、partyUI 43.7KB、storyUI 12KB、strings 15KB、ContentText 7.8KB 等），静态固定模板/JSON/普通引号大部分已在 16477 中；**动态模板/短标签是主要剩余**，不是“只漏了 game.html”。
- **噪声**：R108 报告已承认仍有 CSS/字体/编辑器/和弦名等噪声；R107/R108 放宽后候选池中可能混入日志/错误文案（本次未新增改动，沿用 R108 报告）；DeepSeek 多保留为原文而非加工程。建议后续抽验新增候选（尤其动态/短词）按来源上下文标 UI/日志，不要只看总数。
- **静态引号内转义/大小写**：R108 已还原 `\' \" \`` 并支持 narrativeMarker；本次只读扫描仍见 `_say` 动态 `"I'll need ${...}"` 等因 `${}` 漏而非转义；大小写短标签漏见上。纯静态转义未发现新的系统性漏（除动态表达式）。

### 2) RuntimeInjection 残漏（当前 HEAD e9822734）
- **已修复/有效**：applyNode translatedOwned（新原文/未知英文先释放旧 orig/owned 再翻译；禁用只还原 owned 节点）；applyAttr attrOwned + attributes observer + 首次未命中→新值更新；文本/属性动态复用 Node vm 回归已过（R108 报告11/11）。
- **剩余通用缺口（按对 Sunmeadow 概率）**：
  1. **通用逐字/多节点文本**：仅 `.lu-dialog__text` 有 typewriter overlay（按 innerText 整句查 dict→Shadow DOM 覆盖显示）；若 Sunmeadow 其它界面/选项/角色面板把词拆进多个 span/每字 span，逐节点查不到整句就保持英文；`walkInline` 只对单层一个 inline 子做拼接（且 hosts 列表不含 button/a/option/summary/dt/dd/legend/图标签），多 inline/kbd+span/多链接/每字 span 不聚合。**这是确定的覆盖限制**，是否能对上 library 抓到的具体界面需看真实 DOM 样例。
  2. **Shadow DOM/iframe**：walk 只 document.body 普通树；不进入 open/closed shadowRoot、不进入 iframe/webview；若 prompt/菜单用 Web Components 或 iframe，整块不译；document.title 不在 body 也不译；aria-description/aria-valuetext/value 不在 ATTRS（仅 title/aria-label/placeholder/alt）。
  3. **Canvas/WebGL**：EnginePatch=false for Electron；three.js 画场景无文本，但若某菜单/HUD用 canvas 自绘，DOM 注入完全看不到；需靠 CDP canvas hook 或明确边界。
  4. `walkInline` 内联写入的 inlineOwned 归属机制存在；本次未发现新的 stale bug；但动态仅新增子 inline 时 MutationObserver 只 walk added 子，不会重跑父 host 的 walkInline，需等下一次 catchTimer（前8次/12秒）或其它全扫；12秒后新拆分文本可能漏内联聚合。
- **无证据不要归因**：library 当前只抓到 title 全中文；不能把未验证的 canvas/拆词说成已发生根因，需对比真实玩法 DOM/截图。

### 3) 字典构建（当前 Sunmeadow）
- `FromSegments`：无条件排除空白/译文空白/Original.Trim()==Translated.Trim()；**未看 `s.Excluded`、未按 Kind 过滤/优先级**；`_map.TryAdd(Normalize(Original), Translated)` 与 `_rawMap.TryAdd(Original.Trim(),Translated)` first-wins；`_rawMap` 未NFKC、CJK子串只对含中文输入（英文源不走）；`Normalize` NFKC+`char.IsWhiteSpace`折叠，不清零宽（200B/C/D/2060）、软连字符00AD、部分弯引号/破折号；JS norm 同源但同样未清。
- **Sunmeadow 数据结论**：Excluded=0/Failed=0/Kind message12957+runtime3520；唯一归一原文4924、不同译文冲突0 → **first-wins/Excluded 未导致当前半译**；同原文大量重复是 JSON message 重复，译文一致；字典4924键=唯一原文数，与 title-dom dictKeys4924吻合。`rawExactConflict=1` 极小项，不影响总体。
- **通用风险仍在**：其它工程若 excluded 或同原文多译文会误注入/错选首条；建议后续过滤 Excluded、同 Original 多译文记录冲突并保留候选/按Kind优先；零宽/软连字符/弯引号清理需 C#/JS 同步，加回归避免单边漂移。
- **弱匹配**：weakDict按小写+去尾部标点，对英文短词 `Run/run/RUN` 能命中；但首条键冲突时 first-wins；本次工程无译文冲突，不是残漏根因。

### 4) 最小通用修复方案/工作量/风险（建议先方案再落地）
- **P1 动态模板模式（最高收益，但不应15min内硬做）**：
  - 提取：在 `ExtractTemplateUiTexts` 对 backtick 原文做**括号感知扫描**，把 `${...}`（含嵌套 `${}`、三元、`.repeat`）替换为统一占位符（如 `⟦0⟧`/`{0}`，记录 literal片段+占位数量+可选 hint）；仅当至少含2-3个英文词或句末标点、占位≤6、长度4..600、过滤日志/CSS/GLSL/代码后输出**模板候选**（Kind=`runtime-template` 或单独工程字段，不混普通Segments以免现有词典把 `{0}` 当字面）。
  - 翻译：DeepSeek指令要求保留占位符顺序/数量；翻译结果如 `你需要一把斧头才能⟦0⟧。铁匠Bram在Willowbrook打造。`；项目保存模板原文/译文/占位元数据；不把实际变量值计入翻译。
  - 注入：RuntimeDictionary 将模板编译为锚定正则：literal部分 Regex.Escape + `(.+?)`/`([^...]+?)`捕获（限制输入长度/占位数量，防ReDoS/跨句吞）；JS `translateText` 在整条字典 miss后按模板顺序（literal长度降序、占位少优先）匹配取捕获；将译文按占位符替换为捕获值；若捕获值本身在词典（如物品名）可选择二次翻译或保留（需产品决策，首版建议仅保留变量值，避免二次误译）；只对非空文本/整节点生效，随已有 orig/owned 机制可关闭还原。
  - 风险/工作量：嵌套/转义/模板中模板解析需小心；模式冲突（多条模板相似）需按specificity选择/记录歧义；占位捕获贪婪会吞标点，先要求 literal边界足够（至少两边有≥1词或锚点）并限占位；**新工程/旧工程需要重提取+补译，R110 15-20min内无法安全完成全链路+验证**；估计 ElectronAdapter提取+C#模板模型/词典+JS匹配+Node vm/自测约2-4h。**本轮未改代码，不建议仓促大改**。
  - 轻量过渡：只把动态模板的**静态完整句片段**（如 `Bram the blacksmith in Willowbrook forges one.`、`Tom sells what grows this season.`）提取为普通 sentence 键；RuntimeInjection 已有 `bySentences` 可按句切分，使动态句的第二句可中文（第一段仍英文，半译不完整）——收益有限且可能半句混排，**仅作临时缓解不建议默认上**。
- **P2 短 UI 标签提取（小-中风险）**：对 backtick 纯字母2-3字符/小写已知分类词抽为候选（人工/DOM验证）；避免全量标题/枚举污染；可与模板一起抽候选清单交产品翻译；本轮未改。
- **P3 RuntimeInjection 通用逐字/多节点（中风险）**：参考现有 `.lu-dialog__text` overlay，扩展到“容器文本大部分由每字符/短span组成、整体 innerText 命中词典且节点数≥N”的通用只读 overlay（不重排原DOM/不动事件）；或增强 walkInline 支持多inline（保留锚点）与 hosts BUTTON/A/OPTION/SUMMARY。需大量DOM形状回归，防误覆盖代码/kbd/链接；本轮未改。
- **P4 低风险小改（可后续）**：ATTRS 增 aria-description/aria-valuetext/value 并加入 observer attributeFilter（注意 value 为表单值不要写回错误）；document.title 也走 translateText；open shadowRoot 递归（attachShadow hook）；iframe via CDP allFrames 需平台层；不建议本轮顺手改。
- **P5 字典健壮性**：FromSegments 过滤 Excluded；同 Original 不同译文保留冲突清单/不静默覆盖；规范化零宽/软连字符/弯引号对齐 C#/JS 并加 Node vm 测试；对 Sunmeadow 当前不是根因但通用必要。

## 三、下一步最小验证（10min内可做，不改代码）
1. 向 library/lead 要 R110 真实玩法残留英文的**DOM outerHTML/textContent + 是否 canvas 可见 + `__gtboxStats`**（或 audit 最新 `ocr-current`/CDP）。对每条英文：查 project Original/NFKC原形是否在工程；若在→注 in-place/拆分/属性/orig；若不在→查是否来自动态 `_say/_toast` 模板（RanchSystem 上述 pattern）或短标签/其他 bundle。
2. 对具体动态句在 RanchSystem JS grep 源模板（例如 `No ${rt[r].toLowerCase()} seeds!` 等），确认 UI 调用上下文；用 Node vm 复现当前注入函数 `translateText(finalSentence)` 返回 null；对照 R108 动态模板 scanned list。
3. 对短标签 `Cow/Yam/Koi/Elk/Pip` 在 app.asar JS 查显示调用点（不是仅key）；若实际 DOM 可见则列候选交翻译/模板方案。
4. 若 library 抓到 canvas 自绘：用 CDP hook CanvasRenderingContext2D.fillText 记录字符串，确认是否字典可译；若来自 three.js 3D纹理则只能明确边界/引擎级方案。
5. 回归基线：`tools/runtime-injection-p0-tests` Node vm 现有11/11（本次未修改代码/未重跑），Core R107/R108属性动态修复已在 HEAD；任何模板/overlay改动需新增 Node vm 回归 + C# selftest。

## 四、边界/诚实说明
- 本次只读审计真实 `.gtbproj`/app.asar（未写游戏目录）、未跑GUI/网络/产品构建；未改产品/测试/版本/未commit/push。临时提取在 `%TEMP%\sun-asar-r110`，仅repo新增本报告与`evidence\r110-audit`只读脚本/统计。
- 606/589 动态模板为启发式初筛（含少量代码/路径/GLSL未剔干净），不是最终可翻译清单；`Cow/Egg/...`短词是否实际显示需DOM/调用点确认，不能直接全译（含id/枚举噪声）。
- library当前audit仅title/初始OCR，未抓到用户玩法具体残留句（R110期间H1.87.77 title全中文）；上述动态模板/短标签/注入拆词是确定代码覆盖缺口，是否正好对应用户当前看到的那句需真实玩法DOM确认。R107/R108已修复的静态叙事/标题/属性复用不重复算未修。

## 五、R110 本次已落地的最小安全修复（A+B；lead提供真实HUD残句后）

> 修改文件仅 `src\GTBox.Core\Runtime\RuntimeInjection.cs`、`tools\runtime-injection-p0-tests\run-injection-js-tests.mjs`；未碰 UI/RunModeDialog、未改真实 `.gtbproj`、未bump/commit/push。轻证据 `evidence\r110-audit\node-vm-r110.txt`（13/13）、`additional-entries.json`（也写到 `H:\File\DeepSeek\gtbox-audit-20261224\r110-sunmeadow-english\additional-entries.json`）。

### A) 前导装饰符号（▶▸•●✓等）
- `translateText` 在整句/弱/UI/规则未命中后，用 `LEAD_DECOR` 剥离前导装饰（不把符号当词典键），保留前缀（含其后空白）递归走同一翻译链（整句/逐句/片段兜底等）；命中后返回 `前缀+译文`，并累计 `stats.decoratedHits`。
- 示例：`▶ Go inside the house and meet Claire.` → `▶ 进屋去见克莱尔。`（工程已有去箭头句译文）；前导/尾随原始空白保留。
- 仅在剥离后仍有非空 core 时触发；若词典本身收录带符号整句，原整句命中优先，不受影响。

### B) HUD/组合片段保守兜底
- 位置在整句/弱/UI/rules/逐句/CJK子串均未命中后。只处理含≥2连续拉丁字母、非纯中文、非 http/www/@ 地址的文本；`stats` 新增 `fragmentHits/fragmentWords/decoratedHits`（不改变原 hits 计数语义）。
- **快捷键标签**：`I: bag · B: journal` → `I：背包 · B：日志`（单字母键名保留，冒号转全角；仅当词可译）。
- **安全拆分**：只替换拉丁词（`[A-Za-z]+`含撇号），空白/数字/`·`/`/`/`:`/`|`/破折号/标点/未知词原样保留；不重排、不改 DOM 结构/事件。
- **词表优先级（仅片段兜底）**：内置小表 `hudWords`（短星期 Mon→周一…Sun→周日；完整星期 Monday→星期一…Sunday→星期日，与工程现有 Monday 等一致；Spring/Summer/Autumn/Winter；Feed→饲料、Water→水量、Bag→背包、Journal→日志、Pick→镐、Stash→储藏）→ 主词典/弱词典（大小写/原形/首字母大写/全大写/小写变体）→ uiDict；同译文为原文的词不算命中。
- **保守采用门槛**：有效字母 token（长度≥2）中至少1个命中；若文本具 HUD 结构（含数字/·/•/|/:：/—– 或键帽标签命中）则命中 token 至少 75%（`matched*4 >= significant*3`），未知词保留不改写；非结构普通句必须所有有效 token 均命中且有效 token≤4，否则**整段返回 null保持原文**。纯中文/无拉丁字母不进入。
- **HUD语境冲突**：工程已有 `Water`→水域、`Pick`→选择、`Stash`→储物箱（engine/strings/RanchSystem），直接改这些原词会破坏普通句。因此仅在片段兜底 token 级用 `hudWords` 覆盖为水量/镐/储藏；整句精确节点仍按主词典。`Bag`/`Journal` 工程已与 HUD 一致。`Feed` 工程精确 Original 缺失，由 hudWords 提供，并列入 `additional-entries.json` 候选新增。
- **新增候选** `additional-entries.json`：仅8个项目中不存在的精确 Original（Mon..Sun短星期、Feed→饲料），不改既有译文；列出既有 skipped/`hudContextOverrides`（Water/Pick/Stash等）供 lead 决策是否合并；本代理未改真实工程。
- **Node vm 回归**（`tools\runtime-injection-p0-tests\run-injection-js-tests.mjs` 新增2条，全量 **13/13 PASS**，日志 `evidence\r110-audit\node-vm-r110.txt`）：
  - `▶ Go inside the house and meet Claire.`→`▶ 进屋去见克莱尔。`（含前后空白保留）；
  - 真实HUD mock 字典仅含 `Water→水域`、`Bag→包`、objective句：`Mon · Spring 1`→`周一 · 春季 1`；`Feed 6/0   Bag 0/10`→`饲料 6/0   背包 0/10`；`Water 0/12   I: bag · B: journal`→`水量 0/12   I：背包 · B：日志`；`I: bag · B: journal`→`I：背包 · B：日志`；`Pick 2/3`→`镐 2/3`；`Stash 0/10`→`储藏 0/10`；未知长句 `The farm looks just like I remember.` 保持英文不乱译（即使 Farm 可译，未达门槛）。
- **未做/限制**：只跑了 Node vm（实际读取本次修改后的 RuntimeInjection.cs）；未在本轮跑 C# 全量构建/selftest（他人同时改 UI，avoid冲突；请lead/chona构建），未更新真实.gtbproj或真机复测HUD；动态 `${}` 模板的通用模式方案（C）本轮**未实现**（需要占位符模型/翻译/正则全链路，见前文，报告已列仍约589动态候选/真实 `_say` 约20+）；片段兜底对普通句子故意非常保守，动态叙事句仍需模板方案；`hudWords` 仅片段兜底，独立纯 `Water` 整节点仍主词典水域，若 HUD 无数字/结构的单 token 需要项目语境表或扩展；片段兜底可能对含数字的短技术英文（如 `Season 2` 若词表命中）翻译，已有75%阈值但上线仍需回归。
