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
