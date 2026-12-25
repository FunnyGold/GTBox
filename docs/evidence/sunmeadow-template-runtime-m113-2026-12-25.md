# R113/M1 运行时模板匹配/回填实现（2026-12-25）

范围：只改 `src\GTBox.Core\Runtime\RuntimeDictionary.cs`、`src\GTBox.Core\Runtime\RuntimeInjection.cs`、`tools\runtime-injection-p0-tests\run-injection-js-tests.mjs`；未改 UI/RunModeDialog/ElectronAdapter/真实 `.gtbproj`/app.asar；未 bump/commit/push。以下均为本地验证结果。

## 1. 数据模型与 C# 编译（RuntimeDictionary.cs）
- 新增 `RuntimeTemplateRule { Original, Translated, Id, PlaceholderCount }`，`TemplateRules` 只读列表；`RejectedTemplates` 记录被跳过的非法模板。
- `FromSegments`：`Kind="runtime-template"`（忽略大小写）**只走模板校验，不进 `_map/_rawMap`**；普通段行为不变。模板原文/译文均经 `Normalize`（NFKC+空白折叠+trim），长度≤1200；占位符用 `⟦(\d+)⟧`。
- 校验（不抛异常，失败仅跳过/计数）：Original 占位 1..8、编号集合必须为连续 0..n-1 且不重复；Translated 占位数量相同、编号集合与 Original 完全一致、每个恰好一次（缺失/重复/多余均拒绝）；去除合法 marker 后不得残留 `⟦`/`⟧`；原/译文非空且不相同；同 Original 模板后续重复跳过（first-wins）。
- `ToJson()` 原样只输出普通归一化 dict（不含模板/marker）；新增 `ToJsonTemplates()` 输出 JSON array `[{original,translated}]`（保持紧凑，不带 Id）。
- 条件：普通整句/rawMap 保持原行为；模板 ID=File+"|"+Locator 仅 C# 诊断保留。

## 2. BuildScript 与调用者兼容（RuntimeInjection.cs）
- `BuildScript(RuntimeDictionary dict, bool enginePatch=false)` → `BuildScript(dict.ToJson(), dict.ToJsonRaw(), enginePatch, dict.ToJsonTemplates())`。
- `BuildScript(string dictionaryJson, string rawJson="{}", bool enginePatch=false, string templatesJson="[]")` 保留旧3参调用兼容，新增可选第4参；脚本顶部 `const rawTemplates = ...`（空/空白回退 `[]`）。
- 调用者全仓检查（src，排除 bin/obj）：
  - **传模板（dict overload）**：`ElectronRuntimeSession.InjectAsync(dict)`（Electron 实际注入路径）、`MvMzInjector.BuildScript(dict)`、`SelfTest.Runtime.cs`、`SelfTest.RuntimeInjectionP0.cs`、Node测试 harness（新增 templates 参数并注入 rawTemplates）。
  - **保持3参默认 `templatesJson="[]"`**：`RuntimeHostView.xaml.cs:257`、`RuntimeHostWindow.xaml.cs:1121`（嵌入宿主以字符串表达式 `window.__gtboxDictData/window.__gtboxRawData` 调用，未改UI；若未来需嵌入宿主模板，需另传 `window.__gtboxTemplatesData`；当前不报错且行为同旧）、`SelfTest.Injection.cs:10-11`（合成测试常量字符串）。
  - `tools/ponytail-review-*` 等历史快照不在当前生产/src构建；未改。App Debug 构建 **0错误**（含所有调用者）。

## 3. RuntimeInjection JS 模板匹配/回填
- 脚本内编译 `rawTemplates`（防御性再校验），生成 `templateRules`：literal 经 `Regex.Escape`（等价 JS escape），空白 run → `\s+`；占位 → `(.{0,120}?)`（**允许空捕获**，因为 HUD 模板如 `Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧` 末尾可选 `${u}` 常为空；同时限制单占位≤120、总模板≤1200，防贪吞）；全模式 `^...$` 匹配规范 `norm()` 整句（NFKC/空白折叠）；不跨句。占位数量/编号/译文缺失重复/残留 bracket 非法规则 JS 侧也跳过。
- 排序：literal 去空白长度降序 → 占位少优先 → original 长度降序；调用最多尝试 `MAX_TEMPLATE_ATTEMPTS=300` 条；重复文本 `Map` 缓存（最多500条，超出清空）；模板优先于逐句/CJK子串/R110片段兜底，且片段兜底绝不调用模板。
- 尝试顺序：普通整句/弱/UI/rules → 前导装饰剥离递归（命中保留 `▶` 等前缀）→ 模板匹配 → bySentences/bySubstring → R110片段兜底。故旧整句优先于模板；未知句不匹配保持原文；模板 miss 不会残留 marker/改写。
- 回填：译文按 `⟦n⟧` 用 Original 捕获组（按原占位出现顺序建立 index→group 映射）替换；**默认保留捕获原文**；若捕获值是未含中文且含≥2字母的英文，安全调用普通 `lookupWord` **一次仅用于回填**（不递归模板/片段），命中译名则回填（如 Ethan→伊森），否则原样。捕获值不二次解释为模板；空捕获回填空串；译文校验保证替换后无 `⟦`/`⟧` 残留。
- 统计：`stats.templateHits/templateMisses` 新增并在 `window.__gtboxStats()` 输出（同时输出 decoratedHits/fragmentHits）；DTO `RuntimeInjectionStats.TemplateHits/TemplateMisses` 解析。命中实际文本时 `templateHits++`，有规则但未命中 `templateMisses++`；普通 dict 命中路径不尝试模板。
- ownership/禁用：沿用 R107 `translatedOwned/inlineOwned/attrOwned`；禁用还原当前原文（含模板输入）、重新开启恢复译文；重新注入先 dispose 还原旧模板译文，再以新 rawTemplates 构建（空模板即不再应用）；旧 13 测试全部保持通过。

