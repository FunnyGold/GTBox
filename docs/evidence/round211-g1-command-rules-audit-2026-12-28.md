# G1 CommandBridge 规则文件与审计（2026-12-28，Round70）

- 起点：H 安装 1.88.40+145391d7d9316bf6518127e196dc5faa8bb2a85d（commit 145391d7）；本轮产品推进到 1.88.41（本地，未 push/未 Release/未签名）。
- 目标：G1 “规则加载、崩溃保护/回滚/诊断”中的规则文件与审计：为合成 CommandBridge 增加可配置命令启用/参数上限规则和 JSONL 审计，并验证桥流量审计不含 payload/密钥。

## 1. 代码改动
- 新增 `src/GTBox.Core/Injection/BridgeCommandRules.cs`
  - `BridgeCommandRule { name, enabled=true, max_args_chars=512, description="" }`、`BridgeCommandRulesFile { commands[] }`。
  - `BridgeCommandRules`：最多 64 条；名称经 `BridgeTextProtocol.IsValidCommandName`；max_args_chars 0..512；description ≤200 且无 NUL；重复名/未知字段/注释/尾随逗号/坏 JSON 拒绝；`TryGetEnabled`/`EnabledNames`/`Empty`/`Create`/`ToJson`；规则 JSON 上限 64KiB。
- 新增 `src/GTBox.Core/Injection/BridgeAudit.cs`
  - `BridgeAuditRecord`（ts/op/ok/code/seq/payload_chars）；`BridgeAuditLog.TryAppend`（best-effort、lock、目录创建、UTF-8 无 BOM JSONL、安全 token 清洗、异常返回 false）、`ReadAll`（缺失/坏行忽略、上限 20000）；不保存 payload 文本/译文/参数/密钥。
- `src/GTBox.Core/Injection/BridgeProtocol.cs`
  - `BridgeSessionGate` 构造器新增可选 `commandRules`、`auditSink`。
  - `command` 分支：有规则时 `TryGetEnabled` + `args.Length <= MaxArgsChars`（否则 forbidden）；无规则沿用 `_allowedCommands`。
  - `Process` 拆为 `Process`（锁内 `ProcessCore` + 锁外 auditSink 回调）与 `ProcessCore`；审计含每次响应（含认证/重放/未知操作/坏负载）；sink 异常被吞、不影响响应。
- `src/GTBox.Core/CommandLine/BridgeSelfTestCommand.cs`
  - child 使用规则 `get_status`（max_args_chars=64）+ 审计路径 env `GTBOX_BRIDGE_AUDIT_PATH`；parent 在 `AppPaths.DataDir\logs\bridge-selftest-audit-<session>.jsonl` 写审计并验证 9 条。
- `src/GTBox.App/SelfTest.G1Bridge.cs`：新增 2 条断言（规则解析/过滤/拒绝；Gate 规则+审计+sink 异常）。

## 2. 验证
- Debug selftest：**1744/1744 PASS**（`r211-g1-rules-audit\selftest-debug\logs\selftest-20261228-153709.log`）。
- Debug CLI `bridge-selftest`：**16/16 PASS**（`r211-g1-rules-audit\bridge-selftest.out`），exit0，无残留；新增项：
  - `跨进程审计JSONL：9次操作记录、含forbidden/malformed_payload、无payload文本/密钥 — count=9 ops=ping,capabilities,capture_text,apply_text,apply_text,command,command,command,shutdown`。
- 审计文件示例（`bridge-env\logs\bridge-selftest-audit-*.jsonl`，9 行）：
  - `{"ts":...,"op":"ping","ok":true,"code":"ok","seq":1,"payload_chars":0}`
  - `{"op":"apply_text","ok":false,"code":"malformed_payload","seq":5,"payload_chars":27}`
  - `{"op":"command","ok":false,"code":"forbidden","seq":7,"payload_chars":35}`
  - `{"op":"shutdown","ok":true,"code":"ok","seq":9,"payload_chars":0}`
  - 文件不含“合成文本”“译文”“set_time_scale”、sessionId。

## 3. 最终门禁（已收尾）
- 从干净 HEAD ed3dd588 重建 publish+setup 成功；H 安装 `1.88.41+ed3dd58831a1c3a7f6c80dbbd820bde78ba8e61a`；H release selftest **1743/1743 PASS**（`r211-g1-rules-audit\\h-selftest\\logs\\selftest-20261228-154645.log`）；Debug selftest **1744/1744 PASS**；`bridge-selftest` **16/16 PASS**。
- 本地镜像/dist 同步 1.88.41；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 仍合成协议：规则/审计只在 bridge-selftest/合成夹具使用；无真实引擎/宿主/产品 UI 接线，不执行真实命令。
- 审计只记 op/code/seq/payload 长度，不记 payload 内容；如需诊断需另加受控/脱敏字段；JSONL 不轮转、无权限/加密；sink 在调用线程同步执行（调用方应快速返回）。
- 规则文件读取为严格 JSON；暂无 CLI 从规则文件加载到产品桥；后续接入真实 CommandBridge（RGSS/Godot）时使用。
- 仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
