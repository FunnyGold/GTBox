# H1-M2 OCR 取词后端证据（2026-12-19）

> 性质：生产后端实现 + 隔离 harness 实测；**未修改** `OcrService.cs` 现有行为、Shell/XAML、`MainViewModel*.cs`、`SelfTest*.cs`、版本号；未 commit/push/Release/签名证书。所有 OCR 样本是 `System.Drawing` 合成图（与 `tools/ocr-spike` 同文本/字体布局，非游戏实拍）；翻译测试走 `127.0.0.1` 回环 Mock，Mock 译文是规则生成的模拟文本，不代表真实翻译质量或日文 OCR 准确率。

## 1. 结论

- 生产新增 `src/GTBox.App/Ocr/ScreenOcrService.cs`、`ScreenOcrModels.cs`、`OcrTextNormalizer.cs`；隔离构建 `GTBox.App` Release **0 错误**（新增文件无 CS 警告）。
- 独立隔离 harness `tools/ocr-m2-test` 最新实测（2026-12-19 20:20:34 起，对当时最新工作树隔离重建后复跑）：**80 / 80 断言通过，失败 0，跳过 0**。原始输出与完整错误原文在 [`tools/ocr-m2-test/results.txt`](../../tools/ocr-m2-test/results.txt)，结构化结果在 `tools/ocr-m2-test/work/summary.json`。
- 真实 Windows OCR（本机已装标签实测为 `en-US`、`ja`、`zh-Hans-CN`）通过日/英/中/混排/竖排合成样本；真实 GDI 区域截图（920×420 自建无边框窗口）→OCR→归一化→翻译通过，子区域截取只识别选区内文字；真实 `MainViewModel.TranslateClipboardTextAsync` 方法组一行接入通过：首轮真实 usage 30/12/42、术语占位保护/还原、二次 OCR 共享缓存命中 0 请求/0 tokens、预算 42/42 时 `BudgetBlocked` 且无外呼。
- 已修复一处产品校验缺口：GDI+ 对截掉 IDAT 后半段的 PNG 仍能解出宽高，旧校验会放行并让 OCR 返回空行；现在 PNG 输入先做块结构校验（IHDR/IDAT/IEND、块长度越界即 `InvalidImage`），截断 PNG 返回明确错误，不返回半截文本。

## 2. 改动文件（写作用域内）

| 文件 | 说明 |
| --- | --- |
| `src/GTBox.App/Ocr/ScreenOcrService.cs` | 语言解析、物理像素区域截图、显式语言 OCR、归一化、翻译编排。 |
| `src/GTBox.App/Ocr/ScreenOcrModels.cs` | `PixelRect`、`OcrErrorCode`、`OcrLanguageResolution`、`ScreenCaptureResult`、`OcrRecognitionResult`、`OcrTranslateResult`、`OcrTextLine`。 |
| `src/GTBox.App/Ocr/OcrTextNormalizer.cs` | 纯文本归一化规则（无 WinRT/UI 依赖，可单测）。 |
| `tools/ocr-m2-test/` | 自包含隔离 harness（csproj、Program、SampleImages、MockOpenAiServer、README、.gitignore、results.txt；`work/` 为运行产物已 gitignore）。 |
| `docs/evidence/p0-h1-m2-ocr-backend.md` | 本报告。 |

未改 `OcrService.cs`；工作树原有未提交改动（MainViewModel/XAML/AppEnvironment/LocalTranslationServer 等）均未触碰。隔离构建输出位于 `E:\Downloads\DeepSeek\gtbox-audit-20261218\h1-m2\artifacts-app` 与 `...\artifacts-harness`，仓库内不产生 bin/obj。

## 3. 公开 API（命名空间 `GTBox.App.Ocr`）

### 3.1 结果类型（所有公开方法失败不抛常规异常，返回 `Ok=false` + `OcrErrorCode` + 中文 `Error`）

- `OcrErrorCode`：`None / InvalidArgument / InvalidImage / ImageTooLarge / LanguageUnsupported / LanguageUnavailable / CaptureFailed / Timeout / Canceled / EngineFailure / NoText / TranslationFailed / BudgetBlocked`。
- `OcrLanguageResolution`：`Ok, Known, RequestedLanguage, WindowsTag, Error, SupportedRequestLanguages, CandidateTags, AvailableTags`。`Known=false` 表示标签不支持；`Known=true, Ok=false` 表示本机语言包缺失。
- `ScreenCaptureResult`：`Ok, ErrorCode, Error, Png(byte[]?), Region, ImageWidth, ImageHeight, ElapsedMs, IsCanceled`。
- `OcrRecognitionResult`：`Ok, ErrorCode, Error, IsCanceled, IsEmpty, RequestedLanguage, UsedLanguage, RawText, NormalizedText, Lines(OcrTextLine[]), ElapsedMs, CaptureElapsedMs, RecognitionElapsedMs, ImageWidth, ImageHeight, Region?`。
- `OcrTextLine`：`RawText`（原始行 Trim）、`Text`（归一化行）、`Left/Top/Width/Height`（相对截图左上角的物理像素，来自 `OcrService` 行包围盒）。
- `OcrTranslateResult`：`Ok, ErrorCode, Error, IsCanceled, IsBudgetBlocked, RequestedLanguage, UsedLanguage, RawText, NormalizedText, TranslatedText, Lines, ElapsedMs, CaptureElapsedMs, OcrElapsedMs, TranslateElapsedMs, CacheHit, PromptTokens, CompletionTokens, TotalTokens, ProviderName, Recognition`。token/缓存字段语义与 M1 `ClipboardTranslateResult` 一致。
- `PixelRect(int X, int Y, int Width, int Height)`（结构体，物理像素，可为负的虚拟桌面坐标）；`PixelRect.FromDip(leftDip, topDip, widthDip, heightDip, dpiScaleX, dpiScaleY)` 向外取整。

