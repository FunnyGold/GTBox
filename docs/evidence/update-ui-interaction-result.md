# P0-1 更新页真实按钮交互验证结果（GTBox 1.85.20）

- 时间：2026-12-18 04:03–04:06（Asia/Shanghai）
- 被测：`dist\GTBox-1.85.20-Setup.exe` 对应的已安装隔离副本 `GTBox-1.85.20-installtest`（GTBox.exe 复制到每个场景的隔离 `app\`，`GTBOX_DATA_DIR` 指向场景隔离 `data\`，`GTBOX_NEWFRONT_PAGE=5` 进入“更新与关于”页）
- 方式：真实 WPF 窗口 UI Automation 读取文本/按钮 Enabled/ProgressBar 数值，InvokePattern 真实点击“检查更新 / 立即更新 / 取消下载”及 ThemedDialog 按钮；本地 Python HTTP 更新源（127.0.0.1），`/slow/` 路径按 16KiB/80ms 分块发送 4MiB 载荷，普通路径返回小体积假安装器（真实编译的 exe，返回 0 或 5，记录收到的参数）
- 脚本：`E:\Downloads\DeepSeek\GTBox\tools\update-ui-interaction-test.ps1`
- 运行命令（Windows PowerShell 5.1）：
  `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-ui-interaction-test.ps1 -Scenario All`
- 退出码：`0`；结果：PASS=4，FAIL=0，UNVERIFIED=0
- 结果与证据目录：`E:\Downloads\DeepSeek\update-ui-e2e\runs\20261218-040304\`
  - 汇总：`result.json`（另有 `E:\Downloads\DeepSeek\update-ui-e2e\latest-result.json`、控制台日志 `E:\Downloads\DeepSeek\update-ui-e2e\run-all-console.log`）
  - 各场景证据在其 `evidence\` 下：UIA 快照（`*.ui.json`）、对话框快照（`*.dialog.json`）、下载时间线（`*-samples-*.json`）、HTTP 事件（`http.jsonl`）、App 日志副本（`logs\`）、假安装器日志（`fake-setup.log`）、捕获的 pending / update-result / apply-update 脚本。

## 场景结果

| # | 场景 | 结果 | 关键证据 |
|---|------|------|----------|
| A | `A_cancel_recover`：检查更新→取消“发现新版本”确认（跳过）→点“立即更新”→慢速下载中→点“取消下载”→恢复后再次“检查更新/立即更新”→完成下载与二次校验→启动假安装器(rc=0)→重启 | **PASS**（18 项检查，69.6s） | 初始态：v1.85.20 / 暂无可用更新 / 检查更新=True / 立即更新=False / 取消下载=False。点“立即更新”后下载进度条数值从 0 前进到约 6%（文本“阶段：正在下载 …%”）；期间取消下载=True、检查更新/立即更新=False。点“取消下载”后显示“已取消下载更新”“阶段：已取消下载”，进度条从 UIA 树消失，两次 0.6s 稳定采样阶段不变、无进度条；按钮恢复：检查更新=True、立即更新=True、取消下载=False，旧 App 仍存活、无残留弹窗。HTTP：`client_disconnected`，`bytes_sent=638976/4194304`（ConnectionAbortedError），慢速请求从未 complete。取消后 `pending.json` 不存在、`attempts` 下 0 个目录、无 `.part`/Setup.exe（updates 下仅剩 `update.lock`），无 wscript/cmd/安装器进程。随后再次检查更新成功拿到可用更新；再次立即更新完成下载/二次校验并弹出“下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。”；点“知道了”后旧 App 退出，cmd 真实启动假安装器（日志含 `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART … /DIR=<隔离 app> /LOG=<隔离日志>`，rc=0），脚本写 `OK` 并重启新 App；重启后页面与弹窗如实提示“安装器报告成功，但当前仍是 v1.85.20，未能确认升级到 1.85.21。请查看安装日志后手动安装。”（未误报“上次自动升级成功”），确认后 pending 清除、attempts 无残留。 |
| B | `B_sha_fail_retry`：清单 sha256 写成全 0 → 立即更新失败 → 错误弹窗与页面原因 → 关闭后按钮恢复 → 修正清单重试成功 | **PASS**（11 项检查，56.8s） | 失败页保留 `更新失败：SHA-256 或文件大小校验不通过（可能下载被代理改写或文件不完整）` 与 `阶段：下载失败`；弹窗“下载/校验 1.85.21 失败：… 可以稍后重试；…手动下载安装包：http://127.0.0.1:<port>/fast/GTBox-1.85.21-Setup.exe”。关闭弹窗后原因仍在，检查更新=True、立即更新=True、取消下载=False，进度条无；无 pending、attempts=0、无 `.part`/exe、未启动 wscript/cmd/安装器（fake log 为空）。修正 sha 后重新点“检查更新”成功，取消确认后“立即更新”再次下载/校验通过并出现安装提示，假安装器 rc=0、重启新 App；报告如实显示“安装器报告成功，但当前仍是 v1.85.20”（假安装器未真正替换 exe），未误报成功。 |
| C | `C_installer_fail5`：清单正确 + 假安装器返回 5 → 立即更新 → 重启更新页显示“上次自动升级…失败（FAIL 5）”→ 再次重启不重复弹 | **PASS**（10 项检查，37.7s） | 成功点击路径同上；`captured-pending.json` 含 Version 1.85.21、隔离 AppDir/SetupPath/AttemptDir/ResultPath；`captured-update-result.txt` = `FAIL 5`；fake-setup.log 记录 rc=5 且参数含 `/VERYSILENT`、`/DIR=<隔离 app>`、`/LOG=`；update.log 含 `installer exit code 5`。重启后弹窗消息“上次自动升级到 1.85.21 失败（安装脚本结果：FAIL 5，当前仍是 v1.85.20）。请查看安装日志后手动运行安装包。”，页面 `UpdateLastResultText` 同样显示，未出现成功文案。确认后 pending 清除、attempts 无残留；再次启动后无旧报告弹窗，`UpdateLastResultText` 回到默认“暂无自动升级记录”，初始按钮态正常（检查更新=True、立即更新=False、取消下载=False）。 |
| D | `D_pending_inject`：隔离 data 手工写 pending.json + `attempts\<id>\update-result.txt(FAIL 5)`，另放诱饵 attempt 目录与 updates 根 LEGACY-DECOY 旧标记 → 启动显示 → 重启不重复 | **PASS**（5 项检查，21.4s） | 启动即弹窗并在更新页显示同上的 FAIL 5 报告（未串到诱饵内容）；消费后 pending.json 与指定的 attempt 目录被清理；无关的诱饵 `attempts\decoy…\keep\unrelated.txt` 仍在。再次启动无旧结果弹窗，页面回到默认“暂无自动升级记录”。 |

## 发现的缺陷 / 行为记录

1. **P0 三项按钮交互未发现功能缺陷**：无按钮卡灰 / CanExecute 不刷新 / BusyText 不恢复 / 状态文本卡住；下载中取消、sha 失败、失败后重试成功后，按钮状态均正确恢复；无重复弹窗；取消与失败都清理了本次 attempt 和 `.part`，未产生 pending、未进入安装链。
2. **观察（环境并发限制，非用户单实例路径缺陷）**：第一次全量运行时（`E:\Downloads\DeepSeek\update-ui-e2e\runs\20261218-035947\`）场景 C 在 55s 内未启动假安装器：当时有**另一个测试代理的 `GTBox.exe`**（`E:\Downloads\DeepSeek\update-dual-e2e\…\实例一\GTBox.exe`）仍在运行。原因：`src\GTBox.App\UpdateService.cs` 生成的 `apply-update.cmd` 用 `tasklist /FI "IMAGENAME eq GTBox.exe"` 等待**全机同名进程**退出，不按安装路径过滤；该次证据：`C_installer_fail5\evidence\captured-pending.json` 已写入、`update.log` 仅停在 `waiting for GTBox to exit`、`fake-setup.log` 为空。等外部实例退出后按同一脚本重跑（最终 run `20261218-040304`）C 完整通过。建议：若需支持“多个隔离安装副本并行/另一个 GTBox 副本仍在运行”，安装脚本应只等待当前安装目录的进程，而不是全机 `GTBox.exe`。
3. **测试构造说明（D 的诱饵断言）**：第一版断言要求 updates 根下旧固定路径 `update-result.txt`（LEGACY-DECOY）也保留，实际被清掉。核对源码 `UpdateService.ClearPending`（`UpdateService.cs` 第 835 行）无条件删除 legacy 根标记，再由 `ResolveResultPath` 删除 pending 指向的 attempt 内标记，且 `TryDeleteOwnAttempt` 只删除 pending.AttemptDir。因此这是**旧格式根标记的常规清理，不是产品清错活动 attempt**；测试已改为断言无关诱饵 attempt 目录保留、报告未串内容，并把 legacy 根文件被清记为观察项。
4. **说明**：本地无版本高于 1.85.20 的可执行包，未走真实替换 exe 的成功升级；成功路径用真实编译的假安装器（rc=0）走完 cmd/VBS/重启链，App 因当前版本仍 1.85.20 < 1.85.21 而如实提示“安装器报告成功，但当前仍是…”，属设计中的保守提示而非误报缺陷。真实 Inno 替换语义未在本次验证范围内。

---

# 最终回归：已安装 1.85.23（补充验证）

- 被测：`E:\Downloads\DeepSeek\GTBox-1.85.23-installtest`（复制到隔离 app，`GTBOX_DATA_DIR` 隔离 data，`GTBOX_NEWFRONT_PAGE=5`）；更新源目标版本设为 **1.85.24**（高于本机版本，才能触发“有可用更新”）。
- 命令：
  ```
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-ui-interaction-test.ps1 -InstallSource E:\Downloads\DeepSeek\GTBox-1.85.23-installtest -Version 1.85.24 -Scenario All
  ```
- 退出码：**0**；**PASS=4，FAIL=0，UNVERIFIED=0**（脚本已改为从被测 GTBox.exe 自动读取 CurrentVersion，断言不再硬编码 1.85.20/1.85.21）。
- 汇总：[result.json](E:\Downloads\DeepSeek\update-ui-e2e\runs\20261218-045751\result.json)；控制台日志：`E:\Downloads\DeepSeek\update-ui-e2e\run-all-1.85.23-console.log`

| 场景 | 结果 | 1.85.23 证据要点（`...\runs\20261218-045751\<场景>\evidence\`） |
|---|---|---|
| A `A_cancel_recover`（18 项） | **PASS**（48.2s） | 初始页显示 v1.85.23 / 暂无可用更新 / 立即更新禁用；检查更新→取消确认后显示可用更新；立即更新后进度条数值前进到约 8%（“阶段：正在下载 12%”）；取消下载后“已取消下载更新”“阶段：已取消下载”、进度条消失、两次稳定采样不回跳；按钮恢复（检查更新=True、立即更新=True、取消下载=False），旧 App 存活、无弹窗；HTTP `client_disconnected`，bytes_sent=688128/4194304；取消后 pending 不存在、attempts=0、无 .part/Setup.exe（updates 下为空）、无 wscript/cmd/安装器。恢复后再检查→立即更新→安装提示→假安装器 rc=0（参数含 /VERYSILENT /DIR=隔离 app /LOG=）→重启，重启报告“安装器报告成功，但当前仍是 v1.85.23，未能确认升级到 1.85.24”，不误报成功；确认后 pending 清除、attempts 无残留。 |
| B `B_sha_fail_retry`（11 项） | **PASS**（41.0s） | sha 错时页面保留“更新失败：SHA-256 或文件大小校验不通过…”与“阶段：下载失败”，Ui.Error 弹窗给出原因、重试建议与手动下载地址；关闭弹窗后原因保留、按钮恢复；无 pending/attempt/.part，fake log 为空，未启动安装链。修正清单后重新检查→立即更新成功，安装提示→rc=0 假安装器→重启报告“安装器报告成功，但当前仍是 v1.85.23”，不误报成功。 |
| C `C_installer_fail5`（10 项） | **PASS**（46.5s） | 假安装器 rc=5，参数含 /VERYSILENT /DIR=隔离 app /LOG=；捕获 pending（Version=1.85.24、隔离路径）与 update-result.txt=`FAIL 5`；update.log 含 `installer exit code 5`。重启弹窗与页面显示“上次自动升级到 1.85.24 失败（安装脚本结果：FAIL 5，当前仍是 v1.85.23）”；确认后 pending/attempts 清理；再次启动无旧报告弹窗，页面“暂无自动升级记录”，按钮态正常。 |
| D `D_pending_inject`（5 项） | **PASS**（24.1s） | 手工注入 pending + attempt 内 `FAIL 5` 后启动，页面与弹窗显示同一 FAIL 5 报告（当前 v1.85.23），未串 LEGACY-DECOY；指定 pending/attempt 清理；无关诱饵 attempt 目录及文件保留（legacy 根标记仍被常规清理，同前观察）；再次启动不重复弹旧结果，回到默认文案。 |

## 场景 E：锁目录不可写 → “无法创建更新互斥锁”提示 — **UNVERIFIED（保守评估，未执行 UI）**

- 轻量评估已加入脚本 `-Scenario LockUnavailable`，运行命令：
  `powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-ui-interaction-test.ps1 -InstallSource E:\Downloads\DeepSeek\GTBox-1.85.23-installtest -Version 1.85.24 -Scenario LockUnavailable`
- 退出码：**3**（仅 UNVERIFIED，无断言失败）；结果：`E:\Downloads\DeepSeek\update-ui-e2e\runs\20261218-050059\result.json`（`latest-lock-assessment.json`）；评估详情：`...\runs\20261218-050059\E_lock_unavailable\lock-unavailable-assessment.json`。
- 无法隔离验证的原因：
  1. `UpdateRunLock.GlobalLockDirectory`（`src\GTBox.App\UpdateRunLock.cs` L57-66）优先用 `Environment.GetFolderPath(SpecialFolder.LocalApplicationData)`，**仅当返回空**才回退 `LOCALAPPDATA` 环境变量，再回退临时目录；锁目录与 `GTBOX_DATA_DIR` 无关，是每用户固定路径。
  2. 探针实测（`E:\Downloads\DeepSeek\update-ui-e2e\lock_env_probe.ps1` / `.out.txt`）：子进程设 `LOCALAPPDATA=Z:\nonexistent-gtbox-probe\LocalAppData`（并设无效 USERPROFILE/APPDATA）后，`GetFolderPath(LocalApplicationData)` 仍返回 `C:\Users\Administrator\AppData\Local`，解析锁目录仍为 `C:\Users\Administrator\AppData\Local\GTBox`（真实存在，其中有 update-global.lock）。
  3. 要让该目录不可写只能占名/改 ACL 等，会触碰隔离范围之外并与同用户真实 GTBox、其它实例共享的目录，超出授权且可能影响 H/其他测试，故不执行，不伪造 UI 结果。
- 仅源码核对（未运行验证）：`MainViewModel.Update.cs` L515 取锁后，L525-533 对 `Degraded` 在任何 CTS/attempt 创建前 `Ui.Error(UpdateRunLock.UnavailableMessage)` 并 return；`UnavailableMessage = "无法创建更新互斥锁，请检查 %LOCALAPPDATA%\GTBox 目录写权限后重试；本次未开始下载"`，同时 `UpdateStatusText = "更新失败：" + UnavailableMessage`、`UpdateStageText = "阶段：更新不可用（无法创建更新互斥锁）"`，using 释放 Busy。产品内置 `SelfTest.HiddenUpdate.cs` 用显式 lockDir 参数测过 TryAcquire 降级与提示文案，但本次未执行该自测，也不等同于 UI 验证。

## 1.85.23 回归结论

- A/B/C/D 全部 **PASS**（真实 UIA 点击、真实本地 HTTP 慢速/断流观察、真实 VBS→cmd→假安装器→重启链）；P0 按钮交互未发现功能缺陷。
- 新构建的初始页多出“恢复上次版本”按钮（禁用），未影响更新按钮可用性；其余取消/失败/重试/报告行为与 1.85.20 一致。
- 场景 E **UNVERIFIED**：受隔离权限与产品全局锁路径设计限制，未做真实 UI 触发；原因与源码依据如上。

---

# 1.85.24 回归（2026-12-18 05:30–05:33）

## A–D（对已安装 1.85.24）

- 命令：`powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-ui-interaction-test.ps1 -InstallSource E:\Downloads\DeepSeek\GTBox-1.85.24-installtest -Version 1.85.25 -Scenario All`
- 退出码 **0**；**PASS=4，FAIL=0**。证据：`E:\Downloads\DeepSeek\update-ui-e2e\runs\20261218-053033\result.json`；控制台：`E:\Downloads\DeepSeek\update-ui-e2e\run-all-1.85.24-console.log`。
- A `A_cancel_recover`（18 项，39.0s）**PASS**：v1.85.24 初始态；检查→取消确认→立即更新，进度到约 5.5%（阶段“正在下载 8%”）；取消后“已取消下载更新”“阶段：已取消下载”，进度条消失、稳定不回跳，按钮恢复（检查/立即更新可用、取消下载禁用）；HTTP `client_disconnected`，507904/4194304；无 pending/attempts/.part/Setup、无 wscript/cmd/安装器、无弹窗；恢复后再次立即更新→安装提示→假安装器 rc=0（真实 /VERYSILENT /DIR=隔离目录 /LOG=）→重启提示“安装器报告成功，但当前仍是 v1.85.24，未能确认升级到 1.85.25”，pending/attempts 清理。
- B `B_sha_fail_retry`（11 项，35.3s）**PASS**：sha 错页面显示“更新失败：SHA-256 或文件大小校验不通过…”+“阶段：下载失败”，Ui.Error 说明原因/重试建议/手动地址；关后按钮恢复，无 pending/attempt/.part，未启动安装链；修正清单后重试成功→rc=0 假安装器→重启如实提示当前仍 1.85.24。
- C `C_installer_fail5`（10 项，41.0s）**PASS**：假安装器 rc=5 参数含 /VERYSILENT /DIR=隔离目录 /LOG=；捕获 pending（Version 1.85.25）与 `FAIL 5`；update.log 含 installer exit code 5；重启弹窗与页面显示“上次自动升级到 1.85.25 失败（安装脚本结果：FAIL 5，当前仍是 v1.85.24）”；确认后 pending/attempts 清理；再次启动不重复旧报告、回到“暂无自动升级记录”，按钮态正常。
- D `D_pending_inject`（5 项，19.5s）**PASS**：注入 FAIL 5 后显示同报告（当前 v1.85.24），指定 pending/attempt 清理，诱饵 attempt 目录及文件保留、报告未串 LEGACY-DECOY，再次启动不重复弹旧结果。

## E：锁目录不可写（显式测试模式）— **PASS**

- 命令：`powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-ui-interaction-test.ps1 -InstallSource E:\Downloads\DeepSeek\GTBox-1.85.24-installtest -Version 1.85.25 -Scenario LockUnavailable`
- 退出码 **0**；**PASS**（14 项，24.2s）。证据：`E:\Downloads\DeepSeek\update-ui-e2e\runs\20261218-053002\result.json`；`...\runs\20261218-053002\E_lock_unavailable\evidence\`（UIA/对话框快照、`http.jsonl`、`after-lock-errors.artifacts.json`、logs、scenario-result.json）。
- 方法：脚本 `Start-App` 增加 `-ExtraEnv`，启动被测 GTBox 子进程时设 `GTBOX_TEST_MODE=1`、`GTBOX_TEST_UPDATE_LOCK_DIR=E:\Downloads\DeepSeek\update-ui-e2e\runs\20261218-053002\E_lock_unavailable\blocked-lock-dir`，该路径先写入普通文件占名，使 `TryAcquire` 的 `Directory.CreateDirectory` 失败→Degraded；未触碰真实 `%LOCALAPPDATA%\GTBox`。
- 结果（全部 PASS）：
  1. 开启动自动检查（回环安全源）：发现新版弹“发现新版本 1.85.25”确认，点“取消”跳过→“有可用更新”、立即更新可用。
  2. 点“立即更新”：弹出 `GTBox — 出错了` Ui.Error，消息**精确等于**“无法创建更新互斥锁，请检查 %LOCALAPPDATA%\GTBox 目录写权限后重试；本次未开始下载”；页面显示“更新失败：<同一提示>”与“阶段：更新不可用（无法创建更新互斥锁）”；HTTP 清单请求数保持 1、无 fast/slow 下载请求；关弹窗后无残留弹窗，立即更新/检查更新=True、取消下载=False、App 存活（Busy 已恢复）。
  3. 点“检查更新”：同样弹出精确 Ui.Error；页面同一失败文本与阶段；清单请求数保持 1（未新增请求）、无下载请求；关弹窗后检查更新=True、取消下载=False、无弹窗、App 存活，页面原因保留且阶段不再是“正在检查更新”。
  4. 全程无 pending、`updates\attempts` 未创建、updates 下 0 个文件（无 .part/Setup）、无 wscript/cmd/安装器进程、fake-setup.log 为空；占名文件仍在；真实默认锁目录未被本场景改动。
- 可选附加项（仅设 `GTBOX_TEST_UPDATE_LOCK_DIR` 但不设 `GTBOX_TEST_MODE=1` 应仍用默认锁不降级）**未单独跑 UI 验证（UNVERIFIED）**；源码 `UpdateRunLock.cs` L105-118 及内置 SelfTest.HiddenUpdate.cs 有对应门槛（本次未执行自测）。

## F：非回环 HTTP 更新源安全提示 — **UNVERIFIED（未实现/未执行）**

- 本次未在脚本中实现 F 场景、未执行 UI 验证，故不给 PASS/FAIL。
- 可行性记录：本机存在非回环 IPv4（192.168.1.202 等），技术上可用非回环地址绑定本地 HTTP server；但需扩展 server bind 与单独确认/取消/确认后“安装包地址不是 HTTPS，无法下载”的弹窗序列，在 7 分钟窗口内未完成，按约定标 UNVERIFIED。
- 仅源码核对（未运行）：`MainViewModel.Update.cs` L152-198 定义 `InsecureFeedTitle="不安全更新源"`、确认文案“当前清单源使用不安全的 HTTP。仅允许继续检查清单；安装包下载仍强制 HTTPS（回环除外）…”；自动检查在 `IsInsecureHttpFeed` 为真时直接设为“自动检查已跳过：更新源不是 HTTPS，请手动检查并确认或改用 HTTPS”且不发请求（L373-385）；手动检查取消不发请求（ConfirmInsecureFeed 返回 false）；确认后 `allowInsecureHttp=true` 仅用于查清单，`IsUsableUpdate` 拒绝非 HTTPS/非回环安装包地址并 `ShowUpdateUnavailable`→“发现新版 …，但安装包地址不是 HTTPS，无法下载”/“阶段：无法下载（安装包地址不是 HTTPS，无法下载）”，禁用立即更新并提示用户（L300-346、L391-400）。

---

# F 场景实际验证（非回环 IPv4 HTTP 更新源）— **PASS**

- 脚本已实现：Python 本地更新源增加 `--bind <host>`；`Get-LanIPv4Candidate` 从 `Get-NetIPAddress -AddressFamily IPv4` 选 Preferred 非 127/169.254 地址并试绑定 `TcpListener`；本次选中 **192.168.1.202**（以太网 2），HTTP server 绑定该 IP 的端口 52236；隔离 data 的 `UpdateFeedUrl=http://192.168.1.202:52236/gtbox-update.json`（非回环 HTTP，不是 127/localhost）；清单 `version=1.85.25`，安装包 URL 为 `http://192.168.1.202:52236/fast/GTBox-1.85.25-Setup.exe`（同为非回环 HTTP），sha256/size 正常。
- 命令：
  ```
  powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-ui-interaction-test.ps1 -InstallSource E:\Downloads\DeepSeek\GTBox-1.85.24-installtest -Version 1.85.25 -Scenario InsecureFeed
  ```
