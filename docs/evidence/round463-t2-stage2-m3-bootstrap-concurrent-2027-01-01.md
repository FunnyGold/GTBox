# Round363 T2 Stage2 M3.5：G1 慢 Eval 运行期间并发 bootstrap 旧 AuthRun（+77/+78 真正交错）

- 日期：2027-01-01
- 轮次：文档 Round363（goal round 362 自动轮；审计 **r491**）
- 性质：**T2 Stage2 M3.5 跨模块并发子类交错验证（实验宿主/实验探针协议预研）**；操作入口是 `RealGameHarness`（实验宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r491-t2-stage2-m3-bootstrap-concurrent`（manifest **103** 文件全部一致；`src/` 24、`fixtures/` 10）

## 1. 本轮改动

- `experimental/RgssG1M3/RealGameHarness.cs` → **73,180B** SHA-256 `5c2fd3fe26da0dbd0e2869d81d258f35cbb6bdf49f1eccd0cc7b17673489cc5a`。
- 在首会话慢 Eval 测试（5c）中加入真正的并发交错：
  1. 写入 `sleep 6` 触发文件；将 G1 `toggle_god` 放入后台 Task 执行；
  2. 等待 300ms 后，**并发**调用 bootstrap 旧探针的 `AuthRun("::GTBoxCheats.god?")`（走 WM_APP+77，旧 `EvalOnMainThread` 以 5s `SendMessageTimeout` 等窗口线程）；
  3. G1 慢 Eval 正在窗口线程执行 `sleep 6`，所以旧 AuthRun 应在约 5s 超时并返回 **-1003**（`EvalDone=false`），不得成功执行脚本；
  4. 随后 G1 命令按原路径：约 5s `unknown`、`Unknown=true`、变更被阻止、立即 `state_read` 得 `busy`、等待后 `state_read` 见 god=true/modified=1、`restore_all` 复位；
  5. 恢复后再调用一次 bootstrap `AuthRun("::GTBoxCheats.god?")`，期望返回 **0**，证明旧/新子类链均恢复完好。
- 新增断言 3 项：并发 bootstrap AuthRun 返回 -1003；其耗时约 5000ms（4500–6500）；恢复后再调返回 0。
- 探针未改：源码仍 84,518B SHA `2c8b0a78…e3b8ea`；DLL 243,712B SHA `6ae68158…34a68ed1`；`Program.cs` 未改：28,639B SHA `2478de2e…3de7`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r491）

- **真实 rux 默认 3×77 PASS**（PID 65168 / 59760 / 61196；20,365 / 20,111 / 20,148 ms；`wm_quit(1)` exit0）：
  - 并发 bootstrap AuthRun 均返回 **-1003**，耗时 **5005 / 5006 / 5005 ms**；G1 慢 Eval unknown/busy/完成核对/`restore_all` 全部通过；恢复后再调 bootstrap AuthRun 均返回 **0**；
  - 顺序 bootstrap 共存、Unicode 长路径（196 UTF-16 码元含 emoji）等断言保持通过。
- **真实 rux running-disable（sleep 6）3×80 PASS**（PID 42196 / 66212 / 51080；26,246 / 26,132 / 26,175 ms）：
  - 并发 bootstrap 交错 True；运行中 Disable -2106 1500/1501/1501ms；EOF 6006/6006/6006ms；第二次 Disable 5/3/4ms→0。
- **真实 rux running-disable-fast（sleep 3）3×80 PASS**（PID 64504 / 57396 / 61728；23,249 / 23,216 / 23,179 ms）：
  - 并发 bootstrap 交错 True；运行中 Disable -2106 1500/1500/1500ms；EOF 3011/3007/3010ms；第二次 Disable 4/3/4ms→0。
- 回归：lifecycle **3×13**（2,354/2,300/2,280ms）、nonce **3×14**（39,430/38,910/38,816ms）、initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r491-t2-stage2-m3-bootstrap-concurrent`，manifest **103** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 并发交错仅覆盖“G1 **running 慢 Eval** 期间旧 AuthRun（+77）超时”这一种组合；未测 G1 命令 **pending** 阶段并发 +77、G1 Disable/Stop 过渡期间并发 +77、以及两个慢命令互相竞争等多种组合。
- 该场景旧 AuthRun 按设计超时返回 **-1003**（不执行脚本），并非并发成功执行；它验证了子类链在超时/恢复后仍完好。
- 其他未验/未修：`CancelIoEx` 取消后 500ms 仍未完成的极端驱动 I/O、Unicode 接近 255/MAX_PATH/UNC/多 emoji、Disable 约 1.5s 临界竞争、真实效果/F8/实时地图。
- 仍为实验宿主/实验探针/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round365**）。

## 4. 下一步

1. 评估 G1 pending 状态并发 +77、Disable/Stop 过渡并发 +77；再补充 Unicode 接近上限/多代理对/UNC 与 1.5s 临界竞争。
2. 评估 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF。
3. 下一推送节点 **Round365**；最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