### 3.2 语言解析（显式、绝不静默回退）

```csharp
IReadOnlyList<string> ScreenOcrService.AvailableWindowsLanguages();           // 直接委托 OcrService.AvailableLanguages()
IReadOnlyList<string> ScreenOcrService.SupportedRequestLanguages;
OcrLanguageResolution ScreenOcrService.ResolveLanguage(string? lang);
OcrLanguageResolution ScreenOcrService.ResolveLanguage(string? lang, IReadOnlyList<string>? available); // 可注入快照供 UI 预览/测试
```

显式映射（忽略大小写匹配请求标签；本机可用标签按候选顺序精确选取，无匹配即失败）：

| 请求标签 | 允许匹配的本机 Windows 标签（按优先级） | 本机实测解析 |
| --- | --- | --- |
| `ja-JP`、`ja` | `ja-JP`, `ja` | `ja-JP → ja`、`ja → ja` |
| `en-US`、`en` | `en-US`, `en` | `en-US → en-US`、`en → en-US` |
| `zh-CN`、`zh-Hans-CN`、`zh-Hans` | `zh-Hans-CN`, `zh-CN` | `zh-CN → zh-Hans-CN`、`zh-Hans-CN → zh-Hans-CN` |

`zh-TW`、`fr-FR`、`ko-KR`、空串返回 `LanguageUnsupported`；`ja-JP` 在只有 `en-US, zh-Hans-CN` 时返回 `LanguageUnavailable`（不会回退到中/英）；只装 `zh-Hant-TW` 时 `zh-CN` 仍失败（不跨脚本回退）。`OcrService.CreateEngine` 旧回退逻辑为兼容现有 CLI/OCR 兜底保留未改，新取词路径不使用它做语言选择。

### 3.3 截图

```csharp
PixelRect ScreenOcrService.GetPrimaryScreenBounds();
PixelRect ScreenOcrService.GetVirtualScreenBounds();                          // 多屏包围盒，X/Y 可为负
Task<ScreenCaptureResult> ScreenOcrService.CaptureScreenRegionAsync(PixelRect rect, CancellationToken ct = default);
ScreenCaptureResult ScreenOcrService.CaptureScreenRegion(PixelRect rect, CancellationToken ct = default); // UI 线程请用 Async 或放后台
Task<ScreenCaptureResult> ScreenOcrService.CapturePrimaryScreenAsync(CancellationToken ct = default);
Task<ScreenCaptureResult> ScreenOcrService.CaptureVirtualScreenAsync(CancellationToken ct = default);
```

- 物理像素坐标：`System.Drawing.Graphics.CopyFromScreen` 截取 `PixelRect` 并在内存编码 PNG，不落盘、不记录内容；`ImageWidth/Height` 为物理像素。
- 区域限制：宽高须 >0，单边 ≤ `10000`，总像素 ≤ `40_000_000`；超出虚拟桌面的部分裁剪到桌面内（`Region` 返回实际截取区域）；整区域在桌面外返回 `InvalidArgument`。WPF DIP 先按 `VisualTreeHelper.GetDpi(window)` 的缩放经 `PixelRect.FromDip` 换算（向外取整）。
- 遵循应用 manifest 的 PerMonitorV2；WPF 选区建议用 `window.PointToScreen` 或 `FromDip` 换算，详见 §8。

### 3.4 识别（复用 `OcrService.RecognizePngAsync` + `AvailableLanguages`）

```csharp
Task<OcrRecognitionResult> ScreenOcrService.RecognizePngAsync(byte[] png, string lang, CancellationToken ct = default);
Task<OcrRecognitionResult> ScreenOcrService.RecognizePngAsync(byte[] png, string lang, TimeSpan? timeout, CancellationToken ct = default);
Task<OcrRecognitionResult> ScreenOcrService.RecognizeRegionAsync(PixelRect rect, string lang, CancellationToken ct = default);
Task<OcrRecognitionResult> ScreenOcrService.RecognizeRegionAsync(PixelRect rect, string lang, TimeSpan? timeout, CancellationToken ct = default);
```

