# R113/M1 Electron 动态 JS 模板全链路：设计 + 提取原型报告（2026-12-25）

**范围/边界**：本地开发基线 H仓库 `4c6c9d97/1.87.80`（未 commit/push、未 bump、未碰 UI/RunModeDialog、未改真实 `.gtbproj`/app.asar/游戏目录）。本阶段只做**设计 + 提取侧原型**；运行时匹配/回填留待下一步，避免与 Canvas hook 冲突。全中文。

## 1. 现状只读检查
- `GTBox.Core.csproj` 只有 `ZstdSharp.Port 0.9.1`，无 JS parser 依赖；无网络新增包必要，采用**轻量词法 + 括号感知扫描器**（非 AST）。
- `ElectronAdapter.ExtractTemplateUiTexts` 用正则反引号 `TemplateLiteralRx` 提取；`TemplateInterpIdentRx` 只折叠同文件 `${ident}` 简单常量，其余含 `${` 被 `Add` 丢弃；不支持嵌套 `${...}`/表达式内字符串/嵌套反引号可靠边界。
- `JsLiterals.Scan` 只返回普通引号字符串，遇到模板整体跳过。所以动态模板此前不在工程/词典，运行时最终整句自然无命中。

## 2. M1 最小落地架构（建议；实现分阶段）
### 2.1 提取候选 → 项目存储
- 新增 `JsTemplateExtractor`（本次已实现）输出 `JsTemplateCandidate`：
  - `Template`（规范化空白，动态表达式替换为稳定占位符 **`⟦0⟧,⟦1⟧…⟦n⟧`**；按出现顺序编号）。
  - `RawTemplate`（原始反引号内容）、`Expressions`（每个占位符原 JS 表达式）、`FoldedConstants`（折叠记录如 `Q=Ethan`）、`Context`（附近源码，供 UI/噪声审计）、`File/Start/Length`。
- 未来写入 `.gtbproj` 建议**复用 Segment**：
  - 新增 `Kind="runtime-template"`；`Original=Template`（`⟦0⟧…`），`Translated` 由翻译后同标记文本填入；其它字段沿用 Id/File/Locator/Excluded/Failed。旧工程无此 Kind → 行为完全不变；旧 reader 忽略未知 Kind 或按普通段显示不影响旧静态提取。备选独立 `TemplateRules` 列表以便不计入总进度；推荐先 Segment 以复用现有翻译/导出/备份管线和 DeepSeek 补译。
  - `RawTemplate/Expressions` 存附加可选字段（或仅候选审计阶段保存），运行时只需要 Template/Translated+占位符编号；**不要把表达式值当文本翻译**。
  - 全常量折叠的 `static-folded` 输出**普通静态文本候选**（可交 DeepSeek 补译后作为普通 runtime 段或直接匹配），**绝不重复生成 pattern/runtime-template**；纯静态无反引号表达式模板跳过（保持现有静态提取职责）。
- 翻译规则：提示词要求保留 `⟦n⟧` 占位符数量/编号/每个一次（可语序调整但不能删/重复/改写）；保存前校验占位符集合及计数一致，失败拒绝入库并保留原文；译文里若 marker 重复出现需报错。

### 2.2 RuntimeDictionary / RuntimeInjection（下一步实现，不在本阶段改动）
- `RuntimeDictionary.FromSegments` 目前将所有段 `TryAdd(Normalize(Original))`；加模板后必须：
  - 跳过 `Kind=="runtime-template"` 的 literal 整句表（不能把 `⟦0⟧` 当普通字面）；单独收集 `TemplateRules`。
  - 编译锚定正则：按 `⟦(\d+)⟧` 拆 literal/占位；literal 做 `Regex.Escape`，空白 run 变 `\s+`；占位用受限捕获 `(.+?)`（建议加最小非空/最大长度上限/原节点长度总限，默认不跨句/不贪心）；`^...$` 锚定并忽略首尾空白（可套用现有 norm/trim 策略）；占位≤8、模板总字符上限（例如 1200）。
  - 排序：literal 总长度降序/占位少优先/全字面词典优先于模板；合并重叠命中只取一个最specific；同模板多译文/多规则保留候选并记录冲突。命中结果解析译文占位符（要求编号在 0..n-1 各一次）把捕获原文回填；**首版捕获值保持原样**（不对捕获词二次翻译，避免乱译/递归），后续可选仅对捕获值查普通词典。
  - RuntimeInjection：`translateText` 在现有「整句→弱→UI→rules→前导装饰→逐句→CJK子串→R110片段兜底」之后、片段兜底前（或按产品定义在装饰处理后）尝试模板匹配；模板整句优先于片段兜底，避免 HUD/句子被拆词乱译。新增 `stats.templateHits/templateMisses` 可选诊断。沿用 R107/R110 ownership（translatedOwned/attrOwned、前导装饰、片段兜底）确保禁用/动态复用/还原安全。
