# G1 规则文件加载 / 审计汇总 / CLI（2026-12-28，Round71）

- 起点：H 安装 1.88.41+ed3dd58831a1c3a7f6c80dbbd820bde78ba8e61a（commit ed3dd588）；本轮产品推进到 1.88.42（本地，未 push/未 Release/未签名）。
- 目标：把 Round70 的规则/审计从测试夹具变为可操作工具，并让合成子进程真正从规则文件加载。

## 1. 代码改动
- `src/GTBox.Core/Injection/BridgeCommandRules.cs`
  - `MaxRulesJsonChars`/`MaxRulesBytes` 改为 public（均 64KiB）；新增 `TryLoadFile`：缺失→`file_missing`、读取异常→`read_failed`、字节超限→`too_large`、非法 UTF-8→`invalid_utf8`、允许 UTF-8 BOM、随后严格 `TryParse`。
- `src/GTBox.Core/Injection/BridgeAudit.cs`
  - 新增 `BridgeAuditSummary` 与 `BridgeAuditLog.Summarize`（成功/失败、forbidden/malformed、payload 总字符与最大、首末时间、SortedDictionary 按 op/code 计数；空集零值；跳过 null）。
- 新增 `src/GTBox.Core/CommandLine/BridgeRulesCommand.cs`：`bridge-rules --file` 文本/JSON；valid/invalid 分别返回 0/1；缺 `--file` 返回 2；错误码落盘到输出。
- 新增 `src/GTBox.Core/CommandLine/BridgeAuditCommand.cs`：`bridge-audit --file [--last N] [--json]`；缺失文件返回 1（JSON 时 `{path,error:"file_missing"}`）；文本输出 9 条汇总/按操作/按结果/最近 N 条。
- `src/GTBox.Core/CommandLine/Cli.cs`：新增两个 case，帮助更新为 42 个子命令并补 `bridge-rules`/`bridge-audit`/`bridge-selftest` 用法。
- `src/GTBox.Core/CommandLine/BridgeSelfTestCommand.cs`
  - 新增 `RulesEnv="GTBOX_BRIDGE_CHILD_RULES"` 与 `SyntheticRules()`；child 有 env 时用 `TryLoadFile`，失败 stderr+返回 4，否则内置规则；parent 写 `logs\bridge-selftest-rules-<session>.json` 并设 env；测试项文案改为“规则文件加载 get_status 成功”“规则外 set_time_scale 被 forbidden 拒绝”；仍断言 9 条审计。
- 新增 `src/GTBox.App/SelfTest.BridgeTools.cs` 并在 `SelfTest.cs` 注册 `TestBridgeTools()`：2 条自测（规则文件加载/审计汇总）。

## 2. 验证
- Debug build：CLI/App 均 exit0；Debug selftest **1746/1746 PASS**（`r212-g1-rules-cli\selftest-debug\logs\selftest-20261228-155818.log`）。
- `bridge-selftest`（隔离 `GTBOX_DATA_DIR=r212-g1-rules-cli\bridge-env`）：**16/16 PASS**；logs 下生成 `bridge-selftest-rules-9bcaf9cb….json`（104B）与 `bridge-selftest-audit-9bcaf9cb….jsonl`（816B，9 行）；无残留进程。
- CLI 实测：
  - `bridge-rules --file <rules>` → `共 1 条命令，启用 1 条`、`[enabled] get_status max_args=64 desc=synthetic status`，exit0。
  - `bridge-rules --json` → `valid=true,count=1,enabled=["get_status"]`，exit0。
  - 非法规则 `{"commands":[],"extra":1}` → 文本 `规则文件无效：unknown_field` exit1；JSON `valid=false,error=unknown_field` exit1。
  - `bridge-audit --file <audit> --last 5` → `记录 9 条：成功 6，失败 3（forbidden 1，malformed_payload 2）；payload 总字符 198，最大 70`；按操作/结果/最近 5 条正确，exit0。
  - `bridge-audit --json --last 2` → summary 同值、recent 2 条、exit0。
  - `bridge-audit --file missing` → `找不到审计文件` exit1。

## 3. 最终门禁（已收尾）
- 从干净 HEAD 83f3c138 重建 publish+setup 成功；H 安装 `1.88.42+83f3c138399f7feec166f6a4056500f3a786fcc5`（GTBox 与 CLI 一致）；H release selftest **1745/1745 PASS**（`r212-g1-rules-cli\\h-selftest\\logs\\selftest-20261228-160557.log`）；Debug selftest **1746/1746 PASS**；`bridge-selftest` **16/16 PASS**。
- 安装版 H CLI 复核：`bridge-rules` → `共 1 条命令，启用 1 条` exit0；`bridge-audit` → `记录 9 条：成功 6，失败 3…payload 总字符 198，最大 70` exit0；缺失文件 exit1。
- 本地镜像/dist 同步 1.88.42；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 仍是合成协议：规则/审计仅 bridge-selftest/合成夹具与 CLI 校验；无真实引擎/宿主/UI 接线，不执行真实命令，不修改游戏。
- 规则文件加载只校验和列出，不热加载到运行中的桥；`TryLoadFile` 读取瞬间可能与其他写入竞争（未加文件锁）。
- 审计仍仅 op/code/seq/payload 长度，不存 payload 内容；JSONL 不轮转、无权限/加密；sink 同步执行。
- 仅单机离线；未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
