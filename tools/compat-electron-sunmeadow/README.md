# compat-electron-sunmeadow

Sunmeadow Ranch（Electron 独立窗口 + CDP 附加注入）隔离真机收口工具。
- Round1/2（空库运行、WM_CLOSE/结束游戏/关闭工具栏/覆盖层 WM_CLOSE、回主窗 P0 修复）：
  见 `docs\evidence\electron-sunmeadow-2026-12-21.md`。
- Round3（H1.87.25 运行时 DOM 翻译注入、深度 CDP 探针、测试译文种子、OCR/统计/关闭复验）：
  见 `docs\evidence\electron-sunmeadow-translate-2026-12-21.md`。

## 入口

`run-electron-sunmeadow.ps1`（Windows PowerShell 5.1，UTF-8 BOM）。

隔离根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\`
- `app\`：H 1.87.24 Release 只读复制（历史基线）
- `app-fix\`：1.87.24 Debug 构建（含 Round2 回主窗修复）
- `app-1.87.25\`：H 1.87.25 Release 只读复制（Round3 真机基线，已含回主窗修复）
- `games\electron-sunmeadow\`：原件 robocopy 隔离副本
- `data\electron-sunmeadow-<Tag>`、`runtime\home\<Tag>`：每轮从零生成，不读 H 数据

## 用法

```powershell
& .\run-electron-sunmeadow.ps1 -Mode wmclose -Tag translate-h18725 -WaitSec 25 `
  -SeedProjectFrom .\seed-title-translations.project.json -DeepProbe -DeepProbeAt 20 `
  -AppDirOverride E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\app-1.87.25
```

- `-Mode`：`wmclose`（向 Electron 窗口发 WM_CLOSE）/ `overlay-wmclose`（向覆盖层发 WM_CLOSE）/
  `overlay-toolbar`（真实鼠标点悬浮按钮→「关闭工具栏」→确认）/ `endgame`（真实鼠标→「结束游戏」→确认）。
- `-RealClickInject`：真实鼠标点「注入运行」（默认 UIA Invoke）。
- `-SeedProjectFrom <project.json>`：把测试译文项目放到隔离 data 的 `projects\<gid>.project.json`；
  `seed-title-translations.project.json` 为 Sunmeadow 标题/欢迎页静态标记译文种子（无 Provider/网络），
  `seed-title-translations.map.json` 是映射清单。
- `-DeepProbe -DeepProbeAt 20`：到点后做只读 CDP 深度探针（`Runtime/Log/Page.enable` 收 console/exception/log +
  5 个 `Runtime.evaluate` 读 DOM/React/GTBox 状态/正文），存 `06-cdp-deep.json`；输出含统计、标记译文节点、React 检测等。
- 每轮输出到 `docs\evidence\electron-sunmeadow\<Tag>\`：`result.json`、`timeline.txt`、
  `03-game-t{02,06,12,19}-printwindow.png` + `.ocr.txt`（en-US）+ `.ocr.zh.txt`（zh-Hans-CN）、关键轮 `-screen.png`、
  `06-cdp*.json`、`06-cdp-deep.json`、`05-overlay-panel.*`、`05-confirm-dialog.*`、`07-after-*`。

## 依赖

- OCR：`tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe`
- Win32 探针：复用 `tools\compat-triage\WinProbe.cs`
- 只读 CDP 批量交换：`CdpProbe.cs`（`ElectronProbe.Cdp2.Exchange`）、`CdpDeepProbe.ps1`（`Get-DeepProbe`）

注意：Electron 忽略隔离 APPDATA，自行使用 `%APPDATA%\Sunmeadow Ranch`；脚本只操作隔离副本进程，
不触碰原件与 H 真实数据。
