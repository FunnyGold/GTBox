# R115 / M3：运行时漏译可观测诊断与可导出（Electron 完整化）

- 日期：2026-12-25（本地收口至 2026-12-26 00:03）
- 仓库：`H:\File\DeepSeek\GTBox`，基线 `6c3068c9` / 1.87.82（未 commit / push / bump）
- 写作用域：`RuntimeInjection.cs`、`ElectronHostController.cs`、`ConstructivistHostOverlayWindow.cs`、`OverlayAction.cs`（仅新增 1 个可选属性，导出按钮无障碍名/自动化 Id 必需的最小改动）、`run-injection-js-tests.mjs`、本报告与 `tools/compat-electron-sunmeadow/evidence/r115-diagnostics/`
- 未触碰：真实 H 盘数据、APPDATA、真实 Sunmeadow 工程、魔女的侵袭；未启动真实游戏/真实安装版

## 1. 实现

### 1.1 JS 注入侧（`src/GTBox.Core/Runtime/RuntimeInjection.cs`）
- 在所有翻译链（整句 / 弱匹配 / UI 字典 / rules / 前导装饰 / 模板 / 逐句 / CJK 子串 / 片段）均未命中后，仅当文本满足“可见英文文案”候选时才记漏译：
  - DOM 文本：`applyNode` 中 `hit === null && isEn`（已有可见性判定：矩形宽高 + display/visibility），来源 `dom-text`。
  - 属性：`title` / `aria-label` / `placeholder` / `alt`，元素可见（`offsetParent` 或矩形宽高 + 样式）且未命中，来源 `attr-title` / `attr-aria-label` / `attr-placeholder` / `attr-alt`。
  - Canvas2D（仅 `enginePatch=false`，即 Electron/Twine 路径）：`fillText` / `strokeText` / `measureText` 未命中，来源 `canvas-fill` / `canvas-stroke` / `canvas-measure`；`measureText` 仅测量不绘制，单独标记。
- 候选过滤（保守）：`trim` + 折叠空白；空串 / >240 字符 / 已含中文 / 不含连续 2 个拉丁字母（排除纯数字、纯标点、单字母、纯符号）/ 纯 URL / 纯邮箱 / 点分技术键（`a.b.c`）/ snake_case、kebab-case、camelCase 技术键 / JSON 或标签样式片段 → 不记录。
- 有界结构：
  - `missTotal`：所有合格未命中事件总次数（无论是否进入样本表）。
  - 内部 `Map` 去重表上限 **200** 条；满后只累加 `missTotal`，不再收新样本。仅大小写不同的文本合并为同一条（key 小写，显示保留首见文本）。
  - 每条 `{ text(≤160，超长截为 160 含末尾"…"), count, source(首见), sources(全部来源，≤8) }`；可选字段 `sources` 用于“保留各来源”。
  - `topMisses` 按 `count` 降序、同次数按首次出现顺序排序，最多 **50** 条。
- `window.__gtboxStats()` 在原 JSON 中新增 `missTotal`、`topMisses`；原有字段和 `scriptVersion: 'p0-3'` 保持不变。
- 禁用（`__gtboxSetEnabled(false)`）时：DOM 文本在翻译前返回、属性只做恢复、Canvas wrapper 直通，均不新增漏译。重新注入时旧 `__gtboxDispose` 清掉旧观察器/Map；新脚本建立新 `stats`，`missTotal=0`、`topMisses=[]`。
- 未做：命中后从 miss 表移除 / `resolvedFromMisses` 计数。首版按“历史保留计数”实现；同一句若后续命中不会删样本（当前单次注入内行为基本不变，主要影响未来词典热更新场景）。
- 未做：调用栈采集（`stack` 省略，控制回执体积）。`reason` 字段未输出。

### 1.2 C# 回执模型与解析（`RuntimeInjection.cs`）
- 新增 `public sealed record MissDiagnostic(string Text, int Count, string Source)`，附 `Sources`（`sources`）与 `JsonPropertyName` camelCase 标注。
- `RuntimeInjectionStats` 新增只读属性：`long MissTotal`、`IReadOnlyList<MissDiagnostic> TopMisses`（默认 0 / 空数组），原有属性全保留。
- `RuntimeInjectionReceipt.TryParseStats` 手动 `JsonDocument` 解析：
  - 旧回执缺 `missTotal`/`topMisses` → 0 / 空数组，仍返回 true。
  - `missTotal` 支持数字（long）或字符串数字；负值归 0。
  - `topMisses` 只取数组前 50 条；每条需为对象且 `text` 非空；`text` 截断 ≤160；`count` 支持 int 或字符串、<1 归 1；`source` ≤40 字符，缺失时回退 `sources[0]`；`sources` ≤8 去重；坏条目/非数组安全跳过，不抛异常。
  - 继续兼容单层 JSON 对象与多层 JSON 字符串包装。

