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
- 发布：`publish.ps1 -Version 1.89.4` exit0，commit `81d09eb42dfab6157bed25924f006c5749885248`（sourceTreeClean=True）；zip `dist\GTBox-1.89.4-win-x64.zip` **112,893,172B** SHA-256 `207655EA99F15085A038DBAF5886C81079F3C4F9EF495AA413724F4C5AC0995B`；`build_setup.ps1` exit0，`dist\GTBox-1.89.4-Setup.exe` **100,620,209B** SHA-256 `77154E52753FA7DC60719F25EB90F5908D0A553C5F7806C58A21A36FBD34E210`。
- H：静默安装 exit0，`1.89.4+81d09eb4…`；H 自测 **1799/1799**（含 `TestRgssAudit`）；H GTBox.exe 74,699,527B SHA-256 `06F18AE6…78FE`；build-info sourceTreeClean=true。
- 真机 `r397` H1.89.4 rux（`GTBOX_RGSS_INJECT=1`、WaitSec220、hostTestExit0、elapsed242.3s）：悬浮层“修改”页 8 按钮真实点击全部 ok（金钱+10000 后 gold 0→10000、无敌、穿墙、全部恢复默认且 gold 保留、不遇敌、移速2×、移速4×、全部恢复默认）；日志 8 条 `悬浮层修改器…RGSSEval=0`；`bridge-audit.jsonl` 同 sessionId `7fc68332668fbb5e`：`attach`(auto:attach,pid30592)→8×`action`(overlay:modifier:button,evalRc=0,ok)→`disable_skip`(auto:dispose,target_exited)；关闭日志 INFO 跳过无 WARN；无残留。
- 真机 `r398` FORCE_DARK sayoko（WaitSec70）：PID28492，`watchdogAbort=true`（64.13s），进程存活；中止后外部 AuthInit=-2019、RunAuth=-2019、Run=-2013；`bridge-audit.jsonl` 同 sessionId `686f63a6ee6345a5`：`attach`→`watchdog_abort`(aborted,pid28492)→`disable`(ok)；日志 WARN 近黑后 INFO 已软禁用；无残留。
- 数据保护：真实 `%APPDATA%\Godot` 最新写入仍 2026-12-30 17:55；本次隔离 data/home/evidence 已清理；探针未改（SHA `0550FE35…A909`）。
- **边界**：Stage 1 只做宿主侧统一审计，RGSS 数据面仍是远程线程 HMAC-SHA256，未接入 G1 命名管道/GTB1；写失败注入、4MB 轮转、`disable_fail` 分支未逐一真机实测。完整证据见 `docs/evidence/round396-t2-rgss-audit-1.89.4-2026-12-31.md`。

## 推送状态（Round305）
- 已随 Round305 从 E 镜像推送 GitHub main（`c4e1b2f6..04ce09e3`，12 提交；远端 main `04ce09e373076196eb1ef1eb4b272618de6ba10f`）；1.89.4/1.89.5 首次上 GitHub；未 Release/tag/签名。
