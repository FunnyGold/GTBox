# Round360 T2 Stage2 M3.5：生命周期多线程并发压力（8 线程混合 400 调用 + 并发 G1Stop/Disable）

- 日期：2027-01-01
- 轮次：文档 Round360（goal round 359 自动轮；审计 **r485**）
- 性质：**T2 Stage2 M3.5 生命周期并发压力验证（实验夹具/协议预研）**；操作入口是实验测试 `FpcLifecycleStressTests` + 假 RGSS/测试宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r485-t2-stage2-m3-lifecycle-stress`（manifest **103** 文件全部一致；`src/` 24、`fixtures/` 10）

## 1. 本轮改动

- 新增 `experimental/RgssG1M3/FpcLifecycleStressTests.cs` → **8,559B** SHA-256 `2750015458f2633ced2b14708e8516d354a03f6c16fe815956f69cec1de7b24d`（13 项）；`Program.cs` → **28,639B** SHA-256 `2478de2e3294b3b6fc9ab004268cbbfdc0a4557287d7e36752e763d17e903de7`：新增 `fpc-lifecycle` 模式。
- 新增测试宿主 `g1_m3_lifecycle_host.lpr/.exe`（212,480B SHA `f004ab05758c3299642e73c11aaebfb23188ea43e7991b194ce287caf76fff2f`）：
  1. 加载假 RGSS301 与实验探针，`GTBoxRgssG1InitV2` 建立会话；写 ready 标记并泵消息直到 go 文件；
  2. **阶段1**：8 个线程（4 种模式各 2 个）并发各 50 次调用：
     - `GTBoxRgssG1InitV2(@Cfg)`：期望 `-2101`（活动拒绝）或 `-2107`（有界锁忙）；
     - `GTBoxRgssAuthInit`：期望 `-2020`（G1 活动时 Auth 拒绝）；
     - `GTBoxRgssRun('1')`：期望 `-2013`（旧未认证入口拒绝）；
     - `GTBoxRgssG1IsStub`：期望 `0`；
     共 **400 次**调用，汇总每个线程 mismatch。
  3. **阶段2**：8 个线程同时调用 `GTBoxRgssG1Stop` 各 1 次，期望全部 `0`；
  4. **阶段3**：8 个线程同时调用 `GTBoxRgssDisable` 各 1 次，期望全部 `0`；
  5. 随后 `AuthInit`、`G1InitV2` 均期望 `-2019`；写 `.result` 文件，泵消息至 stop 文件后再次 `G1Stop` 并退出。
- 探针未改：源码仍 84,518B SHA `2c8b0a78…e3b8ea`；DLL 243,712B SHA `6ae68158…34a68ed1`；`RealGameHarness.cs` 未改（67,445B SHA `04536c1c…905a2c0`）；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r485）

- **lifecycle 并发压力 3×13 PASS**（2,363 / 2,242 / 2,221 ms）：
  - 阶段1 **400 次调用 mismatch=0**（`G1InitV2` 返回 -2101/-2107、`AuthInit` -2020、`Run` -2013、`G1IsStub` 0）；
  - 阶段2 8 线程并发 `G1Stop`：**8 次全部 0，mismatch=0**；
  - 阶段3 8 线程并发 `Disable`：**8 次全部 0，mismatch=0**；
  - 禁用后 `AuthInit=-2019`、`G1InitV2=-2019`；`STUB_MODE=0`、`AUTH_AFTER_G1=-2020`；
  - 宿主 `G1_STOP=0`、`ALL_OK=True`、exit 0、stderr 空；每轮均无死锁/崩溃/残留。
- **真实 rux 默认模式 3×68 PASS**（PID 60588 / 51704 / 65228；20,347 / 19,805 / 19,805 ms；`wm_quit(1)` exit0；Unicode StatePath 断言保持）。
- **真实 rux running-disable（sleep 6）3×71 PASS**（PID 63824 / 62296 / 28820；25,675 / 25,710 / 25,674 ms）：-2106 1500/1500/1501ms；EOF 6004/6004/6003ms；第二次 Disable 3/4/4ms→0。
- **真实 rux running-disable-fast（sleep 3）3×71 PASS**（PID 63276 / 63268 / 54820；22,757 / 22,798 / 22,944 ms）：-2106 1501/1501/1500ms；EOF 3011/3009/3004ms；第二次 Disable 3/4/4ms→0。
- 回归：nonce 配额/TTL **3×14**（39,471 / 38,932 / 38,856 ms；窗口 5,813/5,698/5,701ms、TTL 后首次恢复、宿主 waited 37016/36890/36906ms）；initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r485-t2-stage2-m3-lifecycle-stress`，manifest **103** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 生命周期压力阶段是**分离的**（先并发只读/拒绝调用，再并发 Stop，再并发 Disable），未测试并发 `G1Stop` 与 `G1InitV2` 重连混合竞争；使用**假 RGSS 宿主**，未在真实 rux 上重复压力。
- 其他仍未验/未修：`CancelIoEx` 取消后 500ms 仍未完成的极端驱动 I/O（正常取消路径已覆盖、极端分支仅代码检查）；跨模块 bootstrap 旧 +77 共存；补充平面/代理对/emoji/超长/UNC Unicode 状态路径；Disable 约 1.5s 临界竞争；真实效果/F8/实时地图。
- 仍为实验夹具/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round365**）。

## 4. 下一步

1. 评估跨模块 bootstrap 旧 +77 与 G1 +78 子类共存（顺序/交错）；补充 Unicode 代理对/长路径、运行中 Disable 1.5s 临界竞争。
2. 评估 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF。
3. 下一推送节点 **Round365**；最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