- 退出码 **0**；**PASS**（14 项，27.6s）。证据目录：`E:\Downloads\DeepSeek\update-ui-e2e\runs\20261218-053359\`（`result.json`；`F_insecure_http_feed\evidence\` 下含 UIA 快照、对话框快照、`http.jsonl`、artifacts、logs、`fake-setup.log`、captures）；控制台：`E:\Downloads\DeepSeek\update-ui-e2e\run-F-insecure-feed-console.log`。
- 实跑结果（全部 PASS）：
  1. 探针：本机 `Invoke-WebRequest` 访问 `http://192.168.1.202:52236/gtbox-update.json` 返回 200（计入 1 次清单请求；本机经非回环 IP 可达，防火墙未阻断）。
  2. 启动自动检查（UpdateAutoCheck=true）：页面显示“自动检查已跳过：更新源不是 HTTPS…”与“阶段：自动检查已跳过（不安全更新源）”；无确认/错误弹窗；**App 自动检查未发清单请求**（探针 1 次后 HTTP 清单计数仍为 1）、无下载请求；无 pending/attempt/更新文件/安装链进程。
  3. 手动点“检查更新”：弹出标题 **“不安全更新源”** 的确认框，正文含“仅允许继续检查清单”“安装包下载仍强制 HTTPS（回环除外）”“点「确定」仅继续检查”“点「取消」放弃”，并附更新源地址；点“取消”后页面“已取消：更新源不是 HTTPS”“阶段：已取消检查”，无弹窗、App 存活；清单请求仍为 1 次（未增加）、无下载请求；按钮：检查更新=True、立即更新=False、取消下载=False。
  4. 再次手动检查→在确认框点“确定”：发出 1 次清单请求（累计 2 次，探针+确认后手动检查），解析到新版 1.85.25；因安装包非 HTTPS/非回环，页面显示 **“发现新版但不可下载：安装包地址不是 HTTPS，无法下载”**、状态 **“发现新版 1.85.25，但安装包地址不是 HTTPS，无法下载”**、阶段 **“阶段：无法下载（安装包地址不是 HTTPS，无法下载）”**；弹出 Ui.Info 说明清单源/安装包地址并提示“安装包下载只允许 HTTPS（本地回环测试除外）…”。点“知道了”后无残留弹窗，按钮：立即更新=False、取消下载=False、检查更新=True；页面保留原因与阶段。
  5. HTTP 日志：仅 2 次 `/gtbox-update.json`（探针与确认后的 App 手动检查），**0 次** `/fast/*` 或 `/slow/*` 安装包下载请求；无 pending、`updates\attempts` 未创建、updates 无文件、无 wscript/cmd/安装器、fake-setup.log 为空。
