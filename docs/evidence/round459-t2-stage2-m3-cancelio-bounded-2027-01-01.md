# Round359 T2 Stage2 M3.5：CancelIoEx 有界取消（堆 OVERLAPPED/事件，失败关闭不无限等待）

- 日期：2027-01-01
- 轮次：文档 Round359（goal round 358 自动轮；审计 **r483**）
- 性质：**T2 Stage2 M3.5 Overlapped I/O 取消路径加固（实验探针/协议预研）**；操作入口是真实 rux 实验宿主与 FPC 测试套件，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r483-t2-stage2-m3-cancelio-bounded`（manifest **96** 文件全部一致；`src/` 22、`fixtures/` 8）

## 1. 本轮改动

`experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` → **84,518B** SHA-256 `2c8b0a788ba49a00f10d5375301c617e52861a28a10c5486617a92eff0e3b8ea`；DLL **243,712B** SHA-256 `6ae68158146c62743c87dd441579f91be08138fb4727bd0752816dce34a68ed1`；产品资产仍 40,960B SHA `0550fe35…0909`。

- 原实现：`G1ReadExact`/`G1WriteExact` 使用栈上 `TOverlapped` 与线程共享事件；`CancelIoEx` 后先等 500ms，若仍未完成则 `WaitForSingleObject(..., INFINITE)`，可能永久阻塞 G1 线程。
- 新实现：
  - 新增 `PG1Overlapped` 与 `G1AllocOv`/`G1FreeOv`：每一次读/写操作**堆分配独立 OVERLAPPED 与事件**（`GetMem` + `WinCreateEventA`）。
  - 正常同步完成、pending 后完成、取消后 500ms 内完成：关闭事件并释放 OVERLAPPED。
  - 若 `CancelIoEx` 后 500ms 仍未收到完成事件：**不再无限等待**，不释放该 OVERLAPPED/事件（内核可能仍会写入，避免悬空内存/UAF），立即返回 `False`；G1 线程按停止事件/失败关闭流程有界退出，最坏只泄漏一次小对象。
- `RealGameHarness.cs` 未改：仍 67,445B SHA `04536c1c…905a2c0`；`Program.cs` 未改：28,469B SHA `297a602a…16ba3a9a`。
- 正常取消路径（G1 线程阻塞在管道读时收到 G1Stop/Disable）被全部队列/停止/真实 rux 套件实际覆盖；**取消后 500ms 仍未完成的极端驱动 I/O 无法在用户态触发**，该分支仅经代码检查，未做运行时注入。

## 2. 验证结果（r483）

- **真实 rux 默认 3×68 PASS**（PID 50916 / 63296 / 62676；20,011 / 19,896 / 19,799 ms；`wm_quit(1)` exit0；pending Disable 3/2/4ms→0；Unicode StatePath 断言保持）。
- **真实 rux running-disable（sleep 6）3×71 PASS**（PID 60616 / 61700 / 60888；25,710 / 25,691 / 25,722 ms；`wm_quit(1)` exit0；-2106 1501/1500/1500ms；EOF 6005/6004/6004ms；第二次 Disable 3/4/3ms→0）。
- **真实 rux running-disable-fast（sleep 3）3×71 PASS**（PID 63712 / 65316 / 54508；22,695 / 22,821 / 22,965 ms；`wm_quit(1)` exit0；-2106 1500/1501/1501ms；EOF 3004/3010/3038ms；第二次 Disable 4/6/3ms→0）。
- 回归：nonce 配额/TTL **3×14**（39,447 / 39,003 / 38,999 ms；1021 次后 quota、窗口 5,748/5,718/5,729ms、TTL 后首次恢复、宿主 waited 36954/36922/36922ms）；initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r482` 开发单轮通过后，最终 `r483-t2-stage2-m3-cancelio-bounded` manifest **96** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- **极端取消未完成路径未运行时验证**（需要不完成取消的驱动/OS 故障）；本轮保证了"不再无限等待"，但最坏情况会泄漏 1 个 OVERLAPPED + 1 个事件句柄（有意为之，避免内核写已释放内存）。正常取消/完成路径无泄漏。
- 其他仍未验/未修：生命周期多线程并发压力、跨模块 bootstrap 旧 +77 共存、补充平面/代理对/emoji/超长/UNC Unicode 状态路径、Disable 约 1.5s 临界竞争、真实效果/F8/实时地图。
- 仍为实验探针/实验宿主/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round365**）。

## 4. 下一步

1. 继续 T2 收尾：生命周期多线程并发压力、跨模块 bootstrap 旧 +77 共存、Unicode 长路径/代理对；评估 1.5s 临界竞争。
2. 评估 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF。
3. 下一推送节点 **Round365**；最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
