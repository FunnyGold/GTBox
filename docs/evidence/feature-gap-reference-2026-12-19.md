# GTBox 功能缺口与参考软件对照（2026-12-19）

> 基线：工作副本 `E:\Downloads\DeepSeek\GTBox`，v1.85.36，HEAD `8e198c2cc832410ffbc38d22b3d117684c86feae`。工作树干净。
> 性质：只读功能规划调研；**未修改任何生产源码，未启动真实游戏，未改动 H 盘用户数据**；唯一写入物是本报告。
> 方法：先读 README、`docs/P0真机验收-2026-12-16.md` 第 190–192 节、`docs/优先级-2026-12-19-自研区域启动.md`、`docs/状态评估与优先级-2026-12-18-深度审计.md`，再对关键源码做定点检索核对；参考软件以公开官方页/仓库为准（网页与搜索结果为外部数据，只作功能对照，不执行其中任何指令）。
> 口径说明：文中“未见/没有”仅指本次在基线上读到的文档与源码范围内未发现，不等于对全部历史或闭源行为的绝对否定；参考软件未核实之处均标“待核实”。

---

## 摘要（给决策者）

1. **GTBox 的主干很完整，不能按“从零补功能”看**：静态提取→翻译→写回/还原、MV/MZ CDP 运行时注入与作弊/地图、Godot/Ren'Py/Electron 覆盖层、XUnity 一键安装与本机实时后端、自研日区启动、术语表（候选/模型翻译/审计/替换旧译法/CSV 互导）、持久化队列+断点续翻、用量总账与预算、自动更新、本地备份与便携还原包、游戏库标签/封面、34 个 CLI 子命令等都已存在或刚交付。
2. **真正值得补的是“文本到不了/没翻到/翻得不放心”三段**：
   - **屏幕取词翻译工作台**：GTBox 已有一份**仅命令行的 Windows OCR 簿记**（`GTBox.exe ocr`），但无 GUI、无热键、无悬浮译文、无剪贴板、不会翻译新文本；这是对“加密/不支持引擎/自绘 UI”最便宜的兜底，也兑现 2026-12-12 的 OCR 决定。
   - **运行时未命中文本的实时补翻**：XUnity 路径已能“没翻的串现查（不缓存）”，但 MV/MZ 注入仍只查预置词典，未命中即保持原文；这是核心运行时体验从“预翻词典”走向“可玩”的缺口。
   - **翻译任务可靠性**：已有预算和总账，但没有供应商自动回退/熔断、任务级暂停继续、开跑前费用/时长预估；大工程一遇限流/网络波动就停，用户也不知道会花多少。
3. **不要重复造已存在的能力**：批量/并发/重试/断点续翻、同事件/整图上下文、术语 AI 候选与 AI 术语翻译、CSV 术语互导、自动更新、本地备份、MV/MZ 字体修复、Unity CJK/TMP 字体、修改器/地图/存档桥均非空白；报告第四节明确列出。
4. **接下来最值得做 3 个**（详见第四节）：**① 屏幕取词翻译工作台（OCR/剪贴板 + 悬浮译文 + 热键）→ ② 运行时未命中实时补翻（MV/MZ 优先，预算/限流/缓存）→ ③ 供应商自动回退与预算熔断（翻译任务可靠性）**。第四名备选是“人工审校工作台 + 译后记忆库”，如果更看重翻译质量与可复用资产，可与第③项交换顺序。
5. **现阶段不建议**追通用 native 文本 Hook/自研引擎 loader、全量插件市场、云账号/付费翻译体系、TTS/语言学习、Android/跨平台。它们不是没价值，而是与 GTBox 的“本地优先、可还原、轻量兜底”定位或当前体量不匹配；文本 Hook 的成本/风控尤其高，OCR 只读取屏幕即可先覆盖同类需求。

---

## 一、已核实 GTBox 能力摘要

### 1.1 已核实的能力

| 领域 | 已核实现状 | 证据（仓库内） |
|---|---|---|
| 静态提取/写回 | MV/MZ、Ren'Py、Tyrano、Kirikiri、XP/VX/VX Ace、Twine、Electron、Godot 可提取回写；Unity 仅实验性扫描；WOLF 只读；RM2000–2003/SRPG 只识别 | `README.md:37-52,162-169` |
| 安全与还原 | 回写前自动备份/一键还原/便携还原包；原文变化条目跳过；RGSS 字节级保护；MV/MZ 可只用 `GTBoxTranslations.json`+只读插件运行时覆盖 | `README.md:34,64-70` |
| 翻译引擎 | OpenAI 兼容（DeepSeek/OpenAI/Ollama 等自定义 BaseUrl/Model/Extra/价格）、MyMemory、DeepL、LibreTranslate、Google、Echo；多供应商配置档 | `README.md:56`；`src/GTBox.Core/Translation/Providers.cs:89-124`；`AppSettings.Providers` |
| 批量与队列 | 批量+并发+失败重试+断点续翻；地图/全包/试翻/外部文件；持久化队列（按游戏折叠、排序、重命名、停用、复制、删除、执行历史、跨游戏、队列后自动回写） | `README.md:57-59`；`MainViewModel*.cs`、`QueueStore.cs`、`QueueHistoryStore.cs` |
| 上下文与缓存 | 上下文开关“关闭/同事件/整图”；同事件按行给上下文提示；翻译缓存全局按 `ProviderId+SourceLang+TargetLang+术语/控制码签名+原文` 命中；缓存有 20,000 条/8,000,000 字符软上限与代次防复活 | `Providers.cs:182-229`；`TranslationService.cs:1395,1492-1594,1899-1902`；验收 §191 P1-B |
| 术语表 | 本游戏/全局、启停、锁定、分类、别名、备注、命中次数、历史；候选发现（统计式）+ 调用模型翻译术语 + 审计/冲突/旧译法批量替换/按术语重译/回写未生效；CSV 导入导出、冲突预览、只增模式 | `README.md:21,61`；`Models.cs` `GlossaryEntry`；`GlossarySuggester.cs`、`GlossaryTranslator.cs`、`GlossaryAudit.cs`、`GlossaryCsv.cs`、`GlossaryImport.cs`；验收 §191 P1-B/P2-C |
| 导出/审校输入 | 导出 JSON/CSV 给人工或 AI 校对后导回；导出 JSONL、拆分文件、仅未译等选项；漏翻检查窗口（1.85.34 修复可读性）；重复原文扫描；控制码/数字保护 | `README.md:62`；`MainViewModel.Export.cs`；验收 §190 |
| MV/MZ 运行时 | CDP 注入/内嵌宿主/运行时覆盖；翻译、修改器、日志、状态、F6/F8 作弊、实时地图/小地图/事件筛选/坐标传送；P0-3 后以真实回执为准，关→开重新挂引擎钩子；真机样本已验“后续新消息”生效 | `README.md:22,59,77,80-81`；验收 §190-191 |
| 其它运行时 | Godot 覆盖包/内嵌（真实样本 Prepare/启动已验，无中文画面 OCR 证据）；Ren'Py 运行时翻译覆盖层；Electron 外挂字幕/内嵌；Twine 外挂字幕；XUnity 一键安装（BepInEx/IL2CPP、CJK/TMP 字体、本机端口写回+真实 HTTP 自检）；原生内存 Hook 仅实验性 | `README.md:48-50,78`；验收 §191 P1-A/P2-A/P2-B；`docs/P2-5-B-…`；`docs/设计决定-注入优先-作弊-OCR-2026-12-12.md` |
| 自研日区启动 | 外部 Locale Emulator 依赖已移除；`native/locale` Rust Hook DLL x64/x86 + 自研入口闸门启动器；59 个 Hook；六项探针（原生与 .NET 8/.NET Framework 4.8 的 x86/x64）通过；.NET Framework 为实验性，真实商业游戏未实测；Electron 仅语言参数 | `README.md:3,8`；验收 §190.2；`docs/evidence/p0-1-own-locale-*.md` |
| 游戏库/体验 | 封面自动素材+手动更换（1.85.36）、搜索/状态筛选/自定义标签（重命名/改色/颜色/空库入口）、扫描进度与取消、命令面板 Ctrl+K、六主页面、空态/占位符/可访问名修复 | `README.md:21-23`；`docs/release-notes-1.85.36.md`；验收 §191 P1 视觉、§192 |
| 更新/备份/诊断 | 安装版启动静默检查更新→下载→SHA-256→静默升级→自动重启；清单严格校验、构建提交可追溯、notes 单一来源；项目备份/恢复、存档备份与批量恢复事务化、恢复失败不谎报；`diag`、自检、引擎边界预检 | `README.md:196-202`；验收 §190-191；`AppSettings.Update*`、`UpdateService.cs`、`EngineBoundaryPreflight.cs` |
| 自动化与 CLI | 34 个 `gtbox-cli` 子命令；Debug selftest **1358/1358**（1.85.36）；外部文件翻译、本机 HTTP `/translate`、`/v1/chat/completions` | `README.md:78,108-121,138`；`release-notes-1.85.36.md:20` |

### 1.2 容易误判的四件事（不是空白，或不只是“缺一个开关”）

1. **OCR 不是完全没有**。`src/GTBox.App/Ocr/OcrService.cs` 使用 `Windows.Media.Ocr`；`src/GTBox.App/CommandLine/OcrCommand.cs` 是 `GTBox.exe ocr` 命令行入口（`Program.cs:33-34` 分发），支持 `--image`、`--langs`、`--game`（启动/`--attach` 已在运行的游戏、等待后截窗口）、`--click <文字>`（过启动门的实验操作）、`--json`。但它：**不在 `gtbox-cli` 的 34 个子命令里、不在 README 命令表里、GUI 无入口**；输出只是“识别行 + 在项目里按原文完全相等查到已有译文”，**不会把未命中行送去翻译，也没有覆盖在游戏上的悬浮译文层**。所以缺口是“把 OCR 从诊断 CLI 做成用户可用的取词翻译工作台”，不是“从零做 OCR”。
   另：2026-12-12 的 `docs/设计决定-注入优先-作弊-OCR-2026-12-12.md` 决定“OCR 由 GTBox 独立运行，抽 TransLens.Core、模型可选组件”；该形态在当前 README/验收/关键源码中未发现落地，当前实际是 Windows OCR CLI。两者不矛盾，但立项时需明确：**先产品化现有 Windows OCR，还是补强 OCR 引擎**；不要把“依赖另一个软件”作为方案前提。
