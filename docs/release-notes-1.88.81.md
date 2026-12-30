# GTBox 1.88.81 发布说明（Round123，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T3-C 原型完善）**：`CdpEmbedHostWindow` 增加**嵌入失败回退**语义——嵌入失败（含诊断故障注入 `GTBOX_CDPEMBED_FORCE_FAIL=1`）时记录状态/日志、自动关闭宿主、**不断开杀游戏**（`StopAsync(killGame:false)` 断开 CDP，游戏继续作为独立窗口运行）；正常路径仍关闭宿主即结束本次启动的游戏（`killGame:true`）。新增诊断开关用于真机验证回退分支；H 1.88.81 正常暖轮回归通过。
产品提交：`998f0d01eb9cb06d6be4086044dc53b126f6e929`（1.88.81）；H 安装 `1.88.81+998f0d01eb9cb06d6be4086044dc53b126f6e929`。
上次 GitHub 推送：Round115（`0375ae3f`）；下次推送节点：工作轮 Round125。

## 变更（1.88.81）

- `src/GTBox.App/CdpEmbedHostWindow.xaml.cs`：
  - 新增字段 `_fallbackMode`。
  - 嵌入阶段：若环境变量 `GTBOX_CDPEMBED_FORCE_FAIL=1`（诊断故障注入，默认不设，不影响真实嵌入）→ 强制返回 `(false, "诊断强制嵌入失败（GTBOX_CDPEMBED_FORCE_FAIL=1）")`。
  - 嵌入失败（`r.Item1 == false`，无论真实失败还是诊断）：设 `_embedFailed=true; _fallbackMode=true`；日志 `嵌入失败（游戏仍在独立窗口）：<原因>` + `回退为独立窗口：关闭宿主但不结束游戏；断开 CDP 后游戏继续运行`；写审级日志 `MZ CDP 嵌入宿主回退：<游戏>：嵌入失败（<原因>），将关闭宿主并断开 CDP，游戏继续运行（不结束进程；可改用仅打开/启动游戏后附加运行）`；仍创建悬浮层显示状态；约 **1.6 秒后自动 `Close()`** 宿主窗口。
  - `OnClosed`：若 `_fallbackMode` → `session.StopAsync(killGame:false)`（只断开 CDP），日志 `回退：已断开 CDP，游戏继续运行（未结束本次启动的游戏进程）` + `MZ CDP 嵌入宿主已关闭（回退）：…（断开 CDP，游戏继续运行，未结束进程）` + 最终 `MZ CDP 嵌入宿主已关闭：…（回退：断开 CDP，游戏继续运行）`；否则保持原语义 `StopAsync(killGame:true)`（结束本次启动游戏）+ `（结束本次启动的游戏）`。
- 版本号 bump 到 1.88.81（六文件）；Debug selftest **1783/1783**、H selftest **1782/1782**（计数不变）。

## 真机验证 A：嵌入失败回退（`r267-t3c-cdp-embed-fallback\run1`，H 1.88.81，`--cdpembedhosttest=<kingdomId>` + `GTBOX_CDPEMBED_FORCE_FAIL=1`，隔离 data/APPDATA，无项目，不写 plugins.js）
- hostPid 48504；宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）` hwnd 3937232 rect [320,110,1600,970]；`embedded` 未置真、`fallbackLogged=True`。
- 日志：`08:09:18 启动原 exe 并等待本机回环调试端口…` → `08:09:20 已附加 CDP：chrome-extension://…/index.html（端口 55742，PID 20392）` → `项目无译文：先只附加（翻译开关不可用）` → `08:09:24 作弊面板已注入：作弊面板已注入（17168 字符）` → `08:09:24 找到游戏主窗口 hwnd=0x8F10BA` → `显式附加：命中已确认的运行中游戏 PID=20392 hwnd=0x8F10BA title='Kingdom of Collars'（仅接管现有窗口，不启动新进程）` → **`08:09:24 嵌入失败（游戏仍在独立窗口）：诊断强制嵌入失败（GTBOX_CDPEMBED_FORCE_FAIL=1）`** → **`回退为独立窗口：关闭宿主但不结束游戏；断开 CDP 后游戏继续运行`** → `MZ CDP 嵌入宿主回退：…将关闭宿主并断开 CDP，游戏继续运行（不结束进程；可改用仅打开/启动游戏后附加运行）` → **`08:09:26 回退：已断开 CDP，游戏继续运行（未结束本次启动的游戏进程）`** → `MZ CDP 嵌入宿主已关闭（回退）…（断开 CDP，游戏继续运行，未结束进程）` → `已关闭…（回退：断开 CDP，游戏继续运行）`。
- 结果：宿主窗口自动关闭（`hostGone=True`）、GTBox `exit=0`；+2s tasklist **`Game.exe` 仍有 10 个进程存活**（游戏继续独立运行，符合回退设计）；审计收尾清理本次 Game.exe 后 0 残留；Kingdom 清单 **1753/1,144,631,692B same=true**。
- 性质：**诊断故障注入**（强制嵌入失败），非真实渲染/全屏嵌入失败；验证了回退分支的完整日志/窗口/进程语义。

