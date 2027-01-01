# Round361 T2 Stage2 M3.5：跨模块 bootstrap 旧 AuthRun（WM_APP+77）与 G1 队列子类（WM_APP+78）共存

- 日期：2027-01-01
- 轮次：文档 Round361（goal round 360 自动轮；审计 **r487**）
- 性质：**T2 Stage2 M3.5 跨模块窗口子类共存验证（实验宿主/实验探针协议预研）**；操作入口是 `RealGameHarness`（实验宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r487-t2-stage2-m3-bootstrap-coexist`（manifest **103** 文件全部一致；`src/` 24、`fixtures/` 10）

## 1. 本轮改动

- `experimental/RgssG1M3/RealGameHarness.cs` → **71,256B** SHA-256 `195066c99880e54714773b445e19731d71044b2bccb510f6901f3504b41ff8e6`。
- `RealGameInjector` 新增 `BootstrapRunAuth`：复用已经 AuthReady 的 bootstrap 探针副本及其密钥，**不重复 AuthInit**，直接远程调用 `GTBoxRgssRunAuth`（请求 Magic/Script/MAC64 与既有 `BootstrapRuby` 一致，仅跳过 AuthInit）。
- 在首个 G1 `state_read`（已安装 `WM_APP+78` 队列子类）之后插入两轮跨模块交错：
  1. 调用 bootstrap 旧探针 `AuthRun("::GTBoxCheats.god?")`，期望返回 **0**；随后 G1 `state_read`，期望 cheatModule=true、gold 不变、modified=0；
  2. 再调用 bootstrap `AuthRun("1 + 1")`，期望返回 **0**；随后 G1 `state_read`，同样状态保持。
- 探针未改：源码仍 84,518B SHA `2c8b0a78…e3b8ea`；DLL 243,712B SHA `6ae68158…34a68ed1`；`Program.cs` 未改：28,639B SHA `2478de2e…3de7`；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 验证结果（r487）

- **真实 rux 默认 3×72 PASS**（PID 60920 / 55000 / 56556；19,963 / 19,935 / 19,772 ms；`wm_quit(1)` exit0）：
  - 每轮两次 bootstrap AuthRun 均返回 **0**，每次之后 G1 state_read 均正常（`bootstrap_coexist_ok=True`）；
  - pending G1Stop 2/2/3ms、pending Disable 2/3/2ms；Unicode StatePath 断言保持。
- **真实 rux running-disable（sleep 6）3×75 PASS**（PID 61048 / 48728 / 65340；25,857 / 25,731 / 25,812 ms）：
  - bootstrap 共存两轮均 True；运行中 Disable -2106 **1501/1501/1500ms**；EOF **6007/6003/6007ms**；第二次 Disable 4/4/4ms→0。
- **真实 rux running-disable-fast（sleep 3）3×75 PASS**（PID 58440 / 48708 / 63296；22,746 / 22,790 / 22,790 ms）：
  - bootstrap 共存两轮均 True；运行中 Disable -2106 **1500/1500/1501ms**；EOF **3007/3008/3036ms**；第二次 Disable 4/5/3ms→0。
- 回归：lifecycle 并发压力 **3×13**（2,383/2,295/2,343ms）；nonce 配额/TTL **3×14**（39,327/39,007/38,834ms）；initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r487-t2-stage2-m3-bootstrap-coexist`，manifest **103** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 共存验证是**顺序交错**（G1 子类安装 → bootstrap AuthRun → G1 state_read → bootstrap AuthRun → G1 state_read），**未做真正的并发交错**：没有在 G1 队列命令 pending/running 期间同时调用旧模 AuthRun（+77 vs +78 竞争）；也没有在真实 rux 上做多轮冷/暖/压力重复（每轮仅两轮交错）。
- 其他未验/未修：`CancelIoEx` 取消后 500ms 仍未完成的极端驱动 I/O、补充平面/代理对/emoji/超长/UNC Unicode 状态路径、Disable 约 1.5s 临界竞争、真实效果/F8/实时地图。
- 仍为实验宿主/实验探针/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round365**）。

## 4. 下一步

1. 评估真正的并发 +77/+78 交错与跨模块子类竞争；或补充 Unicode 代理对/长路径、1.5s 临界竞争。
2. 评估 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF。
3. 下一推送节点 **Round365**；最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
