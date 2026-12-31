# Round301 证据：T2 Stage 1 宿主侧统一审计 bridge-audit.jsonl 实施 + H 1.89.4 真机验证

日期：2026-12-31；轮次：Round301；产品/H **1.89.4**（源码 `81d09eb42dfab6157bed25924f006c5749885248`）；注入主线 T2（宿主审计，未接 G1 命名管道）；审计 `r396-t2-rgss-audit-1894`、`r397-t2-rgss-audit-rux-1894`、`r398-t2-rgss-audit-watchdog-1894`。本轮含真实 UI 作弊验收（操作入口=GTBox 悬浮层“修改”页按钮 → 宿主 RgssInjectionClient.Eval → RGSS 真状态读回）。

## 1. 实现（源码提交 `81d09eb4`）
- 新增 `src/GTBox.Core/Injection/RgssAudit.cs`：`AppPaths.LogsDir\bridge-audit.jsonl`；schema=1、family=`rgss`、transport=`remote-thread-hmac-sha256`；每行必填 `tsUtc/schema/family/transport/sessionId/kind/initiator/result`，可选 `action/evalRc/probeVersion/pid/stateDigest/note`；>=4MB 轮转到 `.1`；写入异常全部吞掉；不记录会话密钥/HMAC/脚本正文/游戏原文。
- `RgssInjectionClient`：`ProbeVersion` 懒加载内嵌探针 SHA256 前 12 位；认证成功写 `attach`；`Dispose` 各分支写 `disable`(ok) / `disable_skip`(target_exited) / `disable_fail`(thread_create_failed|timeout_or_exit|exception)；保持 1.89.3 先尝试 Disable 的语义。
- `NativeHostWindow`：`ExecuteRgssModifierAsync` 成功/失败/异常分别写 `action`（initiator=`overlay:modifier:button`，含 action/evalRc/result/probeVersion）；看门狗 `darkStreak>=5` 写 `watchdog_abort`（initiator=`auto:watchdog`，result=aborted，含 pid/probeVersion）。
- 版本六文件升 1.89.4（App/Cli/Core csproj、publish.ps1、GTBox.iss、README release notes 链接修正）；`docs/release-notes-1.89.4.md` 新增。

## 2. 构建/自测/安装
- Debug 构建 0 错误；Debug 自测 **1800/1800**（新增 `TestRgssAudit`：JSONL 字段断言 + 不含 sessionKey/token/script/ruby；日志 `r396...\selftest-debug-1800.log`）。
- `publish.ps1 -Version 1.89.4`：exit0；构建提交 `81d09eb42dfab6157bed25924f006c5749885248`（sourceTreeClean=True）；`GTBox.exe`/`gtbox-cli.exe` 均 ProductVersion=`1.89.4+81d09eb4…`；zip `dist\GTBox-1.89.4-win-x64.zip` **112,893,172B** SHA-256 `207655EA99F15085A038DBAF5886C81079F3C4F9EF495AA413724F4C5AC0995B`。
- `build_setup.ps1` exit0；`dist\GTBox-1.89.4-Setup.exe` **100,620,209B** SHA-256 `77154E52753FA7DC60719F25EB90F5908D0A553C5F7806C58A21A36FBD34E210`。
- 静默安装 H exit0；H `GTBox.exe` **74,699,527B** SHA-256 `06F18AE615F85BF9C1EEEBF6EAF418E13CE84720F579797C964A6FE6628278FE`，`gtbox-cli.exe` **76,554,658B** SHA-256 `F4F4635AE9606E507DDF048AECA8F96E7233AA38B36588D46ED2E777B8D68959`；版本均 `1.89.4+81d09eb4…`；H build-info `sourceTreeClean=true`。
- H 自测 **1799/1799** 全部通过（含新增 T2 RGSS 审计断言；日志 `r396...\selftest-h-1799.log`）。Debug/H 计数差 1 为既有 Debug-only 自测差异。
- 探针未改：`GTBoxRgssProbe32.dll` 40,960B SHA-256 `0550FE354F4B341FF0499427E5AFD3382133FFE5FFF084A3255859CF8A0DA909`；审计 probeVersion=`0550fe354f4b`。