### 1.3 宿主导出入口（`ElectronHostController.cs` + Overlay）
- `ElectronHostController.BuildMissDiagnostics()`：用最近一次 `__gtboxStats()` 解析结果生成 JSON（`version=1`、`time`、`game`(id)、`title`、`engine`、`engineId`、`dictEntries`、`templateRules`、`rejectedTemplates`、`statsAvailable`、`statsCapturedAt`、`missTotal`、`topMisses`、`note`）。`note` 明示只统计运行时未命中、不包含隐藏/未渲染/图片/WebGL/Canvas 纹理、不代表全部英文，并说明重载/重注入后清零、topMisses 上限与截断。
- `BuildMissDiagnosticsReport(...)` 为纯构建静态方法（便于后续单测/复用）。
- `RefreshStatsCoreAsync` 每次读取真实回执后解析并缓存 `_parsedStats`、`_statsCapturedAt`。触发时机：注入完成、切换翻译开关、点击“运行时统计”、点击“导出漏译诊断”（导出前强制重读一次，禁止使用旧缓存）。
- 新增 Overlay 动作 **“导出漏译诊断”**（`Category="state"`，状态页签动作区）：`HostOverlayAction` 新增可选 `AutomationId`；动作设置 `AutomationId = "ExportMissDiagnosticsButton"`，`ConstructivistHostOverlayWindow.MakeActionTile` 同时在 TextBlock 与 Border 设置 `AutomationProperties.AutomationId` 及中文 `AutomationProperties.Name = Label`（WPF 实际暴露的是 TextBlock 无障碍元素）。
- 导出行为：`AppPaths.DataDir\diagnostics\<安全gameId>-miss-<yyyyMMdd-HHmmss-fff>.json`（UTF-8 无 BOM，中文不转义）；成功 `ShowToast` 文件路径 + 实际 `missTotal` / 样本数，日志记录“漏译诊断已导出：…（missTotal=…，样本 … 条）”。
- 状态/诊断文本：`OverlayDetails()`（也嵌入 `OverlayDiagnostics()`）新增漏译摘要、前 5 条样本预览、上次导出路径与实际 missTotal/样本数；`运行时统计` 的 Toast 改为摘要（hits/misses/漏译次数/样本数），避免带 50 条样本的完整 JSON 撑爆 Toast（完整 raw JSON 仍在“统计：”行）。
- 数据覆盖说明：统计只存在于页面当前注入闭包内；重新加载或重新注入后从 0 开始，未导出的旧统计会丢失，因此报告建议定期导出；每次导出为独立时间戳文件，不覆盖历史导出文件。

## 2. 验证结果

| 验证 | 结果 | 证据 |
|---|---|---|
| `dotnet build src/GTBox.Core/GTBox.Core.csproj` | **0 错误**（23 警告，既有 CA1416 等） | `core-build.log` |
| `dotnet build src/GTBox.App/GTBox.App.csproj` | **0 错误**（33 警告） | `app-build.log` |
| Node vm 注入回归 `run-injection-js-tests.mjs` | **31/31 passed**（24 既有 + 7 新增 M3） | `node-injection-tests.log` |
| C# 临时控制台 TryParseStats / STJ 校验 | **17 项全部 PASS** | `csharp-parse-check.log`、`csharp-parse-check/` |
| 真实安装版 Electron/Sunmeadow 真机 | **未跑**（时间盒耗尽，见下） | — |

### 2.1 Node 新增 M3 用例（7 条）
1. 未知可见英文句 → `topMisses`、`source=dom-text`；已知句 `Start Game` 命中不记。
2. 重复 3 次（2 DOM + 1 属性）合并为 `count=3`、`source=dom-text`、`sources=[dom-text, attr-title]`；63 事件只回传 50 条且按次数降序；230 条不同文本 → `missTotal=230`、`topMisses=50`、同次数先见在前（内部表 200 上限）。
3. 纯数字/纯标点/单字母/URL/中文/241 字符/技术键/隐藏文本/隐藏属性 → `missTotal=0`；161..240 字符长句只保留 160 字符样本（末尾“…”）。
4. Canvas `fillText` / `strokeText` / `measureText` 未命中分别记 `canvas-fill` / `canvas-stroke` / `canvas-measure`，纯数字不入表；同文本 fill+measure 合并 `count=2`、保留双来源。
5. 属性 `title` / `aria-label` / `placeholder` / `alt` 未命中分来源；已知 `Options` 属性命中不记。
6. 禁用后新改的 DOM 文本、属性、Canvas 调用都不新增；重新注入后旧会话 2 条样本消失，新会话仅按当前可见未知属性记 1 条，文本命中计 hits。
7. `__gtboxStats()` 返回字符串可 `JSON.parse`；`missTotal` 为 number、`topMisses` 为数组、条目键 `count/source/sources/text`；旧字段仍在。

