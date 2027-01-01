# Round343 T2 Stage2 M3.4 生命周期加固：互斥锁、G1 模式锁、陈旧状态文件失败关闭（实验宿主，非 GTBox UI 验收）

- 日期：2027-01-01
- 轮次：文档 Round343（goal round 342 自动轮；审计 **r452**）
- 性质：**T2 Stage2 M3.4 生命周期加固（注入主线/协议预研）**；操作入口仍是**实验宿主 `RealGameHarness`**，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r452-t2-stage2-m3-lifecycle`（manifest **37** 文件，全部一致；`src/` 13 文件）

## 1. 本轮改动

### 1.1 Real 实验探针：入口互斥 + G1 模式锁 + 状态文件失败关闭

`experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` → 源码 **69,090B** SHA-256 `8864ce6acd2d7605d536b350fa09acea911631e5ce6e7549322e02625dc1578f`；DLL **239,616B** SHA-256 `7ddeb325b49a77a8d2a621c2f3f56c604b56ab3efae07e65bc599f4926511beb`；仍 9 导出；主探针/产品资产仍 **40,960B** SHA-256 `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909`。

1. **递归生命周期锁 `G1LifecycleCs`**（库 `begin` 初始化）：8 个导出 `AuthInit`/`RunAuth`/`G1Init`/`G1Stop`/`G1InitV2`/`Run`/`Disable`/`AgentProcess` 改为薄包装，全部 `EnterCriticalSection(G1LifecycleCs)` → 调用 `*Impl` → `finally LeaveCriticalSection`；`G1InitV2Impl→G1InitImpl`、`DisableImpl→G1StopImpl` 用内部实现避免多余递归。G1 管道线程与窗口 Eval 回调**不取**此锁（避免与 G1Stop join 互锁）。用于消除 Init/Stop/Disable/AuthRun 并发时重复关句柄和旧线程/新会话交错。
2. **`G1ModeUsed` 永久模式锁**：G1 首次真正启动时置真；此后旧无认证 `GTBoxRgssRun`、`GTBoxAgentProcess` 返回 `-2013`/100009，`AuthInit` 在 G1 停止后返回 `-2019`（活动时仍先返回 `-2020`，保留既有 `AUTH_AFTER_G1=-2020` 断言），`RunAuth` 返回 `-2013`；但 **`G1InitV2` 二次会话仍允许**。`G1ResetState` 不清 `G1ModeUsed`。
3. **状态文件失败关闭**：`state_read` 删除旧 `StatePath` 时，若文件仍存在且 `DeleteFile` 失败，直接返回 `unavailable`，不再冒险读取旧 JSON（旧实现忽略删除失败）。
4. 保留上一轮固定缓冲（`G1SidHex`/`G1StatePath`/`G1SeenNonces`）与活动态 `G1InitV2` 前置检查。

### 1.2 实验宿主：旧入口/Auth 负例

`experimental/RgssG1M3/RealGameHarness.cs` → **47,244B** SHA-256 `2666a608f9e2614dbfbf2e3d3ecb8847227a237411a42b9e83a468fb0ba504b4`；`Program.cs` 不变。

- 在首会话 `G1Stop=0` 后、第二会话前新增：
  - 远程调用 `GTBoxRgssRun("1")`，断言 **-2013**（G1 使用后旧无认证入口不可用）；
  - 远程调用 `GTBoxRgssAuthInit(32B key)`，断言 **-2019**（停止后也不能切回 Auth 模式）。
- 保留上一轮活动态二次 Init 负例（-2101 且首会话摘要不变）与同进程第二会话（新 token/server/channel/新状态文件；G1InitV2=0、seq=7、状态保持、toggle_god/restore_all、二次 G1Stop=0）。
- 关闭仍为 WM_QUIT 优先（`wm_quit(3)`，exit 0，无强杀）。

## 2. 真实 rux 隔离验证（3 轮独立进程/会话）

- 环境同前：隔离 rux 副本、`RGSS300.dll`、`GTBOX_RGSS_INJECT=0`、APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE 重定向到 `runN/isolated-home`、不写游戏脚本/Game.ini；运行时 `GTBoxCheats` 由第二 Real 副本旧 AuthInit/AuthRun 纯内存注入（bootstrap 不属 G1 协议，不落盘）。
- 每轮 **39 PASS / 0 FAIL**，3 轮关键值一致：
  - 标题 → 地图 **21「開始用真っ暗」**(0,7)、gold 0→10000、god/wall/noenc true、speed2/4、`restore_all` 复位保留 10000、首会话 seq **21**；
  - 活动态二次 `G1InitV2` = **-2101**，随后 `state_read` 摘要仍 `0a74f28d4c1a…`；
  - 首会话 `G1Stop=0` 且进程存活；旧 `GTBoxRgssRun` = **-2013**；`GTBoxRgssAuthInit` = **-2019**；
  - 第二会话：`G1InitV2=0`、seq **7**、`state_read` 保持 map21/gold10000/cheatModule true/摘要 `0a74f28d4c1a…`；`toggle_god`→`1af7ec297e27…`、`restore_all`→回 `0a74f28d4c1a…`；
  - 第二次 `G1Stop=0`；主探针 `Disable=0`、bootstrap `Disable=0`；`wm_quit(3)`、退出码 **0**、无强杀、无残留。
- 进程：run1 PID **49120**（创建 UTC `2027-01-01T00:26:36Z`）、run2 PID **22760**（`00:26:46Z`）、run3 PID **48472**（`00:26:57Z`）；首/二会话 token、管道、状态路径独立。
- 真实 `%APPDATA%\Godot` 前后均 `2026-12-30 09:55:12Z`（本地 17:55）；rux 副本最新文件写入仍 **2026-12-21 13:23:47**，无 `Scripts.gtbox.rvdata2`。

## 3. 验证结果

- 真实 rux：**3×39 PASS / 0 FAIL**、exit 0（外部耗时 10,741 / 10,564 / 10,625 ms）。
- 假 RGSS 路径（r444 `RGSS301.dll` + `g1_m3_real_host.exe` + 最终 Real DLL）：**3×9 PASS / 0 FAIL**；`AUTH_AFTER_G1=-2020`、`G1_INIT=0`、`G1_STOP=0`、`ALL_OK=True` 保持。
- C# 实验项目默认回归：**3×77 PASS / 0 FAIL**。
- r443 stub 回归：**23 PASS / 0 FAIL**。
- 审计 r452：`src/`（13 文件）、Real DLL、3 轮 run 目录、回归输出、`verification.json`、`manifest-sha256.txt`（37 文件）；`all_run_sets_ok=true`。

## 4. 上一轮只读审查风险的处置

| 审查项 | 本轮状态 |
|---|---|
| 生命周期入口无互斥 | **已加递归 `G1LifecycleCs`**（8 个导出统一包装）；但并发压力测试未做 |
| G1Stop 后旧无认证入口重新放行 | **已加 `G1ModeUsed` 永久锁**：旧 Run/AgentProcess -2013/100009、AuthInit -2019、RunAuth -2013；G1InitV2 仍可重启；真实 3 轮与 fake 9/9 验证 |
| AuthRun HMAC 全局缓冲不在 G1 锁内 | `RunAuth` 现由 `G1LifecycleCs` 串行保护；未做多远程线程并发 AuthRun 压力测试 |
| 状态文件删除失败陈旧读 | **已改失败关闭**：存在且删除失败→`unavailable`；未做强制删除失败注入测试 |
| `G1InitV2` 先写路径后检查 | 上一轮已加前置检查；本轮继续保留负例 |
| `G1SeenNonces` 跨线程释放 | 上一轮已固定缓冲；本轮无回退 |

**仍未处理/未验证**：
- `CancelIoEx` 后若 IoEvent 500ms 未完成仍进入无限等待；取消永不完成会让 G1Stop 持续 `-2106`、Disable 无法完成。
- `EvalOnMainThreadRaw` 的 `SendMessageTimeoutA` 超时后旧回调仍可能执行，与下一次调用共享 `ScriptBuf/EvalDone/OldProc`；尚未实现 `WM_APP+78` 单槽队列、`busy`/`timeout_not_started`/`unknown` 区分与 `PostMessage` 非阻塞投递。
- 生命周期锁没有并发 Init/Stop/Disable 压测；G1Stop 若遇到在途长 Eval（最长 5s）仍可能 1.5s join 超时返回 `-2106`。
- `StatePath` 仍仅 ASCII（0x20..0x7E）；未实现 Unicode 路径、G1Stop 失败注入、1024 nonce 满额/TTL 边界压力、看门狗/冷热多轮。
- 未验证真实无敌/穿墙/不遇敌/移速效果、F8 面板、实时地图/字体 fallback；**不是 GTBox UI 作弊验收**。
- 产品 `RgssInjectionClient`/`RgssAudit`/`GTBox.Core` 未改；未推送/未 Release/未签名（非节点，下一 Round345）。
- 本轮派出的只读子代理已返回 **M3.5 主线程队列设计审查**：建议独立短持有 `G1QueueCs` + `WM_APP+78` 单槽队列（代号/状态/截止时间三重校验）、1000ms pending 超时→`timeout_not_started`、5000ms running 超时→`unknown`、G1Stop 只取消 pending 不取消 running；先补假 RGSS 延迟/消息泵暂停与 C# `busy`/`timeout_not_started`/已应用后 unknown 测试，再上真实 rux。完整审查见 [设计审查-T2-Stage2-M3.5-主线程队列-2027-01-01.md](设计审查-T2-Stage2-M3.5-主线程队列-2027-01-01.md)；本轮未改队列代码。

## 5. 下一步

1. 按 M3 设计 §6 实现 **WM_APP+78 单槽队列**：独立完成事件、1000ms 等待 UI 取走超时（`timeout_not_started`，不执行）与执行 5000ms 超时（`unknown`，保持执行/结果缓冲）、`PostMessage` 取消/停止语义；把旧 `WM_APP+77` 的 `SendMessageTimeout` 回调重叠问题纳入设计。
2. 补并发 Init/Stop/Disable、G1Stop `-2106` 注入、长 Eval/取消完成测试；评估用有界等待/安全 OVERLAPPED 生命周期替代无限等待。
3. 状态路径 Unicode/UTF-16；状态文件删除失败注入测试。
4. 评估把 `TryVerifyForRequest`/审计/密钥副本清零提升到 `GTBox.Core`，再推进 M4 默认 OFF 与真正 GTBox UI 按钮/UIA 作弊验收。
