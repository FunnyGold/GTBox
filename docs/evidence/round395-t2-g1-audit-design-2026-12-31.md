# Round300 证据：T2 RGSS ↔ G1 统一桥/审计只读设计（Stage 1 审计 / Stage 2 后续）

日期：2026-12-31 12:3x；轮次：Round300；产品/H **1.89.3**（无代码改动）；只读设计评审，未启动游戏/未注入/未触碰 APPDATA；非作弊 UI 验收。

## 1. 核实现状
- G1 `BridgeProtocol.cs`：GTB1 帧头16B、16KiB帧上限、TokenKey32/SessionId16/Nonce16/Mac32、replay cache默认4096（上限1e6）；操作白名单 ping/capabilities/shutdown/capture_text/apply_text/command；响应认证字段 version/sessionId/nonce/sequence/ok/code/payload 固定时间比较。
- `BridgeTransport.cs`：命名管道 `GTBox.Bridge.<sessionId>.<128bit随机>`，`PipeOptions.CurrentUserOnly`，单连接。
- RGSS `RgssInjectionClient.cs`：独立远程线程 HMAC-SHA256 会话（32B key/16hex sessionId，每 Eval 一次 GTBoxRgssRunAuth），**未经过 G1 GTB1 帧/命名管道**；sessionId 仅写 GTBox 日志；无统一审计 JSONL。

## 2. 设计结论（见计划文档）
- **Stage 1（建议下一轮实施，低风险）**：新增宿主侧 `bridge-audit.jsonl`，公共 schema：schema=1/family=rgss/transport=remote-thread-hmac-sha256/sessionId/kind(attach/action/eval/disable/disable_skip/disable_fail/watchdog_abort)/initiator(overlay:modifier:button 等)/action(evalRc,result,probeVersion,可选 stateDigest)。不记录密钥/HMAC/脚本正文/游戏原文；写失败不影响主流程；一次 sayoko/rux 悬浮层按钮会话验证同一 sessionId 的 attach→action→disable/disable_skip，evalRc=0 与真实读回一致，并加自测断言字段/无敏感字段。
- **Stage 2（独立工程，暂不做）**：RGSS x86 FPC 探针真正接入 G1 命名管道（B1 探针直连，或 B2 宿主适配，但必须明确 B2 不等于探针接管道）；需跨位数命名管道、GTB1 frame/HMAC/nonce/seq、操作白名单、x86 线程/超时/重连/多版本探针与安全评审，估算≥3–5轮。
- 诚实口径：日志里有 sessionId ≠ 已统一 G1/审计；Stage 1 仅宿主审计，不改变 RGSS 数据面/探针。1.89.3 软禁用与 HMAC 会话保持不变。

## 3. 边界与状态
- 本轮无代码改动、未启动/未注入/未碰 APPDATA、未 push；记录提交后本地领先6，下一节点 Round305。
