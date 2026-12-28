# GTBox 1.88.41 更新说明（Round70；本地构建，未 push/未 Release）

## G1：CommandBridge 规则文件 + 桥审计
- 新增 `BridgeCommandRules`（`src/GTBox.Core/Injection/BridgeCommandRules.cs`）：
  - 严格 JSON 规则文件：`{"commands":[{"name":"get_status","enabled":true,"max_args_chars":64,"description":"..."}]}`；最多 64 条；名称须符合命令名规则；`max_args_chars` 0..512；description ≤200 且无 NUL；重复名/未知字段/坏 JSON/超限拒绝。
  - `TryGetEnabled(name)` 仅返回启用规则；`EnabledNames`；`Empty`/`Create`/`ToJson`。
- 新增 `BridgeAuditLog`（`BridgeAudit.cs`）：`BridgeAuditRecord`（ts/op/ok/code/seq/payload_chars）+ best-effort JSONL 追加/读取；op/code 清洗为安全 token；**不记录 payload 文本、译文、命令参数、token/密钥**。
- `BridgeSessionGate`：
  - 可选 `commandRules`：`command` 操作改用规则校验（未启用/未知命令→forbidden；`args` 长度超过规则 max_args_chars→forbidden）；未提供规则时沿用旧 `allowedCommands`。
  - 可选 `auditSink`：每次 `Process` 结果在锁外回调一次；sink 抛异常被吞、不影响响应；仍先做 HMAC/会话/重放/时间窗/白名单。
- `bridge-child`：使用 `BridgeCommandRules`（get_status, max_args_chars=64）+ `GTBOX_BRIDGE_AUDIT_PATH` 写审计；`bridge-selftest` 设置隔离审计路径并验证：审计 JSONL 9 条（ping/capabilities/capture_text/apply_text×2/command×3/shutdown，含 forbidden/malformed_payload），不含“合成文本”“译文”“set_time_scale”或 sessionId；**16/16 PASS**。
- Debug selftest **1744/1744 PASS**（新增 2 条：规则严格解析/启用过滤/重复/未知字段/非法名/超限；Gate 规则 enabled/args上限/禁用/未知→forbidden + 审计计数 + sink 异常不影响响应）。
- 边界：仍为**合成协议层**；规则文件/审计仅用于 bridge-selftest/合成夹具，未接真实引擎/宿主/产品 UI；不执行真实命令；审计不含 payload 内容（诊断需另加受控字段）；JSONL 不轮转、无权限/加密保护；仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。证据：`docs/evidence/round211-g1-command-rules-audit-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD ed3dd588重建publish+setup成功；H安装`1.88.41+ed3dd58831a1c3a7f6c80dbbd820bde78ba8e61a`；H release selftest **1743/1743 PASS**（含规则/审计断言；日志r211-g1-rules-audit\\h-selftest\\logs\\selftest-20261228-154645.log）；Debug selftest **1744/1744**；bridge-selftest **16/16**；本地镜像/dist同步1.88.41；GitHub保持45d74f8f（新提交未push）；未Release/签名。
