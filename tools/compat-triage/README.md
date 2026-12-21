# compat-triage — 其它引擎真实游戏兼容性 triage 工具（2026-12-21）

配套报告：`docs/evidence/game-compat-triage-2026-12-21.md`。  
对象：H 安装版 GTBox 1.87.21+579de75 的隔离副本 `E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\app\GTBox.exe`。
所有样本都先复制到 `E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\games\`；原始 `E:\Other\Game`、`H:\Game\Other\GTBox\data`
全程只读。脚本固定使用 `$TriageRoot = E:\Downloads\DeepSeek\gtbox-compat-20261221\triage`（见 `common.ps1`）；
换机器复跑时改这一处即可。

## 文件

| 文件 | 用途 |
|---|---|
| `common.ps1` | 隔离 data（GTBOX_DATA_DIR）/APPDATA 环境、窗口/进程树/OCR 公共函数、`#32770` 对话框文本读取与 Shift-JIS→GBK mojibake 还原 |
| `WinProbe.cs` | Win32 探针：枚举窗口/子窗、客户区、临时置顶截图、像素亮度/黑屏统计、WM_CLOSE/真实点击；由 `common.ps1` 的 Add-Type 编译（Windows PowerShell 5.1 兼容 C# 5） |
| `prepare-samples.ps1` | 按 `triage\samples.json` 用 robocopy 复制 12 个样本到隔离区并核对 exe SHA-256（不写源目录） |
| `test-direct.ps1` | **裸启动**：启动副本 exe、跟踪 launcher→子进程、启动期 `#32770` 提示框自动点“确定”、截图 OCR、WM_CLOSE 退出/残留 |
| `test-gui.ps1` | **真实主窗 GUI**：启动隔离 GTBox `--new-frontend`，UIA 点「注入运行」，观察 `GTBox · 游戏名` 宿主 / WebView2 子窗 / 原生游戏嵌入子窗、截图 OCR、读宿主 UIA 与日志；关闭游戏窗口（可选第二轮关宿主）并记录游戏进程/宿主消失/主窗回前毫秒数与残留 |
| `probe-gui.ps1` | 只启动 GTBox 主窗并 dump UIA 按钮/文本/截图，用于确认隔离 data 下主窗和按钮名 |
| `ocr-box/` | 独立拷贝的 Windows.Media.Ocr 小工具（`OcrRead.exe <png> [lang]`），只需 `dotnet build`，不联网 |
| `collect-evidence.ps1` | 把 `triage\evidence` 复制进仓库 `docs\evidence\game-compat-triage\` 作为随仓库证据 |

## 构建与运行

```powershell
# 1) 构建 OCR 小工具（.NET 10 SDK）
dotnet build tools\compat-triage\ocr-box\OcrRead.csproj -c Release

# 2) 准备隔离副本（samples.json 已随 triage 根目录生成；只读源）
powershell -ExecutionPolicy Bypass -File tools\compat-triage\prepare-samples.ps1

# 3) 裸启动（例：Kirikiri 被侵犯的勇者IV；注意 launcher 子进程会在 +2.3s 才被追踪到）
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-direct.ps1 -Key kiri-hero4 -StartupSec 16 -CloseWaitSec 8

# 4) 长等待样本（MZ 冷启动约 15–22s 才出标题；首图前等 14s）
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-direct.ps1 -Key mz-mogitate -StartupSec 34 -ShotDelaySec 14 -WindowHoldSec 18

# 5) 真实主窗 GUI：注入运行 → 宿主/嵌入 → 关闭游戏 → 返回主窗（VXAce）
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-gui.ps1 -Key vxace-sayoko -Tag gui -WaitSec 32 -ObserveSec 6 -CloseMode game

# Kirikiri launcher 缺陷复现（宿主不会嵌入，关闭宿主后原先会残留子进程；脚本 finally 会兜底清理）
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-gui.ps1 -Key kiri-hero4 -Tag gui -WaitSec 34 -ObserveSec 9 -CloseMode host

# MV/MZ/Twine 内置 WebView2 宿主（不启动游戏 exe；关闭宿主即返回主窗）
powershell -ExecutionPolicy Bypass -File tools\compat-triage\test-gui.ps1 -Key mv-nursery -Tag gui -WaitSec 40 -ObserveSec 12 -CloseMode host
```

Windows PowerShell 5.1 会把无 BOM 的 UTF-8 `.ps1` 按 ANSI 读取，导致中文字符串语法错误；本目录脚本均已保存为
**UTF-8 with BOM**。编辑后请保留 BOM。

## 证据口径与已知脚本边界

- 证据落在 `triage\evidence\<key>\direct\` 与 `triage\evidence\<key>\<tag>\`：`timeline.txt`（时间线）、`result.json`（结构化结果）、
  `gtbox-log-tail.txt` / `data-logs\`（GTBox 日志）、`start.png` / `start.ocr.txt` 或 `03-host.png` / `03-host.ocr.txt`、
  `03-running-snapshot.json`（含宿主子窗几何）、`05-after-close.png`。
- 裸启动 `close.exited=False` 若伴随 `dialogsAfter`（例如游戏自己的「确认」/「是/否」退出确认），不是崩溃/挂起，而是等待用户在游戏内确认；
  脚本不代点退出确认，只记录并 finally 强杀本次隔离副本进程。`forcedKill=True` 仅指脚本收尾强制结束自己的副本进程。
- `test-gui.ps1` 的 `embedded` 选择规则偏向面积最大的可见子窗；Kirikiri 选中 `TApplication`（1264×711），其几何可与裸启动的
  `TTVPWindowForm` 客户区比较判断比例。
- Electron：`ElectronHostController` 只弹 `GTBox 覆盖层` + 独立 Electron 窗口，不创建 `GTBox · 游戏名` 宿主；因此 `test-gui.ps1`
  的通用等待/截图循环不会截 Electron 画面，只会记录覆盖层/进程与 `04-before-close.windows.json`。本轮 Electron 画面/CDP 未验；
  后续可单独用 `GTBox.exe --electronhosttest=<gameId>` 或为 Electron 分支增加独立窗口截图。
- MZ 内置 WebView2 宿主截图是整窗 OCR；黑屏判断依据 `pixels.meanLuma/darkRatio` 与 OCR 文本，不依赖目视。
- 脚本只清理本次隔离副本路径内的进程与本次启动的 GTBox 进程树；不会杀 H 安装版/其它 agent 的进程。
- 不联网、不写 H 真实数据、不改原始 `E:\Other\Game`；但 NW.js（MV/MZ）和 Electron 自身把 `--user-data-dir` 写到系统用户目录
  （`C:\Users\Administrator\AppData\Local\User Data` / `AppData\Roaming\Sunmeadow Ranch`），APPDATA 环境变量隔离对它们不彻底，报告已注明。

## 本次 triage 结果入口

报告：`docs\evidence\game-compat-triage-2026-12-21.md`  
随仓库证据副本：`docs\evidence\game-compat-triage\`（原始文件在 `triage\evidence\`）。