2. **术语/AI 术语不是空白**。已有统计式术语候选（`GlossarySuggester`）、调用模型翻译术语（`MainViewModel.GlossaryExtra.TranslateGlossaryAsync` → `GlossaryTranslator`）、术语审计、冲突处理、旧译法批量替换并重译相关条目、未生效检查/重译，以及 CSV 导入导出。真正的缺口只剩“交换格式/原生术语表透传/社区术语包”等边缘能力，见 M6，不应写成“建议新增术语表”。
3. **翻译缓存不等于人工翻译记忆库（TM）**。`TranslationCache.Key(ProviderId, SourceLang, TargetLang, variant, Original)` 是全局机翻结果缓存，帮助“省额度”；人工改过的译文只存在各项目 `Segment.Translated` 中，没有“已审阅”状态、改动差异、TM 导入导出、人工确认后的跨项目复用，也没有防止同原文在不同游戏/角色间串用的隔离。缺口是“审校后的译文资产化”，不是“再加一个 map 缓存”（H3）。
4. **自动更新、本地备份、字体修复不是缺口**。安装版更新通道、项目/存档备份、便携还原包、MV/MZ 字体检查/替换/字号、Unity CJK 字体与 TMP bundle 都已有。其它引擎（Godot/Ren'Py/Electron 覆盖层、RGSS 脚本作弊）的中文字形策略在本次范围内**未逐引擎核实**，不能直接断言“都没有字体保障”，因此不把它列为已核实缺口；若要统一，只做在 H7 的“缺字诊断/提示”里收口，不先承诺全引擎字库注入。

---

## 二、参考软件常见功能（公开资料核实）

> 以下为 2026-12-19 检索/读取到的公开页面要点，只作功能对照；闭源软件不推断其内部实现，未写明处标“待核实”。