- `timeout`：`null`=默认 10 秒；`TimeSpan.Zero`=立即超时（用于确定性测试）；`Timeout.InfiniteTimeSpan`=不超时。
- 流程：显式语言解析 → 精确 `OcrEngine.TryCreateFromLanguage(new Language(WindowsTag))` 前置校验（失败即 `LanguageUnavailable`，不交给回退逻辑）→ PNG 输入做块结构校验 + `Image.FromStream(validateImageData:true)` 解码校验 → 尺寸不超过 `OcrEngine.MaxImageDimension`（本机 10000）→ `Task.Run(() => OcrService.RecognizePngAsync(png, windowsTag)).WaitAsync(linkedToken)` → 把 `OcrService.LastError` 中以「识别异常」开头的情况区分于合法空图 → 行级归一化。
- 空结果：合法但无文字的图/纯色图 → `Ok=true, ErrorCode=None, IsEmpty=true, Lines=[], RawText="", NormalizedText=""`；翻译编排层对 `IsEmpty` 返回 `Ok=false, ErrorCode=NoText, Error="未识别到可翻译的文字。"` 且不调用翻译委托。
- 失败：空字节/null/随机字节/截断 PNG/缺 IEND → `InvalidImage`；不支持的标签 → `LanguageUnsupported`；缺包/引擎创建失败 → `LanguageUnavailable`；超时 → `Timeout`；调用方取消 → `Canceled`；引擎异常 → `EngineFailure`；截图失败 → `CaptureFailed`。`RecognizeRegionAsync` 先校验语言再截图，语言不可用时不截屏（`CaptureElapsedMs=0`）。
- 原始文本：`RawText` 保留 `OcrService` 返回行的原始空格（Trim 后逐行以 `\n` 连接）；`NormalizedText` 为逐行归一化后丢弃空行并以 `\n` 连接。翻译始终使用 `NormalizedText`。

### 3.5 归一化规则（`OcrTextNormalizer`）

```csharp
bool OcrTextNormalizer.IsCjkJoinChar(char c);
string OcrTextNormalizer.NormalizeLine(string? line);
string OcrTextNormalizer.NormalizeText(string? text);                         // 按 CR/LF 分行，逐行归一化、丢空行、'\n' 连接
string OcrTextNormalizer.NormalizeLines(IEnumerable<string?> lines);
```

- 删除**两侧都可合并**的 CJK 字符之间的水平空白（半角空格、Tab、全角空格 `U+3000`）。
- 可合并字符：平假名 `U+3040–309F`、片假名 `U+30A0–30FF`（含长音 `ー`）、片假名扩展、CJK 统一汉字及扩展 A/兼容区、半角片假名、`々〆〻`、日文/中文全角标点（`、。，．！？：；「」『』（）【】《》〈〉〔〕・…‥〜～`），以及 ASCII 句读 `?!.,:;`（仅当另一侧也是可合并字符时生效）。
- 保留：ASCII 单词间空格、ASCII 字母与标点之间空格、非 CJK 内容、CJK 与 ASCII 字母边界空格（如 `日本語 English 単語` 不被粘连）。

实测样例（来自 `results.txt`）：

| 语言/样本 | RawText（OCR 原始） | NormalizedText（归一化） |
| --- | --- | --- |
| ja `ja_dialog_white.png` | `勇 者 よ 、 目 を 覚 ま せ 。` / `こ は 始 ま り の 村 だ 。` / `宿 屋 で 休 ん で い く か い ?` / `薬 草 を 三 つ 持 っ て い る 。` | `勇者よ、目を覚ませ。` / `こは始まりの村だ。` / `宿屋で休んでいくかい?` / `薬草を三つ持っている。` |
| en `en_dialog.png` | `The quick brown fox jumps over the lazy dog.` 等 3 行 | 与原文逐字一致（空格/标点保留） |
| zh `zh_dialog.png` | `勇 者 ， 你 终 于 醒 了 。` / `这 里 是 起 始 之 村 ， 先 休 息 一 下 吧 。` | `勇者，你终于醒了。` / `这里是起始之村，先休息一下吧。` |
| ja 混排 `mixed_ja_en.png` | 4 行：日文带空格、英文 `WeIcome to the village.` / `Press any key tO continue.` | `勇者よ、目を覚ませ。` / `WeIcome to the village.` / `薬草を三つ持っている。` / `Press any key tO continue.` |
| ja 竖排 `ja_vertical.png` | `勇 者 よ 目 を 覚 ま せ` / `こ こ は 始 ま り の 村 だ`（两列：包围盒 32×330、33×368） | `勇者よ目を覚ませ` / `ここは始まりの村だ`（不改列顺序） |

### 3.6 OCR→归一化→翻译编排

```csharp
// 可注入任意字符串翻译委托（测试/其它翻译实现）
Task<OcrTranslateResult> ScreenOcrService.RecognizeAndTranslateAsync(byte[] png, string lang,
    Func<string, CancellationToken, Task<string>> translate, CancellationToken ct = default);
Task<OcrTranslateResult> ScreenOcrService.RecognizeRegionAndTranslateAsync(PixelRect rect, string lang,
    Func<string, CancellationToken, Task<string>> translate, CancellationToken ct = default);
Task<OcrTranslateResult> ScreenOcrService.TranslateRecognizedAsync(OcrRecognitionResult? recognition,
    Func<string, CancellationToken, Task<string>> translate, CancellationToken ct = default);

// 直接复用 M1 MainViewModel.TranslateClipboardTextAsync（一行接入，推荐生产路径）
Task<OcrTranslateResult> ScreenOcrService.RecognizeAndTranslateAsync(byte[] png, string lang,
    Func<string, CancellationToken, Task<ClipboardTranslateResult>> translate, CancellationToken ct = default);
Task<OcrTranslateResult> ScreenOcrService.RecognizeRegionAndTranslateAsync(PixelRect rect, string lang,
    Func<string, CancellationToken, Task<ClipboardTranslateResult>> translate, CancellationToken ct = default);
Task<OcrTranslateResult> ScreenOcrService.TranslateRecognizedAsync(OcrRecognitionResult? recognition,
    Func<string, CancellationToken, Task<ClipboardTranslateResult>> translate, CancellationToken ct = default);
```

