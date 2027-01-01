# Round342 T2 Stage2 M3.4 重启加固：固定缓冲、活动态二次 Init 负例、同进程第二会话（实验宿主，非 GTBox UI 验收）

- 日期：2027-01-01
- 轮次：文档 Round342（goal round 341 自动轮；审计 **r450**）
- 性质：**T2 Stage2 M3.4 真实 rux 隔离验证的收尾加固（注入主线/协议预研）**；操作入口仍是**实验宿主 `RealGameHarness`**，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r450-t2-stage2-m3-real-restart`（manifest **37** 文件，全部校验一致；`src/` 13 文件）

## 1. 本轮改动

### 1.1 Real 实验探针：移除 G1 路径的全局托管字符串

`experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` → 源码 **66,752B** SHA-256 `6f75a89862483b62dac5accd0439344583e01ed9828f166f65b1bd6239bb1cff`；DLL **238,080B** SHA-256 `eeb6382ae733de70c37028c61c546559702cbac7a9bfeaf911500b573c69d4f3`；仍 9 导出；主探针/产品资产仍 **40,960B** SHA-256 `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909`。

- `G1SidHex` 由 `AnsiString` 改为 **32 字符定长数组 + `G1SidLen`**；`G1StatePath` 改为 **256 字节定长数组 + `G1StatePathLen` + 终止符**；`G1SeenNonces`（1024 槽重放缓存）由 `AnsiString` 数组改为 **每槽 65 字节定长 + 长度**。
- 新增 `G1SidStr`/`G1SidEquals`；`G1Exchange`/`G1SendSignedResponse`/`G1RequestMacValid` 使用**当前线程局部快照**；`G1ThreadProc` 用 `G1SidEquals` 比较；`state_read` 用线程内 `StatePath` 副本调用 `DeleteFile`/`G1BuildStateRuby`/`G1ReadStateFile`。
- 消除上一轮“放弃指针”的每会话几十字节泄漏；G1 路径不再有全局托管字符串。
- **修复 `G1InitV2` 副作用顺序**：入口先检查 `AuthDisabled`（-2019）、`G1Active`（-2101）、`AuthReady`（-2102）、`G1Thread<>0`（-2106），通过后才写 `G1StatePath`；失败不再破坏活动首会话的状态路径。
- `GTBoxRgssDisable` 同时清空 `G1StatePath`/长度；`IsMultiThread` 保持在库初始化。

### 1.2 实验宿主：活动态负例 + 同进程第二会话 + 确定性关闭

`experimental/RgssG1M3/RealGameHarness.cs` → 源码 **46,573B** SHA-256 `d2d96390e71d183ad93b604448837c023f0477b4996acef216ef08316b52e5ef`；`Program.cs` 的 `real-game` 模式不变。

1. **活动态二次 `G1InitV2` 负例**：首会话仍活动时再调 `G1InitV2`，断言返回 **-2101**，随后 `state_read` 仍成功且 gold/开关/speed/摘要与 `restore_all` 后一致（验证状态路径未被破坏）。
2. **同进程第二会话**：首会话 `G1Stop=0` 后保持同一 rux 进程/同一探针模块，新建 token/server/channel 与 **新状态路径 `g1-state-2.json`**，再调用 `G1InitV2`，完成 ping/caps/state_read，并执行 `toggle_god` + `restore_all` 验证命令仍可用；随后再次 `G1Stop=0`。
3. **关闭策略**：真实运行发现**注入后的 rux 对 WM_CLOSE 行为不稳定**（前一轮 r449 有一次在 WM_CLOSE 后自行以 `3604547` 退出；其余多次需 WM_QUIT；直启裸 rux 标题/进图 WM_CLOSE 对照均退出码 0）。宿主改为**先向游戏线程发送 `WM_QUIT`**（主消息循环退出，进程退出码 0、无强杀）；若仍存活才回退 WM_CLOSE，最后才强杀。3 轮均为 `wm_quit(3)`、exit 0。

## 2. 真实 rux 隔离验证（3 轮独立进程/会话）

- 环境同上一轮：隔离 rux 副本、`RGSS300.dll`、`GTBOX_RGSS_INJECT=0`、APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE 重定向到 `runN/isolated-home`、不写游戏脚本/Game.ini；运行时 `GTBoxCheats` 由第二 Real 副本旧 AuthInit/AuthRun 纯内存注入（bootstrap 不属 G1 协议，不落盘）。
- 每轮 37 PASS / 0 FAIL；关键读回 3 轮一致：
  - 标题 `inGame=false/mapId=0/gold=0/cheatModule=false`；UP+ENTER 进入地图 **21「開始用真っ暗」**(0,7)，gold 0、cheatModule false；
  - 运行时模块注入后 cheatModule true；`gold_add_10000`→**10000**；`toggle_god`/`toggle_wall`/`toggle_no_encounter`→true；`speed_set 2→2`、`4→4`；`restore_all`→全复位、gold 保留 10000、modified 0；
  - 首会话 seq **21**；随后 **活动态二次 G1InitV2 = -2101**；`G1Stop=0` 且进程存活；
  - 第二会话：`G1InitV2=0`、ping/caps 通过、`seq=7`；`state_read` 保持 **地图21 / gold 10000 / cheatModule true / modified 0 / 摘要 `0a74f28d4c1a…`**；`toggle_god`→`1af7ec297e27…`；`restore_all`→`0a74f28d4c1a…`；
  - 第二次 `G1Stop=0`；主探针 `Disable=0`、bootstrap `Disable=0`；关闭 `wm_quit(3)`，退出码 **0**、无强杀、无残留。
- 进程：run1 PID **42832**（创建 UTC `2027-01-01T00:09:38Z`）、run2 PID **50424**（`00:09:48Z`）、run3 PID **5804**（`00:09:59Z`）；首/二会话 token、管道、状态路径均独立（报告见 `runN/real-run-report.json`）。
- 真实 Godot `%APPDATA%` 前后均 `2026-12-30 09:55:12Z`（本地 17:55）；rux 副本最新文件写入仍 **2026-12-21 13:23:47**，无 `Scripts.gtbox.rvdata2`。

## 3. 验证结果

- 真实 rux：**3×37 PASS / 0 FAIL**、exit 0（外部耗时 10,684 / 10,555 / 10,757 ms）。
- 假 RGSS 路径（r444 `RGSS301.dll` + `g1_m3_real_host.exe` + 最终 Real DLL）：**3×9 PASS / 0 FAIL**、exit 0（2,673 / 2,248 / 2,364 ms）。
- C# 实验项目默认回归：**3×77 PASS / 0 FAIL**、exit 0（2,931 / 3,011 / 2,902 ms）。
- r443 stub 回归：**23 PASS / 0 FAIL**（2,141 ms）。
- 审计 r450：`src/`（13 文件）、Real DLL、3 轮 run 目录、回归输出、`verification.json`、`manifest-sha256.txt`（37 文件）；`all_run_sets_ok=true`。

## 4. 只读审查结论（子代理 `real-probe-lifetime-review`）

审查基于上一轮 r446 副本（未改文件），确认：
- 固定缓冲改造方向正确；除 `G1SidHex`/`G1StatePath` 外，`G1SeenNonces` 是**仅剩的全局托管字符串**，第二会话启动时 `:= ''` 正是跨线程释放路径（本轮已改固定缓冲并实测通过）。
- `G1InitV2` 先写 `G1StatePath` 后检查 `AuthDisabled/AuthReady/G1Active` 是确定的副作用缺陷（本轮已加前置检查并加负例）。
- G1Stop 的 `SetEvent → WaitThread → CloseHandle` 顺序正确；join 超时不关闭句柄/不清 key。
- 仍存在的潜在问题（本轮未修）：
  1. `G1Init/G1InitV2/G1Stop/Disable` 无生命周期互斥，并发调用可能重复关闭句柄或与旧线程交错。
  2. `G1ReadExact/G1WriteExact` 在 `CancelIoEx` 后若 IoEvent 500ms 未完成会进入无限等待；若取消永不完成，G1Stop 每次 `-2106`、Disable 无法完成。
  3. `EvalOnMainThreadRaw` 的 `SendMessageTimeoutA` 超时后旧回调仍可能运行，与下一次调用共享 `ScriptBuf/EvalDone/OldProc`，存在窗口过程链错乱风险。
  4. `G1Stop` 后、`Disable` 前旧无认证入口 `GTBoxRgssRun`/`GTBoxAgentProcess` 会重新放行；若产品要求“统一认证后永不回退”，需要加模式锁。
  5. `GTBoxRgssRunAuth` 的 HMAC 全局缓冲不在 `G1EvalCs` 保护内（多远程线程并发 AuthRun 的潜在竞争；本轮未触发）。
  6. 状态文件若删除失败可能读到上次 JSON；当前第二会话使用独立路径，但生产化应检查删除/加会话标识。
  7. 状态路径仍仅支持 ASCII（0x20..0x7E）；非 ASCII 用户路径会在 `G1InitV2` 返回 -2100。
- 另：审查建议的 “G1Stop 后旧入口重新放行” 本轮作为**已知边界**记录，未改变语义（Stop 允许重建 G1 会话；Disable 才永久锁定）。

## 5. 未完成/下一步

- 本轮仅固定缓冲/重启/负例/关闭策略加固；**仍未实现**：生命周期互斥、取消完成有界等待、EvalOnMainThread 超时后回调隔离、旧入口模式锁、`WM_APP+78` 单槽队列、`PostMessage` 取消、UI 等待1000ms/执行5000ms、`busy|unknown`、Unicode 状态路径、G1Stop `-2106` 失败注入/并发/长 Eval 压测、1024 nonce 满额/TTL 边界压力。
- **不是 GTBox UI 作弊验收**；未验证真实无敌/穿墙/不遇敌/移速效果、F8 面板、实时地图/字体 fallback。
- 产品 `RgssInjectionClient`/`RgssAudit`/`GTBox.Core` 未改；`TryVerifyForRequest`/审计/密钥副本清零提升到 Core、M4 默认 OFF 灰度未做；未推送/未 Release/未签名（非节点，下一 Round345）。
- 下一步建议顺序：①生命周期互斥 + 旧入口模式锁 + 取消有界等待；②`WM_APP+78` 队列/取消/`busy|unknown` 与长 Eval 测试；③Unicode 状态路径；④把审计/密钥清零提升到 Core 并评估 M4 默认 OFF，再回到真正 GTBox UI 按钮/UIA 作弊验收路线。
