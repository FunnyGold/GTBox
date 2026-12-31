# Round283 证据：T2 RGSS 收尾只读核查（HMAC 现状 / Dispose 边界 / 探针禁用设计）

日期：2026-12-31 09:2x；轮次：Round283；产品/H **1.89.0**（`c03f0199…`，无代码改动）；只读静态核查，未启动游戏/未注入/未触碰 APPDATA；非作弊 UI 验收（无按钮点击/状态读回）。

## 1. 核查结论
- 目标文本中“RGSS 未认证远程 Eval”已过时：`RgssInjectionClient` 已于 1.88.76（Round111）实现 HMAC-SHA256 会话认证；本轮核实代码现状。
- **RgssInjectionClient**（`src/GTBox.App/RgssInjectionClient.cs`）：
  - `TryAttach`（:50-119）：WOW64 校验；远程 LoadLibraryW 探针；32B 随机会话密钥 + 8B sessionId；`GTBoxRgssAuthInit` 一次性建立（失败拒绝回退旧入口，:77-101）。
  - `Eval`（:138-174）：`_evalLock` 串行化；HMAC-SHA256(key, script UTF-8) 64 ASCII；16B 请求 Magic `AUTG`/ScriptPtr/MacPtr/MacLen64；远程线程 `GTBoxRgssRunAuth`，8s 超时；未加载/已 Dispose 返回 -1100。
  - `Dispose`（:265-271）：`_disposed=true`、`CloseHandle`、`_exportAddr=0`；**未清零 `_sessionKey`；无远程探针禁用；不 FreeLibrary**。
- **探针**（`experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr`）：
  - `GTBoxRgssAuthInit`（:217-225）：AuthReady 时 -2010，空 key -2015；AuthKey[32] 驻留。
  - `GTBoxRgssRunAuth`（:230-257）：未认证 -2011；magic/args/len 校验 -2016/-2017/-2018；HMAC 固定时间比较 -2012/-2014；主线程 RGSSEval。
  - `GTBoxRgssRun`（:259-270）：AuthReady 后 -2013（旧入口禁用）。
  - `GTBoxAgentProcess`（:272-320）：AuthReady 时 Result2=100009（文件脚本入口禁用）。
  - 导出 4 项（:322-326）：AuthInit/RunAuth/Run/AgentProcess；**无 Disable/停用导出，无 AuthKey 清零**。
  - HMAC 仅覆盖 script 字节，无 nonce/计数器绑定；为本地完整性保护，不防御同用户调试权限内存重放。
- **NativeHostWindow**（`src/GTBox.App/NativeHostWindow.xaml.cs`）：`GTBOX_RGSS_INJECT=1` opt-in（:185）；注入前亮度稳定检测（:320-334）；附加日志 sessionId（:337）；注入后 30s 看门狗、连续 5 次 luma<15 中止 Ruby 并 `finally` Dispose（:343-388）；成功后转交 `_rgssInject`（:375-381）；`Closed` Dispose（:125-131）。
- **自测**（`SelfTest.RgssProbe.cs:8-44`）：仅检查内嵌 DLL 32 位/RGSS300-302/导出名/无硬编码路径；**无 Dispose/Disable/密钥清零断言**。
- 历史证据：Round110（1.88.75）`GTBOX_RGSS_WATCHDOG_FORCE_DARK=1` 故障注入验证中止/回滚；Round111（1.88.76）RGSS 探针 HMAC 认证；Round112（1.88.76）rux HMAC 悬浮层修改器 4 步真机（金币/无敌/穿墙/恢复）通过。

## 2. 缺口矩阵
| 项 | 状态 | 说明 |
|---|---|---|
| HMAC-SHA256 会话认证 | **已有**（1.88.76） | 一密钥一会话；旧 `GTBoxRgssRun`/AgentProcess 已禁用；无 nonce/重放绑定 |
| 悬浮层修改器真机 | **已有**（1.88.73–76 sayoko/rux） | 1.89.0 未复跑 rux；最近一次 rux 为 1.88.76 |
| 看门狗“探针黑屏” | 故障注入已验证；真实未复现 | 注入后 30s 窗口；中止仅停止后续 Ruby，探针仍驻留 |
| Dispose/卸载边界 | **仅关句柄** | 托管 key 未清零；探针 AuthKey 未清零；无 Disable 导出；不 FreeLibrary |
| 统一 G1/命名管道/审计 | **未接入** | RGSS 独立 HMAC 会话；sessionId 仅日志；未进 BridgeProtocol 审计 |
| 自测覆盖 | 部分 | 无 Disable/Dispose/清钥断言 |

## 3. 下一步设计（详见 `docs/计划-T2-RGSS收尾-2026-12-31.md`）
- 探针新增 `GTBoxRgssDisable` 导出 + `AuthDisabled` 标志：清零 AuthKey/AuthEvalCount；禁用后 AuthInit/RunAuth 返回 -2019、Run 返回 -2013、AgentProcess Result2=100009；不远程 FreeLibrary。
- 宿主 Dispose：先置 `_disposed`，best-effort 短超时远程调用 Disable（失败仅 WARN），清零 `_sessionKey`（CryptographicOperations.ZeroMemory），清 `_exportAddr`，关句柄。
- 重建 32 位探针 DLL（需定位 FPC/Lazarus；当前仓库仅 .lpr）→ 更新内嵌资源/哈希/自测/版本（预计 1.89.1）→ H 真机 sayoko/rux 悬浮层回归 + FORCE_DARK 中止路径 + 外部旧入口/禁用后拒绝外部审计。
- 统一 G1/命名管道另立设计，不在本轮小步内；不声称热卸载/强安全边界。
- 本轮无代码改动/未启动/未触碰 APPDATA/未 push；记录提交后本地领先10，下一节点 Round285。
