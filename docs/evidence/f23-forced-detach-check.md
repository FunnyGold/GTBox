# F-23 补测：关闭时占用翻译闸门触发 2000ms 强制超时 detach 分支

- 结论：**PASS**（F23 子项 12/12 PASS，failed=0）
- 补测时间：2026-12-20 15:31（Asia/Shanghai）
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，基线 `1c9ef46`（GTBox 1.87.11，Release `GTBox.dll` ver=1.87.11.0）
- 测试性质：Release 进程内控制台 harness，STA 线程、无消息循环/无 WPF 窗口；反射获取 `MainViewModel._clipboardTranslateGate` 后占用并调用真实 `MainViewModel.OnClosing()`。**不启动 GTBox GUI、不重建 Debug、不联网、不改产品源码**
- 原始输出：
  - `tools/quality-fixes-test/f25-large/f23-output.txt`（SHA-256 `1d6b51a9aa9153b5a86ac9d2f08b4c363c10a0a311d417a1f0c922a7cef55da3`）
  - `tools/quality-fixes-test/f25-large/results.txt`（全量 43 项输出中的 C 段）
- Harness 源码：`tools/quality-fixes-test/f25-large/Program.cs`（`RunF23`，第 368 行起）

## 被测实现（只读核对，未修改）

`src/GTBox.App/MainViewModel.cs:4100-4118`：

```csharp
public event Action? ClipboardOperationShutdownRequested;

public void OnClosing()
{
    _timer.Stop();
    _settingsSaveTimer?.Stop();
    try { ClipboardOperationShutdownRequested?.Invoke(); }
    catch (Exception ex) { Log.Warn("关闭前取消剪贴板/OCR 操作异常：" + ex.Message); }
    try
    {
        if (_clipboardTranslateGate.Wait(2000))
            _clipboardTranslateGate.Release();
        else
            Log.Warn("关闭前等待剪贴板/OCR 翻译结束超时（2000ms），已安全 detach：后续结果不再写入窗口或 UI。");
    }
    catch (Exception ex) { Log.Warn("关闭前等待剪贴板/OCR 翻译异常：" + ex.Message); }
    // ...随后有界等待暂停落盘任务、取消项目加载等清理
}
```

- `_clipboardTranslateGate` 定义：`src/GTBox.App/MainViewModel.Clipboard.cs:63`（`private readonly SemaphoreSlim _clipboardTranslateGate = new(1, 1);`）。
- Shell 侧订阅与取消：`src/GTBox.App/Views/ConstructivistShellWindow.Clipboard.cs:95-96` 订阅 `ClipboardOperationShutdownRequested`；`153-157` 的 `OnClipboardShutdownRequested` 置 `_clipboardShuttingDown=true` 并 `CancelClipboardOperation()`。本次 harness 未实例化 Shell/窗口，未端到端验证该 UI 路径（见“限制”）。

## 场景 1：测试线程占用 gate 且不释放 → 强制超时 detach

harness 反射得到 `SemaphoreSlim _clipboardTranslateGate`（F23-00 PASS），新建 `MainViewModel(new HarnessUi())`，确认 `CurrentCount==1`（F23-01 PASS），测试线程 `gate.Wait(0)` 成功占用（`acquired=True CurrentCount=0`，F23-02 PASS）；订阅 `ClipboardOperationShutdownRequested` 记录触发次数与相对耗时，随后在同一 STA 线程直接调用 `vm.OnClosing()` 并计时。

实际输出（`f23-output.txt`）：

```text
  OnClosing 返回耗时 elapsedMs=2052（预期约 2000ms，容差 ±500ms）
  ClipboardOperationShutdownRequested fired=1 atMs=0
  LOG [15:31:07] WARN  关闭前等待剪贴板/OCR 翻译结束超时（2000ms），已安全 detach：后续结果不再写入窗口或 UI。
```

| 编号 | 断言 | 实际结果 |
|---|---|---|
| F23-00 | 反射找到 `MainViewModel._clipboardTranslateGate` 且类型为 `SemaphoreSlim` | PASS，`System.Threading.SemaphoreSlim _clipboardTranslateGate` |
| F23-01 | 新 VM 闸门初始可用 | PASS，`CurrentCount=1` |
| F23-02 | 测试预先占用闸门模拟在途请求 | PASS，`acquired=True CurrentCount=0` |
| F23-03 | 强制超时分支 `OnClosing` 不抛异常 | PASS，`no exception` |
| F23-04 | gate 被占用不释放时 `OnClosing` 有界等待约 2000ms（1500..2500ms） | PASS，`elapsedMs=2052` |
| F23-05 | 返回前先触发 `ClipboardOperationShutdownRequested` | PASS，`fired=1 atMs=0` |
| F23-06 | 超时分支写 WARN 日志，含“超时”“2000ms”“安全 detach”及后续不写 UI 说明 | PASS，`logDeltaLen=73`，日志全文见上 |
| F23-07 | 超时返回时测试仍持有闸门（未强杀/未提前 Release） | PASS，`CurrentCount=0` |
| F23-08 | 在途任务收尾 `Release()` 后闸门计数正常可复用 | PASS，`reusable=True CurrentCount=1` |

日志文件位于本次隔离 root 下 `LogsDir` 的 `gtbox-20261220.log`；harness 以调用前日志长度为基线，只截取本次 `OnClosing` 新增的日志进行断言（该日志位于临时隔离目录，运行结束已清理）。

## 对照场景（同一 Release harness）

### 场景 2：在途任务约 300ms 后自行释放闸门

```text
  对照 OnClosing elapsedMs=340（预期约 300ms，应明显小于 2000ms）
```

- F23-09 PASS：`ex=none`，`OnClosing` 等待释放后提前返回（约 250..1500ms）。
- F23-10 PASS：`deltaLog` 为空，提前释放路径**不写**超时日志；归还计数后闸门可用（`reusable=True CurrentCount=1`）。

### 场景 3：无在途请求

```text
  对照 OnClosing elapsedMs=24（预期 < 500ms）
```

- F23-11 PASS：`ex=none`，立即返回且 `CurrentCount=1`。

### 多次运行稳定性

同一 Release 可执行文件本次会话内多次运行均 PASS：强制超时分支实测 `2052ms`、`2053ms`、`2055ms`（最新一次为 2052ms），均落在 1500..2500ms；对照提前释放分支实测 `336-340ms`，空载 `23-24ms`。

## 范围与限制

- 已验证：在真实 Release `MainViewModel` 中，以真实字段 `_clipboardTranslateGate` 被占用且不释放的状态调用 `OnClosing()`，其有界等待分支约 2 秒后返回、不抛异常、触发关闭事件、写出规定 WARN 日志、不强杀且不提前归还闸门，之后闸门计数可正常复用。
- 未验证：真实 WPF Shell 窗口关闭流程（`Window.OnClosing`/`DisposeClipboardHotkey`）、真实在途异步翻译/OCR 请求的取消与续体是否真的不再写 UI、以及日志中“后续结果不再写入窗口或 UI”的端到端行为。本次只证实 VM 的等待/超时/detach 日志分支及事件触发；UI 续体抑制属于源码路径核对（见上）而非本 harness 实测，且未启动任何真实窗口。

**F-23 判定：PASS（12/12，VM 强制超时 detach 分支与日志）；真实 WPF 窗口/在途请求续体抑制未在本项覆盖（UNVERIFIED，非失败）。**
