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

## Round27 修复实测（1.87.43，2026-12-23）

`src\GTBox.Core\Runtime\NativeEmbedSession.cs` 共享摆放出口 `ApplyPlacement` 已实现结果校验回退：
请求尺寸 MoveWindow 后读回实际窗口，若与请求差超过 4px（`ShouldUseNativeSizeFallback`）则把原生尺寸在宿主客户区
居中（`CenterNativeInHost`），仅 `SetWindowPos(..., SWP_NOSIZE|SWP_NOZORDER|SWP_NOACTIVATE)` 定位；
`Embed` 首次摆放、`Resize`、`ReapplyChrome`、`ForceRelayout` 末尾共用；固定尺寸后 `ForceRelayout`/`ApplyRelayoutStep`
不再抖尺寸；其它引擎 resize 生效时不进回退。

- 真机脚本：`run-actual-host-debug.ps1` 是从 `tools\compat-library-triage5\run-actual-host.ps1` **复制的独立副本**
  （原脚本未改；副本仅增加 `-ExePath` 参数，默认仍为 H 安装版，用来指定 fresh Debug `GTBox.exe`）。
  示例：`powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\run-actual-host-debug.ps1 -Key hentaiusagi -Tag wolf27-final -ExePath <Debug>\GTBox.exe -ObserveAfterHostSec 24`
- 最终 fresh Debug（1.87.42.0，SHA256 `2B457F…643F`）真实 WOLF：日志
  `嵌入尺寸回退：请求 800×600 未被采纳（实际 960×540，固定尺寸窗口）→ 按原生尺寸在宿主内居中 (152,141)，仅 SWP_NOSIZE 定位（结果=True）`；
  子窗 `rect=480,281,960×540`，在 `Static 328,140,1264×822` 内居中（相对 Static `152,141`，四边 152/141/152/141）；
  宿主整窗 OCR 读到 `SAWATARI OKINA / 136cm / LUCK / NGER / 100%` 等角色 UI（中文 OCR 另读到 `所持金 1000`、`0x…`）；Game/H `Responding=True`；
  关闭 `gameGone=hostGone=mainForeground=944ms`、`residualGamePids=[]`。真机三轮（r1/r2/final）几何一致。
- 真实非 WOLF 回归（generic/GameMaker `monstergirls`，同一最终 Debug）：子窗 `328,208,1264×686`（原生比例 1.8426 fit 到 1264×822 居中），
  日志**无** `嵌入尺寸回退`，与修复前 r18 几何一致；宿主 OCR `Magical Monstergirls Academy`；Responding=True；关闭 919ms、残 0。
- 证据：`evidence/run-wolf27-debug-{r1,r2,final}.log`、`evidence/run-monstergirls-debug-reg-final.log`、
  `evidence/selftest-r27-final.log`（1515/1515）、`evidence/round27/`（最终真机 result/OCR/截图/几何）。
- 完整报告：`docs\evidence\wolf-embed-fix-2026-12-23.md`。
