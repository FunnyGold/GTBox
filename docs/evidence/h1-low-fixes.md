# H1 低项修复（task-46）— F-11 / F-12 / F-13 / F-22 / F-30 / F-33

- 基线：`main` HEAD `568b9fb`（1.87.5）；本报告对应工作树修改，**未改版本号、未 commit/push、未签名/Release**。
- 写作用域：`src\GTBox.App\Ocr\*`、`src\GTBox.App\Views\ConstructivistShellWindow.Clipboard.cs`、`src\GTBox.App\Views\ClipboardTranslateWindow.xaml.cs`、`tools\ocr-m2-test\`（仅追加测试）、`tools\quality-fixes-test\h1-low\`（新增）、本报告。
- 未触碰其它并行 agent 的 Server / TaskControl / GlossaryExtra / MainViewModel / FindReplace / AssetPack / GamePatch / TranslationService 文件，未碰真实游戏数据、外网或真实 API Key。

## 1. 修复摘要

### F-11 OCR 超时/取消后底层任务与共享静态 `LastError` 误判

- **`src\GTBox.App\Ocr\OcrService.cs`**
  - 新增 `RecognizePngDetailedAsync(byte[]? png, string? preferLang)` → `OcrEngineResult { Ok, Error, Diagnostics, Lines }`：每次调用返回独立结构化结果，异常在本次结果中返回（`Error = Diagnostics = "识别异常：类型：消息"`；合法空图 `Ok=true, Lines=0, Error=null`）。
  - 旧的 `RecognizePngAsync` / `RecognizeFileAsync` / `LastError` 保留为兼容包装（命令行 `OcrCommand`、`SelfTest.Ocr` 仍可用）：`RecognizePngAsync` 仅作为旧入口把本次结果写入 `LastError`，内部不再有共享状态参与判定。
- **`src\GTBox.App\Ocr\ScreenOcrService.cs`**
  - `RecognizePngCoreAsync` 改为 `Task.Run(() => OcrService.RecognizePngDetailedAsync(png, windowsTag))`，按返回对象 `outcome.Ok/Error` 判定 `EngineFailure`；**完全移除对 `OcrService.LastError` 的读取**。
  - 超时/外部取消/异常路径统一调用 `ObserveBackgroundFault(recognizeTask)`：已完成任务读取 `task.Exception`；未完成任务注册 `OnlyOnFaulted` 延续观察迟到异常，避免 `UnobservedTaskException`，结果被丢弃且不写任何共享状态。
  - 限制说明：WinRT `OcrEngine.RecognizeAsync` 本身不接收取消令牌，超时/取消后底层任务仍会在后台收尾到结束（与原行为一致）；本次修复的是**不污染诊断、误判与未观察异常**，未声称强制终止 WinRT 底层识别。

### F-12 `TranslateRecognizedAsync` 空参校验三元两边相同

- **`src\GTBox.App\Ocr\ScreenOcrService.cs`** `TranslateRecognizedAsync(OcrRecognitionResult?, Func<string, CancellationToken, Task<string>>, CancellationToken)`：拆成两个显式检查：
  - `recognition is null` → `InvalidArgument` / `"识别结果为空。"`
  - `translate is null` → `InvalidArgument` / `"翻译委托为空。"`
  - 与 `ClipboardTranslateResult` 重载的处理顺序/文案保持一致。

### F-13 OCR 归一化吞掉英文标点后的空格

- **`src\GTBox.App\Ocr\OcrTextNormalizer.cs`**
  - 保留公开 `IsCjkJoinChar(char)` 作为并集判定（兼容调用方），新增 `IsCjkCore` / `IsCjkFullwidthPunctuation` / `IsAsciiPunctuation` / `ShouldDropSpace(prev, next)`。
  - 删空白只在有方向条件下发生：
    - 左侧是 CJK 基础字符（假名/汉字/半角片假名/々〆〻）时，右侧是 CJK 基础字符、全角标点或 ASCII 句读 `?!.,:;` → 删除（`勇 者`→`勇者`、`かい ?`→`かい?`）；
    - 左侧是全角/CJK 标点、半角句读时，右侧是 CJK 基础字符或全角标点 → 删除（`「 勇 者 」`→`「勇者」`）；
    - 左侧是 ASCII 标点或英文字母等 → **一律保留空白**。
  - 效果：`Hello world. Next`、`Note: 日本語`、`Version 1.0, 世界`、`Hello, world! 日本語`、`価格 1,000 円` 空格全部保留；`Note: 日本語 の 説 明`→`Note: 日本語の説明`；`日 本 語 : テスト`→`日本語: テスト`；`日本語 ！ Next`→`日本語！ Next`；日文/中文原有 CJK 归一化用例不变。

### F-22 OCR 语言下拉切换与“重新翻译”源语言

- **`src\GTBox.App\Views\ConstructivistShellWindow.Clipboard.cs`**（未改 XAML）
  - `InitClipboardHotkey()` 中在代码里挂接 `OcrLanguageCombo.SelectionChanged += OnOcrLanguageSelectionChanged`（构造函数里 `InitializeComponent()` 之后调用）；新增 `_lastOcrLang` 记录当前 OCR 语言。
  - `OnOcrLanguageSelectionChanged`：仅当 `_clipboardTranslateWindow` 当前有已加载且 `IsOcrMode: true` 的浮窗时，读取 `SelectedOcrLanguage()` 更新 `_lastOcrLang` 并调用 `SyncOcrSourceLanguage(lang)`；剪贴板 F9 模式下不动用户手动选择的源语言；异常只记日志。
  - OCR 成功后记录 `_lastOcrLang = SelectedOcrLanguage()` 并同步源语言（若识别在途时用户切了下拉，以当前下拉为准，避免被旧语言覆盖）。
  - `RetranslateEditedOcrAsync`：入口处 `var ocrLang = SelectedOcrLanguage(); _lastOcrLang = ocrLang; SyncOcrSourceLanguage(ocrLang);` 后再进行源/目标判定与翻译；保留/补齐 **源=目标时不调用翻译** 提示分支：显示 “OCR 识别完成（{ocrLang}）。当前源语言与目标语言同为 …，未调用翻译；请到设置切换目标语言后点‘重新翻译’，或选择其它 OCR 语言。” 并 `return`（在 `BeginClipboardOperation` / VM 调用之前）。
  - 语义说明：OCR 浮窗的“重新翻译”以当前 OCR 下拉语言作为源语言；剪贴板 F9 不覆盖设置里手动改的源语言。用户若在设置页手动改源语言后仍点 OCR 重译，会按任务要求以 OCR 语言为准同步（符合下拉显示与源语言一致的目标）。
  - 备注：全仓 HEAD 中不存在 `RetrySelectedOcrLang` 符号，仅有 `ClipboardTranslateWindow.RetryRequested`；本次按上述行为在 `OnOcrLanguageSelectionChanged` / `OnClipboardWindowRetryRequested` → `RetranslateEditedOcrAsync` 路径实现，无需改变 `RetryRequested` 事件签名。

### F-30 窗口关闭后错误分支复用旧 `win`

- **`src\GTBox.App\Views\ConstructivistShellWindow.Clipboard.cs`**
  - 新增 `_clipboardTranslateWindowClosed` 标志：`EnsureClipboardWindow` 仅在“未关闭且 `IsLoaded: true`”时复用现有窗口；`Closed` 事件（引用匹配时）置 `true`、清空 `_clipboardTranslateWindow` 并 `CancelClipboardOperation()`；新建窗口置 `false`。这样即使 WPF 已关闭窗口 `IsLoaded` 仍为 `true`，也不会被复用。
  - `TriggerClipboardTranslateAsync` / `TriggerScreenshotOcrAsync` / `RetranslateEditedOcrAsync` 的 catch 分支不再用局部旧 `win`，统一 `EnsureClipboardWindow()` 取当前/重建窗口后显示错误，并 `Topmost`/`ShowIfHidden`/`Activate`；内层 try/catch 失败 `GTBox.Core.Log.Warn(...)` 记录（剪贴板读取失败/框选失败提示同样保护）。
  - 仅在 `IsCurrentRequest(seq)` 有效时进入错误显示；`Closed` 仍递增代际取消在途，不写已关闭旧窗。
  - 1.87.5 修复保留：`ShowIfHidden` 仍为 `if (!win.IsVisible) win.Show();`（未改回 IsLoaded 门槛）；`BeginClipboardOperation`/`Interlocked.Increment(ref _clipboardRequestSeq)`/`CancelClipboardOperation` 代际取消；`IsBusy` 时 Esc/右键取消恢复旧窗并改为可重试提示的 `G-07` 逻辑均未删除。

### F-33 剪贴板读取/复制占用重试

- **`src\GTBox.App\Views\ConstructivistShellWindow.Clipboard.cs`**
  - 新增 `ClipboardRetryPolicy`（命名空间 `GTBox.App.Views` 内 `internal static`）：
    - 默认 3 次、间隔 50ms；**仅对 `ExternalException`（含 `COMException`，如 `CLIPBRD_E_CANT_OPEN 0x800401D0`）重试**；其它异常立即抛出；耗尽后 `throw last!` 抛出最后一次原始异常。
    - `RunAsync<T>` 故意不 `ConfigureAwait(false)`，保证异步读取重试回到调用方同步上下文（WPF Clipboard 需要 STA/UI 线程）。
  - `TriggerClipboardTranslateAsync` 读取剪贴板不再 `ContainsText()` + `GetText()` 两次非原子 Win32 调用，改为 `raw = await ReadClipboardTextWithRetryAsync(cts.Token)` → `ClipboardRetryPolicy.RunAsync(() => Clipboard.GetText() ?? "", ct)`；重试间隔可被本请求 CTS 取消（被新请求/关闭取代时静默退出）；最终失败仍显示 `读取剪贴板失败：` + 原始 `ex.Message`，并正常弹出/显示浮窗。
- **`src\GTBox.App\Views\ClipboardTranslateWindow.xaml.cs`**
  - `OnCopyClick` 改用 `ClipboardRetryPolicy.Run(() => Clipboard.SetText(text))`（同样 3 次/50ms/原始异常）；失败仍走原 `catch` → `StatusText.Text = "复制失败：" + ex.Message;`，译文/原文与按钮状态不变；成功仍显示“已复制译文到剪贴板。”。

## 2. 验证结果

构建/运行均在隔离目录 `E:\Downloads\DeepSeek\gtbox-audit-20261218\h1-low\`，未向生产目录写 `bin/obj`、不联网、不读真实 Key/用户数据。

| 验证 | 命令 / 产物 | 结果 |
| --- | --- | --- |
| 隔离 App 构建 | `git archive HEAD` 基线快照 `h1-low\src-snapshot` 仅叠加本作用域 5 个生产文件；`dotnet build ...\GTBox.App.csproj -c Release --artifacts-path ...\h1-low\artifacts-app -p:NuGetAudit=false` | **成功**（仅既有警告；产物 `GTBox.dll`/`GTBox.Core.dll` 已生成） |
| OCR harness（原 80 + 新增 23） | `tools\ocr-m2-test` 扩展 `Program.cs` 追加 `G. H1 低项修复` 区块（未改 harness runner/Mock 核心）；隔离构建 `artifacts-harness`，`OCR_M2_WORK=...\h1-low\ocr-work` | **103 / 103 PASS，失败 0，跳过 0，退出码 0**；`tools\ocr-m2-test\results.txt` 已更新为本次结果 |
| ├ F-13 | 12 条新增纯规则断言 + 原有 A/C 区日文/中文/中英混排真实 OCR 用例 | 全部 PASS：`Hello world. Next`、`Note: 日本語`、`Version 1.0, 世界`、`Hello, world! 日本語`、`価格 1,000 円` 原样；`Note: 日本語の説明`、`日本語: テスト`、`日本語！ Next`、`「勇者」` 符合预期；`宿屋で休んでいくかい?` 仍通过；真实 Windows OCR 日/中/英/混排/空图原有断言全部通过 |
| ├ F-12 | 3 条新增：null recognition、null 委托（非空认结果）、两者皆 null | 全部 PASS：`InvalidArgument` + 精确错误文案 `识别结果为空。` / `翻译委托为空。` |
| ├ F-11 | 8 条新增：结构化有效图/空图/坏图；`LastError` 不被结构化入口写入；残留失败 `LastError` 下合法空图仍 `Ok+IsEmpty`；并发坏图+空图隔离；1ms 超时返回 `Timeout`；等待 2.5s 后 `LastError` 不变且后续空图仍 `Ok+IsEmpty` | 全部 PASS（真实 Windows OCR 引擎参与；坏图 `Error=识别异常：COMException：`，类型保留） |
| 剪贴板重试夹具 | `tools\quality-fixes-test\h1-low\`（反射调用 `ClipboardRetryPolicy.Run/RunAsync`，用抛 `COMException("OpenClipboard failed", 0x800401D0)` 的纯委托模拟占用；**不调用真实 Clipboard、不弹窗**） | **8 / 8 PASS，退出码 0**：占用两次后第 3 次成功（同步实测 elapsed=37ms ≥ 两次 15ms 间隔）；连续 3 次耗尽抛最后一次原始 `COMException`（HRESULT 0x800401D0、消息保留）；非占用异常只尝试 1 次立即抛出；无占用只调用 1 次；异步读两次占用后成功；异步耗尽抛原异常；异步等待期间取消令牌触发 `OperationCanceledException` 且仅 1 次尝试；异步非占用异常不重试 |
| 源码契约走查 | `powershell -File tools\quality-fixes-test\h1-low\check-contracts.ps1`（Windows PowerShell 5.1；只读源码） | **21 / 21 PASS**：覆盖 1.87.5 生命周期保留（`ShowIfHidden` 仅 `!win.IsVisible`、Seq/CTS、`IsBusy` 恢复）、F-11 结构化/无静态读取/4 处 `ObserveBackgroundFault`、F-12 拆分空值、F-13 有方向 `ShouldDropSpace`、F-22 事件挂接/仅 OCR 模式同步/`_lastOcrLang`/重译先同步/源=目标提前 return、F-30 关闭标志/三处 catch 统一 `EnsureClipboardWindow` + 7 处 `Log.Warn`、F-33 无 `ContainsText`/重试策略/原错误提示/复制重试 |

### 未执行 / 限制

1. **F-22 / F-30 / F-33 的真实 WPF UI 自动化本轮未跑**：共享桌面当前有其他并行 agent，且 `run-ui-lifecycle.ps1` 会占用全屏遮罩/真实剪贴板和热键；按任务约定不长时间占 UI。本次对这三项提供的是：Release 编译通过 + 源码契约走查 21/21 + F-33 重试策略的反射运行夹具 8/8（真实 `System.Windows.Clipboard` 与浮窗关闭重开路径未做 UI 自动化）。合并后建议由集成方重跑 `tools\ui-lifecycle-regression\run-ui-lifecycle.ps1` 的 48 条，并额外手工/UI 验证：OCR 结果后切 OCR 下拉→点“重新翻译”用新源语言；F9 在途关闭浮窗后错误分支重建窗口；占用剪贴板时复制提示保留。
2. **共享工作树直接构建曾失败**：约 07:05 对 `E:\Downloads\DeepSeek\GTBox` 直接 `dotnet build GTBox.App` 时，`GTBox.Core\Server\LocalTranslationServer.cs(226,19) CS1501 WriteTextAsync 5 参数`、`H2RealtimeTranslationService.cs(333,20) CS1061 BudgetStopped` 来自其它并行 agent 的在途修改，非本作用域；因此本报告全部构建/测试使用 **HEAD 基线快照 + 本作用域改动**，不包含其它 agent 未完成改动。集成时需在完整工作树合并态重新构建一次。
3. **WinRT OCR 底层不可取消**：F-11 已消除共享诊断与未观察异常，但超时/取消后底层 WinRT 识别仍会占用线程到自然结束（API 限制，已在结果错误文案与代码注释中如实保留）。
4. **测试均为合成样本/纯委托/源码走查**，不代表真实游戏截图 OCR 准确率或真实 UI 观感。
5. 本子任务未修改 `tools\ui-lifecycle-regression`（不在写作用域）；未新增版本号/安装包。

## 3. 关键改动定位（符号）

- `OcrService.RecognizePngDetailedAsync` / `OcrEngineResult`：`src\GTBox.App\Ocr\OcrService.cs` L93、L369。
- `ScreenOcrService.RecognizePngCoreAsync`（L400 起结构化识别、L409-429 观察迟到异常）、`ObserveBackgroundFault`（L464）、`TranslateRecognizedAsync`（L546 字符串重载）。
- `OcrTextNormalizer.ShouldDropSpace` / `IsAsciiPunctuation`：`src\GTBox.App\Ocr\OcrTextNormalizer.cs` L51、L60、L97。
- `ClipboardRetryPolicy`：`src\GTBox.App\Views\ConstructivistShellWindow.Clipboard.cs` L15 起；`ReadClipboardTextWithRetryAsync` L231；`OnOcrLanguageSelectionChanged` L237；`EnsureClipboardWindow` 关闭标志约 L161-178；`TriggerClipboardTranslateAsync` 读取/异常分支 L263、L270、L339；OCR 成功同步约 L489；`RetranslateEditedOcrAsync` 同步/源=目标分支约 L559-569、异常分支约 L600。
- `ClipboardTranslateWindow.OnCopyClick`：`src\GTBox.App\Views\ClipboardTranslateWindow.xaml.cs` L126-134。
- 新增测试：`tools\ocr-m2-test\Program.cs` 末尾 `G. H1 低项修复` 区块；`tools\quality-fixes-test\h1-low\`（`H1LowHarness.csproj`、`Program.cs`、`check-contracts.ps1`）。

## 4. 复现命令（隔离）

```powershell
$repo = 'E:\Downloads\DeepSeek\GTBox'
$base = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\h1-low'
# 隔离构建（快照由 git archive HEAD + 仅本作用域改动组成；完整工作树合并后可对主工作树重跑）
dotnet build "$base\src-snapshot\src\GTBox.App\GTBox.App.csproj" -c Release --artifacts-path "$base\artifacts-app" -p:NuGetAudit=false
$app = "$base\artifacts-app\bin\GTBox.App\release"
dotnet build "$repo\tools\ocr-m2-test\OcrM2Harness.csproj" -c Release --artifacts-path "$base\artifacts-harness" -p:GTBoxBinDir="$app" -p:NuGetAudit=false
$env:OCR_M2_ROOT = "$repo\tools\ocr-m2-test"; $env:OCR_M2_WORK = "$base\ocr-work"
& "$base\artifacts-harness\bin\OcrM2Harness\release\OcrM2Harness.exe"   # 期望 103/103，退出码 0

dotnet build "$repo\tools\quality-fixes-test\h1-low\H1LowHarness.csproj" -c Release --artifacts-path "$base\artifacts-h1low" -p:GTBoxBinDir="$app" -p:NuGetAudit=false
& "$base\artifacts-h1low\bin\H1LowHarness\release\H1LowHarness.exe"    # 期望 8/8，退出码 0
powershell -NoProfile -File "$repo\tools\quality-fixes-test\h1-low\check-contracts.ps1"  # 期望 21/21
```
