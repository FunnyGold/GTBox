# F-07 补测：回退场景 tokens 状态行格式化（真实 Release 程序集反射调用）

- 结论：**PASS**（F07 子项 13/13 PASS，failed=0）
- 补测时间：2026-12-20 15:31（Asia/Shanghai）
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，基线 `1c9ef46`（GTBox 1.87.11）
- 测试性质：Release 进程内控制台 harness（STA 线程），反射加载真实 `GTBox.dll`（`GTBox.App assembly=...\bin\Release\net10.0-windows10.0.19041.0\GTBox.dll ver=1.87.11.0`）中的私有静态格式化方法；**不启动 GUI、不联网、不发起真实翻译/回退请求、不修改产品源码**
- 原始输出：
  - `tools/quality-fixes-test/f25-large/f07-output.txt`（SHA-256 `509a3e64085dd838a355be950c52f7123f6d6080e14272511d017c304d3f6b`）
  - `tools/quality-fixes-test/f25-large/results.txt`（全量 43 项输出中的 B 段）
- Harness 源码：`tools/quality-fixes-test/f25-large/Program.cs`（`RunF07`，第 206 行起）

## 反射到的真实签名

```text
type=GTBox.App.Views.ConstructivistShellWindow assembly=GTBox ver=1.87.11.0
FormatTokenPart signature: private static String FormatTokenPart(Int64 totalTokens, Int64 billedTotal, Int32 billedRequests, Int32 attempts, Boolean fallbackUsed, Boolean cacheHit)
FormatOcrTranslationInfo: private static String FormatOcrTranslationInfo(OcrTranslateResult r, String lang)
```

与源码 `src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs:398-404` 完全一致：

```csharp
private static string FormatTokenPart(long totalTokens, long billedTotal, int billedRequests, int attempts, bool fallbackUsed, bool cacheHit)
{
    if (cacheHit) return "缓存命中（0 token）";
    var tokens = billedTotal > 0 ? billedTotal : totalTokens;
    var hadRetry = fallbackUsed || attempts > 1 || billedRequests > 1;
    return hadRetry ? $"共 {tokens} tokens（含回退尝试）" : $"{tokens} tokens";
}
```

## 用例与实际输出（`FormatTokenPart` 直接调用）

构造真实的 `ClipboardTranslateResult`，按 `(TotalTokens, BilledTotalTokens, BilledRequests, Attempts, FallbackUsed, CacheHit)` 传入：

| 编号 | 场景 / 输入 | 期望 | 实际输出 | 结果 |
|---|---|---|---|---|
| F07-01 | 普通单引擎：total=60、billed=60（50+10）、billedRequests=1、attempts=1、fallback=false、cache=false | `60 tokens` | `60 tokens` | PASS |
| F07-02 | 回退成功：total=60、billed=60、billedRequests=2、attempts=2、fallback=true | `共 60 tokens（含回退尝试）` | `共 60 tokens（含回退尝试）` | PASS |
| F07-03 | 回退成功但旧 `TotalTokens=0`（仅末次成功尝试字段）、billed=60、billedRequests=1、attempts=2、fallback=true | `共 60 tokens（含回退尝试）`（不得显示 0） | `共 60 tokens（含回退尝试）` | PASS |
| F07-04 | 仅 `billedRequests=2`（fallback=false、attempts=1） | `共 60 tokens（含回退尝试）` | `共 60 tokens（含回退尝试）` | PASS |
| F07-05 | 仅 `attempts=2`（fallback=false、billedRequests=1） | `共 60 tokens（含回退尝试）` | `共 60 tokens（含回退尝试）` | PASS |
| F07-06 | 缓存命中：cache=true、total=0、billed=0、billedRequests=0、attempts=1、fallback=false | `缓存命中（0 token）` | `缓存命中（0 token）` | PASS |
| F07-07 | 缓存命中且残留 total=999、billed=120、requests=2、attempts=2、fallback=true（缓存分支应优先） | `缓存命中（0 token）` | `缓存命中（0 token）` | PASS |
| F07-08 | 旧结果无 billed 字段：total=60、billed=0、requests=0、attempts=1、fallback=false | `60 tokens` | `60 tokens` | PASS |
| F07-09 | 旧结果无 billed 但有回退标志：total=60、billed=0、requests=0、attempts=2、fallback=true | `共 60 tokens（含回退尝试）` | `共 60 tokens（含回退尝试）` | PASS |

## OCR 状态行（`FormatOcrTranslationInfo` 反射调用）

`src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs:388-395` 的 OCR 状态行拼接 `FormatTokenPart(...)`，用真实 `OcrTranslateResult` 核对：

| 编号 | 输入要点 | 实际输出 | 结果 |
|---|---|---|---|
| F07-10 | 普通单引擎：total=60、billed=60、requests=1、attempts=1、fallback=false | `完成 · OCR ja-JP · 截图 12ms · 识别 34ms · 翻译 56ms · 主引擎 · 60 tokens` | PASS |
| F07-11 | 回退成功：provider=主引擎、actual=备用引擎、fallback=true、attempts=2、fallbackAttempts=1、requests=2、total=0、billed=60 | `完成 · OCR ja-JP · 截图 12ms · 识别 34ms · 翻译 56ms · 备用引擎 · 共 60 tokens（含回退尝试）` | PASS |
| F07-12 | 缓存命中：cache=true、total=0、billed=0、requests=0、attempts=1 | `完成 · OCR ja-JP · 截图 12ms · 识别 34ms · 翻译 56ms · 主引擎 · 缓存命中（0 token）` | PASS |

## 对应产品调用点（只读核对，未修改）

- `src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs:325`：剪贴板浮窗结果行使用 `FormatTokenPart(result.TotalTokens, result.BilledTotalTokens, result.BilledRequests, result.Attempts, result.FallbackUsed, result.CacheHit)`。
- `src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs:597`：另一处结果展示同样使用 `FormatTokenPart`。
- `src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs:393`：OCR 状态行末尾拼接 `FormatTokenPart`。

## 范围与限制

- 本项通过反射直接调用 Release `GTBox.dll` 中的真实私有静态格式化方法，覆盖了普通/回退（含旧 `TotalTokens=0`）/缓存/旧结果兼容等分支及 OCR 状态行拼接；**未**启动真实 WPF 窗口做像素/控件文本抓取，也**未**调用真实线上引擎触发回退或计费（不联网、不碰 Key）。
- 因此本证据证明的是“UI 状态行/token 文本格式化函数在 1.87.11 Release 程序集中的行为”，不包含真实网络回退链路或 WPF 绑定刷新时序；后者由其它真实 UI/E2E 证据覆盖。

**F-07 判定：PASS（13/13）。**
