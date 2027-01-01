# Round366 T2 Stage2 M3.5：G1 running Disable 过渡期间并发 bootstrap 旧 AuthRun（+77/+78）

- 日期：2027-01-01
- 轮次：文档 Round366（goal round 365 自动轮；审计 **r495**）
- 性质：**T2 Stage2 M3.5 运行中 Disable 过渡 + 并发 bootstrap 旧 AuthRun 组合验证（实验宿主/实验探针协议预研）**；操作入口是 `RealGameHarness`（实验宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r495-t2-stage2-m3-bootstrap-disable`（manifest **103** 文件全部一致；`src/` 24、`fixtures/` 10）

## 1. 本轮改动

- `experimental/RgssG1M3/RealGameHarness.cs` → **76,924B** SHA-256 `d694da7881e3868bf75ba1a98c4b5c832b8d19bdd097a4b119e999d264f134c7`。
- `running-disable`（sleep6）收尾增加 Disable 过渡期间并发 bootstrap 旧 AuthRun：
  1. 慢 `toggle_god` 后台运行；300ms 后将远程 `Disable` 放入后台 Task（约 1.5s 超时返回 -2106）；
  2. 再 200ms 后启动旧 bootstrap `AuthRun("::GTBoxCheats.god?")`（WM_APP+77）；此时窗口线程仍在 `sleep 6`，旧 `SendMessageTimeout` 将在约 5s 超时返回 -1003；
  3. 等待 Disable -2106、在途命令 EOF、旧 AuthRun -1003；
  4. 500ms 后第二次 `Disable` 返回 0；再调用一次 bootstrap AuthRun 期望返回 **0**（子类链/旧探针仍可用）。
- 新增断言 3 项：并发旧 AuthRun 返回 -1003；等待耗时约 5000ms（4200–6500）；Disable 过渡后旧 AuthRun 返回 0。`running-disable` 测试数 82→**85**；`running-disable-fast` 不做该并发（保持 82）；默认保持 79。
- 探针未改：源码仍 84,518B SHA `2c8b0a78…e3b8ea`；DLL 243,712B SHA `6ae68158…34a68ed1`；`Program.cs` 未改：28,639B SHA `2478de2e…3de7`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r495）

- **真实 rux 默认 3×79 PASS**（PID 62024 / 64240 / 61968；20,213 / 20,232 / 20,242 ms；`wm_quit(1)` exit0）：pending 并发 AuthRun 0（716/711/711ms）、慢 Eval 并发 AuthRun -1003、emoji 长路径/顺序共存等保持通过。
- **真实 rux running-disable（sleep 6）3×85 PASS**（PID 40540 / 59604 / 67052；26,270 / 26,239 / 26,233 ms；`wm_quit(1)` exit0）：
  - 运行中 Disable **-2106** 1501/1501/1501ms；
  - Disable 过渡期间并发 bootstrap AuthRun：**-1003**，等待 **5710 / 5706 / 5707 ms**；
  - 在途命令 EOF **6010 / 6006 / 6007 ms**；第二次 Disable **1 / 1 / 1 ms→0**；
  - Disable 过渡后 bootstrap AuthRun 均返回 **0**。
- **真实 rux running-disable-fast（sleep 3）3×82 PASS**（PID 64696 / 64052 / 66516；23,254 / 23,246 / 23,264 ms）：-2106 1501/1501/1501ms；EOF 3007/3008/3009ms；第二次 Disable 4/4/4ms→0（不做 Disable 过渡并发 AuthRun）。
- 回归：lifecycle **3×13**（2,371/2,269/2,255ms）、nonce **3×14**（39,388/38,949/38,849ms）、initwait **3×7**（6,218/6,135/6,168ms）、队列 **3×25**（11,617/11,614/11,566ms）、停止/Disable **3×39**（20,820/20,804/20,761ms）、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r495-t2-stage2-m3-bootstrap-disable`，manifest **103** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 仅覆盖 **running 慢 Eval 的 Disable 过渡**期间并发 +77；**未测** G1 `Stop`（非 Disable）过渡期间并发 +77、pending 状态 Disable 期间并发 +77，以及旧 AuthRun 与多次 Disable/Stop 重复交错。
- 旧 AuthRun 在过渡期间按设计超时 -1003（不执行脚本）；它验证了子类链在 Disable 失败(-2106)→第二次成功(0) 的整个过渡与恢复后仍完好。
- 其他未验/未修：`CancelIoEx` 取消后 500ms 仍未完成的极端驱动 I/O、Unicode 接近 255/MAX_PATH/UNC/多 emoji、Disable 约 1.5s 临界竞争、真实效果/F8/实时地图。
- 仍为实验宿主/实验探针/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round375**）。

## 4. 下一步

1. 评估 G1 Stop 过渡期间并发 +77、pending Disable 期间并发 +77；再补充 Unicode 接近上限/UNC/多 emoji 与 1.5s 临界竞争。
2. 评估 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF。
3. 下一推送节点 **Round375**；最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