- 未验证分支（可选）：清单 HTTP 非回环但安装包为 HTTPS 的“允许继续更新”路径未测试，仍为 UNVERIFIED；本次仅验证安装包也为 HTTP 非回环→不可下载分支。

---

# 1.85.25 回归（2026-12-18 05:48–05:56）

被测：`E:\Downloads\DeepSeek\GTBox-1.85.25-installtest`（GTBox.exe FileVersion 1.85.25.0），更新源目标版本 **1.85.26**。

| 场景 | 结果 | 证据目录 / 命令 |
|---|---|---|
| A `A_cancel_recover` | **PASS**（18 项，43.0s） | run `runs\20261218-054835`（A–D 同一次 All，命令 `-InstallSource E:\Downloads\DeepSeek\GTBox-1.85.25-installtest -Version 1.85.26 -Scenario All`，退出码 0）：v1.85.25 初始态；检查→取消确认→立即更新进度约 6.25%，取消后“已取消下载更新”“阶段：已取消下载”、进度条消失稳定、按钮恢复；HTTP `client_disconnected`（524288/4194304）；无 pending/attempts/.part/Setup、无 wscript/cmd/安装器、无弹窗；恢复后再次立即更新→安装提示→假安装器 rc=0（/VERYSILENT /DIR=隔离目录 /LOG=）→重启提示“安装器报告成功，但当前仍是 v1.85.25，未能确认升级到 1.85.26”，pending/attempts 清理。 |
| B `B_sha_fail_retry` | **PASS**（11 项，39.4s） | 同上 run：sha 错页面“更新失败：SHA-256 或文件大小校验不通过…”+“阶段：下载失败”，Ui.Error 含原因/重试建议/手动地址；关后按钮恢复，无 pending/attempt/.part，未启动安装链；修正清单后重试成功→安装提示→rc=0 假安装器→重启如实提示当前仍 1.85.25。 |
| C `C_installer_fail5` | **PASS**（10 项，49.4s） | 同上 run：假安装器 rc=5（参数 /VERYSILENT /DIR=隔离目录 /LOG=），捕获 pending（Version 1.85.26）与 `FAIL 5`，update.log 含 installer exit code 5；重启弹窗与页面显示“上次自动升级到 1.85.26 失败（安装脚本结果：FAIL 5，当前仍是 v1.85.25）”；确认后 pending/attempts 清理；再次启动不重复旧报告，回到“暂无自动升级记录”，按钮态正常。 |
| D `D_pending_inject` | **PASS**（5 项，22.0s） | 同上 run：注入 FAIL 5 显示同报告（当前 v1.85.25），未串 LEGACY-DECOY；指定 pending/attempt 清理，无关诱饵 attempt 目录及文件保留（legacy 根标记仍被常规清理）；再次启动不重复旧结果。 |
| E `E_lock_unavailable` | **PASS**（14 项，20.3s） | run `runs\20261218-055115`，退出码 0；命令 `-InstallSource E:\Downloads\DeepSeek\GTBox-1.85.25-installtest -Version 1.85.26 -Scenario LockUnavailable`；控制台 `run-E-lock-1.85.25-console.log`。`GTBOX_TEST_MODE=1`+`GTBOX_TEST_UPDATE_LOCK_DIR=<隔离目录，普通文件占名>`；自动检查（回环）→取消确认得可用更新；点“立即更新”和“检查更新”均弹出精确 Ui.Error“无法创建更新互斥锁，请检查 %LOCALAPPDATA%\GTBox 目录写权限后重试；本次未开始下载”，页面“更新失败：…”“阶段：更新不可用（无法创建更新互斥锁）”；两次阻断均未新增清单请求、无下载请求；关弹窗后按钮恢复（检查更新/立即更新=True、取消下载=False）、无弹窗、App 存活；无 pending、attempts 未创建、updates 0 文件、无安装链、fake log 为空；占名文件仍在，未触碰真实锁目录。 |
| F `F_insecure_http_feed` | **PASS**（14 项，27.7s） | run `runs\20261218-055555`，退出码 0；命令 `-InstallSource E:\Downloads\DeepSeek\GTBox-1.85.25-installtest -Version 1.85.26 -Scenario InsecureFeed`；控制台 `run-F-insecure-1.85.25-console.log`。非回环 IPv4 192.168.1.202、HTTP 源 `http://192.168.1.202:61319/gtbox-update.json`、安装包 URL 同为 HTTP 非回环；探针 1 次清单 GET 后：自动检查页面“自动检查已跳过…更新源不是 HTTPS…”/“阶段：自动检查已跳过（不安全更新源）”，无弹窗、App 未发清单请求；手动检查弹“不安全更新源”确认框（正文含仅继续检查清单/安装包下载仍强制 HTTPS/确定仅继续检查/取消放弃），取消→“已取消：更新源不是 HTTPS”“阶段：已取消检查”、无新增请求、按钮恢复；再次检查→确定→仅 1 次清单 GET（累计 2 次含探针），页面“发现新版但不可下载：安装包地址不是 HTTPS，无法下载”“发现新版 1.85.26，但安装包地址不是 HTTPS，无法下载”“阶段：无法下载（安装包地址不是 HTTPS，无法下载）”，Ui.Info 提示安装包下载只允许 HTTPS（本地回环测试除外）；关后立即更新=False、取消下载=False、检查更新=True、页面原因保留；0 次下载请求、无 pending/attempt/文件/安装链。 |
| G 绿色版（无 unins000.exe）+ 非回环 HTTP 清单 + HTTPS PageUrl | **UNVERIFIED** | 本次未实现/未执行（7 分钟窗口内优先保证 A–F 回归），不伪造结果；需复制 exe/cli 到无 unins000.exe 的临时目录、构造 page 为 HTTPS 的清单并走“手动确认不安全源→绿色版确认→可用状态/发布页路径”分支，且避免实际打开浏览器。 |

## 1.85.25 回归备注
- 最终 A–F 全 PASS。F 调试过程中两次 FAIL 均为**测试脚本自身或外部并发**，非产品回归：① F 断言里残留硬编码目标版本 1.85.25（已改为动态 `$Version`，运行 055555 全 PASS）；② 另一代理的 update-e2e 测试（如 S6 bad_sha256）在跑，其临时持有每用户全局更新锁期间，本场景启动自动检查如实显示“另一个更新正在进行”而未走不安全源跳过分支；等外部 GTBox/更新锁空闲后重跑 F 即全 PASS（055555）。这符合 `UpdateRunLock` 的跨进程互斥设计，不属于 F 功能缺陷，但也说明并行运行多个 GTBox 测试时需等待更新锁空闲。
- F 仍只验证“清单非回环 HTTP + 安装包同为非回环 HTTP→不可下载”分支；安装包为 HTTPS 的绿色版可用分支（G）未测。