主代理 UI 的推荐调用（**在 UI 线程调用**，不要在外层 `Task.Run` 里直接传 `vm.TranslateClipboardTextAsync`，因为 M1 方法需要在调用线程快照 `Settings/SelectedGame`）：

```csharp
// 1) 用户框选完、隐藏遮罩后（建议等待一帧/50–80ms）：
var r = await ScreenOcrService.RecognizeRegionAndTranslateAsync(physicalRect, selectedOcrLang, vm.TranslateClipboardTextAsync, ct);
if (r.Ok)
{
    ShowResult(sourceEditable: r.NormalizedText, translated: r.TranslatedText, usedLang: r.UsedLanguage,
               cacheHit: r.CacheHit, tokens: r.TotalTokens, ms: r.ElapsedMs);
}
else if (r.ErrorCode == OcrErrorCode.BudgetBlocked)
{
    // 直接展示 r.Error（M1 原有中文提示）；r.NormalizedText/Lines 仍有识别原文可看，禁止绕过预算重试。
}
else
{
    ShowError(r.Error); // 已取消/超时/缺语言包/未识别到文字/翻译失败等均可直接展示
}

// 2) 也可分离两步：后台/任意线程只做识别，然后回到 UI 线程再调真实 VM 翻译（已有识别结果/用户修正后重译均可）：
var rec = await ScreenOcrService.RecognizeRegionAsync(physicalRect, selectedOcrLang, ct);
if (rec.Ok && !rec.IsEmpty)
{
    // UI 展示 rec.NormalizedText（可编辑）。未编辑时可直接复用：
    var tr = await ScreenOcrService.TranslateRecognizedAsync(rec, vm.TranslateClipboardTextAsync, ct);
    // 用户编辑了原文后重译：直接 await vm.TranslateClipboardTextAsync(editedText, ct)（仍是 M1 的缓存/术语/预算管线）。
}
```

编排语义：

1. 先 OCR + 归一化；`NormalizedText` 为空时不调用委托，返回 `NoText`；识别失败/语言不支持原样透传到 `OcrTranslateResult.ErrorCode`，委托调用 0 次。
2. 委托只收到 `NormalizedText`（多行以 `\n` 连接，不含 CJK 插入空格）。字符串委托返回 `null`/空白 → `TranslationFailed`；抛异常 → `TranslationFailed` 并保留 `RawText/NormalizedText/Lines` 供重试；取消（`OperationCanceledException` 且 `ct.IsCancellationRequested`）→ `Canceled` 且保留识别文本。
3. Clipboard 委托（真实 VM）路径：把 `ClipboardTranslateResult` 的 `Text, CacheHit, PromptTokens, CompletionTokens, TotalTokens, ProviderName, IsBudgetBlocked, IsCanceled, Error` 原样带出；`r.IsBudgetBlocked` → `BudgetBlocked`；`r.IsCanceled` → `Canceled`；`r.Ok` 但空白译文 → `TranslationFailed`；委托本身抛异常 → `TranslationFailed`。不复制、不修改任何 provider/术语/缓存/预算逻辑。
4. 取消/超时/错误均为非抛异常结果；调用方传 `CancellationTokenSource.Token`，浮窗关闭时 `Cancel()` 即可。

## 4. 隔离 harness 实测（最新一轮 2026-12-19 20:20:34，80/80）

构建：

```powershell
dotnet build src\GTBox.App\GTBox.App.csproj -c Release --artifacts-path E:\Downloads\DeepSeek\gtbox-audit-20261218\h1-m2\artifacts-app -p:NuGetAudit=false
# => 0 个错误
dotnet build tools\ocr-m2-test\OcrM2Harness.csproj -c Release --artifacts-path E:\Downloads\DeepSeek\gtbox-audit-20261218\h1-m2\artifacts-harness -p:GTBoxBinDir=E:\Downloads\DeepSeek\gtbox-audit-20261218\h1-m2\artifacts-app\bin\GTBox.App\release -p:NuGetAudit=false
# => 0 个错误
```

运行环境：`OCR_M2_ROOT=tools\ocr-m2-test`、`OCR_M2_SAMPLES=...\ocr-spike\samples`（只读复用 7 张合成样本；不设置则 harness 用 `System.Drawing` 在 `work\samples` 重新渲染同布局样本）、隔离 `GTBOX_DATA_DIR=work\data`、Mock OpenAI 仅监听 `127.0.0.1:<随机端口>`。