## 3. 真机 A：H 1.89.4 rux 悬浮层 8 个按钮（`r397`，WaitSec220）
- 初次 run0 因通过 Python 启动的 Windows PowerShell 5.1 缺 `Get-FileHash`（未设 `PSModulePath`）在 runner 启动处失败：`host/game window not found`；无进程残留。设 `PSModulePath=C:\Windows\System32\WindowsPowerShell\v1.0\Modules;C:\Program Files\WindowsPowerShell\Modules` 后重跑；run0 输出保留为 `run0*.txt`。
- 有效 run：py_exit0、hostTestExit0、elapsed242.3s；host 正常关闭 `wmClose=true`；无残留。
- 注入：game PID **30592**；`injectionLoaded=true`（78.92s）；legacyRun 负例 `-2013`；RGSS300 HMAC 会话 **`7fc68332668fbb5e`**；地图就绪 map3 `冒険者ギルド (20,9)`。
- 操作入口/按钮（真实点击 GTBox 悬浮层“修改”页，状态由宿主 RGSS 状态读回）与结果：
  1. 金钱 +10000 → gold `0→10000`，其他 false/1×，modified `0`；`ok=true`
  2. 无敌 → god `false→true`，modified `1`；`ok=true`
  3. 穿墙 → wall `false→true`，modified `2`；`ok=true`
  4. 全部恢复默认 → god/wall `false`，gold 保留 `10000`，modified `0`；`ok=true`
  5. 不遇敌 → noenc `false→true`，modified `1`；`ok=true`
  6. 移速 2× → speed `1→2`，modified `2`；`ok=true`
  7. 移速 4× → speed `2→4`；`ok=true`
  8. 全部恢复默认 → god/wall/noenc false，speed `4→1`，gold 保留 `10000`，modified `0`；`ok=true`
- 宿主日志：8 条 `悬浮层修改器：…已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`；关闭 INFO `RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）`、无 WARN；`elapsed241.x` 说明见 host log。
- 归档 `r397...\bridge-audit.jsonl`（2,658B）10 行（同一 sessionId `7fc68332668fbb5e`）：
  - 1× `attach`（`auto:attach`，ok，pid30592，probeVersion0550fe354f4b）
  - 8× `action`（`overlay:modifier:button`，ok，evalRc=0；actions=`gold_add_10000`、`toggle_god`、`toggle_wall`、`restore_all`、`toggle_no_encounter`、`speed_set:2`、`speed_set:4`、`restore_all`）
  - 1× `disable_skip`（`auto:dispose`，result=`target_exited`）
- 无任何 sessionKey/HMAC/token/script/ruby/脚本正文键；无残留进程。

## 4. 真机 B：H 1.89.4 FORCE_DARK 看门狗（`r398`，sayoko，WaitSec70）
- `GTBOX_RGSS_WATCHDOG_FORCE_DARK=1`；game PID **28492**；`watchdogAbort=true`（64.13s，`injectionLoaded=false` 预期：看门狗先命中）；`process_alive=true`；探针模块 `GTBoxRgssProbe32-0550FE354F4B.dll` base `246939648`。
- 中止后外部探针调用：`AuthInit` rc=-2019、`RunAuth(nil)` rc=-2019、`legacy Run` rc=-2013（软禁用已生效）。
- 宿主日志 WARN `注入后画面连续近黑（luma=0.0，streak=5，连续5秒），中止 Ruby 执行并回滚注入客户端`，随后 INFO `RGSS 探针已软禁用（AuthDisabled/密钥清零；DLL 驻留至游戏退出）`。
- 归档 `r398...\bridge-audit.jsonl`（716B）3 行，同一 sessionId **`686f63a6ee6345a5`**：`attach`（05:05:07.796Z，pid28492）→ `watchdog_abort`（05:05:12.971Z，result=aborted，pid28492）→ `disable`（05:05:12.976Z，result=ok）。
- 无残留进程。

## 5. 数据保护/清理/边界
- 仅本次 runner tag `r397h1894`（失败 run0）、`r397h1894b`、`r398h1894` 的 data/home/evidence 已清理；r396 隔离 selftest data/h-data 已清理；真实 `%APPDATA%\Godot` 最新写入仍 **2026-12-30 17:55**；无残留进程。
- 归档目录均含 `manifest-sha256.txt`（r396=6、r397=61、r398=21 文件）。
- **诚实边界**：Stage 1 只做宿主侧统一审计；RGSS 数据面仍是远程线程 HMAC-SHA256（transport 字段如实标注），**未接入 G1 命名管道/GTB1 帧**。审计写失败静默吞掉仅由代码路径保证（未单独做写失败注入实测）；4MB 轮转未在真机触发；`disable_fail` 分支仅有代码路径未逐一真机触发；rux `action` 的 stateDigest 未写（状态由 UI 状态读回与结果 JSON 记录）。
