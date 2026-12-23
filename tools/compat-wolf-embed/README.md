# compat-wolf-embed — WOLF 嵌入子窗几何探针（Round26）

只读诊断工具：直接启动真实 WOLF `Game.exe`（不复制、不备份；APPDATA/TEMP 指向 `evidence/home-<mode>`），
用一次性 WinForms 宿主（客户区 1280×860，模拟 H 的 HwndHost Static）做 `SetParent`，
记录 `MoveWindow` / `SetWindowPos` 每次调用后的真实 `GetWindowRect`。

## 运行

```powershell
& .\probe-wolf-window.ps1 `
  -GameExe 'E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe' `
  -Mode early -OutLog .\evidence\probe-early.log
# late = 等 startup 结束（标题出现 F4:Change Display / F8:Change Info）后再 SetParent
```

运行前确认没有 `GTBox` / `Game` 进程；脚本结束时会 `WM_CLOSE` 并（超时后）结束本次启动的 Game 进程。

## 结论（2026-12-23）

- `evidence/probe-early.log`、`probe-late.log`：早嵌/晚嵌结果相同——**不是 startup 完成后的异步覆盖**。
- `evidence/probe-api.log`：任何“带尺寸变化”的 `MoveWindow` / `SetWindowPos` 都被 WOLF 同步改回
  `960×540`，并把位置变为 `请求xy + (656,~280)`（相对宿主客户区）；而
  `SetWindowPos(100,50,0,0, SWP_NOSIZE|SWP_NOZORDER|SWP_NOACTIVATE)` 精确落在父客户区 `(428,191)`，
  说明**只移动、不请求改尺寸**可用。最小修复建议见
  `docs/evidence/wolf-embed-layout-2026-12-23.md` §5（本轮未改产品源码）。

> 注意：默认 `probe-*.log` 若不加 `-OutLog` 会写在本目录；仓库中的三份证据在 `evidence/`。
