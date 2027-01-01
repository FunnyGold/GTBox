# Round358 T2 Stage2 M3.5：真实 rux 慢 Eval <5s 完成前 Disable（sleep 3 快速触发 / qDone 排空）

- 日期：2027-01-01
- 轮次：文档 Round358（goal round 357 自动轮；审计 **r481**）
- 性质：**T2 Stage2 M3.5 运行中 Disable 的 <5s 边界验证（实验探针/实验宿主/协议预研）**；操作入口是 `RealGameHarness`（实验宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**）；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r481-t2-stage2-m3-running-disable-fast`（manifest **96** 文件全部一致；`src/` 22、`fixtures/` 8）

## 1. 本轮改动

### 1.1 实验探针：第二个一次性 `sleep 3` 触发

`experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` → **83,713B** SHA-256 `f2ea5147755bc41516211c588dd080285aefaef1d27c962f94db1957552818e3`；DLL **243,200B** SHA-256 `5d935328026927c1d1b9a9d0ffda3ce67d7ad86ff630d266a32cee40f9a046ad`；产品资产仍 40,960B SHA `0550fe35…0909`。

- 保留原 `GTBOX_G1_TEST_SLOW_TOGGLE_GOD_TRIGGER`（存在时下一次 `toggle_god` 使用固定 `sleep 6; ::GTBoxCheats.god = !::GTBoxCheats.god?`）。
- 新增 `GTBOX_G1_TEST_FAST_TOGGLE_GOD_TRIGGER`（独立触发文件）：存在时下一次 `toggle_god` 使用固定 `sleep 3; ::GTBoxCheats.god = !::GTBoxCheats.god?`，随后删除触发文件，一次性消费。
- 仅实验探针的测试钩子，默认关闭；不接受客户端 Ruby/参数；命令白名单/capabilities/帧格式均未变；`G1ResetState` 同时清理两个触发路径缓存。

### 1.2 真实 harness 的 `running-disable-fast` 模式

`experimental/RgssG1M3/RealGameHarness.cs` → **67,445B** SHA-256 `04536c1c0fea7063e9a276f87b18c76fd19f75e2c7c04c8fbea791dc2905a2c0`。

- `real-game` 新增 `running-disable-fast`（仍保留 `default` 与 `running-disable`）。启动游戏时同时设置两个触发环境变量。
- 慢 Eval 测试（前段）仍使用 `sleep 6` 触发；第二会话收尾的 `running-disable-fast` 使用 `sleep 3` 触发：
  1. 写 fast 触发文件 → 后台 `toggle_god` 运行 → 300ms 后远程 `Disable`；
  2. 期望 -2106（约 1.5s，进程存活）；触发文件消费一次；
  3. 在途命令应在 Ruby 3 秒完成、qDone 排空后以 `EndOfStreamException` 结束（预期 2000–5000ms），不报 ok；
  4. 第二次 `Disable` 返回 0，随后 AuthInit/G1InitV2 -2019、bootstrap Disable 0。
- 报告新增 `runningDisableRubySleepSeconds`（3 或 6）；`Program.cs` 未改（28,469B SHA `297a602a…16ba3a9a`）；Unicode StatePath 断言保持。

## 2. 验证结果（r481）

- **真实 rux 默认模式 3×68 PASS**（PID 59848 / 58780 / 59480；19,862 / 19,770 / 19,806 ms；`wm_quit(1)` exit0）：pending Disable 2/2/2ms→0、pending G1Stop 2/3/2ms；Unicode 状态路径断言全部通过。
- **真实 rux running-disable（sleep 6）3×71 PASS**（PID 58336 / 49172 / 52872；25,709 / 25,703 / 25,731 ms；`wm_quit(1)` exit0）：运行中 Disable -2106 **1501 / 1500 / 1501 ms**；在途 EOF **6004 / 6004 / 6009 ms**；第二次 Disable **5 / 4 / 4 ms→0**。
- **真实 rux running-disable-fast（sleep 3）3×71 PASS**（PID 55128 / 55652 / 57832；22,722 / 22,728 / 22,882 ms；`wm_quit(1)` exit0）：
  - 运行中 Disable **-2106**，耗时 **1500 / 1501 / 1500 ms**，进程存活；
  - 在途命令 **`EndOfStreamException`** 于 **3007 / 3009 / 3006 ms** 结束（Ruby 3s 完成 → qDone 排空，未到 5s unknown 门限），未报 ok；
  - 第二次 Disable **5 / 3 / 4 ms→0**；AuthInit/G1InitV2 -2019、bootstrap Disable 0；
  - 每轮 Unicode 状态路径与宿主可见状态文件断言通过。
- 回归：nonce 配额/TTL **3×14**（39,357 / 39,018 / 38,826 ms；1021 次后 quota、窗口 5,704/5,787/5,719ms、TTL 后首次恢复、宿主 waited 36922/36984/36922ms）；initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r481-t2-stage2-m3-running-disable-fast`，manifest **96** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- 运行中 Disable 目前只测过 Ruby 固定 **6s**（>5s unknown 之前/之后）与 **3s**（<5s，qDone 排空）两个时长；**未测**接近 G1Stop 1.5s 等待边界（如 1.5s 左右）或 <1.5s 时 Disable 尚未返回 Ruby 即完成的竞争。
- 其他仍未验/未修：`CancelIoEx` 取消完成无限等待、生命周期多线程压力、跨模块 bootstrap 旧 +77 共存、补充平面/代理对/emoji/超长/UNC Unicode 状态路径、真实效果/F8/实时地图。
- 仍为实验探针/实验宿主/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round365**）。

## 4. 下一步

1. 继续 T2 收尾：`CancelIoEx` 有界完成、生命周期多线程并发压力、跨模块 bootstrap 旧 +77 共存；评估运行中 Disable 的 1.5s 临界竞争场景。
2. 评估 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF。
3. 下一推送节点 **Round365**；最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
