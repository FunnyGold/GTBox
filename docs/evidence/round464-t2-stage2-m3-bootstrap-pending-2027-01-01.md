# Round364 T2 Stage2 M3.5：G1 命令 pending（窗口线程暂停）期间并发 bootstrap 旧 AuthRun（+77/+78）

- 日期：2027-01-01
- 轮次：文档 Round364（goal round 363 自动轮；审计 **r493**）
- 性质：**T2 Stage2 M3.5 跨模块并发 + 主线程暂停 pending 组合验证（实验宿主/实验探针协议预研）**；操作入口是 `RealGameHarness`（实验宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r493-t2-stage2-m3-bootstrap-pending`（manifest **103** 文件全部一致；`src/` 24、`fixtures/` 10）

## 1. 本轮改动

- `experimental/RgssG1M3/RealGameHarness.cs` → **74,836B** SHA-256 `85af200c1e7797eee79d331cc2b4e3615846a6b4b79528ff119f243e0ba67b11`。
- 在首会话主线程暂停 pending 测试（5b）中加入并发旧 bootstrap AuthRun：
  1. 暂停可见游戏窗口线程；
  2. 后台 Task 发送 G1 `toggle_god`（进入队列 pending，窗口线程不取消息）；
  3. 等待 300ms 后，**并发**调用旧 bootstrap 探针 `AuthRun("::GTBoxCheats.god?")`（WM_APP+77，旧 `SendMessageTimeout` 5s 等待窗口线程）；
  4. G1 约 1s 返回 `timeout_not_started`；`finally` 恢复窗口线程；
  5. 恢复后等待 bootstrap AuthRun 返回：预期 **0**（窗口线程恢复后处理旧 +77，脚本正常执行）；记录其等待耗时（约 705–713ms）；
  6. 再 `state_read` 验证晚到 `WM_APP+78` 仍因代号不符未执行（god=false、modified=0、gold 不变），随后显式重试只执行一次、`restore_all` 复位。
- 新增断言 2 项：pending 并发 bootstrap AuthRun 恢复后返回 0；其等待耗时 300–3500ms。默认 77→**79**，running/fast 80→**82**。
- 探针未改：源码仍 84,518B SHA `2c8b0a78…e3b8ea`；DLL 243,712B SHA `6ae68158…34a68ed1`；`Program.cs` 未改：28,639B SHA `2478de2e…3de7`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r493）

- **真实 rux 默认 3×79 PASS**（PID 49020 / 66460 / 58400；20,287 / 20,209 / 20,051 ms；`wm_quit(1)` exit0）：
  - G1 pending 超时约 1s；并发 bootstrap AuthRun 恢复后均返回 **0**，等待 **705 / 710 / 710 ms**；
  - 晚到 +78 不执行、显式重试只执行一次、restore 复位；
  - 慢 Eval 期间并发 bootstrap AuthRun 仍 -1003（约 5s）；Unicode 长路径（193 UTF-16 码元含 emoji）与顺序共存断言保持。
- **真实 rux running-disable（sleep 6）3×82 PASS**（PID 43936 / 60552 / 56196；26,155 / 26,241 / 26,155 ms）：
  - pending 并发 bootstrap 等待 713 / 713 / 708ms；-2106 1500/1501/1501ms；EOF 6007/6008/6009ms；第二次 Disable 5/3/4ms→0。
- **真实 rux running-disable-fast（sleep 3）3×82 PASS**（PID 65040 / 39584 / 67176；23,125 / 23,149 / 23,191 ms）：
  - pending 并发 bootstrap 等待 703 / 709 / 710ms；-2106 1500ms×3；EOF 3006/3009/3010ms；第二次 Disable 4/3/4ms→0。
- 回归：lifecycle **3×13**（2,332/2,283/2,278ms）、nonce **3×14**（39,364/38,922/38,967ms）、initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r493-t2-stage2-m3-bootstrap-pending`，manifest **103** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 并发 +77 目前覆盖：G1 running 慢 Eval 期间（旧 AuthRun 5s 超时 -1003）与 G1 pending（窗口线程暂停）期间（恢复后成功 0）；**未测** G1 Disable/Stop 过渡期间并发 +77，以及其他多命令/多窗口组合。
- pending 期间旧 AuthRun 的“成功”发生在窗口线程恢复之后，属于恢复后的顺序执行；它验证了 +77/+78 在 pending 队列与子类切换下都不丢消息、不误执行晚到 +78。
- 其他未验/未修：`CancelIoEx` 取消后 500ms 仍未完成的极端驱动 I/O、Unicode 接近 255/MAX_PATH/UNC/多 emoji、Disable 约 1.5s 临界竞争、真实效果/F8/实时地图。
- 仍为实验宿主/实验探针/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一 Round365 为推送节点**）。

## 4. 下一步

1. **Round365 推送节点**：核对 G/E clean、ff 同步、远端 main、H 与 E dist，从 E 推送 GitHub main 并记录范围。
2. 推送后继续：Disable/Stop 过渡并发 +77、`CancelIoEx` 极端路径、Unicode 近上限/UNC/多 emoji、1.5s 临界竞争；评估 Core 提升与 M4。
3. 最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
