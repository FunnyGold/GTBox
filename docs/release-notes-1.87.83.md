# GTBox 1.87.83 更新说明（Round115；ponytail；Electron完整化：M3漏译诊断/导出 + 占位符安全全路径 + 嵌套反引号模板）

Electron 完整化目标 `goal-d022eb30-7a1e-42fd-90f0-7ed7114f91bc` 第三增量。**本地构建安装验证；未 push / 未 Release。**

## M3 运行时漏译诊断与可导出
- `RuntimeInjection` 新增有界漏译采集：整句/弱/规则/模板/逐句/CJK/片段/装饰全部未命中且像可见英文文案时计 `missTotal`；内部表≤200、输出 `topMisses`≤50（按次数降序/先见，text≤160，含 count/source/sources）；来源 `dom-text`、`attr-title/aria-label/placeholder/alt`、`canvas-fill/stroke/measure`；忽略纯数字/标点/单字母/URL/中文/超长>240/技术键/隐藏节点；禁用不记；重注入清空；命中不记；同一文本合并计数/多来源。
- `__gtboxStats()` 带回 `missTotal` 与 `topMisses`；C# `RuntimeInjectionStats` 增 `MissTotal`/`TopMisses` + `MissDiagnostic` 记录；`TryParseStats` 兼容旧回执缺字段；双层 JSON 字符串解析兼容。
- Electron宿主新增 `BuildMissDiagnostics/BuildMissDiagnosticsReport` 纯构建+导出动作 **「导出漏译诊断」**（`ExportMissDiagnosticsButton`）：导出前强制重读真实 stats，写入 `<GTB_DATA_DIR>/diagnostics/<gameId>-miss-<timestamp>.json`，包含 version/time/game/title/engine/dictEntries/templateRules/missTotal/topMisses/边界说明；Toast/日志/Overlay详情显示路径与摘要；报告明确只代表运行时走到且未命中的可见文本，不涵盖图片/WebGL纹理/未渲染文本。
- Node vm **31→32/32 PASS**（新增 M3 7项：未知可见句入表dom-text/已知不记、合并计数/多来源/条数上限、过滤规则/截断、Canvas三分类、属性分类、禁用不记录/重注入清零、stats JSON同串解析；另新增R115捕获整句词典回填1项）。
- 真机导出按钮点击/Overlay实际落盘未由子代理执行；真实安装版 stats 读取由lead验证（见补记）；纯构建/C#17项临时解析测试通过。

## M1收尾：占位符安全全路径 + App自检
- `TemplatePlaceholderGuard` 扩展：`IsTemplateKind/IsAcceptableSegment/InvalidMessage`；普通段恒通过；模板空译文待译允许；非空译文必须占位编号集合一致、每号恰好一次、无残留⟦⟧。
- `ProjectStore`集中落盘防线：`WriteSnapshotJsonGuarded`/`SaveCopyToPath` 遇非法 runtime-template 拒绝写盘并Log/明确error，不备份/不写盘/不提交租约；普通段/待译空通过。
- `PortableText.Apply` 导入（CSV/JSON/JSONL/分片/.gtbpack等）遇非法模板保留旧值/空、标Failed/Error、Rejected++与摘要。
- 手工编辑：`CommitTranslationEdit`/`RecordTranslationEdit` 与 Shell 译文编辑失焦保存前校验，非法恢复旧值/空、标Failed、明确提示并阻止防抖保存。
- 新增 `SelfTest.TemplateGuard.cs` 并注册：16条断言覆盖guard合法/乱序/缺失/重复/多余/残留括号/普通无marker/待译空、SaveCopyToPath拒绝&合法&普通、PortableText.Import拒绝旧值保留/Failed&合法&普通、RuntimeDictionary字典防线。
- **Debug selftest最终 1611/1611 PASS**（全新隔离环境、独立单实例 `r115-debug-selftest2`；子代理并行跑时曾遇1项既有术语表测试失败，lead隔离重跑全绿，判定并发/共享数据环境干扰；证据 `selftest-debug-fresh-isolated-1611pass.log`）。真实工程只读：ProjectFormatValid、segments16681、templates196、dict rules196、Rejected0、非法模板译文0（R115新增合并前；R115新合并见下）。
- 未逐点即时拦截：GamePatch/AssetPack/批量替换等直接赋值路径最终落盘被ProjectStore拒绝；UI可能仅显示统计/明确error，不一定每条双向提示；其它Provider靠下游校验。

