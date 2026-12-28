# G1 合成 TextBridge/CommandBridge v1 协议（2026-12-28，Round206）

- 起点：H 安装 1.88.36+0720a43c81d3ab3f66dd98bb697d2fafd32fbb23（commit 0720a43c）；本轮产品推进到 1.88.37（本地，未 push/未 Release/未签名）。
- 目标：G1 缺口中的“统一 TextBridge/CommandBridge ABI”——先完成协议层（严格负载/处理器/命令白名单/跨进程合成闭环），不做真实引擎 Hook 或任意命令执行。

## 1. 代码改动
- 新增 `src/GTBox.Core/Injection/BridgeTextProtocol.cs`
  - `BridgeTextAbi`：object_id≤128、text≤1024、kind≤32、events≤8、command name≤64、args≤512；`BridgeOperationResult`。
  - 记录：`BridgeTextCaptureRequest`(max_events)、`BridgeTextEvent`(object_id/text/kind/generation/sequence)、`BridgeTextCaptureResponse`(events/truncated)、`BridgeTextApplyRequest`(object_id/text/generation)、`BridgeCommandRequest`(name/args)。
  - 编解码/校验：严格 JSON（根对象、未知字段、重复键、注释/尾随逗号拒绝）；text 中 NUL/控制字符约束；object_id 无控制字符；命令名 `[a-z][a-z0-9_.-]{0,63}`；超限/非法→`malformed_payload`/`too_large`；编码后负载≤`BridgeAbi.MaxPayloadCharacters`。
- `src/GTBox.Core/Injection/BridgeProtocol.cs`
  - 增加 `CaptureText/ApplyText/Command` 操作、wire 名与 `CapabilitiesJson`（六项 + `text_protocol`/`command_policy`；无 eval）。
  - 新错误码 `malformed_payload`/`forbidden`。
  - `BridgeSessionGate` 构造器新增可选 `captureTextHandler`/`applyTextHandler`/`commandHandler`/`allowedCommands`；`Process` 在既有 HMAC/会话/重放/时间窗/白名单认证后分派：无处理器→`unsupported_operation`；负载严格解析失败→`malformed_payload`/`too_large`；命令不在允许集合→`forbidden`；处理器异常→`internal`；处理器成功结果长度受限。
- `src/GTBox.Core/CommandLine/BridgeSelfTestCommand.cs`
  - `bridge-child` 注册合成处理器（capture 一条 `label:/root/Title`=`合成文本 title`；apply 返回 applied+generation；command 仅 `get_status` 允许）。
  - `bridge-selftest` 新增跨进程验证 capture_text/apply_text/坏 apply/允许命令/未授权命令/非法命令名。
- `src/GTBox.App/SelfTest.G1Bridge.cs`：新增 3 条断言（负载往返；严格拒绝未知字段/重复键/空id/NUL/负generation/非法name/超长文本与args；Gate 处理器/白名单/无处理器）。

## 2. 验证
- Debug selftest：**1740/1740 PASS**（`r206-g1-text-command\selftest-debug\logs\selftest-20261228-135640.log`）；上一版 1737，新增 3 断言。
- Debug CLI `bridge-selftest`：**15/15 PASS**（`r206-g1-text-command\bridge-selftest.out`），退出 0，无残留进程。结果包括：
  - 合成子进程绑定 OwnedJob/身份捕获；管道名随机；
  - ping→pong + 响应 HMAC；
  - capabilities 六项操作（ping/capabilities/shutdown/capture_text/apply_text/command；无 eval）；
  - capture_text 返回签名文本事件（label:/root/Title / 合成文本 title / kind=label）；
  - apply_text 返回 `{"applied":true,"generation":1}`；空 object_id 被 `malformed_payload` 拒绝；
  - command `get_status` 成功；`set_time_scale` 被 `forbidden` 拒绝；非法 name 被 `malformed_payload` 拒绝；
  - shutdown 响应签名、子进程退出0、退出后身份不匹配、Dispose 幂等；
  - 15/15 PASS，进程清理干净。

## 3. 最终门禁（已收尾）
- 从干净 HEAD b6656b77 重建 publish+setup 成功；H 安装 `1.88.37+b6656b77690a3ba580a5342ec7f31ac69c2f181f`；H release selftest **1739/1739 PASS**（`r206-g1-text-command\h-selftest\logs\selftest-20261228-140535.log`）；Debug selftest **1740/1740 PASS**。
- 本地镜像/dist 同步 1.88.37；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 仅合成协议层：无引擎 Hook、DLL 注入、真实文本抓取/回填或真实命令执行；仅 `bridge-child` 合成处理器使用；未接 NativeEmbedSession/产品 UI/Godot 桥。
- 未实现内核连接方 PID 证明、多并发连接、命令参数语义解析/规则加载；未实现真实 CommandBridge 的作弊/修改器命令；不提供 eval/内存读写/任意命令。
- 后续任务：把处理器接入实际宿主/原生桥（先 RGSS/Godot 之一）、为命令增加规则/读写权限与审计、真实样本验证；或继续 G4.1 嵌入一体化与 G4.3 指标。
- 仅单机离线；不测「魔女」；未改真实 H/APPDATA；未 push/Release/签名。