### 4.1 归一化/语言（断言节选）

- `NormalizeLine("勇 者 よ 、 目 を 覚 ま せ 。")` → `勇者よ、目を覚ませ。`；`"宿 屋 で 休 ん で い く か い ?"` → `宿屋で休んでいくかい?`；中文 `"勇 者 ， 你 终 于 醒 了 。"` → `勇者，你终于醒了。`；`"勇　者\tよ"` → `勇者よ`；`"日本語 English 単語"` 边界空格保留；英文 3 行逐字不变；混排多行去 CJK 空格且保留 ASCII 行原样。
- 真实可用标签 `en-US, ja, zh-Hans-CN`；`ja-JP/ja→ja`、`en/en-US→en-US`、`zh-CN/zh-Hans-CN→zh-Hans-CN`；`zh-TW/fr-FR/空→LanguageUnsupported`；缺失 ja 包→`LanguageUnavailable` 且 `WindowsTag=null`、错误原文写明「不会回退到其它语言」；只装 `zh-Hant-TW` 时 `zh-CN` 仍失败。
- 真实拒绝示例：`ja_dialog_white.png + zh-TW` → `Ok=False Code=LanguageUnsupported IsEmpty=False lines=0 ms=1 error=<<<不支持的语言标签「zh-TW」；仅支持：ja(ja-JP)、en(en-US)、zh-CN(zh-Hans-CN/zh-Hans)。不会猜测或回退到其它语言。>>>`。

### 4.2 真实 OCR 样本（`UsedLanguage`、行数、耗时为本轮实测；处理时间是单进程合成样本，不是正式基准）

| 样本 | 请求语言 | UsedLanguage | 行数 | 耗时 (总/OCR ms) | 结果 |
| --- | --- | --- | --- | --- | --- |
| `ja_dialog_white.png` 780×300 | ja-JP | ja | 4 | 182 / 153（含冷启动） | 原始带空格；归一化后 4 行正确（见 §3.5；`ここは` 被引擎漏读成 `こ は`→`こは`，属 OCR 限制） |
| `en_dialog.png` 780×240 | en-US | en-US | 3 | 24 / 22 | 三行完全正确，空格保留 |
| `zh_dialog.png` 780×220 | zh-CN | zh-Hans-CN | 2 | 69 / 66 | 两行完全正确，原始带空格、归一化后无空格 |
| `mixed_ja_en.png` 780×280 | ja-JP | ja | 4 | 48 / 45 | 日文去空格；英文两行保留空格（ja 引擎把它读成 `WeIcome`/`tO`，不自动纠正） |
| `ja_vertical.png` 380×400 | ja-JP | ja | 2 | 16 / 14 | 返回两列纵向行（包围盒 32×330、33×368），原文去空格；按引擎给定列顺序，不做重排 |
| `ja_small.png` 780×150 | ja-JP | ja | 2 | 20 总（预算路径记录：OCR 17、翻译 1） | 归一化 `小さい文字は読めるでしようか。\n宿屋で休んでいくかい?`（小字引擎把 `でしょうか` 读成 `でしようか`，属 OCR 限制） |

错误/边界断言全部通过：

- 纯白 640×200 PNG → `Ok=True Code=None IsEmpty=True lines=0 raw="" norm=""`，耗时 5ms（OCR 3ms）。
- 随机字节 → `InvalidImage`，原文：`图片数据无效或已损坏，无法解码为 PNG：ArgumentException：Parameter is not valid.`。
- 截掉 IDAT 后半段的 PNG（前 180 字节）→ 修复后 `InvalidImage`：`图片数据无效或已损坏，无法解码为 PNG：PNG 数据不完整（IDAT 块被截断）。`；不再出现旧行为的 `Ok=True IsEmpty=True`。
- 空字节数组 → `InvalidImage`（`OCR 输入为空：没有可识别的 PNG 图片。`）；`null` PNG → `InvalidImage`（不抛异常）。
- `timeout=TimeSpan.Zero` → `Timeout`（`OCR 识别超时（超时时间为 0）。`），保留 `UsedLanguage=ja`、无文本。
- 预取消令牌 → `Canceled`/`IsCanceled=true`（`已取消 OCR 识别。`），无文本/无行。

### 4.3 真实区域截图→OCR（GDI `CopyFromScreen`）

