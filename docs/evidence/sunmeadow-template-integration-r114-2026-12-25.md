# R114/M1 接入常规 Electron 提取/翻译流程报告（2026-12-25）

范围：本轮仅改 `src\GTBox.Core\Engines\ElectronAdapter.cs`、`src\GTBox.Core\Translation\Providers.cs`、`src\GTBox.Core\Translation\TranslationService.cs`，新增 `src\GTBox.Core\Translation\TemplatePlaceholderGuard.cs`；未改 UI/RunModeDialog/RuntimeDictionary/RuntimeInjection/真实 `.gtbproj`/app.asar；未 bump/commit/push。工作树中 RuntimeInjection.cs/run-injection tests 的修改是其他代理并行改动，非本报告改动。

## 1. ElectronAdapter 接入动态模板
- `ScanJsUi` 现有静态扫描（`JsLiterals`、`ExtractTemplateUiTexts`、HTML）完全保留；在其后对同一 JS 文本调用 `JsTemplateExtractor.Extract(text, rel)`，仅取 `Kind=="dynamic-template"`；`static-folded` 一律不加入（仍由既有静态提取负责），且共享 `seen`（按 `Overlay.OverlayPackage.Normalize`）避免与静态/跨文件重复。
- 写入段：`Kind="runtime-template"`、`Original=cand.Template`（`⟦0⟧…⟦n⟧`）、`Translated=""`（待翻译）、`Speaker=""`。
- 稳定唯一 ID/Locator：
  - `Id = "el-js-tpl-dyn-" + StableTemplateFileTag(rel) + "-" + Start + "-" + Length`；`StableTemplateFileTag` = SHA256(UTF8(rel)) 前 6 字节小写hex（不再使用进程随机化 `string.GetHashCode`）。
  - `Locator = "js-tpl-dynamic:{Start}:{Length}"`，含偏移/长度且同文件唯一。
- 保守过滤 `IsSafeRuntimeTemplate`（沿用 R113 原型 + 集成期噪声控制）：
  - 占位 1..8、模板非空≤1200；要求把 `⟦n⟧` 换成 X 后仍有自然空白（排除只有占位分隔的 `rule.⟦0⟧.label`、`combat.ware.*`、类名/路径拼接）；
  - 排除 `_warn/_error/_log`、`TypeError`、`console.` 上下文；排除诊断/内部文案（ignored/undefined/renamed to/dropped/skipped/does not exist/not valid JSON/is not a/cannot/not here/nobody joins/.../the villager/party member 等）；排除 `__` CSS、` › `、`(from line`、`line ⟦n⟧:`、Story file/Level...of campaign、`the ⟦n⟧ level`、`g lu-flat`、`a rock of ⟦n⟧` 等内部形状。
  - 仅作用于新增 runtime-template，不影响旧静态提取计数/行为。

## 2. 真实 Sunmeadow 只读探针（ElectronAdapter.Extract）
- 真实游戏目录只读：`E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\resources\app.asar`（68个 game JS/全部 JSON）；`SourceLang=en`；调用 `new ElectronAdapter().Extract(game, new ExtractionOptions{SourceLang="en"}, null, None)`；无写游戏/工程（输出仅audit探针JSON）。
- 结果（`H:\File\DeepSeek\gtbox-audit-20261224\r114-template-integration\electron-adapter-probe.json`；repo轻证据 `tools\compat-electron-sunmeadow\evidence\r114-template-integration\electron-adapter-probe.json`）：
  - `totalSegments=16153`，`staticSegments=15957`，`runtimeTemplates=196`
  - 真实工程 `projectRuntimeTemplates=196`（R113已合并的真实 `.gtbproj`），**targetMatched=196/196、missing=0、extra=0**
  - `byFile`: `RanchSystem-DEdHLsp6.js:193`、`CombatSystem-GdeOsoqG.js:3`（正合目标196）
  - `duplicateIds=0`、`duplicateLocators=0`、`invalidPlaceholderSegments=0`、`nonEmptyTemplateTranslated=0`（新模板待翻译）
  - 抽样段字段：Id=`el-js-tpl-dyn-<filehash>-<start>-<length>`、Locator=`js-tpl-dynamic:<start>:<length>`、Kind=`runtime-template`、Translated=`""`；见探针JSON `sampleSegments`。
- **静态段 delta说明**：探针 `static=15957`，真实工程静态段 `16485`，差 -528。本代理未改现有静态扫描代码路径/过滤；新增模板仅追加在静态循环之后，不影响静态段数量/顺序。该差额是当前 HEAD 提取器默认 `ExtractionOptions{SourceLang="en"}` 与真实工程历史累计（之前轮次/不同提取选项或手工补入）之间的存量差异；本轮未做前后基线对比（时间盒），因此不能声称与旧版本差0，但可确认新增模板未替换/删减任何静态段，且新模板196与目标完全一致。
- 真实工程读取用于比对（只读），未修改`.gtbproj`；R113已存在196模板的 `Translated` 在正式合并/重提取时需保留（见§3）。

