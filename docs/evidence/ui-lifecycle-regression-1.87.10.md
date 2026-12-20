# GTBox 1.87.10 最终固定 Debug 真实 UI 回归与 F25 应用/撤销专项报告

- 时间：2026-12-20 13:40–14:12（Asia/Shanghai）
- 仓库：`E:\Downloads\DeepSeek\GTBox`，`main` HEAD `3b38724`（1.87.10；工作树初始干净）
- 被测：Debug `GTBox.exe`（未重建、未替换、未签名/发布）
- 范围：56 项真实 UI 生命周期回归（Stamp `r15-18710-final`）＋ F25 筛选范围“应用替换/撤销替换”真实 UI 专项；3000 条截断警告可选项本次未执行（如实标明）

## 1. 被测二进制与工具

| 项 | 值 |
|---|---|
| exe | `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`，195072 bytes，mtime `2026-12-20T13:23:32.7236296+08:00` |
| FileVersion | `1.87.10.0` |
| ProductVersion | `1.87.10+f7b401073579de2aa369d17900535aa848919927` |
| exe SHA256（运行前＝运行后） | `2f23309d8309c04c14ef20f49dc512abfba67972709444a578fca9e86f0eb72e` |
| dll | 同目录 `GTBox.dll`，2236928 bytes，mtime `2026-12-20T13:23:32.7146958+08:00`，FileVersion `1.87.10.0` |
| dll SHA256（运行前＝运行后） | `4950504d9ef28f8d7dce7cf767448f4e6d00c3c7f4c828d1776ab3719cbb7ab9` |

- 仅改 `tools\ui-lifecycle-regression\run-ui-lifecycle.ps1` 两行：默认 `Stamp = 'r15-18710-final'`；`ENV-01` 版本正则改为 `^1\.87\.(?:[3-9]|10)\.0$`。保留 UTF-8 BOM 供 Windows PowerShell 5.1 解析。
- 新增 `tools\ui-lifecycle-regression\f25-apply-undo-uia.ps1`（隔离数据、真实 UIA/鼠标、项目 JSON 三级快照）。
- `ocr-read` 与 `fake-openai` 的 `bin` 初始缺失，仅用本地 `dotnet build` 构建这两个测试工具（0 warning / 0 error，日志在 run1 目录 `tool-build.log`），未构建产品、未改产品源码/版本号。
- 未 commit/push/Release/签名；未触碰真实数据/真实 Key/外网；仅用 `gtbox-audit-20261220\ui-lifecycle-regression` 与 `gtbox-audit-20261220\ui-f25-apply` 隔离数据。

## 2. 56 项真实 UI 生命周期回归

**最终结果：56/56 PASS（56 PASS / 0 FAIL）。**

- 证据：`tools\ui-lifecycle-regression\runs\r15-18710-final\checks.json`、`run.log`、`run-stdout.log`、`run-stderr.log`（空）、`launch-utf8.ps1`
- 通过分组：`ENV-01..03`、`A-01..05`（F9 剪贴板浮窗）、`B-01..04`（快速连续热键最新优先）、`C-01..06`（F8 框选 OCR）、`D-01..05`（原文修改后仅重译）、`E-01..07`（空白错误态/重试遮罩/Esc）、`F-01..10`（F8 遮罩与旧浮窗隐藏/恢复）、`G-01..08`（本地假慢服务在途 F9/取消/重试）、`F22-01..08`（OCR 语言切换、重译方向与 Settings.SourceLang 持久化）。
- `ENV-01` 记录实测 `FileVersion=1.87.10.0`、`ProductVersion=1.87.10+f7b4010…`、mtime 13:23:32、exe SHA；运行结束后再次计算 exe/dll SHA，与运行前完全一致（见上表）。
- 收尾：本次启动的 GTBox 进程无残留；假慢服务停止。

### 首次运行说明（非产品失败）