## M1嵌套反引号模板增强
- `JsTemplateExtractor` 递归解析 `${...}` 表达式内反引号模板（深度≤32，防深2000层栈溢出/死循环，约45ms）；内层静态→`Kind="nested-static"`（偏移/上下文属于内层）；内层动态→`dynamic-template`；外层仅当 literal 骨架≥2自然词保留为dynamic，加CSS/GLSL/i18n key/诊断护栏。
- runner自测 **16/16 PASS**（原9+新7）；真实Sunmeadow 68JS：`TemplateLiterals 44,305→44,861`；`dynamic 268→338`（+55外层保留+15内层动态）；`nestedStatic=50`；`staticFolded=16`不变；旧268/16全部保留；`rejectedNested 274→138`。分类：新增120候选=108玩家文案（53外层完整句+11内层动态+44 nested-static分支，均RanchSystem）+12诊断/开发残留（已加过滤）。
- `ElectronAdapter` 接入 `nested-static` 过滤后作为普通运行时词典条目（Id含nested，Locator=`js-tpl-nested-static:Start:Length`）；动态模板过滤新增诊断噪声排除（did you mean/is none/story diagnostics等），实际重跑探针：`runtime-template259 + nested-static43`，与真实工程`260/44`相比 **新增0/0**；缺1条旧模板`⟦0⟧: "Evening, Ethan!"`（旧工程仍保留，重提取按Original保留；新提取器不再产出；如实留档）。
- R115新增108条玩家候选交3个DeepSeek子代理翻译；校验108全覆盖/占位符每个编号恰一次一致（含59+个占位符项）。合并真实Sunmeadow工程（备份Rev6 SHA33318cc7…）：新增64动态模板 +43嵌套静态分支（其中一条与已有runtime重复跳过，107实际新增）→ **16,788段全译**（message12957/runtime3571/runtime-template260），Revision7，9,961,333B，SHA256 `51d1d2ec4993b3b9d315648fe4ec15e4435656b2add156d88f20ac3bfc1cf4f5`；原`.gtboxpatch`保留。
- `RuntimeInjection` 模板捕获回填增强：先查完整普通词典/弱词典（回填嵌套静态条件分支短语中文），再退回一次单词查词；不递归模板/片段；Node新增回归通过。
- 报告：`nested-js-template-extractor-r115-2026-12-25.md`、`sunmeadow-miss-diagnostics-m3-r115-2026-12-25.md`、`template-guard-paths-r115-2026-12-25.md` + 证据`r115-nested-template/r115-diagnostics/r115-template-guard`。

## 门禁/边界
- Debug selftest1611/1611；Node32/32；Core/App编译0错；H安装版selftest/UIA/真实H诊断见最终补记；未签名未推送（需新授权）。
- 仍存：WebGL纹理/位图字形不覆盖；真实Canvas2D非Sunmeadow游戏未真机；import/guard部分直接赋值只最终落盘拒绝；R115噪声过滤基于当前Sunmeadow样本；缺1旧模板重提不再产出但旧工程保留；漏译诊断不含隐藏/未渲染/图片文字。


## 最终安装版验收补记（H1.87.83+85fa3134358ade47257f7606035d47d55c9b2fae；本地构建安装，未push/Release）
- 验证：Debug selftest全新隔离 **1611/1611 PASS**（`r115-debug-selftest2\data\logs\selftest-20261226-012112.log`）；Node **32/32 PASS**；Core/App编译0错；H1.87.83 selftest **1610/1610 PASS**（`r115-build-1.87.83\selftest\logs\selftest-20261226-012931.log`）；全页UIA **97/97、6/6 PASS**（`r115-uia-smoke-H1883`）；CLI info真实工程 **16788/16788全译，0待译**。只读探针 ProjectFormatValid、runtime-template260、rules260、rejected0、nested-static43+已有1=44。
- 真实安装版H1.87.83 Sunmeadow（port51161）到HUD：DOM HUD仍全中文；`__gtboxStats()` installed=true enabled=true hits=172 templateHits=2 templateMisses=1713 canvasCalls=356 canvasHits=0 canvasMeasureHits=159 **missTotal=113 topMisses=15**；topMisses真实样本：`WASD/Space/Tab/Esc/Shift`（按键名，count高，来源canvas-measure/dom-text/aria）、`17:12, Golden Hour`（attr-aria-label，11次）、`EN`（aria 6次）、`Hold/to skip`、`1 · Hoe (not owned)`（attr-title）等 → 诊断真实采集并区分来源，可指导后续补齐按键/aria/动态热键栏翻译；这些按键名/时间/语言切换是否应翻译属于产品策略，不自动全改。
- 导出入口：`ExportMissDiagnosticsButton`动作已加并通过编译；真机overlay面板展开点击导出未由lead操作（时间），未验证实际JSON文件落盘路径，列为交付风险/下轮可补；报告JSON结构/Node/C#解析已验证。
- 当前缺口/如实：GT-ISS-001的嵌套反引号模板已大降274→138（剩138外层literal骨架不足等跳过）；新提取器与真实工程相比缺1条旧模板⟦0⟧:"Evening, Ethan!"（旧工程已保留）；新增噪声过滤后新提取=259模板/43嵌套静态与工程260/44一致（新0/0，旧1缺）；guard已覆盖集中保存/导入/手工编辑，但GamePatch/AssetPack/批量替换即时提示仍最终落盘防线；M3导出按钮真机未点；WebGL纹理未覆盖；真实Canvas2D非Sunmeadow未验。
- Setup96,254,173B / zip105,741,531B；H安装1.87.83；H dist仅1.87.83；镜像79–83五版；未签名未推送（需新授权发布）。