- 本机为可交互桌面、DPI 缩放 1.00。harness 在当前 STA/Dispatcher 线程短暂显示本进程无边框 Topmost WPF 窗口（920×420 DIP，`PointToScreen` 得到物理像素矩形 `(160,120,920,420)`，窗口含上行 `REGION OCR 2468`、下行 `OUTSIDE OMEGA 9753`）。
- `CaptureScreenRegionAsync(full)`：`Ok=True`，`bytes=15317`，PNG 魔数 `89 50 4E 47`，`Region=请求区域`，耗时 26ms（本轮）。
- 整窗 → `RecognizeRegionAsync(full, "en-US")`：`Ok=True`、`UsedLanguage=en-US`、`lines=2`、总 53ms（截图 27ms + OCR 20ms）；归一化 `REGION OCR 2468\nOUTSIDE OMEGA 9753`（英文空格保留，两行包围盒 `(47,38,407,35)`、`(46,245,457,30)`）。
- 仅截上半区 `topRegion=(168,128,904,198)`（`ImageWidth×Height=904×198`）→ OCR：`Ok=True lines=1`、总 30ms（截图 17ms + OCR 9ms）；输出仅 `REGION OCR 2468`，**不含** `OUTSIDE/OMEGA/9753`，证明只识别选区内的像素。
- 上半区 → `RecognizeRegionAndTranslateAsync(topRegion, "en-US", 字符串委托)`：`Ok=True`，委托收到 `REGION OCR 2468`，返回 `EN_MOCK[REGION OCR 2468]`，`OcrElapsedMs≥0`、`CaptureElapsedMs≥0`。
- `PixelRect.FromDip(10,20,100,50, 1.25,1.5)` == `(12,30,126,75)`；非法宽 0、宽 10001（超过 10000）、预取消截图分别返回 `InvalidArgument` / `InvalidArgument`（`截图区域过大`） / `Canceled`，均带明确中文 Error；`RecognizeRegionAsync(topRegion,"zh-TW")` 直接 `LanguageUnsupported`、`CaptureElapsedMs=0`（未截屏）。
- 测试窗口已 `Close()`；截图只写入 harness `work/capture_full_window.png` 作证据，生产服务不落盘。

### 4.4 翻译编排（注入字符串委托，mock 断言）

- `RecognizeAndTranslateAsync(jaPng, "ja-JP", async (text, token) => "MOCK["+text+"]")`：委托调用恰好 1 次，收到 `seen == recJa.NormalizedText == JaExpected`；`Ok=True`、`TranslatedText == MOCK[归一化全文]`、`RawText == recJa.RawText`、`Lines` 透传。
- 空图：`Ok=False ErrorCode=NoText Error=未识别到可翻译的文字。`，翻译委托调用 0 次；坏图透传 `InvalidImage`、委托 0 次；`zh-TW` 透传 `LanguageUnsupported`、委托 0 次。
- 委托抛 `InvalidOperationException("boom-from-translator")` → `TranslationFailed`、Error 含异常信息、委托 1 次、保留归一化/原始文本、`TranslatedText=""`；返回空白 → `TranslationFailed`（含『没有返回可用译文』）。
- 委托内部取消并抛 `OperationCanceledException` → `Canceled`/`IsCanceled=true`/`Error=已取消翻译。`，委托 1 次、保留识别文本；预取消 → `Canceled`、委托 0 次；委托 `null` → `InvalidArgument`（`翻译委托为空。`）。
- `TranslateRecognizedAsync(recZh, "ZH_MOCK["+text+"]")` → 传入 `ZhExpected`、结果正确并透传 Raw/Lines/UsedLanguage；`recognition=null` → `InvalidArgument`（`识别结果为空。`）；空识别结果 → `NoText`、不调用委托。

### 4.5 真实 `MainViewModel.TranslateClipboardTextAsync`（一行接入；真实 Core + 隔离目录 + 回环 Mock）

配置：`GTBOX_DATA_DIR=tools\ocr-m2-test\work\data`（`AppPaths.DataDir` 实测位于 work 下，warning=none）；`Settings.ProviderId=openai`、`BaseUrl=http://127.0.0.1:49861/v1`（本轮随机端口）、占位 Key `sk-local-mock-not-secret`、模型 `mock-local-translator`、`SourceLang=ja`、`TargetLang=zh-CN`、`UseGlossary=true, GlossaryEnforce=false, ProtectControlCodes=true, CacheEnabled=true, UsageBudgetTokens=1,000,000`；隔离 glossary 写入 `勇者→勇士`、`薬草→药草`；`Mock` 对收到的受保护文本回显 `〔模拟译文〕`+原文（保留 `⟦…⟧` 占位符）。`vm.LocalServerRunning=false`（单条翻译管线，不启动监听端口）。

1. **首轮** `var real1 = await ScreenOcrService.RecognizeAndTranslateAsync(jaPng, "ja-JP", vm.TranslateClipboardTextAsync);`（方法组直接传参，编译期即证明 `ClipboardTranslateResult` 重载可用）：
   - `Ok=True, Error="", UsedLanguage=ja, RawText=recJa.RawText, NormalizedText=JaExpected`；耗时本轮总 262ms（OCR 29ms、翻译 226ms，含首次 Core 初始化）。
   - Mock 请求数 `0→1`；`PromptTokens=30, CompletionTokens=12, TotalTokens=42`；`CacheHit=false`；`UsageLedger.CumulativeTokens` `0→42`；`ProviderName=OpenAI 兼容接口（推荐）`。
   - Mock 实际收到的受保护文本含 `⟦…⟧` 占位符且不含原始 `勇者`；最终 `TranslatedText`：
     ```
     〔模拟译文〕勇士よ、目を覚ませ。
     こは始まりの村だ。
     宿屋で休んでいくかい?
     药草を三つ持っている。
     ```
     即占位符已还原并强制术语 `勇士/药草`、无残留 `⟦`；OCR 漏字 `こは` 未伪造修正。