## 3. 重提取合并（只读确认）
- 查 `src\GTBox.App\MainViewModel.cs:2143-2179`：`ExtractAsync` 现有合并按 **Original** 分组保留旧译文（`previous = project.Segments.GroupBy(s => s.Original)...`；新提取段 `if (previous.TryGetValue(seg.Original,...)) seg.Translated = t`）。新 `runtime-template` 段的 `Original` 与 R113 已入工程模板均为同样的 `⟦n⟧` 模板；稳定提取保持相同文本→已有 Translated 保留。无需改 UI/合并逻辑（不在本代理作用域，未改）。
- `Id/Locator` 新稳定；当前合并不依赖 Id/Locator，所以即使旧工程 Locator 不同仍按 Original 保留译文；新提取同模板不会因新偏移丢失旧译。static-folded 不加入，不重复旧静态原文（共享 seen + 旧静态路径独立）。
- 旧工程无 runtime-template：提取后正常新增待译模板；旧静态段保持；未做工程格式变更。

## 4. 翻译占位符安全（最小接入）
- 检查 `Providers.cs`：OpenAI 兼容（DeepSeek/Ollama 等）已有 SystemPrompt 要求保留占位符（原已提 `{0}`、`%s`、`⟦1⟧`）；本轮加强为：`含 ⟦数字⟧ 的动态模板必须保留相同编号集合、每个编号恰好出现一次，不得翻译/删除/重复该标记`。MyMemory/DeepL/Libre/Google 不支持自定义说明，依赖下游统一校验。
- 新增 `TemplatePlaceholderGuard.IsValid(original,translated)`（Translation 命名空间，普通段不调用）：
  - 原文/译文非空；原文占位 1..8，编号必须为连续 0..n-1 且每个一次（集合与出现均合法）；译文 marker 数量一致、编号集合与原文一致、每个恰好一次（缺失/重复/多余/乱序集合相同允许）；去除合法 marker 后不得残留 `⟦`/`⟧`。
- 接入 `TranslationService` 统一结果写回边界（`~1862`）：在所有现有术语恢复/控制码修复/清洗之后，仅当 `seg.Kind=="runtime-template"` 校验 `restored`；不合法则 **不写 `Translated`、不写缓存**，设置 `Seg.Failed=true`、`Seg.Error="动态模板译文占位符缺失、重复或编号不一致，已拒绝写入（请重试）"`，计入 failed 并报告进度、可重试；普通 Kind 完全不经过此分支。合法结果才会赋值/写缓存；首版捕获值由 RuntimeInjection 原样/一次查词回填，不涉及译名强制。
- 验证：临时控制台引用 Core（`runtime-guard-test-Program.cs`，证据目录）**15/15 PASS**（10项RuntimeDictionary/注入+5项guard：编号集合相同乱序允许、重复/缺失/多余拒绝、普通无marker不通过因仅用于模板段）。Core Debug build **0错误**。
- 边界如实：其他 provider 无法遵循 prompt 时由共享校验兜底；`GamePatch/导入/手工编辑/PortableText` 等绕过 TranslationService 的路径未统一加 guard，若导入非法模板译文仍可能进入工程——本轮未改这些路径；R114开始生成的 runtime-template 在常规翻译流程（OpenAI兼容/MyMemory等凡经TranslationService）会走校验，但非法译文目前标 Failed而非自动重试循环；没有新增专门 selftest 到 App（用临时控制台测试，未提交新测试工程）。

## 5. 产物/证据
- 报告：`docs\evidence\sunmeadow-template-integration-r114-2026-12-25.md`
- 轻证据：`tools\compat-electron-sunmeadow\evidence\r114-template-integration\`：`electron-adapter-probe.json`、`probe-Program.cs`、`runtime-guard-test-Program.cs`；audit探针JSON：`H:\File\DeepSeek\gtbox-audit-20261224\r114-template-integration\electron-adapter-probe.json`。
- 未改真实工程/游戏目录；探针调用真实只读app.asar与真实工程读取。

## 6. 后续（未做）
- 真实工程需重新提取/合并确认196已有译文保留并新增0噪声（下一步可在H/脚本验证；本轮仅只读探针+合并逻辑确认）。
- 补 App 级 selftest / 常规导入路径占位校验；对各Provider真实输出做占位拒译抽样。
- Runtime注入真机：R113已由lead真机验证HUD/templateHits1；本轮未重跑真机；新接入后重新提取实际H工程才可端到端看到本轮新段（当前真实工程196已含）。