| 参考对象 | 已核实的常见功能 | 来源 |
|---|---|---|
| **MTool**（直接定位对照，闭源） | 拖入 exe 自动识别并启动；19+ 引擎（RPG Maker 全系、Unity Mono/IL2CPP/CoreCLR、UE4/5、Godot 3/4、Wolf、Kirikiri、Ren'Py、Tyrano、SRPG Studio 等）；一键翻译与补丁，支持术语修正（glossary fixes）、在线翻译补丁、外部 JSON 导入导出；已保存译文可离线游玩；字体与运行时修复（切换字体/字号避免乱码溢出、RTP/缺 DLL/非 ASCII 路径/区域问题）；在支持的游戏查看/编辑数值与物品、部分引擎存档备份；Windows 7+ 与 Android 10+；**MCenter 社区中心**分享/下载游戏脚本、翻译修正、Mod 合集；**内置 Live Repair Assistant**：读取实时日志与游戏状态、诊断崩溃/缺字/丢素材/未启动，并可在会话中生成和验证热补丁（Unity/UE5/Godot/RPG Maker/Ren'Py/Winlator）；部分 AI 功能/内置翻译服务需会员 | [MTool 官方功能页](https://www.mtool.app/?lang=en) |
| **Textractor**（开源） | Windows x86/x64 游戏文本 Hook；自动 Hook 多引擎、支持 `/H` hook codes、自动搜索可能 hook 码；高度可扩展（扩展/示例工程）；注入 `texthook` 后 hook 文本输出函数（如 `TextOut`、`GetGlyphOutline`）经管道送回 GUI，再分发给扩展。**它本身是取词器，不内置翻译/OCR** | [Textractor README](https://raw.githubusercontent.com/Artikash/Textractor/master/README.md) |
| **LunaTranslator**（开源 Galileo 游戏翻译器） | 多种文本输入源：剪贴板读取翻译、HOOK（支持特殊码、自动保存/加载游戏与 HOOK 等）、OCR（内置 OCR 引擎、Windows OCR、百度 OCR 等多家）、部分引擎嵌入式翻译；大量翻译源（离线词典、免费在线、LLM、自建）；快捷键分场景（手动执行/自动模式暂停继续、读取剪贴板、选取 OCR 范围、进行一次 OCR、重做 OCR 等）；大模型接口支持历史上下文消息条数、缓存命中优化、自定义 System Prompt/User Message/Prefill；文本处理、翻译优化、TTS（含按角色用不同音色）、语言学习（分词/假名、内置词典、Yomitan、Anki）、网络服务、语音识别、多配置档案 | [LunaTranslator 文档首页（英文）](https://docs.lunatranslator.org/en/README.html)、[快捷按键](https://docs.lunatranslator.org/zh/fastkeys.html)、[大模型翻译接口](http://docs.lunatranslator.org/en/guochandamoxing.html)、[功能列表 README_en（搜索结果）](https://github.com/nonomal/LunaTranslator/blob/main/README_en.md) |
| **Translator++**（CAT/人工翻译工作台） | 自我定位为 **CAT 计算机辅助翻译工具**而非自动翻译器：机器翻译只是辅助，强调人工修正与检查；支持多引擎提取/回写（RPG Maker 等，Unity 通过 xAuto Translator 在 `Translation` 文本记录译文）；8.11 起内置 **AI Assistant**，用于在工作区诊断/修复注入错误等真实问题，可接入 Claude Code/Codex CLI；历史资料提及其网格编辑器、查找替换、翻译进度跟踪、多列候选（旧二手文章，当前版本细节待核实） | [Translator++ FAQ](https://dreamsavior.net/docs/translator/faq/embed/#1)、[8.11 发布文](https://dreamsavior.net/translator-8-11-built-in-ai-assistants-retro-console-translation-and-faster-workflows/)、[Unity Engine 文档](https://dreamsavior.net/docs/translator/unity-engine/)、[RPG.blue 旧介绍（2020，二手）](https://rpg.blue/forum.php?mod=viewthread&action=printable&tid=480415) |
| **XUnity.AutoTranslator**（Unity 自动翻译插件） | 自动拦截 Unity 文本（UGUI/NGUI/IMGUI/TextMeshPro/TextMesh/Utage 等，部分默认关）；翻译器是可插拔 DLL（`Translators/` 下实现 `ITranslateEndpoint`），内置 Google/Bing/DeepL/Baidu/Yandex/Watson 等，也支持 `CustomTranslate`（GET URL 返回字符串）与第三方 LLM 端点；`[Service] FallbackEndpoint` 主接口失败时回退；ALT+0/1/T/R/U/F/Q 等热键（切 UI、切换译文/原文、重载译文、手动 Hook、切字体、重启）；将自动译文缓存到内存与磁盘，手工译文目录/替换/前后处理文件；防刷屏机制（新文本等 1 秒、单会话 ≤8000 请求、一次仅 1 请求、队列过长/连续失败/逐帧刷屏时自动停机等）；`OverrideFont`/TMP 字体；纹理翻译；ResourceRedirector | [XUnity.AutoTranslator README](https://raw.githubusercontent.com/LavaGang/XUnity.AutoTranslator/master/README.md)（[仓库](https://github.com/LavaGang/XUnity.AutoTranslator)） |
| **DeepL / Google Cloud 翻译 API**（术语表能力） | DeepL 词汇表可规定词/短语的精确译法，支持大小写/性/数等词形变化，v3 词汇表接口可增删改查并在翻译请求中应用；一个 glossary 可含多本单向词典（不同语言对）；条目 CSV/TSV 格式。Google Cloud Translation v3 支持创建/管理 glossary（单向术语对或等价术语集），并可列出/增删条目 | [DeepL Managing Glossaries](https://developers.deepl.com/docs/customize/managing-glossaries)、[DeepL Create a glossary](https://developers.deepl.com/api-reference/multilingual-glossaries/create-a-glossary)、[Google Cloud：Creating and using glossaries](https://docs.cloud.google.com/translate/docs/advanced/glossary?hl=en) |
| **Ren'Py 官方翻译框架** | 提供完整翻译框架：对话、菜单与界面字符串、可选语言；翻译放在 `game/tl/<language>/`，用 `translate` 语句按翻译单元组织，并有生成翻译文件的官方流程 | [Ren'Py Translation 文档](https://www.renpy.org/doc/html/translation.html) |
| 其它常见翻译工具 | DeepL/Google 网页/客户端以即时文本翻译、文档翻译、写作润色为主；它们不是游戏汉化工作台，与 GTBox 是可对接的“引擎”而非直接竞品。本次不把其消费级功能逐项当作游戏工具缺口 | 同上 API 文档；其余待核实 |

---

## 三、缺口清单

> 优先级口径（仅用于本功能报告，不改变当前“正确性/质量优先”的发版原则）：**P0 = 下一阶段立即立项的首选新功能**；**P1 = 近期排期/可独立立项**；**P2 = 观察、低优先或暂缓**。当前 1.85.34–1.85.36 已收口上一轮 P0/P1/P2 质量项，以下均为**新增功能候选**，不是对已修缺陷的重复计数。
> 成本粗估：**S**（较小，主要 UI/配置/单模块，约数人日量级）；**M**（中等，跨 2–3 个模块并需真实样本验证，约数人周量级）；**L**（大，跨子系统/长期维护）。均为规划粗估，立项时需拆分确认。

### A. 高价值可做（8 项）

#### H1. 屏幕取词翻译工作台：OCR 框选/窗口识别 + 剪贴板翻译 + 悬浮译文层 + 全局热键
- **GTBox 现状证据**：`src/GTBox.App/Ocr/OcrService.cs`、`CommandLine/OcrCommand.cs`、`Program.cs:33-34` 存在仅命令行的 Windows OCR 实验入口（README 与 `gtbox-cli` 34 个子命令均未列）；`GlossaryTranslator` 之外没有把 OCR 新文本送翻译的路径；`Clipboard` 仅见复制报告/日志（`ResidueWindow`、`ConstructivistShellWindow`），无读取剪贴板翻译；`RegisterHotKey` 仅 `ConstructivistHostOverlayWindow` 的 Alt+G 覆盖层热键，另有 F8 作弊、Ctrl+K 命令面板；没有任意游戏窗口的透明译文层。
- **参考对照**：LunaTranslator 把剪贴板、OCR（内置/Windows OCR/多个在线 OCR）、选 OCR 区域、一次/重做 OCR、自动暂停继续、嵌入翻译做成完整输入源与热键工作流（[文档首页](https://docs.lunatranslator.org/en/README.html)、[快捷按键](https://docs.lunatranslator.org/zh/fastkeys.html)）；旧竞品 RenpyThief 内置 RapidOCR 兜底（仓库内 `docs/竞品分析-注入式汉化工具-2026-12-12.md` §1，来自当时二进制证据）；MTool 官方页**未列** OCR，是否另有 OCR 待核实，不把它当依据。
- **用户价值**：对加密 XP3、认不出的自研引擎、Unity 剧情、Godot/网页自绘 UI、预告片/配音无文本等“提取不到/注入不进”的场景给出**无需改文件、无需注入**的读屏翻译；这是 GTBox 目前唯一完全缺失的兜底闭环，也兑现之前“OCR 独立运行”的方向。
- **成本/风险**：**M**。现有 `OcrService`（截图/找窗口/Windows OCR）可复用，主要工作量在：全局热键与区域/窗口选择器、对识别行合并排版、接翻译管线、置顶透明且点击穿透的译文窗、多显示器/DPI、缓存与节流、首次使用与语言包缺失引导。风险：Windows OCR 对日文竖排/艺术字/半透明文字准确率有限、语言包依赖系统；独占全屏/受保护窗口无法叠加；热键冲突；OCR 只读识别不改变游戏，不存在注入/作弊风控，但截图可能包含敏感内容，默认不上传、不落盘（或明确提示已保存本地调试图）。
- **优先级**：**P0（功能首选）**。
- **依赖现有能力**：`OcrService`（识别/截图/窗口定位）、`ScreenCapture`、翻译引擎抽象与 `TranslationCache`、`GlossaryStore`（术语强制）、`UsageLedger`/预算、现有置顶 WPF 覆盖层与热键注册模式、本地 HTTP 后端（可选）。质量不足时再考虑可插拔第二 OCR 引擎（PP-OCR/manga-ocr 等的体积、许可证、分发方式另评，不在首期绑死）。

#### H2. 运行时未命中文本的实时机翻回填（MV/MZ 优先；XUnity 补缓存与限额）
- **GTBox 现状证据**：`MvMzInjector` 以注入词典命中，状态串为“词典 N 条，已 hook=…，命中 X / 未命中 Y”，`RuntimeInjection.cs` 对未命中文本保持原文；`RuntimeTranslationPrep.cs:16,142-148` 显示只有 Unity/XUnity 路径起本机后端“没翻的串还会现查（不缓存）”，并已写回 `ServiceUrl`。即：MV/MZ 运行时是纯预翻词典，XUnity 有实时查询但无去重缓存。
- **参考对照**：XUnity.AutoTranslator 的定位就是“自动翻译运行时新出现的文本”，并配磁盘缓存、1 秒防抖、限并发/单会话请求上限、队列/失败自动停机等防刷屏机制（[README](https://raw.githubusercontent.com/LavaGang/XUnity.AutoTranslator/master/README.md)）；MTool 一键翻译+在线翻译补丁即开即玩（[官方页](https://www.mtool.app/?lang=en)）。**MV/MZ 的“未命中自动在线补翻”是对 XUnity 思路的移植推断，未核实 MTool 是否同样实现**。
- **用户价值**：玩家不必先全量提取/等待译完再进游戏；漏提取的 UI、新地图/活动文本、DLC 文本在游戏里当句出现时即时变中文；XUnity 现查加缓存可避免同一句重复计费与延迟。对 GTBox 是把“汉化工作台”升级成“边玩边补的中文运行时”的关键一步，也更能展示运行时路线价值。
- **成本/风险**：**M**。需要把运行时 JS 的未命中事件接到本机翻译服务/供应商（或由宿主轮询/批量队列），复用 `LocalTranslationServer`、`UsageLedger`、`TranslationCache`、术语表、预算。风险：费用不可预测、接口延迟导致对白卡顿、同一句反复出现/打字机逐字变化刷请求、批量并发压垮服务、离线/限流失败时影响游戏手感、隐私（游戏文本发给第三方 API 需用户明确开启，不能默认静默发）。
- **优先级**：**P1**（核心体验大；建议 H1 后或并行立项，先在 MV/MZ 样本做开关实验）。
- **依赖现有能力**：MV/MZ CDP 注入钩子与接收真回执、`LocalTranslationServer`/`LocalHttpServer`、Provider 抽象与缓存、预算/用量总账、覆盖层设置；XUnity 后端补“同句去重缓存 + 单会话限额”是低成本顺手修复。
- **必须的边界**：默认关闭、按游戏开启并明示会上传未译文本；仅源语言文字且长度/字符阈值内；打字机/逐帧文本防抖；先仅缓存于内存或项目本地，写盘另设上限；会话/日预算硬熔断；任何失败回退原文且不阻塞游戏线程；后续若做通用 native Hook 也沿用此预算与隐私原则。

#### H3. 人工审校工作台 + 译后记忆库（审校状态、修订历史、批量查找替换、TM 导入导出/跨项目复用）
- **GTBox 现状证据**：翻译中心已有四筛选、搜索、译文行直接改并失焦保存、漏翻检查、导出 JSON/CSV/JSONL，术语表有旧译法批量替换并重译（`README.md:21,62`；`MainViewModel.Export.cs`；`MainViewModel.Glossary.cs`）；`Segment` 字段为 `Id/File/Locator/Original/Translated/Kind/Speaker/Excluded/Failed/Error/Extra`，**没有审校状态（未审/已审/存疑）、审校人、修订记录、备注/锁定**；翻译列表**没有批量查找/正则替换**；人工改动不进入可导出的 TM；`TranslationCache` 是机翻缓存，键不含游戏/人物上下文，不等于审校后资产。Translator++ 定位为 CAT 人工翻译工具，机器翻译仅作辅助，有 AI Assistant 辅助排错（[FAQ](https://dreamsavior.net/docs/translator/faq/embed/#1)、[8.11 发布文](https://dreamsavior.net/translator-8-11-built-in-ai-assistants-retro-console-translation-and-faster-workflows/)）；专业翻译侧 DeepL/Google 以术语表保证一致性（[DeepL](https://developers.deepl.com/docs/customize/managing-glossaries)、[Google](https://docs.cloud.google.com/translate/docs/advanced/glossary?hl=en)）。**“翻译记忆库”作为参考软件的明确营销功能本次未逐一核实，本项核心是 GTBox 自身工作流缺口+CAT 行业常规做法**。
- **用户价值**：GTBox 的差异化长处是“可控、可还原、可分发”的文本资产；人工改过的句子是最高价值资产。审校状态让长文本工程可分阶段验收；批量查找替换可一次修称呼/标点/译名；审校后的 TM 在重跑、做续作、做多语言或第二个游戏同句时复用，不再花额度，也避免机翻把已校对的好句覆盖。
- **成本/风险**：**M–L**。`Segment` 可加可选字段（已有 `[JsonExtensionData] Extra` 可先行减少 schema 震动），主要工作在审校 UI 状态/筛选、diff 记录、替换预览与撤销、TM 文件（锁/原子写/去重/合并/导入导出）、缓存/模型调用前检查 TM 的链路、不覆盖人工修改的策略。风险：错配/串译（同句不同游戏/角色含义不同）污染记忆；未审内容误入；数据增长与并发写；原文变化后旧 TM 过期；旧项目兼容。缓解：默认只复用“已审+同游戏+同目标语言+同术语签名”的条目；跨游戏复用需显式勾选；记录来源项目/上下文/时间；先预览命中再应用；TM 是新增数据文件，须走既有 `StorageSafety`/锁/原子写，不能裸 `File.WriteAllText`；不自动覆盖已有手工译文。
- **优先级**：**P1**（高质量汉化/团队协作线首选；若公司更偏内容质量，可在 Top 3 替换 H4）。
- **依赖现有能力**：`TranslationProject`/`Segment` 持久化与修订号、翻译中心可编辑 DataGrid/虚拟化、`TranslationService` 缓存/术语签名、`ProjectSaveQueue`/`StorageSafety`、`GlossaryCsv` 导入模式、`ResidueWindow` 的“问题视图”思路。
- **验证方式**：改一句标“已审”；退出重开仍在；导出 TM，在第二个隔离项目导入；同句（同游戏/同语言）在关闭缓存时仍命中 TM 且 provider 请求数为 0；未审句/不同游戏未授权/原文已改不命中；勾选跨项目命中后在界面有来源提示；批量替换先预览、命中/未命中计数正确且可撤销；并发保存/断电恢复不损 TM；全部走隔离数据。

#### H4. 供应商自动回退链、连通性自检与预算熔断
- **GTBox 现状证据**：`Providers.cs` 有 6 类供应商与可配置多个 `ProviderSettings` 配置档（`AppSettings.Providers`）；`AppSettings` 有 `RetryCount`、`UsageBudgetTokens`、`UsagePromptTokensTotal…`；P1-B 已将试翻/外部/本机服务/测试连接纳入 `UsageLedger` 与服务层预算检查（验收 §191 P1-B）；但 `AppSettings` 没有 `FallbackEndpoint`/回退顺序字段，`TranslationService` 的重试是同一 provider 内部重试；没有“按错误类型分类熔断、自动切换可用供应商、回退时提示费用变化”的产品化配置。`Providers.cs` 的 DeepL 段未见 glossary 透传（见 M6）。
- **参考对照**：XUnity.AutoTranslator README 明确提供 `[Service] FallbackEndpoint=`（主接口对某条翻译失败时自动回退），并内置多翻译源；LunaTranslator 亦聚合大量翻译源（[文档](https://docs.lunatranslator.org/en/README.html)）。DeepL/Google 等云端可能限流/不可达，免费网页端点更不稳定，这是参考软件做多源/回退的直接原因。
- **用户价值**：长任务不因单一接口限流、超时、临时 5xx 或地区不可达而整批停下；免费额度用尽可自动切备用，用户提前设好顺序与费用上限即可放心离开；统一预算/用量后，这是让“自动切换”不致于变成“自动多花钱”的必要配套。
- **成本/风险**：**S–M**（纯 Core 配置/调度+设置页小改，测试为主）。风险：不同供应商译文格式/术语效果不同，批内混用导致风格不一致；对 401/403/余额不足等非重试错误盲目重试会刷日志；回退到付费接口可能产生预期外费用；密钥/代理配置错误被吞。缓解：仅对超时/429/5xx/连接失败等可重试错误回退；401/403/余额类不重试并明确提示；按批而非按句切换，记录每条/每批使用的 provider 以便排查；回退到付费供应商前显式确认或计入用户设定预算并在超限时中止；保留原 provider 的请求结果/usage；预算检查覆盖回退后的提供方。
- **优先级**：**P1**，且是 H1（实时取词翻译）与 H2（实时补翻）的共同底座，建议提前做。
- **依赖现有能力**：`Providers.cs` 抽象与 `ProviderSettings`、`TranslationService` 重试/并发/取消、`UsageLedger`/`UsageBudgetTokens`、设置页供应商分区、本机 `LocalHttpServer`。
- **验证方式**：用假 provider/mock 服务：主接口 429/超时各 N 次后切备用且总请求数符合配置；备用成功后结果写在正确段落；主接口 401 不循环重试且报错明确；主备都失败时错误可读且不丢已完成译文；超预算时不发起回退请求；禁用回退时行为与现版本一致；真实小样本（免费→备用）验证 usage 入账与费用展示。

#### H5. 翻译任务暂停/继续、开跑前费用与时长预估
- **GTBox 现状证据**：`MainViewModel.cs` 多处 `_cts = new CancellationTokenSource()`；`README.md:57` 承诺“断点续翻”；全文检索 `MainViewModel*.cs`、`TranslationService.cs`、`Queue*.cs` **未见“暂停/Pause”**；取消是中断而非可恢复的暂停状态；`AppSettings` 有 provider 的 `PromptPricePerMillion/CompletionPricePerMillion` 与预算，`TranslationService.FormatUsage` 只给“本轮/估算费用”，是**事后**统计，源码检索不到开跑前按项目规模/抽样/单价的费用与时长预估。
- **参考对照**：直接对应“暂停”的参考功能本次未逐项核实（待核实）。可对照的是：XUnity 的防刷屏机制包括等待稳定、单会话请求上限、队列异常自动停机（保护额度）；LunaTranslator 大模型接口提供上下文消息数与缓存命中优化，降低重复 token 成本（[LLM 接口](http://docs.lunatranslator.org/en/guochandamoxing.html)）。MTool 会员/付费内置服务将费用与会员绑定，说明“翻译成本不可见/不可控”是该类产品的真实痛点（[MTool](https://www.mtool.app/?lang=en)）。本项属于 GTBox 自身任务控制/成本体验深化。
- **用户价值**：长任务可在想玩游戏/夜间/临时出门时暂停；限流时暂停而非失败重试烧额度；开跑前知道大概花多少钱/多久，可调整批次、并发、模型或预算；对接 H2 的实时补翻也复用同一预算/暂停控制。
- **成本/风险**：**S–M**（暂停用“停止派发新批、等在途批完成”、保留 `_cts` 取消语义；预估基于样本/字符与价格表）。风险：暂停时在途 HTTP 请求无法撤回，仍会计费/写结果，需明确文案；暂停与取消/并发保存/队列自动回写的状态竞态；预估误差大误导用户（必须标“估算”，给区间，不承诺精确）；不同 provider token 计数与价格不同，缓存/术语会改变实际成本。缓解：先做暂停=新批派发闸门、在途完成后再进入暂停态；预估由前 N 批 usage 或字符/token 经验值推出范围并显示假设；不新增网络探测；所有状态变更走现有 revision/锁。
- **优先级**：**P1**（可与 H4 同批作为“翻译可靠性”小包；不阻塞 H1/H2）。
- **依赖现有能力**：`_cts`/取消与断点续翻、`Progress` 模型、`UsageLedger`/`FormatUsage`/单价设置、队列调度；`TranslationService.RunAsync` 的 chunk 派发循环。

#### H6. GTBox 汉化补丁包：导出/导入只含译文与元数据的可分享补丁（`.gtboxpatch`）
- **GTBox 现状证据**：`README.md:34,59-62` 显示可导出 JSON/CSV 译文、回写前自动备份、导出便携**还原包**把游戏拷到别的电脑恢复原版；MV/MZ 运行时覆盖生成 `GTBoxTranslations.json`+只读插件；但没有把“某游戏某版本的译文+引擎补丁元数据”打成可导入、带版本/完整性/冲突校验的 **汉化补丁格式**；现有 JSON 导出给人工/AI 校对用，不承担“同版本游戏一键套用+校验+冲突审阅+卸载”。MTool 官方提供在线翻译补丁、外部 JSON 导入导出，MCenter 可分享下载翻译修正/Mod（[官方页](https://www.mtool.app/?lang=en)）；XUnity 以 `AutoTranslator/Translation` 文本目录作为可分发的译文资产（[README](https://raw.githubusercontent.com/LavaGang/XUnity.AutoTranslator/master/README.md)）。
- **用户价值**：汉化作者可把劳动成果以**不含游戏本体**的小包分享给同版本玩家；导入方一键套用并保留还原；对 GTBox 是形成社区与内容生态的最低成本入口（先文件分享，不先做中心服务器）；也方便自己多机迁移项目。
- **成本/风险**：**M**。格式设计（manifest：格式版本、生成器版本、引擎/游戏指纹如 exe/data 哈希或版本、目标语言、条目数/校验和、来源与许可声明）、导出/导入预览、冲突策略（已存在人工译文不覆盖）、按引擎生成 overlay/插件或静态回写指令、卸载还原；风险：游戏版本不匹配导致错位写坏文件、静态回写安全边界被外部包绕过、包内路径穿越/超大解压/恶意文件、版权与合规（不得含游戏本体或未获授权的原文全文；只含译文/映射与必要哈希，默认不带 API Key/本机路径；分发衍生译文的法律责任由发布者承担并需声明）、被当作盗版传播工具。缓解：只允许白名单写入、哈希不匹配默认拒绝、导入前展示影响清单并二次确认、校验和/签名可选、先在运行时只读 overlay 类引擎落地、所有写回仍走既有备份/事务/还原；不内置任何下载执行代码；社区托管/审核留到有真实需求之后。
- **优先级**：**P1–P2**（方向价值高，但依赖 H3 的译文质量/审校状态与格式稳定性；建议先在 MV/MZ 运行时覆盖包做小范围 PoC 再推广）。
- **依赖现有能力**：项目导出/导入、`ProjectStore`/`BackupService`、MV/MZ `GTBoxTranslations.json`+只读插件、Godot/Ren'Py/Electron 覆盖包、便携还原包、引擎指纹/`EngineDetector`、版本化 schema、SHA-256。

#### H7. 内置故障诊断与修复向导（启动/黑屏/缺字/漏翻/宿主配置）
- **GTBox 现状证据**：已有 `diag` 子命令、诊断日志/运行时回执、`EngineBoundaryPreflight` 提示、更新/恢复失败文案、错误弹窗、selftest；`docs/软件限制与引擎样本覆盖-2026-12-18.md` 与验收 §191 记录了多起“配置/端口/字体/重载状态”型问题（如 XUnity `ServiceUrl` 与实际端口不一致、Godot 覆盖包污染、缺字/TMP、日区路线不支持、MV 关闭后旧消息不立即还原）；但**没有面向用户现象的统一向导**：用户看到乱码/原文/崩溃/点不动时不知道先查哪一项，也没有“已收集哪些环境与日志、哪些结论支持/排除、下一步一键复检”的结构化报告；现有信息散在日志、文档与开发命令里。
- **参考对照**：MTool 官方 Live Repair Assistant 读取实时日志与游戏状态，排查崩溃/缺字/素材缺失、测试兼容设置、生成并验证热补丁，并提供翻译缓存/引擎状态问答（[官方页](https://www.mtool.app/?lang=en)）；Translator++ 8.11 内置 AI Assistant 在项目工作区诊断/修复注入等问题（[发布文](https://dreamsavior.net/translator-8-11-built-in-ai-assistants-retro-console-translation-and-faster-workflows/)）。
- **用户价值**：把 GTBox 已有的诊断资产变成用户能用的排障体验，降低“其实只是端口/字体/版本问题却被当成不支持”的流失与支持成本；也为真实样本回归积累结构化证据。对一款自研 Hook/多引擎宿主工具，这类“可信回执+可操作修复建议”比再多一个大功能更能提升口碑。
- **成本/风险**：**S–M**（规则/清单驱动的第一版即可：采集 OS/引擎/运行模式/注入回执/字体检测/日志尾部/端口/区域回执 → 按决策树给结论、置信度、一键修复或复检；AI 可选，不依赖联网）。风险：误诊/过度自信、LLM 幻觉或把游戏文本当指令；日志/配置含 API Key、本机路径、用户名等隐私；自动修复可能改坏游戏；受保护/杀软拦截等环境问题无解。缓解：首版只做本地确定性规则，区分“已证实/可能/信息不足”；只推荐已有验证的修复动作且改前备份、可撤销；报告导出前脱敏（`sk-`/Authorization/BaseUrl query/用户目录）；不默认调用外部 AI，若接 LLM 需用户显式同意并限定只读日志；无解时明确说“不支持/需样本”而非硬给方案。
- **优先级**：**P1**（低成本高感知，可独立先做“症状自检+导出脱敏诊断包”，不必等 AI）。
- **依赖现有能力**：`diag`、`Log`、运行时回执/状态、`EngineBoundaryPreflight`、`MvMzFontFix` 字形检查、XUnity 端口 Probe、自研日区回执、`themed dialog`、现有问题/边界文档。

#### H8. 自定义翻译风格指南 + 分任务模型路由（系统提示词/采样参数/按游戏覆盖）
- **GTBox 现状证据**：`Providers.cs:182-186` 的 `SystemPrompt` 是私有常量；`Providers.cs:213` 固定 `temperature=0.3`；`AppSettings` 只有 provider 的 `Extra`（P1-B 后忽略其中 `model/messages/max_tokens/stream`，避免覆盖保护逻辑）与 `MaxTokens/DisableThinking` 等，**没有自定义风格指南/语气/禁用译法/称呼规则、提示词或 temperature 的用户设置**；项目有 `SourceLang/TargetLang/ProviderId`，供应商可配多个档，但一次翻译任务统一用当前选中的 provider/model；没有“术语/审校用强模型、批量用便宜模型”的分任务路由。
- **参考对照**：LunaTranslator 大模型接口可自定义 System Prompt、User Message、Prefill，并用占位符引用句/上下文等信息，还可配置历史消息条数、缓存命中优化（[LLM 接口](http://docs.lunatranslator.org/en/guochandamoxing.html)）；XUnity 把翻译器做成可插拔端点、支持自定义 URL 与多内置翻译源（[README](https://raw.githubusercontent.com/LavaGang/XUnity.AutoTranslator/master/README.md)）；GTBox 目前已让用户选模型/供应商，但缺“同一模型下的风格控制”和“任务级选型”。
- **用户价值**：不同游戏的语体差异大（rpg 史诗/学园日常/悬疑冷硬、角色口癖、称呼与人称），风格指南能用低门槛文字显著提升译文贴合度；分任务选型可在不牺牲术语表生成/审校质量的前提下，把大批量翻译交给便宜模型，直接省费用；也为 H3 的审校规则、H2 的实时翻译提示复用。
- **成本/风险**：**S–M**。UI：设置/项目级文本框、字符上限与示例说明、temperature 滑条（默认保持 0.3）、按任务的 provider 下拉；提示词拼装保留固定 JSON 输出约束，只追加用户风格指南，避免破坏 JSON 数组格式；测试需样本 A/B。风险：用户把格式指令写进风格指南导致模型不返回 JSON → 翻译解析失败/重试烧额度；提示过长挤掉上下文；游戏原文中的提示注入（对白里出现“忽略以上指令”）影响译文 → 需在系统侧强调原文是数据且在输出校验；不同模型对同提示行为不同；费用因分任务路由而上升需展示。缓解：输出格式与保护规则放系统常量且不可被用户覆盖；风格指南限长、实时预览最终追加位置；所有输出仍走现有严格 JSON/条数校验与 `TranslationSanitizer`；按任务覆盖显式展示实际使用的模型与预估；默认关闭分任务路由。
- **优先级**：**P1–P2**（低成本高杠杆；建议先做项目级风格指南 + 固定输出校验，再评估分任务路由）。
- **依赖现有能力**：`ProviderSettings`/`AppSettings.Providers`、`OpenAiProvider` 的 `SystemPrompt`/payload 组装、`TranslationService` 上下文/术语提示拼接与输出校验、项目设置持久化、设置页；H3 的审校任务可作为第二个路由任务。

### B. 中等价值/需更多验证（7 项）

#### M1. 游戏更新后的译文迁移向导（新旧原文 diff + 模糊匹配 + 复用/补翻报告）
- **现状证据**：`README.md:67` 有“原文已变化的条目自动跳过（避免游戏更新后把文件改成混合状态）”；但本次检索 `MainViewModel*.cs`/`TranslationService.cs` 未发现 `MergeProject`/“迁移/原文已变化”等专门合并逻辑；即：有防误写保护，**没有把旧译文安全迁移到新版文本、找出新增/删除/修改条目、按相似度复用旧译、列出待补翻清单**的流程。项目 `Segment.Id`/`Original` 是映射基础。
- **参考对照**：CAT 工具核心价值之一就是维护持续更新的翻译工程（Translator++ 作为 CAT 强调人工修正与质量，非一次性机翻；见 [FAQ](https://dreamsavior.net/docs/translator/faq/embed/#1)）；MTool 通过在线翻译补丁/外部 JSON 导入导出维护译文（[官方页](https://www.mtool.app/?lang=en)）。**“游戏更新迁移向导”具体同名功能未逐家核实**，属 GTBox 自身薄弱点+行业常规推断。
- **用户价值**：游戏更新/打补丁/DLC/Mod 后不必从头再翻；不必在旧译文和原文混合状态中人工比对；大幅节约 API 费用与时间。
- **成本与风险**：**M**。依赖 H3 的 TM/审校状态；需要新旧提取结果对齐（ID/文件/上下文/说话人）、分类型 diff、相似度匹配（编辑距离/归一化）、用户逐项确认（复用/重译/丢弃）与报告导出。风险：错配把旧语境译文套到新句导致更隐蔽的错误；ID 不稳定/文件重排导致大量假变更；破坏性覆盖。缓解：先只读预览、分级置信度、默认仅精确匹配复用；模糊匹配逐条确认、保留旧备份与撤销；对文件级重命名做人工映射入口；复用结果记录来源，可随时回退。
- **优先级**：**P1–P2**。
- **依赖**：提取引擎稳定 ID、`TranslationProject`、H3 TM、备份/修订机制、导出报告。

#### M2. 角色/说话人感知的上下文增强（角色卡、全书设定、语气约束）
- **现状证据**：`Models.cs:38` `Segment.Speaker` 字段存在且队列构造时复制（`MainViewModel.cs:2017`），但 `TranslationService.cs` 全文检索无 `Speaker`/“说话人/角色”引用；当前上下文仅 `ContextScope = off/event/map`，`TranslationService.cs:1899-1902` 的提示只是“它们属于同一段剧情/同一批数据，请保持上下文连贯、人称/称呼/术语一致”，没有把说话人/角色设定/关系送入模型，也无跨事件全书上下文。
- **参考对照**：LunaTranslator LLM 可配历史上下文消息条数；Translator++（旧资料）多上下文候选单元格；XUnity 有手工替换/前后处理文件。角色专属说话风格/别名等“角色卡”未见上述公开页明确核实（待核实；Luna 文档提到按角色用不同 TTS 音色，不等于翻译角色卡）。
- **用户价值**：日文游戏人称/敬语/口癖/自称随角色变化，模型不知道谁在说容易把「俺/僕/私」都译成“我”、把角色称呼翻译错；角色卡可显著提升对话自然度与区分度，也给术语表提供角色/关系上下文。
- **成本与风险**：**M**。需要提取/人工填写角色卡（名字、性别、自称、对他人的称呼、性格/口癖、关系）、按 `Speaker` 注入有长度上限的提示或按角色分批；角色识别错误/说话人为空时回退现有策略。风险：token 成本上升、上下文窗口挤占正文、角色卡本身剧透或写错、输出不稳定；需 A/B 样例与 token 统计。缓解：默认关闭/仅 OpenAI 兼容路径、限制角色卡长度与只含必要语气信息；只注入当前说话人/同场角色；保留“关闭”即与现状一致；提示词仍受输出 JSON 校验。
- **优先级**：**P2（P1 可试点）**。
- **依赖**：`Segment.Speaker` 现状、H8 风格指南、H3 审校流程（先人工校对样例再扩展）、各引擎提取时补 Speaker（部分引擎已有）。

#### M3. 游戏库批量操作与全库流水线（全选/批量标签/批量入队/批量更新检查）
- **现状证据**：游戏库有搜索、状态筛选、自定义标签、标签筛选、扫描文件夹；验收 §191 明确“未做批量打标签/全选”，即现有卡片操作为逐卡（`更多菜单`：打标签/日区启动/换封面/删除仅移库）；队列虽“跨游戏”但构建单位是每游戏地图（`README.md:59`），未见库级全选后批量操作 UI。
- **参考对照**：MTool 官方页未逐项列出批量标签/批处理库管理（待核实），其重点是拖入即识别/启动与单游戏流程；因此本项主要是 **GTBox 自身效率缺口**，不冒充参考软件有而我们没有。
- **用户价值**：几十上百个游戏的用户维护标签、引擎筛查、逐个启动试翻/批量入队时逐卡操作成本高；批量打标签与批量检查更新/入队能节省大量点击，让大库的日常维护真正可行（本机库规模未在本次核实）。
- **成本与风险**：**S–M**。卡片虚拟化下的多选交互、全选/部分选、筛选内全选语义、批量菜单与批量保存（已有 `LibraryStore` 并发合并）、批量队列/更新前费用估算。风险：误批量启动/回写/付费翻译、标签批量误删/误加、选择范围歧义（当前筛选结果还是全部）、大库 UI 性能与撤销。缓解：先只做批量打标签和批量入队（可取消/预览清单/二次确认），不先做批量回写/原版还原/删除；批量操作显示影响数量；提供撤销/审计；所有保存走现有 try-save 与锁。
- **优先级**：**P2**（低风险快赢可先做“全选+批量标签”）。
- **依赖**：游戏库 DataGrid 选中模型、`LibraryTagCoordinator`/`LibraryStore`、队列 API、估算（H5）。

#### M4. 多目标语言版本与术语语言对隔离
- **现状证据**：`TranslationProject.TargetLang` 单值（`Models.cs` `TranslationProject`）、`AppSettings.TargetLang` 全局；`Languages.All` 已有 18 种目标语言选项；`GlossaryEntry` 只有 `Source/Target`，**没有语言对字段**；若同一游戏先后翻成简中/繁中/英文，项目与术语数据存在互相覆盖或需手工备份的疑问（具体切换行为待实测核实），无法并存多套原文→译文版本。
- **参考对照**：MTool 支持选择源/目标语言与多语言（[官方页](https://www.mtool.app/?lang=en)）；DeepL v3 词汇表支持多本不同语言对词典（[文档](https://developers.deepl.com/docs/customize/managing-glossaries)）；Google glossary 也按语言对/术语集组织（[文档](https://docs.cloud.google.com/translate/docs/advanced/glossary?hl=en)）。**“同一游戏多目标语言并存”是否参考软件支持待核实**，但其术语体系按语言对隔离是行业明确做法。
- **用户价值**：一次提取、多语言分发改用同一原文资产；繁简/英文版本无需各自重复提取；术语按语言对隔离避免把简中术语套到英文译文；给未来多语言界面/多目标导出打基础。
- **成本与风险**：**M–L**。改为按 `(GameId, TargetLang)` 存项目或项目列表，设置/导出/写回/运行时文件命名/队列/备份/外部文件/统计 UI 全部要适配；旧项目迁移；缓存键已含目标语言可继续。风险：数据迁移/并发写入复杂、UI 复杂度上升；用户误切语言导致以为译文丢失。缓解：先维持当前项目为主版本，新增“派生目标语言副本”显式操作，不改变现有单语言默认路径；术语加语言对但旧条目默认当前语言对；充分迁移与回归。
- **优先级**：**P2**。
- **依赖**：`TranslationProject`、`GlossaryEntry`、缓存键、所有导出/队列/运行时读取方、迁移与测试。

#### M5. LLM 二次审校/回译抽检（质量报告，而非自动覆盖）
- **现状证据**：已有漏翻检查、重复原文、术语审计/冲突/未生效、控制符保护、`TranslationSanitizer`；但检索 `MainViewModel*.cs`、`TranslationService.cs` 未见 LLM 审校/回译/评分任务——模型只用于翻译与术语翻译/候选。README 说导出 JSON/CSV 给“人工或 AI 校对”（`README.md:62`），即审校靠外部工具，无内置闭环。Translator++ 8.11 内置 AI Assistant 可诊断/修复工作区问题（[发布文](https://dreamsavior.net/translator-8-11-built-in-ai-assistants-retro-console-translation-and-faster-workflows/)）；其是否内置翻译质量审校/回译待核实。Luna 也聚合 LLM 翻译源但公开页未列专门审校。
- **用户价值**：自动化发现漏译、误译、专有名词不一致、语气突兀，尤其适合长文本大量机翻后的抽样质检；抽审比全量返工便宜，用户只需看少量高风险条目。
- **成本与风险**：**M**。新任务类型（审校 provider/提示模板）、问题清单 UI（复用漏翻检查窗口/筛选/跳转行）、回译或对照原文评测、导出报告；风险：LLM 打分不稳定/误报/幻觉、把合格译文改差、重写控制符或破坏格式、额外 token 花费、可能把未译文本再次发给第三方；“自动修改”风险高，首版只出报告、人工确认后再逐条或批量应用；抽样/长度阈值；独立预算；模型/提示可配（依赖 H8）；审计记录保留；绝不静默替换已审内容。
- **优先级**：**P2**（H3 审校工作台稳定后再加 AI 辅助）。
- **依赖**：Provider、`UsageLedger`/预算、术语表、漏翻/问题窗口、H3 审校状态、H8 提示配置。

#### M6. 术语/译文交换格式扩展与原生术语表透传（XLSX/TMX、DeepL/Google glossary）
- **现状证据**：`GlossaryCsv.cs` 只做 CSV 导出/导入；`MainViewModel.cs:2967,2981` 也是 CSV；`GlossaryImport.Plan` 有只增/冲突预览；字段已很完整（`Source/Target/CaseSensitive/Enabled/GameId/Aliases/Category/Note/Locked/Origin/History/Hits`），但无 XLSX/TMX/TBX、无“社区术语包”；`Providers.cs` 的 DeepL 段（约 395–429 行）仅 `auth_key`/`text`/`target_lang` 请求，未见传 `glossary_id`；Google provider 是免费 web 端点，不能假定支持术语表 API。因此 GTBox 的术语强制目前对非 LLM/传统机翻引擎并不生效（需逐 provider 核实，LLM 路径已生效）。
- **参考对照**：DeepL glossary API 可传 `glossary_id` 应用术语并在 v3 管理多语言对词典；条目 CSV/TSV；Google Cloud glossary 支持术语集/术语对管理与使用（链接同上）。CAT 工具通常支持表格/双语交换格式（TMX/TBX 等，对 Translator++ 具体支持待核实）。
- **用户价值**：专业译者/字幕组用 Excel 维护术语/译文、团队共享术语包；付费 DeepL/Google 用户希望保持专名一致；TMX 可和外部 CAT 工具互通。对 GTBox 是生态兼容和术语强制覆盖面的补全，不是核心新场景。
- **成本与风险**：**S–M**。XLSX 需处理表头/多语言列/编码；TMX/TBX 是 XML 标准需导入导出与校验；DeepL glossary_id 与语言对匹配、创建/同步/删除生命周期；Google 接入要官方 API Key/SDK 或 REST（现有 Google 是免费端点，不应冒然替换）。风险：外部 API 变化、表头/编码脏数据、术语条目超提供方上限、额外费用/权限；缓解：先做 XLSX 与 CSV 双向、保持 CSV 兼容；DeepL/Google 作为可选能力逐 provider 接入并用官方 sandbox/mock 验证；导入先预览、不直接覆盖已锁定条目（已有 `Locked`/Plan 机制）。
- **优先级**：**P2**。
- **依赖**：`GlossaryCsv/Import/Filter`、DeepL/Google provider 代码、设置页术语表入口、可能的 XLSX 轻量读写（仓库当前是否允许新依赖需核实）。

#### M7. 译文排版风险检查：长度膨胀/超宽溢出预警
- **现状证据**：`ResidueWindow` 管漏翻；`ControlCodeGuard`/`TextGuard`/`TranslationSanitizer` 管控制符/格式清洗；`GlossaryAudit` 管术语问题；检索 `MainViewModel*.cs` 与 `TranslationService.cs` 仅见缓存淘汰的 `EvictOverflow`，**没有译文相对原文长度比/字符宽度/预计显示行数的预警或筛选**，也没有按引擎窗口宽度的预算规则。
- **参考对照**：MTool 官方把“切换字体与字号，避免乱码或文字溢出（overflow）”列为字体/运行时修复能力，说明溢出是真实痛点（[官方页](https://www.mtool.app/?lang=en)）；其是否提供译前/译后自动溢出预警未核实（待核实）。XUnity 有 `OverrideFont`、按字符数上限等配置（[README](https://raw.githubusercontent.com/LavaGang/XUnity.AutoTranslator/master/README.md)），也不是逐句溢出评估。
- **用户价值**：中文/英文译文常比日文短或长，固定宽度对话框/按钮/背包名溢出会截断或挤出版面；在写回/发布前把高风险行列出，可减少进游戏逐条试错的成本；对批量长文本尤其有效。
- **成本与风险**：**S–M**（启发式：长度比阈值 + 去控制码后的可视宽度估算；按 `Kind` 分类阈值，导出“疑似超长”清单并可跳转翻译中心）。风险：真实字形宽度取决于游戏字体、字号、缩放与自动换行规则，启发式会误报/漏报；全角/半角/标点/控制码宽度处理；不同引擎布局差异大；不要让用户误以为“检查通过就不会溢出”。缓解：标为“提示/疑似”，不阻断；先用可验证样本校准阈值；后续结合 MV/MZ 运行时字体/窗口宽度与 OCR 实拍证据迭代；复用问题清单窗口与导出。
- **优先级**：**P2**（若 H1 已完成，可把 OCR 实拍/截图测量作为后续增强）。
- **依赖**：`ResidueWindow`/问题筛选、`ControlCodeGuard`/`PlainText`（去掉控制符后的文本）、`Segment.Kind`、各引擎字体信息（MV/MZ 已有 `MvMzFontFix`；其它待核实）。

### C. 暂不建议（5 项；不是永远不做）

#### N1. 通用 native 文本 Hook / 自研全引擎 loader（Textractor、LunaTranslator、MTool 的主路线之一）
- **现状证据**：GTBox 运行时以 MV/MZ CDP、XUnity 外部插件、Godot/Ren'Py/Electron 覆盖层为主；`docs/P2-5-B-完整native-memory-hook-架构与风险评估-2026-12-17.md` 明确 native memory hook 属实验、边界受限；没有 Textractor 式自动搜 Hook/特殊码的通用文本 Hook 产品。
- **参考对照**：Textractor 注入 `texthook`，hook `TextOut`/`GetGlyphOutline` 等文本输出函数，自动搜多引擎 hook 码、`/H` 特殊码、扩展系统（[README](https://raw.githubusercontent.com/Artikash/Textractor/master/README.md)）；LunaTranslator 以 HOOK 为主输入源之一，支持特殊码与自动保存/加载（[文档](https://docs.lunatranslator.org/en/README.html)）；MTool 为 19+ 引擎配专属运行时插件/loader 替换，并称“engine runtime plugins”（[官方页](https://www.mtool.app/?lang=en)）。
- **为何暂不建议**：每个引擎/版本都是持续的逆向与维护黑洞；native 注入会引发杀软误报（Luna 文档自己专门说明 DLL 注入易被 Defender 误删）、反作弊/受保护进程不可触碰；与 GTBox “可还原、开源、静态优先、用户自己进程”的定位和当前小团队产能不匹配。**更划算的替代**：先用 H1 的只读 OCR 覆盖“认不出的引擎/自绘 UI”，等 H1 实装后若某单一高需求引擎反复出现再做一个**只读、限定版本、明示支持边界**的窄 Hook PoC；不做的承诺包括不写回内存、不绕过 DRM/反作弊、不接受保护进程。优先级 **P2**。

#### N2. 全量插件市场 / 开放扩展 SDK
- **现状证据**：已有 `gtbox-cli` 34 子命令、OpenAI 兼容自定义 BaseUrl/Model、本机 HTTP `/translate` 与 `/v1/chat/completions`、XUnity 可指向本机后端（`README.md:32,78`、验收 §191 P1-A）；没有 GTBox 自身的插件加载器、DLL/脚本插件 SDK、扩展市场或审核体系。
- **参考对照**：Textractor “Highly extensible” 扩展系统（[README](https://raw.githubusercontent.com/Artikash/Textractor/master/README.md)）；XUnity 翻译器以 DLL 实现 `ITranslateEndpoint` 放到 `Translators/` 或使用 `CustomTranslate` HTTP URL，并支持第三方 translator 插件（[README](https://raw.githubusercontent.com/LavaGang/XUnity.AutoTranslator/master/README.md)）；Luna 有网络服务/多配置，插件生态细节待核实（[文档首页](https://docs.lunatranslator.org/en/README.html)）。
- **为何暂不建议**：插件 SDK 意味着公开稳定 API、版本兼容承诺、安全沙箱/信任模型、文档与社区运营；当前更缺的是把现有翻译/运行时闭环做稳。用户要新翻译引擎时，OpenAI 兼容接口 + 自定义 BaseUrl/Model 已覆盖大多数；等到第三方适配需求反复出现，先做**轻量外部 Provider 适配说明/配置文件**，不做全量 DLL 市场，避免“装了别人 DLL 出问题由 GTBox 背锅”。优先级 **P2**。

#### N3. 云账号 / 官方付费翻译服务 / 云同步
- **现状证据**：GTBox 定位本地优先、用户自带 API Key、安装版自动更新、项目/存档本地备份+便携还原包（`README.md:5-12,34,193-202`）；没有账号、云配置同步、官方转售翻译额度或社区服务器的代码/文档（本次检索 `OneDrive/WebDAV/云同步/TTS` 均无业务命中；未发现账号模块）。
- **参考对照**：MTool 官方称核心功能免费（含文本导出/译文导入），部分 AI 功能与内置付费翻译服务需会员，并提供 MCenter 社区中心/在线补丁（[官方页](https://www.mtool.app/?lang=en)）。这是 MTool 的商业化与社区壁垒，不是每个本地工具都必须复制的能力。
- **为何暂不建议**：自建账号/计费/密钥托管/云存储带来合规、成本、封号/泄露风险，且与“用自己的 Key、本地优先、MIT 开源”的核心差异冲突；GTBox 的现实收益在工具可靠性与本地体验。**可接受的低成本折中**：提供“一键导出脱敏项目配置/备份到用户指定目录”的 JSON/压缩包，用户自己放网盘目录即可；不代管凭据、不运营云。优先级 **P2**。

#### N4. 语音合成 / 语言学习（TTS、Anki、Yomitan、假名注音、语音识别）
- **现状证据**：GTBox 定位游戏汉化/本地化工作台；本次核心源码/设置/README 检不到 TTS、语音识别、Anki、Yomitan 等模块（检索 `SpeechSynthesizer/TTS/语音` 无业务命中；有 `LangDetect` 仅用于语种识别）。
- **参考对照**：LunaTranslator 文档明确列 Speech Synthesis（含按角色不同音色）、日语分词/假名读音、内置词典、Yomitan、Anki、语音识别等（[文档首页侧栏](https://docs.lunatranslator.org/en/README.html)）；它是 Galgame 翻译+语言学习工具，目标人群比 GTBox 更广。Textractor 本身不含这些翻译/学习功能。
- **为何暂不建议**：TTS/语言学习需要日语形态分析、读音、词典、TTS 引擎与 Anki 等外部集成，维护面大且服务的是“学日语”而非“汉化/本地化”；加进来会稀释 GTBox 的产品定位与界面主线。除非用户明确转向“玩日文 Galgame 的学习工具”赛道，否则不排期。优先级 **P2/不做**。

#### N5. Android / 移动端 / 跨平台
- **现状证据**：GTBox 是 .NET 10 WPF Windows 应用（`README.md:127` 要求 .NET 10 SDK Windows 10+）；自研日区 Hook DLL 为 Windows PE 注入（`native/locale` x86/x64）；运行时是 Windows WebView2/CDP/PE 进程；`docs/软件限制与引擎样本覆盖-2026-12-18.md` 与 `docs/边界清零-平台限制与代码签名评估.md` 均以 Windows 为边界。
- **参考对照**：MTool 官方同时提供 Windows 7+ 与 Android 10+，Android 有内置文件管理与 Winlator 配置试用/部分引擎插件（[官方页](https://www.mtool.app/?lang=en)）；Textractor/Luna/Translator++ 以 Windows 为主（Luna 文档下载仅 Windows 64/32/XP 等；Textractor README Windows 7+ 与 Wine）。即参考中仅 MTool 明显跨到 Android，且其移动端核心是运行 Windows 游戏的容器/Winlator 生态，不是简单重写 UI。
- **为何暂不建议**：把 WPF 宿主、CDP/覆盖层、自研 PE Hook、WebView2 嵌入搬到 Android 近乎重写产品；当前 Windows 侧仍有大量真实样本/引擎边界与平台安全债。若未来真需要移动场景，先评估“把输出译文包交给 Android 上的 MTool/模拟器导入”或仅做**文件管理/译文预览的轻端**，不承诺移动端运行时注入。优先级 **P2**。

---

## 四、推荐接下来最值得做的 3 个

> 排序逻辑：先补“用户进不了游戏文本时的兜底”（H1），再把“已经能运行时翻译的路径补成闭环”（H2），同时用最小工程量补齐两者共用的“成本与可靠性底座”（H4）。三项都建立在现有核心能力上，不新开高风险技术路线。

### 推荐 1（首选）：H1 屏幕取词翻译工作台（OCR/剪贴板 + 悬浮译文 + 全局热键）
- **为什么现在做**：
  1. 这是能力矩阵里最明显且用户可感知的空白：所有“提取不到/不支持/加密/自绘 UI”的场景目前没有产品内兜底；仓库里已有 Windows OCR CLI 与截图基础，却藏在开发命令行里，产品化投入产出比最高。
  2. 之前 2026-12-12 已作出“OCR 要 GTBox 自己独立跑”的决策，但后续 1.85.34–1.85.36 的验收与 README 都未交付 GUI OCR；本项能兑现既有方向，不必依赖外部软件。
  3. 与静态回写/运行时注入是互补而非冲突：只读屏幕、不改游戏文件、不注入，天然避开当前最难的 native Hook/反作弊/代码签名泥潭，也守住可撤销、低风险定位。
  4. 对参考软件形成可感知差异：LunaTranslator 等有强 OCR/剪贴板取词，MTool 强在引擎运行时插件；GTBox 用“OCR 取词 + 自己翻译 + 术语/上下文/成本可控 + 本地缓存”做出自己的兜底路线。
- **粗成本**：M（约数人周量级；如果先把现有 `OcrService` 简单套 UI，1 周内可出内部 PoC：热键截当前窗口→识别→翻当前行→置顶小窗显示；再迭代区域选择、多行合并、剪贴板与质量）。
- **依赖/分期**：
  - 第 1 期（PoC）：全局热键触发当前游戏窗口截图（复用 `FindGameWindow`/`CaptureWindowSmart`）→ Windows OCR → 按行送去当前 Provider（默认仅当前行/用户选中行，防止整屏误翻/高费用）→ 置顶译文小窗（点击穿透/鼠标移开隐藏）；无翻译引擎/OCR 语言包时明确提示。
  - 第 2 期（可用）：手动框选区域/记住按游戏区域、剪贴板文本翻译（读剪贴板而非只写）、多行合并去重、原文/译文并排或仅译文、字号/透明度/位置记忆；术语表、缓存、用量总账/预算全部接入。
  - 第 3 期（增强）：真实样本评估 Windows OCR 对日文竖排/艺术字/战斗小字命中率；若不足，再评估独立可插拔的第二 OCR 引擎（可选组件/首次下载、模型体积与许可证另评），不把 TransLens 作为运行前提；可加“局部 OCR 原位贴图翻译”作为实验项。
- **验证方式**：
  - 真实样本至少覆盖：一个提取/覆盖层不可用的 Unity 文本画面或自绘界面、一个 Ren'Py/Godot 已知游戏画面、一张带 18+ 启动门的样本；中文/日文 OCR 行文本可读，翻译后译文正确显示。
  - 热键从触发到出现译文的目标延迟（如 ≤2–3 秒，按机器/接口设基准）、连续 10 次热键无残留/卡死、不抢游戏焦点（弹出/关闭后当前游戏仍可操作）。
  - 100%/125%/150% DPI 和双显示器、置顶/全屏/窗口化切换；ctl 点击穿透不误触游戏。
  - OCR 无对应语言包/断网/预算耗尽/Provider Key 无效：分别给出明确中文错误，不崩溃、不假成功、不静默烧额度；数据默认不落盘上传第三方（除用户主动翻译文本）。
- **不做的理由/边界（为什么不是别的）**：
  - 不趁此自研通用 native Hook/引擎 loader（N1）：成本/杀软/反作弊/维护风险远大于 OCR；OCR 只读取屏幕像素，风险与工作量都低一个量级。
  - 首个版本不承诺“实时自动连续 OCR 视频式字幕覆盖”（轮询截图成本高、准确率/性能风险大），先做热键按需取词，用真实使用数据决定是否加自动模式。
  - 不先绑定某一家第三方 OCR 软件/模型；Windows OCR 免额外分发，先验证是否够用，再决定是否补强引擎；不以牺牲“独立运行”换效果。

### 推荐 2：H2 运行时未命中文本的实时补翻（MV/MZ 优先，预算/限流/缓存）
- **为什么现在做**：
  1. GTBox 已经在 MV/MZ 上做出翻译注入与覆盖层/修改器/地图，但运行时只认预翻词典；玩家遇到没翻到的 UI/新地图/漏句仍看原文，这是“运行时翻译”体验闭环的最后一块短板。XUnity 路径已经验证了“现查”可行，只是在 MV/MZ 缺失且 XUnity 侧不缓存。
  2. 对用户直观：“开游戏就能玩，漏的句子当句变中文”；也降低全量翻译前的试用门槛（可先用实时补翻玩一段，再决定是否全量翻）。这类“边玩边译”正是 Luna/MTool 类参考软件吸引用户的地方，GTBox 的运行时路线如果只够预翻会显得半成品。
  3. 工程上可复用已有 Local HTTP 翻译服务、Provider/缓存/术语表/预算/回执，新增是“运行时未命中事件→队列→翻译→回写显示”的桥，风险可通过默认关闭、限额、只缓存不外发等产品约束控制。
- **粗成本**：M（约数人周量级；先 MV/MZ 一个引擎 + 仅 OpenAI 兼容/已有 Provider；XUnity 缓存/限额是 S 级顺手补丁）。
- **依赖/分期**：
  - 第 1 期：在 MV/MZ 注入脚本/宿主侧采集未命中文本（同屏/同消息去重、长度/语种阈值），写入有界本地队列；宿主/本机服务用现有 Provider 翻译，按 `UsageLedger` 入账；结果注入回运行时词典，只在当前会话显示；默认关，按游戏开关，界面显示“已补翻 N 条 / 本会话预算”。
  - 第 2 期：XUnity 现查路径补上内存 LRU+可选磁盘缓存、单会话限额、相同串并发合并；统一到 H4 回退/熔断与 H5 预算预估文案；离线/失败回退原文并提示。
  - 第 3 期（按样本）：扩展到 Godot/Ren'Py 等覆盖层“未命中的现查”，必须逐引擎验证不卡主线、不破坏字体/布局，不急于一次全接。
- **验证方式**：
  - 隔离真实 MV/MZ 副本（如现有 A Nursery Tale Story 样本或新样本）：构造/选取一条未翻译的新消息→触发恰好一次 Provider 请求→画面出现中文译文；再次出现同一原文不再请求（缓存命中）；`UsageLedger`/budget 与请求数一致；关闭开关时与现版本逐字节/行为一致。
  - 断网/Provider 401/429/超预算：游戏不卡死，原文正常显示，错误只在覆盖层/日志可见、可重试；不重复弹窗刷屏。
  - 打字机/逐字输出、选项/菜单/备注类短文本、重复出现的 GUI 名：不刷请求（去重/防抖）；一轮 10–15 分钟游戏会话请求数与费用在预设上限内。
  - XUnity：对同一未译串两次查询只计一次、重启后磁盘缓存复用；现有 `ServiceUrl` 写回/真实 HTTP 自证/Play 根因回归不破。
- **不做的理由/边界**：
  - 不把实时补翻默认打开或静默把游戏文本发给第三方 API：费用/隐私不可接受；必须显式开启并展示“会上传原文用于翻译”。
  - 不在第一版做“全自动全引擎实时翻译/所有引擎一次接完”：每引擎的钩子位置、线程/时序与卡顿风险不同；只先 MV/MZ，逐样本扩展。
  - 不为了实时翻译去买/建官方云服务或账号体系（N3）；用用户现有 Provider 配置即可，预算是硬约束。
  - 不把实时结果直接写入游戏文件或磁盘 `GTBoxTranslations.json`（除非用户另行“保存到项目”），避免未审机翻污染已审译文/原项目；会话内存与可导出候选分开。

### 推荐 3：H4 供应商自动回退链、连通性自检与预算熔断（翻译可靠性）
- **为什么现在做**：
  1. 它是 H1/H2 的“水电煤”：OCR 取词和实时补翻会放大外部接口不稳定与费用风险；没有回退/熔断/可观测用量，前端体验越好，用户被限流/扣费打懵的概率越高。
  2. 成本最低、确定性最高：GTBox 的 Provider 抽象、用量总账、预算检查、设置页多档供应商都已存在，P1-B 刚把这些统一入账；补“回退顺序+错误分类+熔断”是顺着新架构加一层，不引入新引擎/新协议。
  3. 参考软件已证明这是基本盘：XUnity 直接内置 `FallbackEndpoint` 与防刷屏，Luna/MTool 聚合多个翻译源；GTBox 既然已有 6 类 Provider，却要用户自己发现失败再手动换引擎，产品完成度明显低于能力储备。
- **粗成本**：S–M（约数人日至 1–1.5 人周量级，主要是 Core 调度/错误分类与测试；设置页只加回退顺序与“允许回退到付费供应商”开关）。
- **依赖/分期**：
  - 第 1 期：`ProviderSettings`/AppSettings 增加有序回退列表或每 provider 的 `FallbackTo`；对超时/429/5xx/连接错误自动切换下一个；401/403/余额不足不重试并直接提示；回退同样走 `UsageLedger` 与预算检查；日志/结果记录实际 provider。
  - 第 2 期：设置页“翻译引擎”增加每个供应商的连通性自检/最近错误/累计用量与费用；支持按用途（批量/实时补翻/术语/审校）选择供应商链，配合 H8。
  - 第 3 期：熔断窗口（连续 N 次失败短暂跳过主接口）、半开复检；批量队列里允许“整批回退”而非逐条乱跳，保持风格一致。
- **验证方式**：
  - 假 Provider/本地 mock：主接口依次超时、429、500 后切到备用成功；401/403 不切换不重试循环；主备都失败时给出聚合错误并保留已完成结果。
  - 预算边界：回退到付费备用前若会超预算则拒绝并发请求，已有用量不丢；回退请求的 usage 同样计入账本；关闭回退时行为与旧版完全一致（回归现有 Provider/Selftest）。
  - 真实小样本：主接口不可达/免费额度用尽的真实错误场景下，备用 provider 自动完成；设置页显示每个 provider 最近成功/失败与用量；日志不含 API Key。
- **不做的理由/边界**：
  - 不首期做复杂动态权重/自动竞价/自建网关（Luna 类研究中的权重算法仅见第三方二手博客，未核实为官方功能，不作为需求）；先用用户可理解、可预测的固定顺序回退。
  - 不自动把请求切换到未配置/未授权的付费供应商；任何可能产生额外费用的回退需默认提示或可关闭。
  - 不用回退掩盖根本错误：配置错误/Key 无效/术语表超限/请求格式问题必须暴露给用户，而不是换一家继续烧钱。

### 如果只能做两项/资源更少时
- **先做 H1 的第 1 期 PoC + H4 第 1 期**：一个是用户可见的新能力，一个是近乎零界面成本的可靠性底线，均能在一两个迭代内独立验收；H2 体积较大但可紧接。
- **若公司更看重“翻译质量与专业作者”而非“覆盖更多游戏”**：把推荐 3 换成 **H3（人工审校工作台 + 译后 TM）**，形成 H1（兜底取词）→H3（质量资产）→H4（底座）的组合，更贴近 Translator++ 的 CAT 路线；但需接受 H3 的数据模型/迁移与 UI 工作量大于 H4。

---

## 五、与任务提示方向的对应表（确保无遗漏）

| 提示方向 | 核实结论 | 对应条目 |
|---|---|---|
| 实时 OCR / 屏幕取词 | 仅 CLI Windows OCR，无 GUI/悬浮/翻译新文本 | **H1** |
| 剪贴板翻译 / 悬浮翻译 | 无；Clipboard 仅复制报告/日志 | **H1** |
| 术语表批量导入导出 / AI 术语 | **已有**（CSV 互导、统计候选、模型翻译术语、审计、锁、替换旧译法）；缺 XLSX/TMX、社区术语包、原生 API 术语透传 | M6（不列为新增大项） |
| 翻译记忆 / 上下文 | 有机翻缓存、同事件/整图上下文；缺人工审校后的 TM、修订历史、角色/说话人感知上下文 | **H3**、M2 |
| 多模型 / 多语言 | 多供应商配置档已有；缺风格提示词/采样参数、按任务选模型、多目标语言并存与术语语言对隔离 | **H8**、M4 |
| 批量翻译队列 / 断点续翻 | **已有**持久化队列、排序/历史/跨游戏/自动回写、取消+断点续翻；缺暂停继续、开跑前费用/时长预估、供应商回退/熔断 | H5、**H4** |
| 多引擎 / 多平台 | 引擎多但运行时/字体/原生 Hook 边界明确；平台只有 Windows；通用 native Hook 不建议现在追 | N1、N5；字体相关见 1.2 与 H7 |
| 插件生态 | 无 GTBox 插件 SDK；已有 OpenAI 兼容自定义 URL/模型与本机 HTTP 后端；全量市场暂不建议 | N2 |
| OCR | 基础为 Windows OCR CLI；产品化见 H1，质量不足再评估第二引擎 | **H1** |
| 语音（TTS/ASR） | 无业务模块；偏离当前定位，暂不建议 | N4 |
| 字库 / 字体注入 | MV/MZ 字体检查替换、Unity CJK/TMP 已有；其它引擎未逐项核实，不冒充空白；缺字诊断归入 H7 | 1.2、H7 |
| 屏幕翻译覆盖层 | Godot/Ren'Py/Electron/MV/MZ 有各自运行时覆盖层；无通用任意窗口译文层 | **H1** |
| 文本导出 / 编辑器 | JSON/CSV/JSONL/拆分导出与行内编辑已有；缺审校工作台/状态/批量替换/TM | **H3** |
| 版本更新通道 | **已有**（自动检查、严格清单、SHA-256、静默升级、构建提交追溯）；非缺口 | 1.2、验收 §191 P1-C |
| 备份 / 云同步 | 本地备份、便携还原包、存档事务恢复已有；云同步/账号不建议，手动导出到用户网盘目录即可 | 1.2、N3、H6（可分享补丁包，不等于云） |
| 快捷键 | 覆盖层 Alt+G、作弊 F8、命令面板 Ctrl+K、XUnity ALT+* 等已有；缺全局取词/剪贴板翻译/暂停等任务快捷键 | **H1**（快捷键随取词）、H5 |
| 批量游戏管理 / 标签 | 游戏库搜索/筛选/自定义标签/扫码进度已有；全选/批量打标签/全库流水线缺 | M3 |

---

## 六、参考来源（URL）

**外部公开页（访问/检索日期 2026-12-19）**

1. MTool 官方功能页（英文）：<https://www.mtool.app/?lang=en>
2. Textractor README（GitHub Raw）：<https://raw.githubusercontent.com/Artikash/Textractor/master/README.md>；仓库：<https://github.com/Artikash/Textractor>
3. LunaTranslator 文档首页（英文，侧栏功能目录）：<https://docs.lunatranslator.org/en/README.html>
4. LunaTranslator 快捷按键（中文）：<https://docs.lunatranslator.org/zh/fastkeys.html>
5. LunaTranslator 大模型翻译接口（英文）：<http://docs.lunatranslator.org/en/guochandamoxing.html>
6. LunaTranslator 功能列表 README_en（搜索结果快照）：<https://github.com/nonomal/LunaTranslator/blob/main/README_en.md>
7. Translator++ FAQ：<https://dreamsavior.net/docs/translator/faq/embed/#1>
8. Translator++ 8.11 发布文（内置 AI Assistant 等）：<https://dreamsavior.net/translator-8-11-built-in-ai-assistants-retro-console-translation-and-faster-workflows/>
9. Translator++ Unity Engine 文档：<https://dreamsavior.net/docs/translator/unity-engine/>
10. Translator++ 旧介绍（RPG.blue，2020，二手资料，仅辅助）：<https://rpg.blue/forum.php?mod=viewthread&action=printable&tid=480415>
11. XUnity.AutoTranslator README（GitHub Raw）：<https://raw.githubusercontent.com/LavaGang/XUnity.AutoTranslator/master/README.md>；仓库：<https://github.com/LavaGang/XUnity.AutoTranslator>
12. DeepL Managing Glossaries：<https://developers.deepl.com/docs/customize/managing-glossaries>
13. DeepL Create a glossary（multilingual v3）：<https://developers.deepl.com/api-reference/multilingual-glossaries/create-a-glossary>
14. Google Cloud Translation — Creating and using glossaries：<https://docs.cloud.google.com/translate/docs/advanced/glossary?hl=en>
15. Ren'Py Translation 官方文档：<https://www.renpy.org/doc/html/translation.html>

**仓库内证据（基线 v1.85.36，HEAD `8e198c2`）**

- `README.md`（能力表、CLI 34 子命令、已知限制、运行默认值、自动更新与许可）
- `docs/P0真机验收-2026-12-16.md` §190（1.85.34 P0 修复：自研日区/存储/运行时回执/扫描/漏翻）、§191（1.85.35 P1/P2 收口与未验证边界）、§192（1.85.36 封面）
- `docs/优先级-2026-12-19-自研区域启动.md`（当前优先级、明确不做范围）
- `docs/状态评估与优先级-2026-12-18-深度审计.md`（1.85.33 审计基线、缺陷与本轮已修口径）
- `docs/release-notes-1.85.36.md`（selftest 1358/1358、封面改动）
- `docs/设计决定-注入优先-作弊-OCR-2026-12-12.md`（OCR 独立运行、抽 TransLens.Core 的历史决定，未在当前验收落地）
- `docs/现状分析与功能缺口-2026-12-12.md`（历史缺口快照，基线 v1.82.8，仅作历史参考；其中多处已被 1.85 修复）
- `docs/竞品分析-注入式汉化工具-2026-12-12.md`（MTool/RenpyThief 当时二进制对照：引擎路线、作弊、RenpyThief RapidOCR）
- `docs/软件限制与引擎样本覆盖-2026-12-18.md`、`docs/P2-5-B-完整native-memory-hook-架构与风险评估-2026-12-17.md`（边界）
- 关键源码：`src/GTBox.App/Ocr/OcrService.cs`、`src/GTBox.App/CommandLine/OcrCommand.cs`、`src/GTBox.App/Program.cs`、`src/GTBox.Core/Translation/{Providers.cs, TranslationService.cs, Glossary*.cs, Languages.cs}`、`src/GTBox.Core/Models.cs`、`src/GTBox.Core/AppEnvironment.cs`、`src/GTBox.Core/Runtime/*.cs`（含 `RuntimeInjection.cs`、`RuntimeTranslationPrep.cs` 等）、`src/GTBox.Core/Storage/{QueueStore.cs, QueueHistoryStore.cs, StorageSafety.cs}`、`src/GTBox.App/MainViewModel*.cs`、`src/GTBox.App/Views/ConstructivistHostOverlayWindow.cs`

---

## 七、核查边界、待核实项与给主代理的说明

1. **只读且未实测**：本报告没有修改 GTBox 源码、没有运行游戏或 GUI 操作，没有验证某功能在最新构建上的真实运行表现；GTBox 现状来自文档+源码定点检索。涉及“未见/没有”的判断基于当前基线仓库文本与关键词检索，可能受命名差异、生成代码或外部插件影响；立项前请以隔离样本复测/原型为准。
2. **参考软件待核实清单**：
   - MTool 是否内置 OCR、逐句实时在线补翻、翻译记忆库、暂停/费用预估等具体机制：官方功能页未逐项列明，闭源不推断。
   - Translator++ 是否支持 TMX/TBX、逐句自动审校、翻译记忆库等：公开页未逐项列明；“CAT 人工翻译工具”定位与 8.11 AI Assistant 已核实。
   - LunaTranslator 的功能列表来自文档首页/快捷按键/LLM 页与搜索摘要；README_en 的仓库路径为搜索返回结果，未逐字对照最新版本；其 OCR 引擎细节（速度/语言包）未实测；Luna 的“网络服务/插件”细节本次未深入。
   - 任何“待核实”标记均不应在对外宣传中写成已核实。
3. **历史文档口径**：`docs/现状分析与功能缺口-2026-12-12.md` 是 v1.82.8 快照，其中“OCR 无”“术语/队列无”等表述均不代表 1.85.36；本报告已以最新验收/源码校正，后续若要更新 README/状态索引，请引用本报告的“1.2 容易误判的四件事”与第 188/190–192 节。
4. **建议主代理后续动作**：先就 Top 3 开窄范围 PoC（H1：`GTBox.exe ocr` + 置顶窗 + 热键的可用原型；H2：MV/MZ 单样本实时补翻开关实验；H4：mock provider 回退/熔断回归）；如有需要，再把选定项拆分写入任务看板并估算排期。报告所提“新增功能优先级”与 `优先级-2026-12-19-自研区域启动.md` 的 P0/P1/P2 质量口径不冲突：质量债仍先于新功能扩张。
