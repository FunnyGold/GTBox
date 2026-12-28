# GTBox 1.88.37 更新说明（Round206；本地构建，未 push/未 Release）

## G1：合成 TextBridge/CommandBridge v1 协议
- 新增 `BridgeTextProtocol`（`src/GTBox.Core/Injection/BridgeTextProtocol.cs`）：
  - 操作负载：`capture_text`（请求 max_events 1..8 / 响应 events+truncated）、`apply_text`（object_id/text/generation）、`command`（name 白名单格式 + args）。
  - 严格 JSON：根对象、未知字段/重复键/注释/尾随逗号拒绝；object_id ≤128 且无控制字符；text ≤1024（capture 非空/apply 可为空、无 NUL）；kind ≤32；events ≤8；args ≤512；负 generation/sequence 拒绝；编码后负载 ≤协议上限。
- `BridgeProtocol`：
  - `BridgeOperation`/`BridgeOperations` 增加 `CaptureText`/`ApplyText`/`Command`（wire: capture_text/apply_text/command）；capabilities 声明六项操作（含 text_protocol/command_policy=allowlist；无 eval）。
  - `BridgeErrorCodes` 增加 `malformed_payload`/`forbidden`。
  - `BridgeSessionGate` 可选注入 `captureTextHandler`/`applyTextHandler`/`commandHandler` 与 `allowedCommands`（命令名严格校验）；仍先做 HMAC/会话/重放/时间窗/白名单，再严格解析负载；无处理器→`unsupported_operation`；非白名单命令→`forbidden`；处理器结果码/负载长度受限，处理器异常→`internal`（不崩连接）。
- `BridgeSelfTestCommand`：
  - `bridge-child` 注册合成处理器：capture 返回一条 `label:/root/Title` 的 `合成文本 title` 事件（generation1/sequence7）；apply 返回 `{"applied":true,"generation":N}`；command 白名单 `get_status` 返回 `{"status":"ok","generation":1}`，其它→forbidden。
  - `bridge-selftest` 跨命名管道真实验证：ping、capabilities 六项、身份匹配、capture_text、apply_text、apply_text 空 object_id→malformed_payload、command get_status、command set_time_scale→forbidden、command 非法 name→malformed_payload、shutdown 签名、子进程退出0、退出后身份不匹配、Dispose 幂等；**15/15 PASS**。
- Debug selftest：**1740/1740 PASS**（新增 3 条：Text/Command 负载往返；严格负载拒绝；Gate 处理器/命令白名单/无处理器行为）。
- 边界：**仅合成协议层**，没有引擎 Hook、DLL 注入、真实文本抓取/回填或真实命令执行；仅 `bridge-child` 自测处理器使用这些操作，未接 NativeEmbedSession/产品 UI/Godot 桥；无内核连接方 PID 证明/多并发；不提供 eval/内存读写/任意命令；仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。证据：`docs/evidence/round206-g1-text-command-bridge-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD b6656b77重建publish+setup成功；H安装`1.88.37+b6656b77690a3ba580a5342ec7f31ac69c2f181f`；H release selftest **1739/1739 PASS**（含Text/Command桥断言；日志r206-g1-text-command\h-selftest\logs\selftest-20261228-140535.log）；Debug selftest **1740/1740**；Debug CLI bridge-selftest **15/15**；本地镜像/dist同步1.88.37；GitHub保持45d74f8f（新提交未push）；未Release/签名。
