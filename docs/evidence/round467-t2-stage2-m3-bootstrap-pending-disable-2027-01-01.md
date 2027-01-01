# Round367 T2 Stage2 M3.5：G1 pending Disable 后窗口线程仍暂停期间并发 bootstrap 旧 AuthRun（+77/+78）

- 日期：2027-01-01
- 轮次：文档 Round367（goal round 366 自动轮；审计 **r497**）
- 性质：**T2 Stage2 M3.5 pending Disable 过渡 + 并发 bootstrap 旧 AuthRun 组合验证（实验宿主/实验探针协议预研）**；操作入口是 `RealGameHarness`（实验宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r497-t2-stage2-m3-bootstrap-pending-disable`（manifest **103** 文件全部一致；`src/` 24、`fixtures/` 10）

## 1. 本轮改动

- `experimental/RgssG1M3/RealGameHarness.cs` → **78,509B** SHA-256 `a7797d8cc59b7f332127a3a478501504ec62199dce97ce47f0a487fc73bd08ea`。
- 在默认模式 pending Disable（第二会话）中增加并发旧 bootstrap AuthRun：
  1. 暂停可见窗口线程；后台发送 G1 `toggle_god`（队列 pending）；200ms 后远程 `Disable` 返回 0（G1Stop 取消 pending、恢复窗口过程）；
  2. **在 `Disable` 已返回 0、窗口线程仍暂停时**启动旧 bootstrap `AuthRun("::GTBoxCheats.god?")`（WM_APP+77）——此时 G1 子类已恢复为原游戏窗口过程，旧探针安装自己的子类并等待窗口线程；
  3. `finally` 恢复窗口线程；旧 AuthRun 在恢复后应成功返回 **0**（实测 300–301ms）；
  4. 之后 `AuthInit`/`G1InitV2` -2019 等保持通过。
- 新增断言 2 项：恢复后旧 AuthRun 返回 0；其等待耗时 0–3000ms。默认 79→**81**；running 85、fast 82 不变。
- 探针未改：源码仍 84,518B SHA `2c8b0a78…e3b8ea`；DLL 243,712B SHA `6ae68158…34a68ed1`；`Program.cs` 未改：28,639B SHA `2478de2e…3de7`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r497）

- **真实 rux 默认 3×81 PASS**（PID 31892 / 46960 / 67892；20,128 / 20,188 / 20,225 ms；`wm_quit(1)` exit0）：
  - pending Disable 并发 bootstrap AuthRun 恢复后均返回 **0**，等待 **300 / 300 / 301 ms**；
  - 在途 G1 命令仍仅 EOF 不误报 ok；晚到 +78 不执行；`AuthInit/G1InitV2` -2019；pending 超时并发 +77、慢 Eval 并发 +77、Unicode 长路径/emoji、顺序共存等保持通过。
- **真实 rux running-disable（sleep 6）3×85 PASS**（PID 68104 / 66588 / 67904；26,195 / 26,266 / 26,184 ms）：Disable 过渡并发 AuthRun -1003 等待 5708/5706/5705ms、过渡后 AuthRun 0 等保持。
- **真实 rux running-disable-fast（sleep 3）3×82 PASS**（PID 68516 / 47644 / 48452；23,404 / 23,200 / 23,215 ms）。
- 回归：lifecycle **3×13**（2,358/2,273/2,275ms）、nonce **3×14**（39,447/38,922/38,810ms）、initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r497-t2-stage2-m3-bootstrap-pending-disable`，manifest **103** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 并发 +77 目前覆盖：G1 running 慢 Eval（-1003）、G1 pending（恢复后 0）、running Disable 过渡（-1003）、pending Disable 后（恢复后 0）；**未测** G1 `Stop`（非 Disable）过渡期间并发 +77、running Disable 与 pending 命令同时的组合，以及多次交错。
- 本轮 pending Disable 并发 AuthRun 是在 G1 Disable 返回 0 之后、窗口线程恢复之前启动，避开了 G1Stop 子类重置与旧 AuthRun 子类安装的直接竞争；它验证的是 Disable 已完成、线程仍暂停下旧探针可安装/恢复子类并成功执行。
- 其他未验/未修：`CancelIoEx` 取消后 500ms 仍未完成的极端驱动 I/O、Unicode 接近 255/MAX_PATH/UNC/多 emoji、Disable 约 1.5s 临界竞争、真实效果/F8/实时地图。
- 仍为实验宿主/实验探针/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round375**）。

## 4. 下一步

1. 评估 G1 Stop 过渡期间并发 +77（需处理/验证 G1 子类重置与旧探针子类竞争）；补充 Unicode 接近上限/UNC/多 emoji 与 1.5s 临界竞争。
2. 评估 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF。
3. 下一推送节点 **Round375**；最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
