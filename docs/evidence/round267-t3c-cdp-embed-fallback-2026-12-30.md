# Round123 证据（注入主线，T3-C 原型完善）：CdpEmbedHostWindow 嵌入失败回退（诊断故障注入）+ H 1.88.81 正常暖轮回归（1.88.81）

日期：2026-12-30 08:0x–08:2x（Asia/Shanghai）
轮次：Round 123（goal round 126；承接 Round122；非推送节点，下次推送工作轮 Round125）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r267-t3c-cdp-embed-fallback`
版本：**1.88.81**（产品提交 `998f0d01eb9cb06d6be4086044dc53b126f6e929`；H 安装 `1.88.81+998f0d01eb9cb06d6be4086044dc53b126f6e929`）
性质：**注入主线（T3-C 原型完善）**：为统一宿主 `CdpEmbedHostWindow` 增加“嵌入失败→回退为独立窗口（不结束游戏）”分支并用诊断开关 `GTBOX_CDPEMBED_FORCE_FAIL=1` 真机验证；正常路径回归通过。

## 1. 实现（`998f0d01`，1.88.81）
- `CdpEmbedHostWindow.xaml.cs`：新增 `_fallbackMode`。嵌入阶段加入诊断故障注入 `GTBOX_CDPEMBED_FORCE_FAIL=1` → 返回 `(false, "诊断强制嵌入失败（GTBOX_CDPEMBED_FORCE_FAIL=1）")`。嵌入失败时设 `_embedFailed=true; _fallbackMode=true`，日志 `嵌入失败（游戏仍在独立窗口）：<原因>` + `回退为独立窗口：关闭宿主但不结束游戏；断开 CDP 后游戏继续运行`，写 `MZ CDP 嵌入宿主回退：…（嵌入失败（原因），将关闭宿主并断开 CDP，游戏继续运行（不结束进程；可改用仅打开/启动游戏后附加运行））`；仍显示悬浮层状态；约 1.6s 后自动 `Close()`。
- `OnClosed`：`_fallbackMode` 时 `session.StopAsync(killGame:false)`（仅断开 CDP），日志 `回退：已断开 CDP，游戏继续运行（未结束本次启动的游戏进程）` + `MZ CDP 嵌入宿主已关闭（回退）：…（断开 CDP，游戏继续运行，未结束进程）` + 最终 `（回退：断开 CDP，游戏继续运行）`；非回退保持 `StopAsync(killGame:true)`（结束本次启动游戏）。
- 版本 1.88.81（六文件）；Debug 1783/1783、H 1782/1782。

## 2. 真机 A：嵌入失败回退（`run1`；H 1.88.81；`--cdpembedhosttest=6a38…` + `GTBOX_CDPEMBED_FORCE_FAIL=1`；隔离 data/APPDATA；无项目；不写 plugins.js）
- 审计 `mz_cdp_embed_fallback_audit.py`；hostPid 48504；宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）` hwnd 3937232 [320,110,1600,970]。
- 日志：`[08:09:18] 启动原 exe 并等待本机回环调试端口…` → `[08:09:20] 已附加 CDP：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 55742，PID 20392）` → `项目无译文：先只附加（翻译开关不可用）` → `[08:09:24] 作弊面板已注入：作弊面板已注入（17168 字符）；F8 打开/关闭` → `[08:09:24] 找到游戏主窗口 hwnd=0x8F10BA` → `[08:09:24] 显式附加：命中已确认的运行中游戏 PID=20392 hwnd=0x8F10BA title='Kingdom of Collars'（仅接管现有窗口，不启动新进程）` → **`[08:09:24] 嵌入失败（游戏仍在独立窗口）：诊断强制嵌入失败（GTBOX_CDPEMBED_FORCE_FAIL=1）`** → **`回退为独立窗口：关闭宿主但不结束游戏；断开 CDP 后游戏继续运行`** → `MZ CDP 嵌入宿主回退：Kingdom of Collars：嵌入失败（诊断强制嵌入失败（GTBOX_CDPEMBED_FORCE_FAIL=1）），将关闭宿主并断开 CDP，游戏继续运行（不结束进程；可改用仅打开/启动游戏后附加运行）` → **`[08:09:26] 回退：已断开 CDP，游戏继续运行（未结束本次启动的游戏进程）`** → `MZ CDP 嵌入宿主已关闭（回退）：Kingdom of Collars（断开 CDP，游戏继续运行，未结束进程）` → `MZ CDP 嵌入宿主已关闭：Kingdom of Collars（回退：断开 CDP，游戏继续运行）`。
- 结果：`fallbackLogged=True`；`hostExit=0`；`hostWindowGone=True`；`GTBox.exe`=0；**`Game.exe` 10 个进程存活**（+2s tasklist；回退设计=游戏继续独立运行）；审计 finally 清理本次 Game.exe 后残 0（`gameProcsAfterAuditCleanup` 空）；Kingdom 清单 **1753/1,144,631,692B same=true**；elapsed 约 35s。