## 真机验证 B：正常路径回归（`r267-t3c-cdp-embed-fallback\warm2`，H 1.88.81，正常无 FORCE_FAIL，隔离 data，译文项目 3 条菜单术语，不写 plugins.js）
- `08:14:40` 启动 → `08:14:44 已附加 CDP（端口 57889，PID 8992）` → 译文注入（3 条）→ 作弊面板 17168 字符 → 找到主窗口 → `已嵌入游戏窗口`；`embedded=True`。
- 宿主 OCR 初始 `… 新 游 戏 继 续`（中文命中 新游戏、继续）；悬浮层“修改”页 UIA 初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；真点 `2×` → `… 游戏变速 ×2 · 非战斗 · 已修改 1 项`（`08:14:54` 日志 `MZ CDP 悬浮层修改器：… CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate…`）；真点 `1×` → `… ×1 · 已修改 0 项`（`08:14:59`）。
- “运行”页真点 `运行时翻译：开（点击关闭）` → `08:15:06 运行时翻译：关（恢复原文）` → 宿主 OCR `New 6ame Continue Options`（英文）；`08:15:12` 远端断开 → `08:15:12 CDP 已自动重连（第 1 次）`（端口 57889）→ 真点 `运行时翻译：关（点击开启）` → `08:15:16 运行时翻译：开` → 宿主 OCR `… 新 游 戏`（中文）。
- 关闭宿主：`hostExit=0`；+2s `Game.exe`=0、`GTBox.exe`=0（`killGame:true` 正常路径未变）；Kingdom 清单 1753/1,144,631,692B `same=true`；elapsed 64.1s。
- 说明：同日首跑 `warm1` 仅在“翻译重开”一步 `toggleOn clicked=False`（UIA 快照 `proto-tmp-run2b-uia.json` 恰逢远端断开/重连时抓到运行页动作面板重建中的空 Pane，为审计抓取时序；Round120/121 同脚本通过）；重跑 `warm2` 全通过。

## 门禁与状态
- Debug selftest **1783/1783**（`r267-t3c-cdp-embed-fallback\selftest-debug\logs\selftest-20261230-080032.log`）；H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-081740.log`）；CLI bridge PID 22832 / `echo:h-r123` / exit 0 / 324ms。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B；Kingdom 1753/1,144,631,692B same=true。
- H 安装 `1.88.81+998f0d01eb9cb06d6be4086044dc53b126f6e929`；E dist 保留 **1.88.77–1.88.81** 五版（移除 1.88.76）；G/E 同步 clean；未 push（远端 main `0375ae3f…`，下次 Round125）。

## 边界
- 回退分支由诊断开关强制触发；未真实遇到 SetParent/全屏/NW 崩溃等真实嵌入失败；回退只是“关闭宿主 + 断开 CDP，游戏继续独立运行”，**未自动切换到 ElectronHostController 悬浮工具栏/仅打开/OCR 等其它方式**；加载条/取消仍未实现。
- 未测进入游戏/战斗/地图、其余修改器按钮、嵌入后输入/缩放/Alt+Enter/多轮冷启。
- 未 Release/未签名/未推送（Round125 节点）。