- 首次以隐藏后台方式直接 `-File` 启动时，宿主控制台代码页为 CP936，`OcrRead` 为 UTF-8 输出，PowerShell 5.1 捕获 `dotnet OcrRead.dll` 标准输出时按 GBK 解码，导致 12 项含 `statusOCR` 的断言把 UTF-8 中文读成乱码而失败（44/56）；同期 UIA 原文/译文、按钮状态、请求方向、磁盘状态等均正确。
- 证据保留在 `tools\ui-lifecycle-regression\runs\r15-18710-run1-ocr-encoding\`（44 PASS / 12 FAIL，全部为 OCR 状态行乱码）。
- 修复仅涉及启动包装：在 `r15-18710-final\launch-utf8.ps1` 内先 `[Console]::OutputEncoding = UTF8` 再调用原脚本，不修改产品与断言；重跑后 56/56 PASS，OCR 状态文本正常（如“已完成（重译修改后的原文）…”）。

## 3. F25 筛选范围“应用替换 / 撤销替换”真实 UI 专项

**最终结果：18/18 PASS（18 PASS / 0 FAIL）。**
证据目录：`tools\ui-lifecycle-regression\runs\f25-apply-18710-final\`（`result.json`、`run.log`、`01..13-*.json`、5 张截图）。

### 3.1 隔离项目

`E:\Downloads\DeepSeek\gtbox-audit-20261220\ui-f25-apply\data-f25\projects\ui-f25-demo.project.json`，仅 4 条：

| Id | 原文 | 初始译文 | Failed |
|---|---|---|---|
| f25-1 | りんごを食べる | 吃苹果 | false |
| f25-2 | アップルパイ | 苹果派 | false |
| f25-3 | バナナ | 香蕉 | false |
| f25-4 | みかん | 苹果汁 | **true**（Error=隔离测试：模拟失败条目） |

### 3.2 是否弹确认框（源码＋实测）

- `src\GTBox.App\Views\ConstructivistShellWindow.xaml:890`：“应用替换”按钮直接 `Command="{Binding FindReplaceApplyCommand}"`；`:891`：“撤销替换”按钮直接 `Command="{Binding UndoFindReplaceCommand}"`（`AutomationProperties.Name="撤销查找替换"`）。
- `src\GTBox.App\MainViewModel.FindReplace.cs:18` 明确注释“本文件不弹任何确认框：UI 层先展示预览摘要/明细并让用户确认，再调用 ApplyFindReplaceAsync”；`:361 ApplyFindReplaceAsync` 直接应用并 `await` 保存；`:450 UndoFindReplaceAsync` 直接撤销并 `await` 保存；`:243/:249` 命令直调上述方法。
- `src\GTBox.App\Views\ConstructivistShellWindow.xaml.cs:702 OnProofreadPreviewClick` 只调用 `_vm.FindReplacePreviewForDefaultScope(TranslateRows.ToList())`；应用/撤销没有代码后置确认拦截。
- 实测：真实鼠标点击“应用替换”与“撤销查找替换”后各 900ms 监控窗口内，App 进程新增顶层可见窗口数均为 0；摘要直接更新并落盘。无需键盘确认。

### 3.3 真实操作与读回

1. `GTBOX_NEWFRONT_PAGE=1` 启动隔离项目，列表显示 4 条原文与译文；chip 为 `全部 4 / 待翻译 0 / 已翻译 4 / 失败 1`。
2. 真实点击“失败 1”chip：UIA 列表行仅 `みかん` 与译文 `苹果汁`，其余 3 条不在列表。
3. 展开查找替换面板，UIA ValuePattern 输入查找 `苹果`、替换为 `梨`，读回一致；“整个项目范围” CheckBox `ToggleState` 由 `On` 真实 Toggle 为 `Off`，仍可见可用。
4. 点击“预览查找替换”：摘要  
   `命中 1 处，可替换 1 处，涉及 1 条（扫描 1 条）。 注意：当前范围仅是界面筛选后的 1 条（项目共 4 条）；如需处理全部译文请先清除筛选或恢复默认的整个项目范围。`  
   警告区另有“当前筛选范围：1/4 条…”；预览明细仅 `苹果汁  →  梨汁`。
5. 仅预览后磁盘项目 SHA256/mtime 与基线完全一致，未写入。
6. **真实鼠标点击“应用替换”**（按钮 `应用替换`，enabled/offscreen 校验可点，屏幕坐标 680,478，`GetForegroundWindow` 为主窗）：
   - 摘要：`已替换 1 处，涉及 1 条。（已保存到项目文件；现在有 1 批替换可撤销）`
   - 撤销按钮随后 `enabled=True`。
7. **真实鼠标点击“撤销查找替换”**（按钮可点，屏幕坐标 756,476，主窗前台）：
   - 摘要：`已撤销查找替换，恢复 1 条。（已保存到项目文件）`
   - 撤销按钮随后 `enabled=False`（无可撤销批次）。
8. 进程存活、应用日志 2 行无 ERROR/FATAL/未处理异常，`WindowPattern.Close` 正常退出，无残留进程。

### 3.4 磁盘项目文件三级快照（逐字段对比）

| 时点 | 4 条译文 | 项目 JSON SHA256 | 文件 mtime（+08:00） | UpdatedAt | Revision |
|---|---|---|---|---|---|
| 基线 | 吃苹果｜苹果派｜香蕉｜苹果汁 | `a97637ca1a439ee6c7dd0714cedd904618b5eb9a2b2eca2614966dd2c156e965` | 14:08:38.8771595 | 1797746918870 | 1 |
| 应用后 | 吃苹果｜苹果派｜香蕉｜梨汁 | `b49b9bbb83206503cd4768d7645ee7285a708d588c83f26b4d0ae37c5adf5d15` | 14:08:49.9907141 | 1797746929981 | 2 |
| 撤销后 | 吃苹果｜苹果派｜香蕉｜苹果汁 | `f29a94dad1969cb068efb570f1ee9e4b8546ac87a71fd9e7410c448996c20591` | 14:08:56.3221722 | 1797746936312 | 3 |

- **应用后**：仅 `f25-4` 的 `Translated` 由 `苹果汁` 改为 `梨汁`；`f25-1..3` 三条 Segment 逐字段与基线完全相同；`f25-4` 的原文/定位/Failed/Error/Excluded/Kind 等非译文字段不变。SHA 与 mtime 改变，等待后文件稳定，证明已保存。
- **撤销后**：4 条 Segment 全部逐字段恢复到基线（含 `f25-4` 苹果汁、Failed=true、Error 原文）；SHA 从应用后值变为新值、mtime 更新，证明撤销结果已落盘。
- 整文件 SHA 不等于基线的原因：项目级 `UpdatedAt` 与 `Revision` 随每次保存递增（1→2→3）；不是译文/业务字段残留。报告不把撤销后文件字节称为“与基线完全相同”，只声明 **4 条 Segment 逐字段恢复且项目元数据按保存递增**。

### 3.5 内存/UI 校验

- 应用后点击“全部 4”chip：UIA 列表四行译文为 `吃苹果 / 苹果派 / 香蕉 / 梨汁`，无 `苹果汁`；原文仍为 4 条。
- 撤销后点击“全部 4”chip：四行译文为 `吃苹果 / 苹果派 / 香蕉 / 苹果汁`，无 `梨汁`；撤销按钮已置灰。
- 注：译文单元格为 WPF `TextBox`（UIA `Edit` + `ValuePattern`），脚本通过读取 ListBox 行内 `Text` 与 `Edit.Value` 组合核对行内容。

### 3.6 非阻塞 UX 观察（如实记录，非核心失败）

- 应用后与撤销后，查找替换面板的“最近预览明细”仍显示旧条目 `苹果汁 → 梨汁`（见 `06-after-apply-ui.json`、`10-after-undo-ui.json` 的 `allTexts`）。核心数据、列表行、摘要、撤销按钮与磁盘均正确；该明细保留属于低影响 UX 观察（可能是保留“最近一次预览”的设计），未判定为产品 bug，未影响 18/18 验收。

### 3.7 脚本自身迭代（非产品失败）

- `f25-apply-18710-run1-text-only`（14/18 PASS）：最初只读取 `Text` 控件导致漏掉 TextBox 译文，且整窗文本混入预览明细；4 项为脚本选择器假阴性。
- `f25-apply-18710-run2-preview-entry-selector`（16/18 PASS）：改为 List 后代后，预览明细 ItemsControl 也暴露为 List，仍混入 `苹果汁 → 梨汁`；2 项为脚本选择器假阴性。
- 最终 `f25-apply-18710-final`（18/18 PASS）：列表行只取行内文本/Edit 值并排除 `→` 预览明细（原始 allTexts 仍保留在 UI JSON 中）。磁盘、摘要、按钮状态、时间等待均无产品失败。

## 4. 未执行/未验证项

- **3000 条截断 Warning**：未执行（VM harness 时间未投入）；`tools\quality-fixes-test\f25-large\` 未新建，**不得视为通过**。后续若需补，可按任务描述构造 3005 条清单调用 `FindReplacePreviewForDefaultScope(3000 条)` 验证 Warning 含“前 3000 条/列表已截断/项目共 3005”，并注明非真实 UI 3000 条点击。

## 5. 证据索引

- 生命周期最终：`tools\ui-lifecycle-regression\runs\r15-18710-final\checks.json`（56/56）、`run.log`
- 生命周期首次编码问题留档：`tools\ui-lifecycle-regression\runs\r15-18710-run1-ocr-encoding\checks.json`（44/56，仅 OCR 解码问题）
- F25 最终：`tools\ui-lifecycle-regression\runs\f25-apply-18710-final\result.json`（18/18）、`01-baseline-project.json`、`05-after-preview-project.json`、`07-after-apply-project.json`、`11-after-undo-project.json`、`06-after-apply-ui.json`、`08-after-apply-all-rows-ui.json`、`10-after-undo-ui.json`、`12-after-undo-all-rows-ui.json`
- F25 文档副本：`docs\evidence\ui-f25-apply-evidence.txt`；截图 `docs\evidence\ui-f25-apply-01-preview-filtered.png`（筛选 1 条+范围 Off+预览）、`ui-f25-apply-02-applied.png`、`ui-f25-apply-03-applied-all-rows.png`、`ui-f25-apply-04-undone.png`、`ui-f25-apply-05-undone-all-rows.png`
- 修改范围：`tools\ui-lifecycle-regression\`（改 1 个脚本、加 1 个脚本、runs 证据与工具 bin/obj）、`docs\evidence\ui-lifecycle-regression-1.87.10.md`、`docs\evidence\ui-f25-apply-*.png/txt`；未改产品源码/版本号，未 commit/push。

## 6. 结论

- 1.87.10 最终固定 Debug 的 56 项真实 UI 生命周期回归 **56/56 PASS**，exe/dll SHA 运行前后一致。
- F25 真实筛选范围“应用替换/撤销替换” **18/18 PASS**：仅失败条目 `苹果汁→梨汁` 被应用并保存，撤销后 4 条业务数据逐字段恢复且保存；其余 3 条全程不变；应用/撤销均无确认弹窗（源码＋实测一致）。
- 未发现阻塞产品 bug；保留一条低影响 UX 观察（旧预览明细未清理）；3000 条截断警告未验证。
