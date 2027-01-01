# Round348 T2 Stage2 M3.5：G1Init 有界生命周期等待（-2107）与状态文件删除失败失败关闭测试

- 日期：2027-01-01
- 轮次：文档 Round348（goal round 347 自动轮；审计 **r462**）
- 性质：**T2 Stage2 M3.5 主线程队列/生命周期收尾加固（实验夹具/协议预研）**；操作入口是实验夹具/宿主，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r462-t2-stage2-m3-initwait`（manifest **52** 文件，全部一致；`src/` 18、`fixtures/` 4）

## 1. 本轮改动

### 1.1 G1Init/G1InitV2 生命周期锁有界等待

`experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` → 源码 **79,622B** SHA-256 `64d5454d045cced93f38f1440c615d383feeaff23a096f6c534a81a152ef52c5`；DLL **242,688B** SHA-256 `95ce501955e33d85775a0937f9510d3c0fc9d556fa34a58c519b378fa0224f0e`；仍 9 导出；产品资产仍 **40,960B** SHA `0550fe35…0909`。

- 新增常量 `G1_LIFECYCLE_WAIT_MS=1000`、`G1_ERR_LIFECYCLE_BUSY=-2107`，导入 `TryEnterCriticalSection`。
- 新增 `G1EnterLifecycleTimeout(TimeoutMs)`：先 `TryEnterCriticalSection`；失败则每 10ms 重试，累计超过 1000ms 返回 False。
- **仅 `GTBoxRgssG1Init` 与 `GTBoxRgssG1InitV2` 包装**改为有界等待：拿不到生命周期锁返回 **-2107**，不再无限阻塞；其他入口（AuthInit/RunAuth/G1Stop/Disable/Run/AgentProcess）仍用阻塞 `EnterCriticalSection`。
- 语义：当旧入口 `RunAuth/Run` 正持有生命周期锁做长 Eval（最长 5s 超时）时，新 G1Init 最多等 1s 后返回 -2107，保持旧模式不变、不写状态路径；正常无竞争路径行为不变。**该 -2107 竞争路径尚未用并发长旧 Eval 实测**，仅代码/编译与正常路径回归。

### 1.2 状态文件删除失败失败关闭测试

`FpcQueueIntegrationTests.cs` → **12,397B** SHA-256 `173ec2f8ce5f6044284443fa8b4e29083aac51c75e1c97f57199a02713d58ad8`；新增测试（队列项 22→**25**）：
- 在初始 `state_read` 成功后，测试进程用 `FileShare.Read`（不允许删除共享）持有 `<statePath>`；
- 再次 `state_read`：探针 `FileExists` 真且 `DeleteFile` 失败 → 返回签名 `unavailable`；C# 收到 `InvalidDataException`（含 unavailable），`channel.Ready=true`、`!Faulted`；
- 释放句柄后再次 `state_read` 成功，状态 mapId=96/god=false，证明可从失败关闭恢复。

## 2. 验证结果（r462）

- **真实 rux 3×39 PASS / 0 FAIL**（外部 11,767 / 11,206 / 11,130 ms；PID 56664 / 54340 / 48988；`wm_quit(1)` exit0）：地图21、gold0→10000、活动态二次 Init -2101、legacy Run -2013、AuthInit -2019、第二会话 seq7、二次 Stop/Disable 0；仅正常执行路径。
- **队列时序 3×25 PASS / 0 FAIL**（含新增状态文件删除失败测试）：pending 1002–1004ms→`timeout_not_started`、unknown 5003ms、晚到 +78 不执行、显式重试只一次、running state_read busy 不 Faulted、完成后核对清 Unknown。
- **停止/Disable 3×39 PASS**：pending G1Stop 12–13ms→0；running G1Stop ~1511ms→-2106、在途仅 EOF、完成后 Stops 12ms→0；pending Disable 12–22ms→0、AuthInit=-2019；running Disable 1509–1511ms→-2106、无 auth、在途仅 EOF、完成后 Disable 0、AuthInit=-2019。
- 假 RGSS **3×9/9**；C# 默认 **3×98/98**；r443 stub **23/23**。
- 审计 r462：`src/` 18 文件、`fixtures/` 4；manifest 52 文件；`verification.json` `all_run_sets_ok=true`。
- 真实 `%APPDATA%\Godot` 前后均 `2026-12-30 09:55:12Z`（本地 17:55）；rux 目录未改（最新 2026-12-21、无 `Scripts.gtbox.rvdata2`）；无残留进程。

## 3. 未完成/边界

- **未实测**：`-2107` 有界等待在并发长旧 RunAuth 下的触发；真实 rux 负载/卡顿/长 Eval 下的 busy/unknown；生命周期锁并发压力；跨模块 bootstrap 旧 +77 共存；`CancelIoEx` 后取消完成仍可能无限等待；`StatePath` 仅 ASCII；1024 nonce 满额/TTL 压力；真实效果/F8/实时地图。
- 既有未修风险：`internal` 仍表示已执行但失败、未纳入 Unknown 门禁；G1Stop/Disable 1.5s join 对已开始长 Ruby 仍 `-2106`（已有测试证明保留状态、完成后重试成功）；状态文件删除失败测试通过但未做文件锁定/权限异常全矩阵。
- **不是 GTBox UI 作弊验收**；未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；未推送/未 Release/未签名（非节点，下一 Round355）。

## 4. 下一步

1. 写并发测试验证旧 `RunAuth` 长 Eval 持锁时 `G1InitV2` 约 1s 返回 **-2107**、旧模式保持；补生命周期锁并发 Init/Stop/Disable 压力。
2. 真实 rux 制造/观察真实卡顿或长 Eval，验证 `busy`/`unknown`；评估宿主 6500ms 与探针 1000+5000ms 预算余量。
3. 设计并实现 `CancelIoEx` 有界完成（堆 OVERLAPPED/引用计数）与 `StatePath` Unicode/UTF-16；再评估验签/审计/密钥清零提升到 `GTBox.Core`，推进 M4 默认 OFF 与真正 GTBox UI 作弊验收。
