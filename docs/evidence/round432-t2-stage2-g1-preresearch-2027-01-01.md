# Round332 证据：T2 Stage2（RGSS 探针接 G1 命名管道）预研设计（只读；未实施）

日期：2027-01-01；轮次：Round332；产品/H **1.89.14**（源码 `ff210578…`，本轮无代码/版本改动）；T2 Stage2 预研（**未启动游戏/未注入/未改探针**）；审计 `r433-t2-stage2-g1-preresearch`。

## 1. 预研内容
- 核对 `BridgeProtocol.cs`/`BridgeTransport.cs`：G1 管道名 `GTBox.Bridge.<sid>.<128-bit随机>`/CurrentUserOnly/单连接；GTB1 帧 16B 头、最大16,384B（payload≤16,368B）；请求字段 v/sid/nonce/ts/seq/op/payload/mac；请求域 `gtbox.bridge.v1.request-auth\0`（长度前缀 sessionId/nonce/op/payload + 8B BE ts/seq）；token32/sid16/nonce16/mac32；Gate 默认30s时间窗、4096重放缓存（上限1e6、fail-closed）；操作白名单 ping/capabilities/shutdown/capture_text/apply_text/command；响应域 `gtbox.bridge.v1.response-auth\0`；CommandRules/allowedCommands/BridgeAudit。
- 核对 `experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr`：5导出 AuthInit/RunAuth/Disable/Run/AgentProcess；AuthInit一次性32B；RunAuth只签script（无nonce/seq/时间绑定）；窗口子类+SendMessageTimeout(WM_APP+77)主线程RGSSEval；全局ScriptBuf/EvalResult/EvalDone、无后台线程；Disable 清key/拒绝后续；不FreeLibrary。
- 产出设计 `docs/计划-T2-Stage2-RGSS探针G1命名管道预研设计-2027-01-01.md`：B1 探针直连命名管道（新GTBoxRgssG1Init/Stop、管道后台线程、GTB1帧/JSON/HMAC/响应校验、状态机RemoteHmac↔G1Active→Disabled、旧入口互斥禁用、固定command白名单+可选state_read、capabilities诚实子集、capture_text/apply_text首版不承诺）、FPC x86 可行性/难点、M1–M5 里程碑（协议测试向量→握手→白名单命令→真机灰度→可选文本协议）、安全不变量/失败关闭用例/已知限制（无内核PID证明、主线程阻塞、软禁用不卸载等）。

## 2. 结论/边界
- 本轮仅预研设计，未实现探针/管道客户端/产品开关，未改任何代码或 RgssProbe；产品/H 仍1.89.14；RGSS 数据面仍独立远程线程 HMAC，**未接 G1 命名管道**（Stage2 未做）；Stage1 统一审计/stateDigest/看门狗/软禁用保持为当前验收基线。
- 未启动/未注入/未做作弊UI验收；原文件只读；APPDATA最新写入仍2026-12-30 17:55；无残留；r433 manifest（summary+probe-exports）；未 push（领先约10，Round335节点）。