## 4. 验证结果
### 4.1 Node vm（真实读取修改后的 RuntimeInjection.cs；harness marker 已更新并注入 `rawTemplates`）
`node tools\runtime-injection-p0-tests\run-injection-js-tests.mjs` → **17/17 PASS**（原13 + 新4）：
- 旧13：安装/关开/链路/动态 text/title 复用/R110装饰/R110 HUD片段/重注入/enginePatch=false 等全通过。
- 新4：
  1. axe 模板整句捕获：`You need an axe to chop down the old oak. Bram the blacksmith in Willowbrook forges one.` → 中文含捕获原文与 Bram、无 `⟦⟧`；`Feed 6 Bag 3/10` → `饲料 6 背包 3/10`（第三占位空捕获成功）；`Ethan is filthy from the coop...` 捕获 Ethan 经一次查词 `伊森`（不递归）；`stats.templateHits≥3`。
  2. `▶ ` 前导保留（`▶ 你需要一把斧头才能...`）；普通 dict 整句 `You have 5 apples.` 优先于模板 `You have ⟦0⟧ apples.`；未知长句 `The farm...` 保持英文；缺后半句 axe 片段不误匹配保持英文。
  3. 非法译文（重复⟦0⟧/缺⟦1⟧/多⟦1⟧/残留⟦）JS侧全拒绝，输入保持原文。
  4. 模板禁用还原/重开恢复/重注入空模板还原且 templateHits=0；R107 ownership 保持。
日志：`tools\compat-electron-sunmeadow\evidence\r113-template-runtime\node-vm-m1.txt`。

### 4.2 C# RuntimeDictionary / 注入脚本生成测试（临时控制台引用 Core；源码存证据）
10/10 PASS（`runtime-dictionary-test-Program.cs`）：
- 模板不进 `_map/_rawMap`，普通 `Start Game` 词典保持；2条合法模板保留，10条非法/超限/重复/同文/9占位/超长/缺失/重复/多余/跳号/残留bracket均被拒绝且 `RejectedTemplates=10`；占位计数/Id正确；`ToJsonTemplates()` 为 `[{original,translated}]`；`ToJson()` 不含模板；`BuildScript(dict)` 含 `rawTemplates = [` 与新统计；`BuildScript("{}","{}",false)` 旧3参兼容为 `rawTemplates = []`；第4参显式模板成功；`MvMzInjector.BuildScript(dict)` 透传。
- 证据：`tools\compat-electron-sunmeadow\evidence\r113-template-runtime\runtime-dictionary-test-Program.cs`（本项目为临时验证工程，未加入仓库 csproj）。

### 4.3 编译
- `dotnet build src\GTBox.Core\GTBox.Core.csproj -c Debug --no-restore`：**0错误**（22既有警告）。
- `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore`：**0错误**（全部调用者编译通过）。

## 5. 限制/下一步
- 本轮未把模板段接入 ElectronAdapter 提取流程或真实 `.gtbproj`；需先翻译候选并保存 Kind=runtime-template 段后才能真机看到模板命中；候选JSON=268 dynamic +16 staticFolded（见R113提取报告）。真实Sunmeadow真机未验证。
- `RuntimeHostView/Window` 字符串调用者默认 `[]`（未改UI）；Electron `ElectronRuntimeSession.InjectAsync(dict)` 及 MvMz注入器自动带模板；其他自定义注入需传 `dict.ToJsonTemplates()`。
- 捕获值只做一次普通查词（lookupWord）非模板/片段递归；多词专名如果普通词典无键保持原英文（如 `chop down the old oak`），符合首版策略；若后续要译捕获值需产品确认。
- 模板 regex 由 literal+受限占位构成、锚定、最多300次尝试、500条缓存；极端相似模板/空占位仍可能产生歧义，已按 literal specificity 排序，真机/翻译后需抽验；模板长度/占位上限已限；未做完整 ReDoS 专用分析。
- `RuntimeDictionary` 中 `AnyTemplateBracketRx` 已不再使用（无害私有字段，可清理）；未 commit/push/bump。
