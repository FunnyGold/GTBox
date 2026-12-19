# tools/ocr-m2-test — H1-M2 OCR 取词后端隔离 harness

独立 .NET 10 控制台 harness（隔离 `work/`、隔离 `GTBOX_DATA_DIR`），验证生产新增的
`src/GTBox.App/Ocr/ScreenOcrService.cs`、`OcrTextNormalizer.cs`、`ScreenOcrModels.cs`。
实测原始输出见 [`results.txt`](results.txt)，逐条结构化结果见 `work/summary.json`（构建/运行产物，`work/` 已 gitignore）。

## 覆盖内容（共 80 条断言，最新运行 80/80 通过）

| 区块 | 内容 |
| --- | --- |
| A 归一化 | 日文假名/汉字/全角标点间空格删除；ASCII 单词间空格与标点保留；中英混排；全角空格/制表符；空文本。 |
| B 显式语言 | `ja-JP/ja → ja`、`en/en-US → en-US`、`zh-CN/zh-Hans-CN → zh-Hans-CN`；`zh-TW/fr-FR/空` 拒绝；缺失 ja、只装 zh-Hant 时拒绝，绝不回退；真实机器已装 `en-US, ja, zh-Hans-CN`。 |
| C 真实 OCR | 合成图：日文白底（原样带空格→归一化）、英文（空格完全保留）、中文、日英混排、竖排尽力；空图 Ok+IsEmpty；坏图/截断 PNG/空字节/null→InvalidImage；`TimeSpan.Zero` 超时→Timeout；预取消→Canceled。 |
| D 翻译编排 | 注入 `Func<string,CancellationToken,Task<string>>`：确认委托收到的是归一化全文、空图/坏图/语言不支持不调用委托、委托异常/空译文/取消/预取消/空委托的错误映射；`TranslateRecognizedAsync` 复用已有识别结果。 |
| E 真实区域截图 | `PixelRect.FromDip` 取整；GDI `CopyFromScreen` 截取本进程短暂显示的无边框窗口（920×420）→ PNG→OCR；只截上半区时仅识别 `REGION OCR 2468`，不出现下半区的 `OUTSIDE OMEGA 9753`；区域→OCR→归一化→翻译一行编排；非法/过大/取消矩形错误。 |
| F 真实 M1 VM/Core | 把 `vm.TranslateClipboardTextAsync` 方法组直接传给 `ScreenOcrService.RecognizeAndTranslateAsync`：走真实 `MainViewModel→LocalTranslationServer→Glossary/Cache/UsageLedger`，provider 是仅监听 `127.0.0.1:0` 的 Mock OpenAI 兼容端点。验证首轮 30/12/42 tokens、术语占位保护/还原（`勇士`/`药草`）、二次 OCR 命中共享缓存（0 请求、0 tokens）、预算用尽时 `BudgetBlocked`（无外呼/无计费，识别原文保留）、空图不触发 provider。 |

> 所有样本均为 `System.Drawing` 合成图（与 `tools/ocr-spike` 的 `render` 相同文本/字体布局，非游戏实拍）；Mock 译文是规则生成的模拟文本，不代表真实翻译质量或日文 OCR 准确率。harness 不联网、不读取真实 API Key、不读写真实 `%LOCALAPPDATA%\GTBox`。

## 构建（不向生产目录写 bin/obj）

```powershell
$repo  = 'E:\Downloads\DeepSeek\GTBox'
$audit = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\h1-m2'

# 1) 隔离构建真实 App（含新增 Ocr 文件；不改版本号、不碰工作树已有 bin/obj）
dotnet build "$repo\src\GTBox.App\GTBox.App.csproj" -c Release `
  --artifacts-path "$audit\artifacts-app" -p:NuGetAudit=false

# 2) 构建 harness，引用上一步隔离产物（Microsoft.Windows.SDK.NET.dll / WinRT.Runtime.dll 也从此目录复制）
$app = "$audit\artifacts-app\bin\GTBox.App\release"
dotnet build "$repo\tools\ocr-m2-test\OcrM2Harness.csproj" -c Release `
  --artifacts-path "$audit\artifacts-harness" -p:GTBoxBinDir="$app" -p:NuGetAudit=false
```

`OcrM2Harness.csproj` 默认 `GTBoxBinDir` 指向 `src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0`（与现有 clipboard harness 约定一致）；正式复现请按上面显式传 `-p:GTBoxBinDir` 指向已含 `ScreenOcrService` 的新构建产物。

## 运行

```powershell
$env:OCR_M2_ROOT = "$repo\tools\ocr-m2-test"
# 可选：复用已有 spike 合成样本目录（只读）；不设置时 harness 在 work\samples 自行用 System.Drawing 渲染完全相同的样本
$env:OCR_M2_SAMPLES = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\ocr-spike\samples'
$env:OCR_M2_WORK = "$repo\tools\ocr-m2-test\work"   # 可选；默认就是这里
& "$audit\artifacts-harness\bin\OcrM2Harness\release\OcrM2Harness.exe"
```

退出码：`0`=全部断言通过；`1`=有断言失败；`3`=环境/启动异常。结果同时写入 `tools\ocr-m2-test\results.txt`（仓库内保留）与 `%OCR_M2_WORK%\results.txt`、`summary.json`。

## 安全边界

- 只读屏幕：`E` 区段短暂显示一个属于本进程的 `Topmost` 无边框 WPF 测试窗口并截取它，结束后 `Close()`；若当前会话无交互桌面导致 GDI 截屏失败，会打印 `CaptureFailed` 原始错误并把截图相关断言记为 `[SKIP]`，合成 PNG 的识别/翻译路径仍完整执行。
- 所有翻译测试使用 `GTBOX_DATA_DIR=<work>\data` + `AppPaths.Initialize()` 强制隔离；provider 只指向回环 Mock 与占位 Key `sk-local-mock-not-secret`。
- 构建产物在 `E:\Downloads\DeepSeek\gtbox-audit-20261218\h1-m2\artifacts-*`；仓库内不提交二进制。