### 2.2 C# 临时控制台（`tools/compat-electron-sunmeadow/evidence/r115-diagnostics/csharp-parse-check/`）
- 链接生产 `RuntimeInjection.cs` + `RuntimeDictionary.cs`（`SegmentStub.cs` 只补 `Segment` 的最小字段，不复制实现）。
- 验证：旧回执缺新字段兼容且旧字段保留；新回执 missTotal long 大数保留；55 条只取 50；text 截断 160；count 字符串/数字；缺 source 回退 sources[0]；空白/非对象条目跳过；双层 JSON 包装；topMisses 类型错误安全降级；仅 installed 的最小旧回执；坏 JSON 仍失败；`MissDiagnostic` camelCase STJ 反序列化与序列化。

### 2.3 已知缺口 / 风险
- **真实安装版未验证**：未启动真实 Electron 或 Sunmeadow 工程；Overlay 按钮真实点击、WPF AutomationId 在 UIA 树中的可见性、真实 Electron 页面下 `__gtboxStats()` 端到端导出未做真机验证，需 lead 后续补跑（步骤见 §3）。
- `BuildMissDiagnosticsReport` 目前只验证了“App 编译通过”，未单跑其 JSON 输出快照。
- 既有 `tools/runtime-injection-p0-tests/RuntimeInjectionP0.Tests.csproj` 的旧 C# 自测当前**无法编译**：其 `Stubs.cs` 的 `Segment` 缺少生产 `RuntimeDictionary.cs` 所需的 `Kind` / `File` / `Locator`（`p0-csharp-selftest.log`，CS1061）。该文件不在本次写作用域，未修改；与本轮新增代码无关。Core/App 本身与新增临时控制台均 0 错误。
- 漏译表为**有界样本**：内部只保留前 200 条不同文本，超过后新文本不计入 `topMisses` 但仍累计 `missTotal`；因此不能把 `topMisses` 当完整英文清单。
- 未采集调用栈；未做 `resolvedFromMisses`；未覆盖 `enginePatch=true`（MV/MZ 引擎 `trEngine` / `Window_Message` 路径）的漏译——该路径在 Electron 宿主不启用，也不在来源枚举内。
- `measureText` 未命中也会入表（可依据 `source=canvas-measure` 过滤）；同一文本被测量和绘制会累计多次、`sources` 保留多来源。
- 隐藏判定：DOM 文本沿用矩形宽高 + display/visibility；属性用 offsetParent 或矩形宽高 + 样式；不检测 opacity:0、被遮挡、clip 以及仅存在于内存/未挂 DOM 的文案；WebGL/Canvas 像素纹理、图片中的文字完全不覆盖。
- `OverlayAction.cs` 在声明的文件清单外做了 +2 行可选属性；`ConstructivistHostOverlayWindow.cs` 仅 `using System.Windows.Automation` + `MakeActionTile` 设置无障碍属性。未改 `MainViewModel*.cs`。
- 工作区同时存在其他代理的未提交改动；本轮补丁见 `m3-diagnostics-owned-files.patch`（只含本轮 5 个文件）。

## 3. 真机后续验证建议（交 lead）
1. 用隔离 `GTB_DATA_DIR`（如 `tools/compat-electron-sunmeadow/evidence/r115-diagnostics/work/data`）启动构建产物，打开真实 Electron 游戏（按授权范围，不写真实 H 数据/真实工程）。
2. 附加注入后等待出现一些未收录英文文案，点 Overlay「状态」页签「导出漏译诊断」；确认 Toast 路径与 `data\diagnostics\<gameId>-miss-<ts>.json` 存在并含真实 `missTotal/topMisses`；确认 `ExportMissDiagnosticsButton` 在 UIA 树中的 AutomationId 与中文名。
3. 重载页面后再点「运行时统计」/导出，确认新报告从 0 重新累计；校验旧报告不被覆盖。
4. 结束清理自己启动的游戏进程与临时数据目录。

## 4. 证据目录
`tools/compat-electron-sunmeadow/evidence/r115-diagnostics/`：
- `node-injection-tests.log`：Node 31/31 全量输出
- `csharp-parse-check.log` + `csharp-parse-check/{CsharpParseCheck.csproj,Program.cs,SegmentStub.cs}`：C# 解析校验源码与 17 项 PASS
- `core-build.log` / `app-build.log`：Core / App 构建日志（0 错误）
- `p0-csharp-selftest.log`：既有 P0 C# 自测因旧 Stubs 缺字段失败的记录
- `m3-diagnostics-owned-files.patch`：本轮 5 个文件的 diff
