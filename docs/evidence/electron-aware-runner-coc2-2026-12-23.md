# Electron-aware triage runner 修复与 COC2/Sunmeadow 真实回归（Round26，2026-12-23）

> 本报告由主代理据 `tools\compat-library-triage5\evidence\round18-electron\summary-round18-electron.json`、`result.json`、timeline/OCR 及审计日志 `H:\File\DeepSeek\gtbox-audit-20261223\logs\r18-coc2-close.out.txt` / `r18-sunmeadow.out.txt` / `r18-rerun-all.out.txt` 整理（子任务 electron-sunmeadow-dev 完成工具修改与真机执行）。**仅测试工具修复，无产品源码/版本修改、无游戏副本/额外备份。**

## 根因（task182）
Round17 “COC2 P1 候选”系 `run-actual-host.ps1` 假设 WPF 嵌入宿主（`GTBox · *`），但 Electron 设计为 CdPAttach 独立游戏窗 + `GTBox 覆盖层`（64×44 Topmost）；旧 runner 把 overlay 丢进 hiddenTopWindows，只采样/关闭不存在的 host，导致 hostWindowsSeen=[]、embedded=null、not-observed 且从不发关闭。非 H 未运行/产品 P1；H 的 Electron 日志只存内存 `_log`，不写 data/logs。

## 工具修复（仅 `tools\compat-library-triage5\run-actual-host.ps1`，+125/-13 附近；保留非 Electron 分支）
- 新增 `InputNative` WindowFromPoint/GetAncestor 辅助，样本加入真实 Sunmeadow 路径；新增 `$isElectron` / `electronOverlay` / `electronOverlayPanel` / `electronGameWindow` 字段，Electron 的 `embedded` 标为 `not-applicable`（不再用 null 当失败）。
- 识别并保留 `GTBox 覆盖层`（不再丢 hiddenTopWindows）；Electron 游戏主窗口按游戏主 PID 顶层 `Chrome_WidgetWin_1` 识别并直接采样像素/OCR/截图，不要求嵌入。
- 真实点击覆盖层中心读取面板 UIA/截图；overlay 中心 `WindowFromPoint` 校验 `overlayOnTop`。
- 关闭改为对 Electron 游戏窗发送 `PostMessage WM_CLOSE`；随后约35s逐 PID 观察主进程+helpers（role/CommandLine/exitMs/selfExited）与最终残留；非Electron关闭路径保留。
- 证据：`summary-round18-electron.json`(27.6KB)、coc2-func/close 与 sunmeadow 的 `result.json`、timeline、OCR文本（轻量纯文本，无大图/副本）；审计日志 r18-coc2-close.out.txt/r18-sunmeadow.out.txt/r18-rerun-all.out.txt。

## H1.87.41 实际安装版真机回归
全部直接真实 `E:\Other\Game` exe，无复制、无额外备份、无 debug GTBox 并发。

| run | 关键结果 |
|---|---|
| **COC2 func**（`合集\老画风\COC2 Package\CoC II.exe`） | `electronMode=true`，游戏窗 t+1.24s；t4/t7 游戏窗采样 1920×1080 aspect1.7778：t4 luma25.18/std53.39/dark0.7237/colors555 → t7 luma99.87/std91.17/dark0.0075/colors505（有渲染变化非黑屏）；overlay 中心命中自身 `overlayOnTop=true`；真实点击覆盖层：64×44 → **430×560**，UIA 14项含 `GTBOX · 运行覆盖层`、`COC2 Package / CoC II`、`Electron 独立窗口 · CDP 附加（不改游戏文件）`、`运行时统计`、`截图`、`结束游戏`、`关闭工具栏`等。关闭：**returnedToMain=true、gameGoneMs=361、residualHelpers=[]、finalResidual=[]**；helpers全部 selfExited：utility12508=311ms、main23076=331ms、gpu22948=335ms、renderer24948=337ms。 |
| **COC2 close**（同一真实 exe，独立轮） | 游戏窗 t+1.17s；overlay 采样/UIA 同上；目标游戏窗 hwnd0x310AF0 WM_CLOSE sent；**returnedToMain=true、gameGoneMs=387、residualHelpers=[]、finalResidual=[]**；helpers全部 selfExited：renderer21728=338ms、utility22844=352ms、gpu22444=355ms、main19348=357ms；观察35925ms（35s）。 |
| **Sunmeadow 回归**（真实 `E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe`） | `electronMode=true`，游戏窗 t+0.65s；采样 1600×900 aspect1.7778：t2 luma14.95/std10.93/colors61 OCR `Sunmeadow Ranch` → t5 luma14.97/std11.28/colors56 OCR `Sunmeadow Ranch SUNMEADOW RANCH Warming up the lanterns`；overlay 点击 64×44→430×560、UIA 14项含 Sunmeadow Ranch/Electron 独立窗口·CDP附加/结束游戏；关闭：**returnedToMain=true、gameGoneMs=2107、residualHelpers=[]、finalResidual=[]**；helpers全部 selfExited：utility7400=936ms、renderer7540=948ms、main26804=2088ms、gpu27552=2090ms；观察35848ms（35s）。 |

## Helper 结论
- 新 runner 正确观察下，COC2 两轮及 Sunmeadow 一轮的 **主进程+全部 helpers 都在 311–2090ms 内自行退出**，35s观察后 `residualHelpers=[]`、`finalResidual=[]`；未复现 task182 单轮中 PID8876 15s 未退。PID8876 历史运行未记录 CommandLine，无法回溯其身份；当时 runner 观察窗口仅15s且未逐 helper 追踪。**本工具修复后无 helper 泄漏证据，不据此改产品/不添加泛杀。**
- 保留边界：H Electron 日志仅内存；可选产品 hardening（落盘 `data/logs/electron-host.log` 或 AutomationId）未做；本轮未重跑非Electron样本回归（脚本保留原分支）；COC2 冷启首轮可能很慢（Round17冷启主PID约62s才出现）本轮 warm t+1.2s；无人工目视内部画面/翻译，只到窗口/覆盖层/关闭层级。
- 真机未改 COC2/Sunmeadow 游戏目录（只运行/发送WM_CLOSE）；GUI已释放无残留。

## 结论
Round17 COC2“H P1”彻底撤销；测试工具已按 Electron 真实架构修正并用真实 COC2（功能+关闭）与真实 Sunmeadow 一轮验证通过。产品侧未改；H1.87.41保持。后续可选记录首次冷启 Electron 长等待（62s）作为慢启P2观察，以及若未来出现 helper 残留再做产品侧按轮次/PID/路径的短宽限清理。