- 兼容旧project：旧文件无 `runtime-template` 段 → 不编译任何模板，与现状逐字节/行为一致；旧静态提取保留不删除；现有 `ExtractTemplateUiTexts` 暂不改，避免噪声/回归（原型独立模块 runner 先产出候选，接入 ElectronAdapter 时建议只读调用新模块另存候选，不混入旧 `Segments` 直到翻译/存储方案落地）。
- 术语/版本：M1 先不加 `FormatVersion` bump；以 Segment.Kind 可选枚举字符串；如未来独立字段则需 WhenWritingNull 保持 legacy hash 兼容（与 R106 Format/Version 同一原则）。

## 3. 本次已实现（可编译提取原型）
- `src\GTBox.Core\Engines\JsTemplateExtractor.cs`（481行，`GTBox.Core` 编译通过）：
  - `ScanTemplates`：轻量 JS 词法：跳过注释、单/双引号字符串、regex（按表达式位置判断），识别反引号模板；括号感知 `ParseExpression` 处理嵌套 `${...}`、对象字面量 `{}`、字符串/注释、嵌套反引号（标记并整条跳过）；LiteralChunks 解码 JS escapes（`\\`、`\n`、`\xNN`、`\uNNNN`、`\u{...}`、转义反引号等）。
  - `Extract(js,file)` → `JsTemplateExtraction{Candidates, Stats}`；同文件简单常量收集：只接受**全文件唯一一次赋值**（排除 `==`/`=>`）且短字符串/简单反引号无 `${`/无换行/无 `$`/无 `\`、长度1..80 的 `ident=literal`；折叠后全常量→`Kind="static-folded"`、无占位、不产 pattern；混合→常量折入 literal，仅真正动态 `${}` 保留 `⟦n⟧`；纯静态无反引号表达式模板跳过。
  - 候选过滤：HTML 标签、GLSL/CSS 关键字/函数/单位/字体、路径/资源扩展名/URL、代码符号 `{ } [ ] = ; \ => && ||`、纯标识符/无自然空白/属性 key、诊断上下文（直接包在 `throw Error(`/`new Error(`/`console.warn|error|log`/`warn(`/`error(`/`_warnX(`/`.push([...` 收集器）排除；谓词/词数门槛见下；含嵌套反引号表达式排除并计数。
  - 结果稳定标记 `⟦0⟧…`、`Expressions`、`FoldedConstants`、`Context`、原始 `RawTemplate`、文件/偏移；同文件按 Kind+Template 去重。
- `tools\electron-template-extractor\`（新 console 项目，仅 ProjectReference `GTBox.Core`，无外网包）：
  - `--self-test`：9 条合成回归；`dotnet run --project tools\electron-template-extractor\electron-template-extractor.csproj -c Debug --no-restore -- --self-test` → **9/9 PASS**（demonstrated：Q=Ethan 静态折叠不产 pattern；Q+n 混合保留 ⟦0⟧/Folded Q=Ethan；注释/字符串忽略；嵌套 `${}` 对象/三元 balance；嵌套反引号整条排除；CSS/GLSL/路径/HTML/class 拒绝；诊断上下文拒绝、`_say` 保留；纯静态跳过；转义反引号+多句）。
  - 输入 = 从真实 app.asar 只读解出的 `game/**/*.js` 临时目录（68个 JS；`%TEMP%\sun-asar-r110`）；输出指定候选 JSON；**不写游戏/工程**。

## 4. 真实 Sunmeadow 提取结果（只读 app.asar，68 JS）
- 输出（audit）：`H:\File\DeepSeek\gtbox-audit-20261224\r113-template-extractor\m1-dynamic-template-candidates.json`；repo轻证据副本 `tools\compat-electron-sunmeadow\evidence\r113-template-extractor\`（候选JSON + 自测日志）。
- 统计（`stats`）：
  - Template literals：44,305（含表达式/静态/嵌套等所有顶层反引号）
  - **dynamicCandidates：268**（`Kind="dynamic-template"`，含占位符 `⟦n⟧`）
  - **staticFoldedCandidates：16**（同文件常量全部折叠成具体句；建议人工/DOM 核对后补译）
  - pureStaticLiteralsSkipped：42,332（有现有静态提取负责）
  - rejectedNested：274（表达式内嵌套反引号，整条排除；NestedTemplateExpressionsSkipped=274）
  - rejectedHtml：40、rejectedCodeLike：905（CSS/GLSL/路径/代码/属性拼接/符号等）、rejectedNotProse：74、rejectedDiagnostic：377（诊断/开发日志上下文）
  - foldedExpressionCount：62（仅安全唯一赋值常量；避免压缩 bundle 中 `t/e/n` 等重复局部变量误折）
- 文件分布：RanchSystem 193、StoryRunner 18、Travel 14、strings 8、CombatSystem 6、SeasonKitParts 5、CampaignStorage 4、game 4…（RanchSystem为主体，符合剧情/HUD模板来源）。
- **真实目标句覆盖（最终JSON实读）**：
  - `You need an axe to ⟦0⟧. Bram the blacksmith in Willowbrook forges one.`（`_toast`，原 `_say/_toast` 动态句）
  - `Cut down the ⟦0⟧. The soil is ready for new seeds.`
  - `I'll need ⟦0⟧ ⟦1⟧ for the fittings. The mine's got it.` / `I'll need ⟦0⟧ ⟦1⟧ for that. The mine has plenty — go dig.`
  - `No ⟦0⟧ seeds! Tom sells what grows this season.`
  - `Press ⟦0⟧ for the ⟦1⟧ to ⟦2⟧.`
  - HUD：`Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧`、`Tools −⟦0⟧% stamina · double harvest ⟦1⟧%`、`⟦0⟧ ×⟦1⟧ · sells for ⟦2⟧ G`、`⟦0⟧ ⟦1⟧ in hand.`
  - 静态折叠：`Ethan is filthy from the coop. Time for a clean shirt.`、`Claire stayed behind and ran Sunmeadow Ranch — … all on her own.`、`For five years, Ethan worked in the city — …`、`Claire is waiting inside the house. Go and see her first.` 等（Q=Ethan 折叠为具体句，未重复 pattern）。
- **抽验质量/已知噪声**：RanchSystem 候选以对白/任务/物品/HUD真实模板为主；非 RanchSystem 仍有少量开发/数据候选残留（如 `CampaignStorage` 的 `campaigns/⟦0⟧/⟦1⟧`、`Level "…"` 校验文案、`CombatSystem` 的 `combat.ware.⟦0⟧.name`/时间提示、`engine` 一些图形/内部模板），需在交给 DeepSeek 前人工按 `context/file` 复审或后续加强过滤；`staticFoldedCandidates` 中也可能有少量非玩家内容（需对照实际调用）。这些如实保留供审计，**不把268条全当可翻译最终清单**。
- 调试发现/修复：最初 `ScanTemplates` 在 `)`/`]`/`}` 后误置 `exprPos=true`，把后续 `/` 当 regex 吞代码导致 RanchSystem 50k–176k 区域漏扫（target `_say` 句丢失）；改为右括号后 `exprPos=false` 后模板扫描 37k→44,305、RanchSystem 候选148→193，目标句全部出现（自测+真实对比）。常量折叠初版因压缩 bundle 局部 `t` 多次赋值把 `${t}` 错折为无关颜色/数值；加「全文件唯一一次简单赋值」门槛后恢复目标 `${t}` 动态占位并保留 Q=Ethan 折叠（self-test9/9）。

## 5. 风险/限制（如实）
- 未做完整 JS AST：regex/除法、模板嵌套、奇异 escapes 为启发式；已用真实Sunmeadow 68 bundle跑通并修正词法状态，但其它Electron游戏/极短/复杂表达式仍需抽验或回归。
- 嵌套反引号表达式整条跳过（274条 outer），含 `cond ? \`A\` : \`B\`` 的模板目前不产候选；为避免 error，先不算 M1 必达，可在后续专门处理（把内层静态文案另提/展开变体）。
- 诊断上下文采用“紧邻调用”规则（throw/console/warn/error/push等）+ literal关键词/符号过滤；非 RanchSystem 仍混少量非 UI 数据/警告候选（见上），需要人工抽验；不会影响现有 `ExtractTemplateUiTexts`/旧静态提取（本次未改ElectronAdapter）。
- 简单常量折叠仅同文件、唯一赋值、短简单字面量；跨文件常量、对象属性、函数结果不fold（保留动态占位）；`Q=Ethan` 类可用；复杂shadow/动态变量仍作为表达式占位，由翻译规则保留。
- 运行时 regex/回填尚未实现：本阶段只交提取侧候选JSON与设计；下一步需实现 `RuntimeDictionary` 模板规则 + `RuntimeInjection` 匹配/回填 + C#/Node vm 回归，并决定是否/如何接入 ElectronAdapter/DeepSeek 翻译工作流；不应直接把候选当已翻译/真机已覆盖。
- 未改真实 `.gtbproj`、未额外改变真实游戏/工程；未 bump/commit/push；未跑 UI/GUI 操作（只读真实app.asar解析+临时JS目录+console runner）。

## 6. 复现命令
```
dotnet run --project tools/electron-template-extractor/electron-template-extractor.csproj -c Debug --no-restore -- --self-test
dotnet run --project tools/electron-template-extractor/electron-template-extractor.csproj -c Debug --no-restore -- "%TEMP%\sun-asar-r110" "H:\File\DeepSeek\gtbox-audit-20261224\r113-template-extractor\m1-dynamic-template-candidates.json"
```
（`%TEMP%\sun-asar-r110` 为本次只读解析 app.asar 的68个 game JS 临时解；runner不依赖网络/包；Core build Debug已通过，仅既有 warnings。）