2. **二次相同 OCR**：`Ok=True, CacheHit=True, tokens=0/0/0, TranslatedText` 与首轮一致；Mock 请求数保持 1、usage 保持 42（未重复入账）；`AppPaths.CacheFile` 位于隔离 work 下且 `vm.Cache.Count≥1`。
3. **预算熔断**：将 `vm.Settings.UsageBudgetTokens=UsageLedger.CumulativeTokens(vm.Settings)`（42/42），换新文本 `ja_small.png` 调同一方法组：`Ok=False, ErrorCode=BudgetBlocked, IsBudgetBlocked=True, Error="累计 token 已达到预算上限（42 / 42），已阻止本机翻译服务继续请求。请到「设置」页提高预算上限或清零累计。"`，`TranslatedText=""`、`CacheHit=False`、tokens 0/0/0；Mock 请求数保持 1、usage 保持 42；`NormalizedText`、`Lines`、`UsedLanguage=ja`、`Recognition` 均保留（OCR 仍成功，供界面展示原文）。测试后恢复预算备份。
4. **接真实 VM 的空图**：`RecognizeAndTranslateAsync(blankPng, "en-US", vm.TranslateClipboardTextAsync)` → `Ok=False, ErrorCode=NoText`，Mock 请求数不增，无计费。

## 5. 主代理 UI 接线建议（未改 Shell/XAML/VM）

1. **热键触发与语言选择**：全局热键（如 M1 的 Ctrl+Alt+Shift+F9 或另设）触发取词浮层；语言下拉只展示/允许 `ja-JP / en-US / zh-CN`（或本机实际 `AvailableWindowsLanguages()` 与显式映射的交集），默认取当前 `Settings.SourceLang` 的显式映射；若 `ResolveLanguage(lang).Ok==false`，直接显示 `resolution.Error` 并引导安装语言包/选择其它语言，**不要自动改用其它引擎**。保存用户上次选择。
2. **注意翻译方向与 OCR 语言解耦**：M1 VM 使用 `vm.Settings.SourceLang/TargetLang` 决定翻译方向；新 OCR 后端不修改设置。若用户把 OCR 语言选为 `en-US` 但 `Settings.SourceLang` 仍是 `ja`，翻译仍按 `ja→目标`。UI 应在用户选择 OCR 语言时同步合适的 `vm.Settings.SourceLang`（或明确提示/禁用不匹配项），避免英文 OCR 文本按日文方向送译；`TargetLang` 仍由现有设置控制。
3. **框选遮罩**：在 `GetVirtualScreenBounds()` 对应的虚拟桌面铺 Topmost 透明/半透明全屏无边框窗口（多屏用统一虚拟桌面坐标；WPF 可按每屏分别铺窗，记录每屏物理偏移）；鼠标拖拽得到选区 DIP；换算物理像素推荐：
   - 对当前遮罩窗口：`var dpi = VisualTreeHelper.GetDpi(overlay);`
     `var p0 = overlay.PointToScreen(new Point(selDip.X, selDip.Y)); var p1 = overlay.PointToScreen(new Point(selDip.Right, selDip.Bottom));`
     得到 `PixelRect((int)Math.Floor(p0.X), (int)Math.Floor(p0.Y), (int)Math.Ceiling(p1.X)-floor0.X, ...)`；或 `PixelRect.FromDip(left, top, width, height, dpi.DpiScaleX, dpi.DpiScaleY)`（本机实测窗口 `PointToScreen` 与 DIP 1:1；混合 DPI 多屏未实机验证）。
   - 只接受宽高 ≥ 约 8px 的选区；小选区放大字号/提示重选可改善 OCR。
4. **隐藏遮罩再截图**：GDI 截的是屏幕像素，若遮罩/选中框仍显示会被截进图里。建议在鼠标抬起后 `IsVisible=false` 或降低透明度，等待一帧 + 约 50–80ms（`await Task.Delay(60)` / Dispatcher 后台优先级），再 `var r = await ScreenOcrService.RecognizeRegionAndTranslateAsync(physicalRect, lang, vm.TranslateClipboardTextAsync, ct);`。若希望“先冻结画面再框选”，可提前 `CaptureVirtualScreenAsync()`，在内存中裁剪并 `RecognizePngAsync(croppedPng, lang, ct)` 再 `TranslateRecognizedAsync(rec, vm.TranslateClipboardTextAsync, ct)`（本后端未提供裁剪方法，用 WPF `CroppedBitmap`/System.Drawing 实现即可；此路径未在 harness 实测）。
5. **悬浮结果卡**：加载态显示“正在识别…”；禁用重复触发或用递增 `CancellationTokenSource` 取消上一轮；显示 `r.TranslatedText`、可编辑 `r.NormalizedText`（标注“OCR 可能有误，可修正后重译”）、`UsedLanguage`（实际引擎标签）、可选 `CacheHit/TotalTokens/耗时`。文案/按钮：复制译文、关闭、重新翻译（编辑后直接 `await vm.TranslateClipboardTextAsync(editedText, ct)`；未编辑重试可直接再调编排）。`Result` 失败时：`BudgetBlocked` 展示 `r.Error` 并引导到设置页预算（保留原文展示、不要自动重试）；`Timeout/Canceled/LanguageUnavailable/NoText/TranslationFailed/CaptureFailed` 直接展示中文 `r.Error`；`InvalidImage` 几乎只会来自内部/测试，可提示重试。保留缓存、术语、控制码、usage 统计展示均来自真实 VM 返回值。
6. **线程/生命周期**：从 UI 线程 `await` 编排方法（不要 `Task.Run` 包装含 VM 委托的调用）；识别与截图内部已后台执行。浮窗 `Closed`/新框选时取消当前 CTS。截图与 OCR 原文/译文仅在内存与已有翻译缓存（共享 `TranslationCache`，与 M1 一致）中流动；不要把 PNG 写入日志或磁盘；若担心隐私，UI 可提供“不保存截图/原文”的明确说明，并只在用户主动触发时截屏。
7. **可选当前窗口/多屏**：现有 `OcrService.CaptureWindow(hwnd)`/`FindGameWindow` 可继续用于窗口取词，把其 PNG 直接交给 `ScreenOcrService.RecognizePngAsync(png, lang)` 或 `RecognizeAndTranslateAsync(png, lang, vm.TranslateClipboardTextAsync, ct)` 即可复用本后端；窗口抓取遇到 D3D 黑屏时再退回区域选屏。多屏区域坐标须为 Windows 虚拟桌面物理像素（可为负），本服务已支持负坐标并按虚拟桌面裁剪。

