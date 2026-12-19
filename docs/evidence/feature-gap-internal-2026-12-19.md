# GTBox 内部功能缺口审计（代码 / 绑定 / 设置，2026-12-19）

> 性质：只读静态审计；**未改生产源码、未构建、未启动真实游戏、未触碰 H 数据**。唯一写入物是本报告；分析脚本与中间输出在 `E:\Downloads\DeepSeek\gtbox-audit-20261218\feature-internal\`。
> 基线：开始时工作副本为 **1.85.36 / HEAD `8e198c2`**（干净）；审计期间 cover-dev 提交 **`62d682e`（1.85.37，仅封面后台补全/版本号/设置文案）**。下文行号已按 `62d682e` 复核（除注明外）；`MainViewModel.cs` 等被并发改过的文件用 `git show HEAD:…` 对照，功能结论在 `8e198c2` 与 `62d682e` 相同。
> 方法：① 抽取 `AppSettings`/`ProviderSettings` 全部属性，在去掉 `SelfTest*` 的 `.cs/.xaml` 中统计引用与消费者；② 抽取 `MainViewModel*.cs` 的 121 个 `*Command` 和设置型属性，统计声明之外的引用；③ 抽取新 Shell 的 `Command="{Binding …}"`（62 个）与 `Click=`（33 个）；④ 用 `git show 609bd4a~1:src/GTBox.App/MainWindow.xaml` 取回被删旧主窗口（2088 行）对比入口；⑤ grep TODO/FIXME/占位；⑥ 对照 `docs\优先级-2026-12-19-自研区域启动.md`、`docs\状态评估与优先级-2026-12-18-深度审计.md`、`docs\evidence\p1-*.md`、`p2-*.md`、`README.md`、`docs\design-constructivist`。
> 证据级别：以下缺口全部是**静态代码/绑定确认**（“存在实现但新前端零引用”），**未做真实 UI 点击与运行时实测**；无入口结论在“全仓库非测试源码零引用”意义上成立，不排除动态反射等非常规调用（已确认没有按名字的字符串引用）。

---

## 一、结论摘要

1. **最大一类缺口不是“没开发”，而是 1.85.32 新 Shell 替换旧 MainWindow 时，大量已实现、已有 VM 命令/后端的功能没有接回入口。** 旧窗口被物理删除（commit `609bd4a`）后，新 Shell XAML 只绑定 62 个命令 + 33 个 Click；`MainViewModel*.cs` 里 **34 个 `*Command` 在声明行之外零引用**（其中一部分已被新 UI 其它命令/处理器替代，但下文 G-00～G-08 是真实无替代入口的）。
2. **主流程有 3 个高影响断点**：新前端没有可见的“提取文本”按钮（未提取项目点“翻译并导出 JSON”只会收到“请先点击‘提取文本’”提示，而该按钮只存在于 Ctrl+K 命令面板）；术语“扫描名词…”能跑但结果区在新前端没有绑定；项目级“导入译文”及 CSV/JSONL/分片导出没有入口。
3. **设置层有一批 dead / hidden settings**：`FontName`、`WindowWidth/Height`、`InstallRuntimePlugin`、`ProviderSettings.Enabled` 无实际消费者或只被复制；另有约 15 个仍生效的设置（`AutoBackupBeforePatch`、`AutoScanGlossary`、`EmbedFixDpiScaling`、Unity 字体、导出/术语导入选项等）在新前端没有任何控件可改。
4. 代码里**没有一条真正的 TODO/FIXME/HACK**；未完成事项全部体现为“孤立命令 / 无绑定属性 / 静态占位 / 文档仍宣传旧能力”，所以只 grep TODO 会漏掉本报告的绝大多数缺口。

---

## 二、已确认的缺口表

> 类别：**缺陷修复**＝现有入口坏掉/提示与界面不符；**功能缺口**＝后端已存在但用户不可达。优先级 P1（用户可见、成本小）/P2（重要但可排后）/P3（清理）。成本 S≤0.5 人日、M≈1–2 人日（估算）。

| 编号 | 类别 | 文件:行号 | 结论 | 用户价值 | 成本 | 优先级 | 证据 / 是否实测 |
|---|---|---|---|---|---|---|---|
| **G-00** | 缺陷修复 | `src\GTBox.App\Views\ConstructivistShellWindow.xaml:706-732`；`MainViewModel.cs:1957-1962,2063-2066`；`MainViewModel.Stage3.cs:87` | **新前端没有可见的“提取文本”按钮**：4 步流水线是静态 TextBlock（“01 提取 / 项目文本已提取”），全 XAML 不绑定 `ExtractCommand`；`PrepareTranslation()` 在 `Project is null` 时弹“请先点击‘提取文本’”，而该按钮只在 Ctrl+K 面板（及旧 `PipelineBar`，已不在新 Shell）里；`SelectedGame`/`OnCardTranslateClick` 均不自动提取。未提取过的游戏点“翻译并导出 JSON”只会被拦下。 | 高：新用户第一次翻译的主路径被堵，必须知道隐藏的 Ctrl+K；属发布级回归 | S | **P1（最先）** | 静态绑定 + 全仓库 `ExtractCommand` 引用仅 `MainViewModel.cs:115/560`、`Pipeline.cs:113`（`PipelineSteps` 在新 XAML 也无绑定）、`Stage3.cs:87`。未实机点击。 |
| **G-01** | 缺陷修复（功能断头） | `ConstructivistShellWindow.xaml:1172`；`MainViewModel.cs:3108-3162,3228-3242`；`MainViewModel.cs:346-360,533`；旧 `MainWindow.xaml:1392,1512` | **“扫描名词…”没有候选展示区**：按钮绑 `SuggestGlossaryCommand`，扫描后填充 `GlossarySuggestions` 并设 `GlossaryCandidatesOpen/Text`、状态栏说“已在候选表里…点「加入」”；但非测试源码中这 3 个属性在 `MainViewModel.cs` 之外 **零引用**，`AddSuggestion` 仅被 `AddAllSuggestions` 内部调用，`AddAllSuggestions/ClearSuggestions` 命令也无绑定。有候选时用户只看到底栏数字，既看不到候选也无法“加入”。 | 高：术语候选是新增术语最省事的入口，现在等于空跑 | S–M | **P1** | 全仓库 usage 扫描；旧 XAML 有候选区（L1392 计数、L1512“全部加入”）。静态确认，未实机。 |
| **G-02** | 功能缺口 | `MainViewModel.cs:142,588,2857`；`MainViewModel.Export.cs:130-203`；`ConstructivistShellWindow.xaml:699,840-841`；`README.md:62` | **项目级“导入译文”与 CSV/JSONL/分片导出在新前端不可达**：新 Shell 只绑 `TranslateAndExportJsonCommand`/`ExportTranslatedJsonCommand`（均为 JSON）；`ImportCommand`、`ExportCsvCommand`、`ExportJsonLinesCommand`、`ExportSplitCommand`、`ExportJsonCommand` 均孤立；导出提示本身还写“填好译文后点「导入译文」回来”（`Export.cs:122`）。README 仍写“导出 JSON / CSV 给人工或 AI 校对，导入后继续回写”。 | 高：人工/AI 校对往返在 GUI 里断开，导出的 JSON 无法从界面导回；CSV/JSONL/分片流程只剩 CLI | S–M | **P1** | 绑定审计 + 旧 `MainWindow.xaml:566-588` 有导出菜单与“导入”。静态确认，未实测。 |
| **G-03** | 缺陷修复 / 功能缺口 | `MainViewModel.cs:122-130,567-575`；`ConstructivistShellWindow.xaml.cs`（无 Busy/Stop 绑定）；旧 `MainWindow.xaml:557` | **翻译开始后界面无法停止/取消，队列整体不可达**：`StopCommand`、`Enqueue*`、`StartQueueCommand`、`ClearQueueCommand` 除声明/构造外零引用，也不在命令面板（`Stage3.cs:63-100` 仅 15 项）；新 XAML 无“停止/取消翻译”，只有 `CancelScanCommand`/`CancelUpdateDownloadCommand`。持久化队列、按地图/范围/整包入队也全部隐藏。 | 中高：长任务/误点只能等完或杀进程，额度不可控；README 宣传的队列能力在 GUI 不存在 | M | **P1** | 全仓库引用扫描；`StopCommand` 仅 `MainViewModel.cs:130,575`。静态确认，未实测耗时行为。 |
| **G-04** | 功能缺口 | `MainViewModel.GlossaryExtra.cs:14,16,34`；`TranslationService.cs:1399,1572`；`MainViewModel.GlossaryAudit.cs:11-18`；`MainViewModel.Glossary.cs:100,108,327,428`；`MainViewModel.GlossaryCleanup.cs:11-43`；`MainViewModel.GlossaryCandidatesProps.cs:8-15`；XAML `1184-1200` | **术语表已实现的 7 类质量工具在新前端无入口**：强制覆盖译文（后端生效，`ToggleGlossaryEnforceCommand` 无绑定）、术语表体检（`AuditGlossaryCommand`）、按术语表重译（`RetranslateByGlossaryCommand`）、重译未落实项（`RetranslateUnfulfilledCommand`）、合并清理与撤销清理（`CleanupGlossaryCommand`/`UndoCleanupGlossaryCommand`）、候选阈值“只列常见词”（`GlossaryScanOnlyFrequent`）；术语状态筛选（`GlossaryStatusFilterIndex`）也无 XAML。新工具栏只有 删除/启用/停用/锁定/解锁/翻译术语/保存/导入/导出/冲突检查/替换旧译法/撤销替换。 | 中高：改完术语后无法一键让旧译文生效/重译，术语一致性的闭环缺失 | S（每项）/M（合计） | **P1–P2** | 全仓库引用扫描；旧 `MainWindow.xaml:1316-1356,1385` 有这些按钮/勾选。静态确认。 |
| **G-05** | 功能缺口 | `MainViewModel.cs:128-130` 等；`MainViewModel.Lang.cs:128-151`；`MainViewModel.WholePack.cs:12-36`；`README.md:30,189` | **“扫描重复原文 / 把已有译文补齐”“整包翻译”无入口**：`ScanDuplicatesCommand`、`FillDuplicatesCommand`、`WholePackTranslateCommand` 孤立；README 仍写“重复原文一键扫描并补齐译文”“「整包翻译」按数据文件成批”。后者对省额度/提速有实际价值。 | 中：同原文复用已有译文不花额度；整包翻译可显著减少请求数 | S | P2 | 引用扫描 + 旧 `MainWindow.xaml:547-550,615-621`。静态确认。 |
| **G-06** | 功能缺口（CLI 有 GUI 无） | `MainViewModel.Server.cs:158,173,200-231`；`GTBox.Core\CommandLine\Cli.cs:57`；`AssessCommand.cs:12-42`；旧 `MainWindow.xaml:373-374` | **“体检这个游戏”只剩 CLI**：`AssessGameCommand`/`AssessGameAsync` 完整可用（只读探测引擎、打包、能力、作弊方式、实测提取条数与耗时），但新 Shell/命令面板无入口；旧 UI 有“体检这个游戏”按钮。CLI `gtbox-cli assess` 正常。 | 中：翻译/购买引擎前先确认该游戏能否提取、能做什么，避免白花额度 | S | P2 | 引用扫描 + 旧按钮文案 + AssessCommand 实现。静态确认；未跑 CLI。 |
| **G-07** | 功能缺口（CLI 有 GUI 无） | `MainViewModel.cs:85-114,1075-1079,1296-1306`；`XUnityInstallCommand.cs:1`；`ConstructivistShellWindow.xaml:976-977` | **Unity/XUnity 运行时安装与字体配置只剩 CLI `xunity`**：`PickUnityFontCommand`、`ClearUnityFontCommand`、`PickUnityTmpFontCommand`、`ClearUnityTmpFontCommand` 全部孤立；`AllowIl2CppAutoInstall`/`UnityCjkFontPath`/`UnityTmpFontPath` 仅 `MainViewModel.cs` 属性与 `XUnityInstallCommand.cs` 消费，无 XAML 绑定。新工具箱只有“导出译文表/导入 XUnity 译文”，没有“安装/更新 XUnity/BepInEx”“选字体”等按钮（旧 `MainWindow.xaml:1845-1855` 有）。 | 中：Unity 玩家无法在 GUI 一键接入运行时汉化/CJK 字体，只能改用 CLI | M | P2 | 引用扫描 + 旧 XAML 对照。静态确认。 |
| **G-08** | 功能缺口（CLI 有 GUI 无） | `Cli.cs:51,52`；`RenpyOverlayCommand.cs`；`EmbedCalibCommand.cs`；`MainViewModel.cs:1089-1124`；旧 `MainWindow.xaml`（`AllowIl2CppAutoInstall` 等同类） | **Ren'Py 运行时覆盖层、内嵌窗口人工校准只剩 CLI**：`renpyoverlay`、`embedcalib` 仅 CLI 分发；`EmbedFixedWidth/Height`、`EmbedFixDpiScaling`、`EmbedCalibrationOffsetX/Y/ScalePercent` 有 VM 属性且 `NativeHostWindow` 消费，但零 XAML 绑定，也没有设置项可切 `EmbedLaunchMode`。新设置页“内嵌运行”只有按原生比例/自动重排/隐藏系统光标三项。 | 中低：异形面板/点击偏移的用户无法在 GUI 校准；Ren'Py 覆盖层不可发现 | S–M | P2 | 引用扫描 + Cli.cs:30-64 对照。静态确认。 |
| **G-09** | 缺陷修复（文案过期） | `Program.cs:367`；`ConstructivistHostOverlayWindow.cs:1087-1103`；`docs\design-constructivist\设计说明.md:36` | 预览模式动作列表仍写“完整修改器待接入 04H”且置灰；实际覆盖层 `BuildModifierButtons` 已接 13 个真实修改器动作（一键满级、经验+1000、变速、战斗失败、预设、全部恢复默认等）。仅影响 `--new-overlay-runtime-preview` 冒烟预览，不影响主程序真实覆盖层。 | 低：避免评审/验收误判 04H 未接 | S | P3 | 静态对照。未实机。 |
| **G-10** | 代码清理（非用户可见） | `ConstructivistShellWindow.xaml:1138-1143`；`ConstructivistShellWindow.xaml.cs:1221-1223` | 工具箱占位 Border `ToolboxPlaceholder` 每次 `ApplyToolboxTab` 都被设为 `Collapsed`，`ToolboxPlaceholderTitle` 的“存档修改 · 施工中”文案永远不会显示（6 个页签都已有真实面板）。属重构残留死代码/陈旧文案，不是功能缺失。 | 低（仅维护性） | S | P3 | 静态确认。 |
| **G-11** | 文档漂移 | `README.md:30,62,78,189`；`Cli.cs:30-64` | README 仍在宣传新前端无入口的能力（重复原文补齐、导入后回写、整包翻译）；README:78 写“34 个子命令”，`Cli.cs` 实际分发 **35** 个 case；`docs\evidence\feature-gap-reference-2026-12-19.md` 也据 README 把“重复原文…/按术语重译/回写未生效”列为现有 GUI 能力（代码层它们只在 VM/CLI）。 | 低–中：决策者/文档会把隐藏后端能力当已交付；需与 G-00～G-08 一并修正口径或补入口 | S | P2 | 逐行对照。静态确认。 |

### 对照：旧主窗口有、新 Shell 绑定缺失的“非缺口”（避免误报）
`RemoveGameCommand`、`RefreshCommand`、`OpenGameFolderCommand`、`LaunchCommand`、`InstallOverlayCommand`/`UninstallOverlayCommand`（旧“写插件”方式）、`ApplyMapCommand`、`TranslateMapCommand` 等也零引用，但新 UI 已由“更多菜单”/卡片点击处理器/命令面板/新流水线替代，或本就有意废弃（旧方式写插件），**不计为缺口**。

### 已知残余（非本轮新发现，不计入上表）
- `AutoCoverOnLaunch`：`8e198c2` 时定义+VM 属性无调用；cover-dev 已在工作区/`62d682e` 接入（启动后台补全缺封面），**已修复**，不再列为新问题。
- `GlossaryTranslator.TranslateAsync`（术语表批量自动翻译）未入 usage 总账：`docs\evidence\p1-translation-billing-fixes.md:101`；`MainViewModel.GlossaryExtra.cs` 仍经它调用（P1-2 残余）。
- 视觉侧：标签批量打标签/全选未做；扫描进度文字单调性、命令面板可访问性剩余等按 `docs\优先级-2026-12-19-自研区域启动.md:5` 的残余口径保留。
- 运行时：Unity 真实宿主 XUnity 命中、Electron 覆盖层真实 E2E/焦点、Godot 中文 OCR、MV/MZ 关闭瞬间已画完消息还原、MZ/超时/重新注入真实样本、Ren'Py 多语言、XP/VX legacy 仍属验证债（p1-runtime-host-fixes.md:26,35,53-59；p2-*.md）。
- 代码层“暂不支持/未实现”是已声明边界：WOLF 只读、RM2000-2003/SRPG 文本层未做、Unity LZMA/加密 XP3/RPA 分片不支持、BISHOP/pygame/NScripter/资源进 exe 仅识别（`EngineDetector.cs:185-216`、`IEngineAdapter.cs:45-55`、`ArchiveCommand.cs` 等）。

---

## 三、Dead / Hidden Settings 清单

> 判定口径：定义在 `AppEnvironment.cs` 的 `AppSettings`/`ProviderSettings`；在去掉 `SelfTest*` 的 `.cs/.xaml` 中统计。`Hidden`＝有真实消费者但新前端无任何控件；`Dead`＝无消费者或仅被复制/无效果。

| 设置 | 定义行 | 非测试代码引用事实 | 判定 |
|---|---|---|---|
| `FontName` | `AppEnvironment.cs:289` | 全仓库仅定义（1 处）；旧全局字体选择遗留 | **Dead**（可删） |
| `WindowWidth` / `WindowHeight` | `:298-299` | 仅定义 | **Dead**（旧窗口尺寸遗留，可删） |
| `InstallRuntimePlugin` | `:176` | 仅定义 + `MainViewModel.cs:1396-1399` VM 包装（无 XAML 绑定）；无消费者 | **Dead**（VM 看起来可设，实际无任何代码读取） |
| `ProviderSettings.Enabled` | `:112` | 仅 `TranslationService.cs:1244,1263` 克隆时原样复制；无按 Enabled 过滤 provider 的代码，设置页 provider 下拉来自 `TranslationProviders.Catalog`（`MainViewModel.cs:886`） | **无效**（启用/停用无效果，且新 UI 无开关；旧 UI 供应商表格有“启用”列） |
| `AutoCoverOnLaunch` | `:150` | `8e198c2` 下仅定义+VM 属性无调用；`62d682e` 已接入 `MainViewModel.Cover.cs`（启动后台补全） | 已修复（进行中转完成） |
| `RetryCount` | `:172` | 仅 `TranslationService.cs:1522` 生效（默认 2） | Hidden（无 GUI 可调） |
| `AutoBackupBeforePatch` | `:174` | `MainViewModel.Runtime.cs:272`（`CreateBackup = Settings.AutoBackupBeforePatch`）生效；VM `AutoBackup`（`MainViewModel.cs:1390`）无 XAML 绑定 | Hidden（**无法在 GUI 关闭写回前自动备份**） |
| `AutoApplyAfterQueue` | `:180` | `MainViewModel.cs:2378` 生效；VM 属性 :1371-1374 无绑定 | Hidden（队列本身也不可达） |
| `AutoScanGlossary` | `:182` | `MainViewModel.cs:1939` 生效；VM 属性 :1365-1368 无绑定 | Hidden（提取后自动预扫描术语不可开） |
| `GlossaryEnforce` | `:162` | `TranslationService.cs:1399,1572` 生效；`ToggleGlossaryEnforceCommand` 无绑定 | Hidden（见 G-04） |
| `GlossaryScanMinCount` | `:185` | `MainViewModel.cs:3131` 生效；`GlossaryScanOnlyFrequent`（GlossaryCandidatesProps.cs:8）无绑定 | Hidden（候选阈值不可调） |
| `GlossaryImportAddOnly` / `GlossaryImportScope` | `:187,189` | `MainViewModel.cs:2982-2983` 生效；VM 属性 :1346-1359 无绑定 | Hidden（导入始终默认“全部范围+覆盖”，不可切“只新增/只全局/只本游戏”） |
| `ExportOnlyUntranslated` / `ExportProtectControlCodes` / `ExportWithGlossary` | `:165,167,169` | `MainViewModel.Export.cs:13-43,67,84-87` 生效；VM 属性无绑定，也无导出选项对话框 | Hidden（默认：只未译=关、**保护控制码=关**、附带术语表=开；GUI 无法改） |
| `EmbedFixDpiScaling` | `:255` | `NativeHostWindow.xaml.cs` 消费；VM 属性 :1103 无绑定 | Hidden |
| `EmbedFixedWidth` / `EmbedFixedHeight` / `EmbedLaunchMode` | `:205-207,203` | `NativeHostWindow.xaml.cs` 消费；VM 属性 :1089-1096 无绑定；`EmbedLaunchMode` 无 UI | Hidden（固定宽高模式不可从 GUI 开启） |
| `EmbedCalibrationOffsetX/Y` / `EmbedCalibrationScalePercent` | `:257-261` | 经 `EmbedCalibCommand`（CLI）与 VM 属性 :1110-1124 写入，`NativeHostWindow` 消费；无 XAML | Hidden（只有 CLI `embedcalib`） |
| `AllowIl2CppAutoInstall` / `UnityCjkFontPath` / `UnityTmpFontPath` | `:196-200` | 仅 `XUnityInstallCommand.cs`（CLI `xunity`）等消费；VM 属性无绑定 | Hidden（仅 CLI） |
| `UsageBudgetTokens` 等用量项 | `:244-248` | 新设置页有预算输入（xaml:1280），正常 | 生效（非缺口） |

> 其余 `AppSettings` 属性（`ProtectControlCodes`、`UseGlossary`、`ContextScope`、`CacheEnabled`、`CheatHotkey`、`CheatPanel`、`EmbedAutoRelayout`、`EmbedHideSystemCursor`、`HostOverlay*`、`Update*`、`LocalServerPort`、`BackupKeepCount`、`Concurrency`、`TimeoutSeconds`、`BatchOverride`、`MaxTokens` 等）均能在新 Shell/宿主/翻译服务找到绑定与消费者，未列为 dead。

---

## 四、TODO / 占位清单摘要

- **`src`（非 `bin/obj`）中 `TODO` / `FIXME` / `HACK`：0 条**；`XXX` 只命中测试夹具字符串 `"XXXX-original"` 与注释“不是 \uXXXX”。`tools`/`tests` 仅 `tools\scan-p0-gdpc-test\Program.cs` 1 条 TODO。**结论：不能靠 TODO grep 评估完成度。**
- **结构性未完成标记（本轮实际依据）**：
  1. 34 个零引用 VM 命令：`AddAllSuggestions`、`ApplyMap`、`BackupSave`、`ClearGlossarySearch`、`ClearQueue`、`ClearSuggestions`、`ClearUnityFont`、`ClearUnityTmpFont`、`EnqueueAll`、`EnqueueApplyAll`、`EnqueueApplyCurrent`、`EnqueueCurrent`、`EnqueueRange`、`EnqueueToEnd`、`ExportCsv`、`ExportJson`、`ExportJsonLines`、`ExportSplit`、`Import`、`InstallOverlay`、`Launch`、`OpenGameFolder`、`OpenProjectFolder`、`PickUnityFont`、`PickUnityTmpFont`、`Refresh`、`RemoveGame`、`RemoveGlossary`、`StartQueue`、`Stop`、`TranslateMap`、`TranslateMapRange`、`TranslateToEnd`、`UninstallOverlay`（含义/处置见 G-00～G-08 与“非缺口”）。
  2. 新 Shell 静态占位：`xaml:706-732` 四步流水线为纯文字卡（不是按钮，见 G-00）；`xaml:1138-1143` “施工中”占位 Border 永远折叠（G-10）；`Program.cs:367` “完整修改器待接入 04H”过期（G-09）。
  3. 代码层“暂不支持/未实现/NotSupported”大多是合法边界提示（引擎不支持列表、Unity LZMA、加密 XP3、RPA 分片、内嵌 PCK 不回写等），已在“已知残余/边界”列明，不算新缺口。
  4. 旧窗口遗留：`ConstructivistShellWindow.xaml.cs` 的 `ApplyToolboxTab` 仍算 `isClean = tab == 4` 等真实页签映射（六页签均为真实面板），无“施工中”用户可见页。

---

## 五、推荐接下来 5 个内部可做事项（前 4 项为用户可见功能/修复）

1. **【P1，S，缺陷】把“提取文本”放回翻译中心可见按钮，并恢复流水线步骤可点（G-00）**：在 4 步卡片或头部加“提取文本”按钮绑 `ExtractCommand`；顺手让 `StartTranslation→停止` 同区提供 `StopCommand`（G-03 的最小部分）。验收：新库选未提取游戏 → 点按钮 → 出现条目数；翻译中可见“停止”。
2. **【P1，S–M，功能】回接术语候选区（G-01）**：把旧候选表（`GlossarySuggestions`/计数/全部加入/逐条加入/清空）作为折叠面板或弹窗接回术语表，绑定 `AddSuggestion`、`AddAllSuggestionsCommand`、`ClearSuggestionsCommand`；同时把 `ToggleGlossaryEnforceCommand`、`AuditGlossaryCommand`、`RetranslateByGlossaryCommand` 放回“术语工具”。验收：扫描名词 → 有候选可见 → 加入后术语表与过滤计数变化。
3. **【P1，S–M，功能】补回“导入译文”与导出格式/选项（G-02）**：翻译中心头部加“导入译文…”（`ImportCommand`）与“导出 ▾”（JSON/CSV/JSONL/分片）；在导出前加“仅未译 / 保护控制码 / 附带术语表”三个选项（绑定现有 `ExportOnlyUntranslated` 等属性，无需新后端）。验收：导出 CSV→改一条→导入→译文更新；导入 JSON 同样可回填。
4. **【P1–P2，S，功能】把“体检这个游戏”“重复原文扫描/补齐”接回（G-05、G-06）**：游戏库“更多”菜单加“体检这个游戏…”（`AssessGameCommand`）；翻译中心/命令面板加“扫描重复原文”和“补齐重复译文”（`ScanDuplicates/FillDuplicates`），两者直接复用已自测后端。验收：体检弹窗显示引擎/能力/实测条数；重复原文扫描后列出分组并可一键补齐。
5. **【P2，S–M，工程】收口 dead/hidden settings 防再漂移**：删除 `FontName`、`WindowWidth/Height`、`InstallRuntimePlugin` 或补消费者；修正 `ProviderSettings.Enabled`（要么按它过滤 provider，要么删字段）；把仍生效但隐藏的 `AutoBackupBeforePatch`、`AutoApplyAfterQueue`、`AutoScanGlossary`、导出选项、术语导入选项、内嵌校准等挂回设置页/工具箱；并加一个自测“VM 的 Command/设置型公开属性必须在新 Shell XAML 或代码中有引用（白名单除外）”，避免下次重构再静默丢入口（同时清掉 G-09/G-10 的过期占位与文档漂移 G-11）。

---

## 六、未验证 / 不可下结论项

- 本审计**未构建、未启动 GTBox、未点击 UI**：G-00～G-08 的“按钮/入口不存在”是静态绑定与引用扫描结论，**未实测运行时行为**；若存在反射式命令查找或运行时动态装载的 XAML，本方法会漏（已确认关键名字在非测试源码中零字符串/引用）。建议每项修复后用真实 UIA/截图补一条验证。
- **并发改动**：审计期间工作副本被 cover-dev 从 `8e198c2` 推进到 `62d682e`（1.85.37）。本文结论按代码中与封面无关的部分复核；`docs\evidence\feature-gap-reference-2026-12-19.md` 为另一子智能体新产出（基于 README 能力对照），其“术语/AI 能力已存在”等口径在后端成立，但**不等于新前端有入口**，合并时请以本报告 G-01/G-02/G-04/G-05 的绑定证据校正。
- 未验证：新前端 `翻译并导出 JSON` 在已有项目上的全流程、导入回填的 id/控制码边界、整包翻译在新配置下是否仍满足旧自测（本轮未跑 selftest/CLI）；各隐藏设置在真实运行中的效果仅由代码消费点判定，未实测开关结果。
- 无法下结论项：`GlossaryStatusFilterIndex` 是否被 `ConstructivistShellWindow.xaml.cs` 以非绑定方式读取（本轮仅确认 XAML 无绑定、MainViewModel 内有筛选使用）；`ProviderSettings.Enabled` 是否被 CLI/外部调用点另行过滤（本轮 grep `\.Enabled` 未在 provider 选择路径发现）；需在修复前用一次“设为 false 再翻译”复核。
