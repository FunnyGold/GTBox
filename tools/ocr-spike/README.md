# tools/ocr-spike — H1 屏幕 OCR / 剪贴板取词技术验证 Spike

独立 .NET 10 控制台原型，只用于验证，不是生产实现；不引用 `GTBox.App`，不修改生产源码。
证据与完整实测见 [`docs/evidence/p0-h1-ocr-spike.md`](../../docs/evidence/p0-h1-ocr-spike.md)。

## 它验证什么

| 命令 | 内容 |
| --- | --- |
| `langs [out.txt]` | 枚举 `OcrEngine.AvailableRecognizerLanguages`、各语言标签 `TryCreateFromLanguage`、复刻生产 `OcrService.CreateEngine` 的回退选择、反射列出 `OcrResult/OcrLine/OcrWord` 属性（无置信度）。 |
| `render <outDir>` | 用 `System.Drawing` 画 7 张合成样本：日文白/深底、小字、竖排两列、英文、中文、日英混合。不是游戏实拍。 |
| `ocr <image> [--lang ja-JP] [--prod] [--json]` | 单图识别，输出原始 `result.Text`、行/词文本与 `BoundingRect` 坐标、耗时；`--prod` 复刻生产候选/回退顺序。 |
| `measure <sampleDir>` | `ja-JP`/`en-US`/`zh-Hans-CN` 三引擎 × 7 样本：冷启动耗时、3 次热耗时、中位数、完整行/词/坐标，写 `ocr-measure.json`。 |
| `flow <image> <lang> <workDir>` | OCR → 日文 CJK 间去空格归一化 → **真实 GTBox.Core** `LocalTranslationServer`（隔离数据目录）→ 本地 loopback Mock OpenAI 兼容端点。验证术语占位保护/还原/强制、缓存、真实 usage 入账、预算熔断。Mock 译文是规则生成的模拟文本，不是真实翻译。 |
| `hotkey` | `RegisterHotKey(NULL, ... Ctrl+Alt+Shift+F9)` + 重复注册冲突（1409）+ `keybd_event` 真实按键注入 + `WM_HOTKEY` 消息泵 + 注销/重注册；全程约 1 秒内自动释放。 |
| `clipboard` | 只读 `ContainsText/GetText`；仅当剪贴板全是纯文本类格式时备份→写入标记→`AddClipboardFormatListener` 等 `WM_CLIPBOARDUPDATE`→读回→恢复并校验。打印长度/哈希，不打印原剪贴板内容。 |
| `capture <outDir>` | 自己进程的无边框、`WS_EX_NOACTIVATE` 卡片（820×300，位于主屏中央，约 0.4 秒）→ `PrintWindow(PW_RENDERFULLCONTENT=2)` 与 `Graphics.CopyFromScreen` → 保存 PNG → OCR。 |

## 构建（不向生产目录写构建产物）

```powershell
$audit = 'E:\Downloads\DeepSeek\gtbox-audit-20261218\ocr-spike'
$repo  = 'E:\Downloads\DeepSeek\GTBox'
dotnet build "$repo\src\GTBox.Core\GTBox.Core.csproj" -c Release --artifacts-path "$audit\artifacts-core" -p:NuGetAudit=false
dotnet build "$repo\tools\ocr-spike\OcrSpike.csproj" -c Release --artifacts-path "$audit\artifacts-spike" `
  -p:GTBoxCoreDll="$audit\artifacts-core\bin\GTBox.Core\release\GTBox.Core.dll" -p:NuGetAudit=false
$exe = "$audit\artifacts-spike\bin\OcrSpike\release\OcrSpike.exe"
& $exe langs "$audit\logs\langs.txt"
& $exe render "$audit\samples"
& $exe measure "$audit\samples"
& $exe flow "$audit\samples\ja_dialog_white.png" ja-JP "$audit\flow"
& $exe hotkey
& $exe clipboard
& $exe capture "$audit\capture"
```

未显式传 `-p:GTBoxCoreDll` 时 csproj 使用工作副本已有 Release `GTBox.Core.dll`（仅供本地试验；正式复现请按上面从 HEAD 构建到审计目录）。

## 安全边界

- 只读生产源码；构建产物、日志、样本全部在 `E:\Downloads\DeepSeek\gtbox-audit-20261218\ocr-spike`。
- `flow` 第一步 `AppPaths.Initialize(<workDir>\gtbox-data)`，强制隔离 `glossary.json` / `translation-cache.json` / `settings.json` / 日志；不访问真实 `%LOCALAPPDATA%\GTBox` 或游戏目录。
- 不读取真实 API Key、不发起外网请求；Mock 使用占位 Key `sk-local-mock-not-secret`。
- 热键/剪贴板/截图测试均有短暂桌面副作用，已在实测后恢复/注销/关闭（见报告）。