## 6. 限制与未验证

- **OCR 准确率**：`Windows.Media.Ocr` 无置信度输出；日文合成样本实测存在漏字/误读（`ここは`→`こは`、`でしょうか`→`でしようか`、英文 `Welcome` 被 ja 引擎读成 `WeIcome`），本后端只做确定性空格归一化，不纠正字符；必须允许用户编辑原文后重译并标注“OCR 可能有误”。真实游戏实拍、深色/高对比干扰、描边字体、全屏独占/DRM/覆盖层、最小字号等未测。
- **竖排**：仅“尽力而为”：引擎将合成竖排样本按列返回为 2 行并保留纵横坐标；本服务不改列顺序、不做真正的竖排逐列重排/右到左排序/标点位置修正，竖排多列阅读顺序可能不符合预期。
- **坏图校验**：PNG 做块结构 + GDI 解码校验；非 PNG 签名交 GDI 解码判定（实现可解 JPEG，JPEG 截断未专门测试）；`ImageTooLarge` 代码存在（`OcrEngine.MaxImageDimension`，本机 10000）但未生成超大图片实测；40M 像素截图上限仅验证了宽 10001 的拒绝路径。
- **超时/取消**：已验证 `TimeSpan.Zero` 立即超时与预取消；“正在识别中”外部取消/正数超时触发路径代码用 `WaitAsync(linkedToken)`，未注入真正卡死的 WinRT 引擎做长时测试。超时/取消后底层 `OcrService.RecognizePngAsync` 的 WinRT 调用无法强制中止，后台可能稍后自行收尾；调用方已立即得到 `Timeout/Canceled` 结果，界面可继续响应。
- **DPI/多屏**：本机实测 DPI 缩放 1.00、主屏 `PointToScreen` 与物理像素一致；`PixelRect.FromDip` 纯函数验证了 1.25/1.5 取整；混合 DPI 多显示器、负坐标显示器、125%/150% 实机、旋转屏、全屏截图与跨屏区域未在本轮实机验证（代码按虚拟桌面物理像素与 PerMonitorV2 设计，属尽力支持）。
- **翻译**：只测了真实 M1 VM + 真实 Core + 本地回环 Mock。未接真实模型/外网/真实 Key，未测英文/中文经 VM 的翻译方向（当前 `SourceLang=ja`），未测真实字幕长度/多行长译文的显示截断；Mock 中的 `〔模拟译文〕` 不是翻译质量证据。预算测试使用隔离目录，未触碰用户真实 usage/设置/术语/缓存。
- **平台**：`Windows.Media.Ocr`、`System.Drawing.CopyFromScreen`、Win32 `GetSystemMetrics` 仅 Windows 10/11；无交互桌面/锁屏/服务会话下 `CaptureFailed` 会被如实返回（本轮桌面可用，实测截图成功）。非 Windows target 不适用。
- **未改/未做**：未改现有 CLI `ocr --image/--game`、`SelfTest.Ocr`、Shell/XAML/MainViewModel/SelfTest；未新增热键/遮罩/浮窗 UI（属主代理接线）；未新增 crop API；未 commit/push/Release/签名。

## 7. 复现

见 [`tools/ocr-m2-test/README.md`](../../tools/ocr-m2-test/README.md)（隔离构建 `--artifacts-path`、设置 `OCR_M2_ROOT/OCR_M2_SAMPLES`、运行 exe 与退出码说明）。最新原始日志：[`tools/ocr-m2-test/results.txt`](../../tools/ocr-m2-test/results.txt)；结构化结果：`tools/ocr-m2-test/work/summary.json`（含 80 条 checks 与全部 OCR/翻译记录的 raw/normalized/translated/error/坐标/tokens）。
