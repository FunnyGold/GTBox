# GTBox 1.89.4 发布说明（Round301，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T2 Stage 1 宿主侧统一审计**——新增 `bridge-audit.jsonl`，把 RGSS 注入会话 attach / 悬浮层修改器按钮 action / 软禁用结果 / 看门狗中止纳入统一审计格式。数据面仍为远程线程 HMAC-SHA256（未接入 G1 命名管道）；本轮只做宿主审计与自测，不改探针、不改 1.89.3 软禁用/HMAC/看门狗逻辑。

## 变更（1.89.4）
- 新增 `src/GTBox.Core/Injection/RgssAudit.cs`（namespace `GTBox.Core`）：
  - 输出 `AppPaths.LogsDir\bridge-audit.jsonl`，schema=1、family=`rgss`、transport=`remote-thread-hmac-sha256`，每行含 `tsUtc/sessionId/kind/initiator/result`，可选 `action/evalRc/probeVersion/pid/stateDigest/note`；
  - `>=4MB` 轮转到 `.1`；写入异常全部吞掉，不影响注入/按钮/关闭主流程；
  - 不记录会话密钥、HMAC、脚本正文、游戏原文；`Digest` 仅用于显式摘要字段。
- `RgssInjectionClient`：
  - `ProbeVersion` 懒加载内嵌探针 DLL 的 SHA-256 前 12 位（小写）；
  - 认证成功后写 `attach`（initiator=`auto:attach`，含 probeVersion/pid）；
  - `Dispose` 各分支：软禁用成功 `disable`(ok)；线程创建失败或等待失败且进程已退出 `disable_skip`(target_exited)；进程存活失败 `disable_fail`(thread_create_failed/timeout_or_exit)；异常 `disable_fail`(exception)；保持 1.89.3 先尝试 Disable 的语义。
- `NativeHostWindow`：
  - `ExecuteRgssModifierAsync` 在 Eval 成功/失败/异常时写 `action`（initiator=`overlay:modifier:button`，含 action/evalRc/result/probeVersion）；
  - 看门狗 `darkStreak>=5` 中止时写 `watchdog_abort`(aborted，含 pid/probeVersion)。
- 版本六文件升 **1.89.4**（App/Cli/Core csproj、publish.ps1、GTBox.iss、README）；README 发布说明链接修正为 `release-notes-1.89.4.md`。

## 验证（源码提交前）
- Debug 构建 0 错误；Debug 自测 **1800/1800**（新增 `TestRgssAudit`：JSONL 字段 schema/family/transport/sessionId/kind/initiator/action/evalRc/result/probeVersion 断言 + 无 sessionKey/token/script/ruby 敏感字段断言）。
- 发布/H、真机 `bridge-audit.jsonl` 验证结果待本轮后续填写。
