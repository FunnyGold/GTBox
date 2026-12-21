# compat-mz — GTBox 内置宿主 RMMZ 启动黑屏修复的隔离验收工具

配套报告：[mz-host-blackscreen-2026-12-21.md](../../docs/evidence/mz-host-blackscreen-2026-12-21.md)。  
样本：`E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\games\mz-mogitate\`（隔离副本，只读使用）。  
全程使用独立 `GTBOX_DATA_DIR` / `APPDATA` / WebView2 UDF，不读写 H 真实数据与游戏原件。

## 文件

| 路径 | 用途 |
|---|---|
| `run-gui.ps1` | 从 `tools/compat-triage/test-gui.ps1` 复制并修正 `-AppExe` 覆盖：原脚本先接收参数再 dot-source `common.ps1`，`common.ps1` 会把 `$script:AppExe` 重设为 Release 版；此副本先保存 `$customAppExe`，再赋值给 `$script:AppExe`，确保隔离 Debug 真正被执行。其余窗口/UIA/截图/OCR/关闭验证逻辑不变。 |
| `collect-evidence.ps1` | 把本报告使用的前后、回归与 selftest 证据复制到 `tools/compat-mz/evidence/`。 |
| `evidence/` | 归档的截图、OCR、像素/关闭结果、诊断 Trace 与 selftest 日志（由上述脚本生成）。 |

## 复跑示例

```powershell
# 最终补丁的隔离 Debug 构建（源码在 triage\work-mz，不动主工作副本 bin/obj）
$exe = 'E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\work-mz\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe'
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-mz\run-gui.ps1 `
  -Key mz-mogitate -Tag mzfix-final1 -WaitSec 42 -ObserveSec 32 -CloseMode host -AppExe $exe

# 回归
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-mz\run-gui.ps1 `
  -Key mv-nursery -Tag mzfix-regress-mv -WaitSec 44 -ObserveSec 18 -CloseMode host -AppExe $exe
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-mz\run-gui.ps1 `
  -Key twine-ashfall -Tag mzfix-regress-twine -WaitSec 40 -ObserveSec 14 -CloseMode host -AppExe $exe

# 归档证据
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-mz\collect-evidence.ps1
```

## 诊断口径

- 修前/修后隔离 Debug 临时增加了 `GTBOX_MZ_DIAG=1` 的 2s 轮询：通过 WebView2 `ExecuteScriptAsync` 读取 `document.hasFocus()`、`SceneManager.isGameActive()`、当前 scene、`frameCount`、`fadeOpacity`、renderer 类型、canvas 尺寸与 `#errorPrinter`；同时捕获 CDP `Runtime.exceptionThrown`。**该诊断循环未进入主工作副本补丁**，最终验收用无诊断的补丁源码重新构建。
- 结果判据：整窗截图 `meanLuma/darkRatio/distinctColors` + `OcrRead.exe` 文本；关闭后 `hostGoneMs/mainForegroundMs/hostStillAlive/returnedToMain`；宿主真实前台窗口由 `03-running-snapshot.json.foreground` 对照窗口列表。
- 环境：Windows PowerShell 5.1；脚本带 UTF-8 BOM。`run-gui.ps1` 只操作 `triage\` 下的隔离数据目录与本次启动的进程树。