## 3. 真机 B：正常路径暖轮回归（`warm2`；H 1.88.81；正常无 FORCE_FAIL；隔离 data；译文项目 3 条菜单术语复制到隔离 data/projects；不写 plugins.js）
- hostPid 25320；宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）` hwnd 10489894 [320,110,1600,970]；`embedded=True`、`embedFailedEarly=False`。
- 日志：`[08:14:40] 启动…` → `[08:14:44] 已附加 CDP：…/index.html（端口 57889，PID 8992）` → 译文注入（3 条）→ 作弊面板 17168 字符 → 找到主窗口 → `已嵌入游戏窗口`。
- 宿主 OCR：初始 `… 新 游 戏 继 续`（中文命中 新游戏、继续）；翻译关后 `New 6ame Continue Options`（英文命中 new/continue/options）；再开后 `… 新 游 戏`（中文命中 新游戏）。
- 悬浮层“修改”页（操作入口=悬浮层按钮真点；真实状态=UIA 文本，宿主经 CDP 回读）：初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；点 `2×` → `… 游戏变速 ×2 · 非战斗 · 已修改 1 项`，日志 `[08:14:54] MZ CDP 悬浮层修改器：Kingdom of Collars：speed:2 → 已执行（游戏变速 ×2；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`；点 `1×` → `… ×1 · 已修改 0 项`（`[08:14:59]`）。
- 悬浮层“运行”页：点 `运行时翻译：开（点击关闭）` → `[08:15:06] 运行时翻译：关（恢复原文）` → 宿主 OCR 英文；`[08:15:12]` 远端断开 → `[08:15:12] CDP 已自动重连（第 1 次）`（端口 57889）→ 点 `运行时翻译：关（点击开启）` → `[08:15:16] 运行时翻译：开` → 宿主 OCR 中文。
- 关闭宿主：`hostExit=0`；+2s `Game.exe`=0、`GTBox.exe`=0（`killGame:true` 正常路径未变）；Kingdom 清单 1753/1,144,631,692B same=true；elapsed 64.1s。
- 排查：首跑 `warm1` 仅在“翻译重开”一步 `toggleOn clicked=False`——快照 `proto-tmp-run2b-uia.json` 恰逢 08:10:50 远端断开/重连时抓到运行页动作面板重建中的空 Pane（悬浮层 RefreshActions 先清空再填充；审计抓取时序，Round120/121 同脚本均通过）；重跑 `warm2` 全通过（非产品缺陷）。

## 4. 门禁与状态
- Debug selftest **1783/1783**（`selftest-debug\logs\selftest-20261230-080032.log`）；H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-081740.log`）；CLI bridge PID 22832 / `echo:h-r123` / exit 0 / 324ms。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B；Kingdom 1753/1,144,631,692B same=true。
- H 安装 `1.88.81+998f0d01eb9cb06d6be4086044dc53b126f6e929`；E dist 1.88.77–81 五版（移除 1.88.76）；G/E 同步 clean；未 push（main `0375ae3f`，下次 Round125）；共享任务无 in_progress。

## 5. 边界与下一步
- 回退由诊断故障注入强制触发，未真实遇到 SetParent/全屏/NW 崩溃等真实嵌入失败；回退只是“关闭宿主 + 断开 CDP，游戏继续独立运行”，未自动切换到 ElectronHostController 悬浮工具栏/仅打开/OCR；加载条/取消仍未实现。
- 未测进入游戏/战斗/地图、其余修改器按钮、嵌入后输入/缩放/Alt+Enter/多轮冷启。
- Round124（下轮）：T3-C 原型收尾或 T3-B 补漏；Round125：推送节点（G/E clean、ff 同步、ls-remote 核对后从 E 镜像 origin main 推送；本地/E 将领先约 14+ 提交，含 1.88.72–1.88.81 之后至 Round124 的全部提交），不擅自 Release/签名。
