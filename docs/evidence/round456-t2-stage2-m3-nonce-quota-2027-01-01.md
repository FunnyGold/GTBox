# Round356 T2 Stage2 M3.5：nonce 1024 配额、quota 失败关闭与 30 秒 TTL 恢复

- 日期：2027-01-01
- 轮次：文档 Round356（goal round 355 自动轮；审计 **r477**）
- 性质：**T2 Stage2 M3.5 nonce 配额/TTL 安全门禁压力验证（实验夹具/协议预研）**；操作入口是实验测试 `FpcNonceLimitTests` + 假 RGSS/测试宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改探针/产品代码/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r477-t2-stage2-m3-nonce-quota`（manifest **81** 文件全部一致；`src/` 22、`fixtures/` 8）

## 1. 本轮改动

- 新增 `experimental/RgssG1M3/FpcNonceLimitTests.cs` → **9,346B** SHA-256 `82a08a7e1ad366286538c0b03bc95aab8577ef2b63997d4ca60ed9566878c642`（14 项）。
- `experimental/RgssG1M3/Program.cs` → **28,469B** SHA-256 `297a602a1cf46b944b6197dd5258b0b30163fed3291637726110a73216ba3a9a`：新增 `fpc-nonce` 模式（参数 realDll/fakeRgssDll/hostExe）。
- 新增测试宿主夹具 `g1_m3_nonce_host.lpr/.exe`（203,776B SHA `6c058f3a3aac0be13066207f814c0cb5840b42e42c81d03f02f601f14a012364`）：由 `g1_m3_queue_host` 复制，仅将程序名改为 `g1_m3_nonce_host`、窗口泵消息等待上限 **30 秒→90 秒**，其余行为一致。
  - 原因：原队列宿主只泵消息 30 秒，等待 30 秒 TTL 期间会先退出（首轮开发运行 `STOP_FILE_SEEN=False waited_ms=30000`、`ALL_OK=False`、客户端 `IOException: Pipe is broken`）；延长宿主存活后才可验证 TTL 后的恢复。
- 探针未改：源码仍 80,923B SHA `d738a990…b838b148f`；DLL 243,200B SHA `2fcc7063…5a38c22`；`RealGameHarness` 未改；产品资产仍 40,960B SHA `0550fe35…0909`。

## 2. 测试流程与验证结果（r477）

`fpc-nonce` 连接假 RGSS 宿主（不设置 `G1_FAKE_EVAL_DELAY_MS`，`toggle_god` 瞬时完成）：

1. 完成 ping、capabilities、初始 `state_read`（探针 nonce 缓存记入 3 个）；
2. 连续发送固定 `toggle_god`：每个成功执行并记入 nonce；当缓存达到 1024 后，下一个签名请求应收到 **`quota`**；
3. 验证 `quota` 是被签名拒绝的响应、未置 `Unknown`、未 Faulted、通道仍 Ready，且被拒命令未执行；
4. 从 quota 起等待 31 秒，让最早 nonce 全部过期（TTL=30s）；
5. 重试 `state_read`：应恢复成功，状态反映此前 1021 次 toggle（奇数 → god=true、modified=1）；随后 `restore_all` 复位并再次读取；
6. 写 stop 文件让宿主正常退出。

- **nonce 配额/TTL 3×14 PASS / 0 FAIL**（39,187 / 39,093 / 39,086 ms）：
  - 1021 次 `toggle_god` 成功执行，第 1022 次返回签名 `quota`；
  - 1024 nonce 窗口在 **5,988 / 5,998 / 5,997 ms** 内打满（<30s TTL）；
  - `quota` 后 `channel.Ready=true`、`Unknown=false`、`!Faulted`；
  - 等待 31 秒后 `state_read` **首次重试即恢复成功**（attempts=1）；状态 god=true、modified=1、金币状态保持，`restore_all` 复位；
  - 宿主 `STOP_FILE_SEEN=True waited_ms=37187 / 37188 / 37187`、exit 0、stderr 空。
- 探针/宿主正常路径保持：真实 rux 默认 **3×66**（PID 58176 / 48256 / 56720；19,753 / 19,618 / 19,560 ms；`wm_quit(1)` exit0）；真实 rux running-disable **3×69**（PID 56856 / 55600 / 59032；25,562 / 25,595 / 25,596 ms；运行中 Disable -2106 均 1500ms、在途 EOF 6003/6003/6005ms、第二次 Disable 4/3/3ms→0；`wm_quit(1)` exit0）。
- 其余回归：initwait 3×7、队列 3×25、停止/Disable 3×39、假 RGSS 3×9、C# 3×98、stub 23。
- 审计 `r477-t2-stage2-m3-nonce-quota`，manifest **81** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- quota/TTL 仅用**假 RGSS/实验宿主**验证，未在真实 rux 上重复 1024 次请求；精确的 29.9s/30s 边界未探测，只验证 31s 后恢复。
- 其他仍未验/未修：真实 rux running Eval<5s 完成前 Disable、`CancelIoEx` 取消完成无限等待、`StatePath` Unicode/UTF-16、跨模块 bootstrap 旧 +77 共存、更广生命周期多线程压测、真实效果/F8/实时地图。
- 仍为实验夹具/协议预研，**不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；M4 默认 OFF 灰度与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round365**，本轮未 push/未 Release/未签名）。

## 4. 下一步

1. 继续 T2 收尾：`CancelIoEx` 有界完成、真实 rux running Eval<5s 完成前 Disable、`StatePath` Unicode/UTF-16、跨模块 bootstrap +77 共存、生命周期多线程并发压力。
2. 评估把 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF；最终必须经 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
3. 下一推送节点 **Round365**；推送前核对 G/E clean、ff 同步、H 与 E dist、远端 main。
