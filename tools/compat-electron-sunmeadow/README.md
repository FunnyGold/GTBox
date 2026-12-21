# compat-electron-sunmeadow

Sunmeadow Ranch（Electron 独立窗口 + CDP 附加）隔离真机收口工具。完整证据与结论见
`docs\evidence\electron-sunmeadow-2026-12-21.md`。

- 入口：`run-electron-sunmeadow.ps1`（Windows PowerShell 5.1，UTF-8 BOM）。
- 隔离根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\`
  - `app\`：H 1.87.24 Release 只读复制（基线）
  - `app-fix\`：共享工作树 Debug 构建（含 `ElectronHostController.cs` 回主窗 +3 行修复）
  - `games\electron-sunmeadow\`：原件 robocopy 隔离副本
  - `data\electron-sunmeadow-<Tag>`、`runtime\home\<Tag>`：每轮从零生成，不读 H 数据
- 用法：
  ```powershell
  & .\run-electron-sunmeadow.ps1 -Mode wmclose -Tag wmclose-fix -WaitSec 21 -AppDirOverride ..\..\..\gtbox-compat-20261221\new-electron\app-fix
  ```
  `-Mode`：`wmclose`（向 Electron 窗口发 WM_CLOSE）/ `overlay-wmclose`（向覆盖层发 WM_CLOSE）/
  `overlay-toolbar`（真实鼠标点开悬浮按钮→「关闭工具栏」→确认）/ `endgame`（真实鼠标→「结束游戏」→确认）。
  可选 `-RealClickInject`（真实鼠标点「注入运行」，默认 UIA Invoke）。
- 每轮输出到 `docs\evidence\electron-sunmeadow\<Tag>\`：`result.json`、`timeline.txt`、
  `03-game-t{02,06,12,19}-printwindow.png` + `.ocr.txt`、关键轮 `-screen.png`、`06-cdp*.json`、
  `05-overlay-panel.*`、`05-confirm-dialog.*`、`07-after-*`。
- OCR 依赖 `tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe`；
  Win32 探针复用 `tools\compat-triage\WinProbe.cs`。
- 注意：Electron 忽略隔离 APPDATA，自行使用 `%APPDATA%\Sunmeadow Ranch`；脚本仅操作隔离副本进程，
  不触碰原件与 H 真实数据。
