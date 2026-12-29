# Round100 证据（注入主线，T2）：GTBox 嵌入路径 RGSS 注入稳定化（画面稳定等待 + 像素看门狗 + 中止回滚 + 落盘日志）与真实 rux 嵌入验收

日期：2026-12-29（Asia/Shanghai）
轮次：Round 100（goal round 101 承接；T2 RGSS 注入稳定化）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r243-t2-embed-rgss`（宿主嵌入）；`r242-t2-rgss-probe`（探针直注）
版本：1.88.67（本地；非推送节点，下次推送 Round105）
本轮性质：**注入主线**（GTBox 嵌入路径 RGSS 探针注入稳定化/看门狗/回滚/日志 + 真实 rux 嵌入验收），非脚本安装/非字体分支。

## 1. 背景与目标

Round99 已验证探针 v3 在真实 sayoko（RGSS301）与鲁克斯利亚遗迹（RGSS300）**独立直启、稳定亮帧后**直接注入并执行 Ruby 成功、未黑屏；但产品历史黑屏发生在 **GTBox 嵌入路径**（`GTBOX_RGSS_INJECT=1`：嵌入后固定 4s 注入探针、再固定等 30s 执行大段 Ruby），且落盘日志无 RGSS 注入行，无法从文件确认探针是否加载/Eval 结果。

Round100 目标：
1. 给 `NativeHostWindow.InitRgssInjectionAsync` 增加**画面稳定后注入**、**注入后 30s 像素看门狗**、**连续近黑中止 Ruby/回滚客户端**、**落盘日志**；
2. `RgssInjectionClient.ExtractProbeDll` 复用临时探针前校验 SHA-256（防旧版/截断/篡改）；
3. 修复兼容测试脚本对新版「运行」→「运行方式弹窗（嵌入模式）→以所选方式运行」UI 的点击；
4. 用 H 1.88.67 + `GTBOX_RGSS_INJECT=1` 在真实 rux 上跑嵌入式验收，拿到落盘 RGSS 日志、采样亮度、OCR、无残留、目录清单一致证据。

## 2. 产品改动（1.88.67，提交 `d7cd18bb`）

### 2.1 `NativeHostWindow.InitRgssInjectionAsync`（`src/GTBox.App/NativeHostWindow.xaml.cs`）
- **注入前画面稳定等待**（最多 12s，每 500ms 采样）：`TryRgssLumaAsync` 用 `CopyFromScreen` 截取嵌入游戏窗口实际屏幕区域（避免 PrintWindow 对 D3D/嵌入子窗偶发黑图），计算平均亮度；连续 2 次 luma≥20 才注入探针；若采集连续失败 4 次则放弃等待继续（不因采集问题阻塞注入）。实测 rux 嵌入后 `luma=126.1 streak=2 waitMs=598`（约 0.6s 即确认稳定）。
- **注入后 30s 看门狗**（替代固定 `Task.Delay(30000)`）：每秒采样一次游戏窗口 luma；若连续 3 次 `0<=luma<15`（近黑），记录 WARN 日志并**中止后续 Ruby 执行**、`finally` 释放 `RgssInjectionClient` 客户端（探针 DLL 已加载无法安全卸载，但不再执行 Eval；不写游戏文件、重启游戏可恢复）。若等待期间宿主关闭/游戏退出，记录并放弃。
- **落盘日志**：新增 `LogRgss(msg, warn)`，同时写 UI `LogText` 与 `GTBox.Core.Log.Info/Warn`（落盘 `logs\gtbox-*.log`），关键节点：注入开始、画面稳定检测值、探针附加成功/失败、30s 等待完成 luma、Ruby 执行结果、注入桥已加载。
- 保留原有 `handedOver/finally` 释放契约与 `_rgssInject` 状态语义。

### 2.2 `RgssInjectionClient.ExtractProbeDll`
- 计算内嵌探针字节 SHA-256；若 `AppPaths.DataDir\tmp\GTBoxRgssProbe32-<hash12>.dll` 已存在，则读取并比较长度+哈希；不一致（旧版/截断/篡改）则覆盖写入，避免加载过期探针。

### 2.3 测试工具兼容（`tools/compat-new-engines2/run-host-test.ps1`）
- 新版 UI 卡片按钮为「运行」而非旧版「注入运行」，点击后弹出独立「运行 · 游戏名」模态窗口（默认选中首个可用模式：VX Ace 为「嵌入模式」），需点「以所选方式运行」。
- 脚本改为：先试「注入运行」→回退「运行」→等待 `运行 · *` 弹窗→点「以所选方式运行」；保留 UTF-8 BOM（Windows PowerShell 5.1）。

## 3. 真实 rux 嵌入路径验收（H 安装版 + `GTBOX_RGSS_INJECT=1`）

使用 `tools\compat-new-engines2\run-host-test.ps1 -Key rux -SampleOffsets '10,22,36,52' -WaitSec 60 -Tag <tag>`，`runnerRoot\games\rux` 为指向真实 `E:\Other\Game\F95Zon\RPG\[RPG.汉化] 鲁克斯利亚遗迹` 的**目录 junction（不复制游戏文件）**；H 数据/APPDATA/TEMP 全部隔离在 `G:\DeepSeek\gtbox-compat-20261221\new-engines2\`。

### 3.1 H 1.88.66 + 探针 v3（固定 4s 注入，无新日志；tag `r100-inject1c`）
- 宿主 GTBox PID 33688；游戏 PID 26988；嵌入后宿主 1280×860；t10/22/36/52 宿主亮度 **141.88/141.88/141.77/141.85**、darkRatio 0.0053、colors 2355/2359/2342/2353；OCR 读到「新的游戏 / 退出游戏」；**未黑屏**；关闭 gameGoneMs=486、hostGoneMs=487、无残留。
- 该版落盘日志**无 RGSS 注入行**（`Log()` 只写 UI），无法从文件确认探针是否加载/Eval；因此本轮补落盘日志。

### 3.2 H 1.88.67 + 探针 v3（画面稳定等待 + 看门狗 + 落盘日志；tag `r100-inject2`，最终验收）
运行 `rux-host-inject2.out.txt`、`evidence\rux-h18725-r100-inject2\`：

- 运行方式：`UIA 点击「注入运行/运行」=True` → `运行方式弹窗已确认（默认嵌入模式） hwnd=0x1860F62`。
- 游戏/宿主：宿主 GTBox PID 23028；游戏 `Game.exe` PID **46564**（ppid 23028，路径 `...\games\rux\Game.exe`，创建于 13:20:18，存活至 t52）；`03-processes.json` 记录。
- **落盘 RGSS 日志（`gtbox-before-close.log`，关键行）**：
  ```
  [13:20:28] INFO  RGSS: 注入桥开始（鲁克斯利亚遗迹，PID 46564）：等待游戏画面稳定后加载探针
  [13:20:29] INFO  RGSS: 注入桥：画面稳定检测 luma=126.1 streak=2 waitMs=598
  [13:20:29] INFO  RGSS: 注入桥：探针已附加（gameHwnd=0xF0FC0，RGSS300/301 双库探针）
  [13:21:00] INFO  RGSS: 注入桥：30s 稳定等待完成 luma=126.2，开始执行 Ruby
  [13:21:00] INFO  RGSS: 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）
  ```
  → 画面稳定后加载探针成功；30s 看门狗期间 luma=126.2 保持正常；Ruby 执行返回成功并加载注入桥。
- **采样亮度/OCR（脚本数组，t10/22/36/52）**：
  - 宿主外窗：meanLuma **141.83 / 141.79 / 141.77 / 141.77**，std≈68.4，darkRatio 0.0053，colors 2352–2358。
  - 游戏子窗（`RGSS Player`，`鲁克斯利亚遗迹1.4  —CT汉化`，1096×822，relL/T/R/B=92/30/92/8）：meanLuma **126.49 / 126.64 / 126.60 / 126.52**，std≈59.0，dark 0.006，colors≈2572–2583。
  - OCR：t10/t36/t52 读到「新的游戏 - 退出游戏」；t22 读到「白 的 鲁克，亚 遗 迹 新 的 游 戏」等（标题菜单可读）。**未黑屏**（历史黑屏约 meanLuma 5.5–8）。
- 关闭：`host-UIA-关闭 0x5106E sent=True`；`gameGoneMs=366 / hostGoneMs=368 / mainForegroundMs=368`；`residualGamePids=[]`，`appAlive=True`；无残留 GTBox/Game。
- 运行后 rux 完整清单对比（`rux-manifest-compare-after-embed.json`，基线 1965 文件/518,701,725 字节）：**1965→1965 文件、518,701,725→518,701,725 字节，added/removed/changed 全空，same=true**；`Game.ini`/`Scripts.rvdata2`/`RGSS300.dll`/`RGSS301.dll` 哈希不变；未写 Scripts/Game.ini。

### 3.3 结论
- 探针 v3（RGSS300/301）+ 画面稳定等待 + 30s 像素看门狗 + 落盘日志在真实 rux 嵌入路径上**成功加载探针并执行 Ruby**，采样全程正常亮画面/标题 OCR，无黑屏、无残留、游戏目录零改动。
- 历史“偶发黑屏”尚不能由 1–2 次通过证明彻底消除；但已从“固定 4s 注入、无观测、无日志、无法确认是否加载”升级为“画面稳定后注入 + 每秒亮度看门狗 + 近黑 3 次中止 Ruby/回滚客户端 + 落盘日志”，且 rux 本轮两次嵌入（1.88.66 与 1.88.67）均亮屏通过。

## 4. 踩坑记录
- 旧测试脚本点击「注入运行」失败：新版卡片只有「运行」，且会弹出独立 `RunModeDialog` 模态窗，直接点「运行」不会启动游戏（首次 `r100-inject1b` 运行 `embedded=null`、`gameProcessCounts` 全空，无游戏进程）；补「以所选方式运行」后正常启动/嵌入。
- 落盘日志无 RGSS 行：`NativeHostWindow.Log()` 只写 UI `LogText`；新增 `LogRgss` 同时写 `GTBox.Core.Log`，才拿到可审计的落盘证据。
- 亮度采集用 `CopyFromScreen` 截取游戏窗口实际屏幕区域；未用 PrintWindow（避免 D3D/嵌入子窗黑图导致看门狗误判）。
- `run-host-test.ps1` 为 Windows PowerShell 5.1 脚本，apply_patch 会去掉 UTF-8 BOM，需补回 BOM 才能正确解析中文。

## 5. 门禁与状态
- Debug selftest **1777/1777 PASS**（`r243-t2-embed-rgss\selftest-debug\logs\selftest-20261229-131419.log`）。
- 版本 **1.88.67**（六文件 bump）；H 安装/selftest/镜像见 §6。

## 6. 收尾记录（H 门禁 / dist / 镜像）
- 干净 HEAD `d7cd18bb`（1.88.67）重建 publish+setup 成功（`publish.log`/`setup.log`）；发布包 `dist\GTBox-1.88.67-win-x64` 含更新后的 `GTBox.exe`。
- H 静默安装成功：`1.88.67+d7cd18bb0b375e7b2a4a7de1a95389c1e097d0f3`（GTBox/CLI 一致）；H `g1\{x64,x86}\gtbox_g1_bootstrap.dll` 哈希仍为 `b196d8b4…`/`224f37f8…`。
- H release selftest：**1776/1776 PASS**（`r243-t2-embed-rgss\h-selftest\logs\selftest-20261229-132449.log`）；Debug **1777/1777 PASS**。
- H CLI bridge 烟测（`h-cli-bridge-x64.out.txt`）：PID **38548**，`success=true stage=ok`，`commandPayload=echo:h-r100`，`targetExitCode=0`，`elapsedMs=297`，exit0。
- E 镜像 dist 保留 **1.88.63 / 64 / 65 / 66 / 67 五版**（按最近 5 版策略移除 `1.88.62` 的 Setup/zip/win-x64）；G/E 经 ff 同步；本轮非推送节点，**未 push**（GitHub `main` 仍 `dd6ae963`，下次 Round105）；未 Release/签名；无残留进程。

## 7. 边界与下一步（Round101）
- 本轮嵌入路径只验证了 rux（x86 VX Ace/RGSS300）；sayoko（RGSS301 松散包）与 HeNTeRia（RGSS301 加密包）的**GTBox 嵌入路径**尚未复测；F8 面板/实时地图交互与近黑看门狗触发路径也未在真实黑屏上验证（无黑屏可触发）。
- 探针仍未接统一 G1 会话/桥/HMAC 审计（`RgssInjectionClient` 仍是 App 私有远程线程 LoadLibraryW + 远程线程 Eval）；`Dispose` 无卸载；`ExtractProbeDll` 已加哈希校验；无 x64 RGSS（VX Ace 仅 WOW64）。
- 下一步 Round101：①对 rux 做多次嵌入重复（至少 3–5 轮）并测 sayoko/HeNTeRia 嵌入路径（含加密包 HeNTeRia），必要时给看门狗加可控故障注入/回滚测试；②F8/实时地图真实交互验收（不写 Scripts）；③把 RGSS 探针接入统一 G1 桥/IPC 或至少共享 token/HMAC 审计/状态；④Round105 前准备第 3 次 GitHub 推送。

## 8. 证据文件清单
- 嵌入运行：`r243-t2-embed-rgss\rux-host-inject1c.out.txt`、`rux-host-inject2.out.txt`
- H 1.88.67 宿主证据：`G:\DeepSeek\gtbox-compat-20261221\new-engines2\evidence\rux-h18725-r100-inject2\`（`result.json`、`timeline.txt`、`gtbox-before-close.log`、`03-t10/22/36/52*.png/ocr/geometry`、`03-processes.json`）
- 清单：`r243-t2-embed-rgss\rux-manifest-compare-after-embed.json`
- 工具：`tools\compat-new-engines2\run-host-test.ps1`（本轮兼容运行方式弹窗）
- 自测：`r243-t2-embed-rgss\selftest-debug\logs\selftest-20261229-131419.log`
