# GTBox 1.88.42 更新说明（Round71；本地构建，未 push/未 Release）

## G1：规则文件加载 + 审计汇总 + CLI 产品化
- `BridgeCommandRules.TryLoadFile`（`src/GTBox.Core/Injection/BridgeCommandRules.cs`）：
  - 文件字节上限 64KiB（`MaxRulesBytes`），允许 UTF-8 BOM；严格 UTF-8 解码（非法字节→`invalid_utf8`）；缺失→`file_missing`；不可读→`read_failed`；超限→`too_large`；其余沿用严格 JSON 解析错误码。
  - 仍最多 64 条，名称/enabled/max_args_chars(0..512)/description(≤200) 校验与 Round70 一致。
- `BridgeAuditLog.Summarize`（`BridgeAudit.cs`）：返回 `BridgeAuditSummary`——记录数、成功/失败、forbidden/malformed 计数、payload 总字符与峰值、首末时间、按 op 与 code 排序计数；空集返回零值；不读取 payload 内容。
- 新 CLI（`Cli.cs` 路由与帮助已更新，共 42 个子命令）：
  - `bridge-rules --file <规则.json> [--json]`：校验并列出规则；无效时文本/JSON 均报稳定错误码，退出码 1；缺 `--file` 退出码 2。
  - `bridge-audit --file <审计.jsonl> [--last N] [--json]`：汇总审计；缺失文件退出码 1；`--last` 1..200；不输出 payload 内容。
- `bridge-child` 规则来源：`GTBOX_BRIDGE_CHILD_RULES` 指向规则文件时用 `TryLoadFile` 加载（失败退出码 4），未设置时回退内置合成规则；`bridge-selftest` 父进程在 `AppPaths.DataDir\logs\bridge-selftest-rules-<session>.json` 写规则文件并验证跨进程 `get_status` 成功、`set_time_scale` forbidden、审计 9 条。
- 新增 `SelfTest.BridgeTools.cs` 2 条自测：规则文件加载（BOM/往返/missing/超 64KiB/坏 UTF-8/未知字段）与审计汇总（成功/失败/forbidden/malformed/payload 总量与峰值/按 op 与 code/空集）。

## 实测
- Debug selftest **1746/1746 PASS**（`r212-g1-rules-cli\selftest-debug\logs\selftest-20261228-155818.log`）。
- `bridge-selftest` **16/16 PASS**（规则文件加载成功；`logs\bridge-selftest-rules-*.json` 为 `{"commands":[{"name":"get_status","enabled":true,"max_args_chars":64,"description":"synthetic status"}]}`）。
- `bridge-rules` 文本：`共 1 条命令，启用 1 条` / `[enabled] get_status max_args=64`；JSON `valid=true/count=1/enabled=[get_status]`；非法规则 `unknown_field` 文本/JSON 均 exit1。
- `bridge-audit` 文本：`记录 9 条：成功 6，失败 3（forbidden 1，malformed_payload 2）；payload 总字符 198，最大 70`；按操作 `apply_text=2, capabilities=1, capture_text=1, command=3, ping=1, shutdown=1`；按结果 `forbidden=1, malformed_payload=2, ok=6`；JSON summary 同值；缺失文件 exit1。
- 边界：仍为**合成协议层**；规则/审计未接真实引擎/宿主/产品 UI，不执行真实命令；审计不含 payload 内容；JSONL 不轮转、无权限/加密；sink 同步执行。仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。证据：`docs/evidence/round212-g1-rules-cli-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD 83f3c138重建publish+setup成功；H安装`1.88.42+83f3c138399f7feec166f6a4056500f3a786fcc5`；H release selftest **1745/1745 PASS**（含规则文件加载/审计汇总断言；日志r212-g1-rules-cli\\h-selftest\\logs\\selftest-20261228-160557.log）；Debug selftest **1746/1746**；bridge-selftest **16/16**；安装版H CLI复核bridge-rules/bridge-audit/缺失文件通过；本地镜像/dist同步1.88.42；GitHub保持45d74f8f（新提交未push）；未Release/签名。
