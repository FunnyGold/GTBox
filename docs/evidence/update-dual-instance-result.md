# 更新双实例互斥 / 崩溃恢复 / 升级窗口保护 隔离测试结果

## 1.85.21 全局锁修复后复测（2026-12-18 04:14–04:17，当前结论）

- 被测程序：`E:\Downloads\DeepSeek\GTBox-1.85.21-installtest\GTBox.exe`，FileVersion `1.85.21.0`，ProductVersion `1.85.21+80d57bc1ef70e2caeec969dc9a765bafcaa8ce19`，SHA256 `e1cd558c315e7db6b2f8002c963de2169acd92a89cb54036daeb79268a576a97`。
- 脚本已更新：锁观测路径为每用户全局 `%LOCALAPPDATA%\GTBox\update-global.lock`（`C:\Users\Administrator\AppData\Local\GTBox\update-global.lock`，支持 `-GlobalLockPath` 显式覆盖）；默认 `AppSourceDir` 改为 `GTBox-1.85.21-installtest`，默认清单目标版本改为 `1.85.22`（高于当前 1.85.21）。
- 新证据目录：
  - A/B/D 同次回归：`E:\Downloads\DeepSeek\update-dual-e2e\run-20261218-041405\`（控制台日志 `run-1.85.21-ABD-console.log`）
  - D 修正轮询竞态后单跑：`E:\Downloads\DeepSeek\update-dual-e2e\run-20261218-041631\`（控制台日志 `run-1.85.21-D-console.log`）
- 结果：
  - **A 同 data 双进程：PASS**（18/18，58.1s，`run-20261218-041405\A_same_data_dual_process`）。第二进程自动检查静默跳过、手动检查弹“另一个 GTBox 进程正在更新，请稍候”，无新 attempt/pending、无清单/下载；第一进程取消后全局锁释放，第二进程再次检查确认“发现新版本 1.85.22（约 2.0 MB）”，开始 HTTP 第2次下载，取消后全局锁内容更新为第二进程 PID。
  - **B 同 data 持锁进程被杀：PASS**（10/10，24.2s，`run-20261218-041405\B_same_data_lock_holder_killed`）。实例1下载持锁（pid 5004）被 `Stop-Process -Force` 后，全局锁文件保留且文本 `pid=5004`，独占探测=`free`；实例2无占用提示、确认“发现新版本 1.85.22”并取得全局锁开始下载（`download_started total=2`、新 attempt=`95e6423ab626458ba32b64960e772bf4`、孤儿 attempt=`0e76cce123ed4139a44d11963a4eee2a` 保留）；取消后锁文本 `pid=13092`（实例2），自身 attempt 清理、孤儿保留。
  - **D 独立安装副本 + 各自独立 data：PASS**（19/19，41.5s，`run-20261218-041631\D_independent_data_global_lock`）。两副本（`副本一`/`副本二`，各自独立 data）解析到同一 `C:\Users\Administrator\AppData\Local\GTBox\update-global.lock`，且锁路径不在任一 data 目录下（`underData1=False underData2=False`）。副本1自动确认后下载持锁（attempt=`17755ddf6ccf4b02bc9db371323b8f6d`，全局锁 busy）；期间启动副本2，其自动检查 0 对话框、清单/下载仍各 1 次、attempt 为空、pending=false、从副本2视角全局锁同样 busy；副本2手动“检查更新”弹“另一个 GTBox 进程正在更新，请稍候”，仍无新清单/下载/attempt/pending；副本1 `.part` 未被截断（bytes 0→16384，`resumed(1)=False`）。副本1取消后全局锁释放（lockText `pid=43728`，实例1），副本2再次检查 → 确认“发现新版本 1.85.22（约 2.0 MB）” → HTTP 第2次 `download_started` 并到达门闩、在副本2 data 下建独立 attempt=`3e81ebb5dec34ccb88eac9355a59b591`、全局锁 busy。副本2取消后全局锁再次释放，`update-global.lock` 文本 `pid=52268`（实例2）。
  - C 窗口保护/FAIL 5：本轮未重跑（沿用 1.85.20 的 PASS 记录，见下方历史部分）；非本轮回归重点。
- D 首轮（`run-20261218-041405`）18/19 PASS，唯一 FAIL 为脚本在 `download_started ordinal=2` 刚发生瞬间即要求 `.part` 长度 >0，实际当时 `attemptBytes=0` 但 `stalled(2)=True`、`lockState=busy`、download_started total=2；已修正为以 HTTP 事件+attempt 目录+门闩判定，`run-20261218-041631` 19/19 PASS。属测试轮询竞态，不是产品缺陷。
- 命令与退出码：
  - `powershell.exe -NoProfile -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-dual-instance-test.ps1 -Only A,B,D` → 退出码 `1`（A、B PASS；D 因上述脚本瞬时字节断言 FAIL）
  - 同上 `-Only D` → 退出码 `0`（D PASS，`run-20261218-041631`）
- 结论：1.85.20 发现的“独立 data 副本不共享 update.lock”范围缺口在 **1.85.21 已修复并实测通过**；同 data 双进程互斥与强杀恢复回归通过。全程仅下载阶段取消，未真正执行安装器；未 build、未改生产源码、未动 H:。

## 以下为修复前 1.85.20 的历史测试记录（缺陷复现证据）

- 时间：2026-12-18 04:00–04:05（Asia/Shanghai）
- 被测程序：`E:\Downloads\DeepSeek\GTBox-1.85.20-installtest\GTBox.exe`（SHA256 `b325bbd4acf20d33203a4fb886d521cf04d4e4c6cdafa601db381db670ef1df8`，FileVersion 1.85.20.0）
- 测试脚本：`tools\update-dual-instance-test.ps1`（只测试；未修改生产源码、未 build、未访问 H:）
- 隔离/证据根目录：`E:\Downloads\DeepSeek\update-dual-e2e\`
- 方法：真实 GUI + UI Automation 读取对话框/更新页文本并调用按钮；Python 本地慢速 HTTP 源（仅 127.0.0.1）发送 16KB 后停在门闩；通过 HTTP 访问日志、进程观测、attempts/.part、update.lock、pending/result 标记取证。不做截图视觉结论。下载均在完成前点“取消下载”，不会执行安装器（HTTP payload 是测试随机字节，不是真实安装包）。

## 结论总表

| 场景 | 配置 | 结果 | 说明 |
|---|---|---|---|
| A 同 data 双进程同时更新 | 同一安装/同一 data 的两个 GTBox 进程 | **PASS** | 第二进程自动检查静默跳过、手动检查提示 update.lock 占用，无新 attempt/pending/HTTP 下载；第一进程取消后第二进程可重新检查并开始下载 |
| B 同 data 持锁进程被杀 | 同一安装/同一 data 的两个 GTBox 进程 | **PASS** | 实例1在下载持锁时被 `Stop-Process -Force`；`update.lock` 文件保留但 OS 已释放独占句柄；实例2正常确认并开始自己的下载，取消后锁文件内容改写为实例2 PID |
| C 窗口保护 + FAIL 5 | 独立隔离实例 + 合成 pending | **PASS** | 窗口内 pending（1.85.22，now，无标记）：自动检查 0 对话框 0 HTTP 请求，更新页显示等待提示，pending/attempt 保留；手动检查提示“另一个 GTBox 进程正在更新，请稍候（安装完成后程序会自动重启）”；写 FAIL 5 后重启立即弹出“上次自动升级到 1.85.22 失败（安装脚本结果：FAIL 5，当前仍是 v1.85.20）”，确认后 pending/标记/合成 attempt 全部清除，更新页保留失败文本 |
| D 独立 data 副本同时更新 | 两个独立安装副本、各自独立 data | **FAIL（真实缺陷）** | 两副本各自持有自己的 `data\updates\update.lock`，互不竞争；几乎同时自动检查后均弹“发现新版本 1.85.21”，各自确认并并行下载（HTTP 两次 download_started 均进入慢速门闩），无任何等待提示 |

## 缺陷：跨安装互斥的范围缺口（独立 data 的两个副本不互斥）

- 现象（D 场景，运行 `run-20261218-040053\D_independent_data_gap`）：
  - 副本1日志：`副本一\data\updates\update.lock`；副本2日志：`副本二\data\updates\update.lock`，两把不同的锁文件。
  - 04:03:36.759 副本1 `download_started ordinal=1`，04:03:36.761 首块 16384 字节后暂停；此时其 `lockState=busy`，attempt=`fcd1de18e7de429eb004bb48be92c264`。
  - 04:03:37.578 副本2 仍请求了清单；04:03:38.156 副本2 `download_started ordinal=2`，04:03:38.158 首块后暂停；其 `lockState=busy`，attempt=`ebe8e968e4674e229d80d503f5ce5717`。
  - UIA 捕获两份对话框均为标题“确认”、按钮“确定”、首行“发现新版本 1.85.21（约 2.0 MB）”，随后被自动确认；没有任何“另一个 GTBox 进程正在更新，请稍候”提示。
- 根因（源码核对）：`UpdateRunLock.ResolveLockPath()` → `UpdateService.DownloadDirectory` → `AppPaths.DataDir\updates\update.lock`；`AppPaths.DataDir` 默认随安装目录（或 `GTBOX_DATA_DIR`），因此独立 data 的副本天然是两把不同文件，互斥只在共享同一 data 目录的进程间成立。
- 影响：稳定版与测试安装等多个副本若各自独立 data，可同时下载并各自安排安装器，不满足“不同安装副本/独立 data 的两个 GTBox 同时更新也必须互斥”的目标。
- 修复方向（主代理已安排）：共享的每用户全局锁（`%LOCALAPPDATA%\GTBox\update-global.lock`，不受 data/install 目录影响）。**本证据基于修复前二进制，修复后需用新构建重跑 A/D 独立 data 场景。**

## 各场景关键证据

### A（PASS，重跑）
- 命令：`powershell.exe -NoProfile -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-dual-instance-test.ps1 -Only A`
- 退出码：0；运行目录：`update-dual-e2e\run-20261218-040415\`；场景证据：`A_same_data_dual_process\evidence\`
- 关键 UIA 文本：实例2手动检查 → 对话框“另一个 GTBox 进程正在更新，请稍候”；实例1取消后实例2再次检查 → “发现新版本 1.85.21（约 2.0 MB）…现在更新吗？”并开始 HTTP 第2次下载（`download_started total=2`，新 attempt=`9bb92c2c617e4ce0825c7ac2cc7278d7`，字节 16384，lock=busy）。
- 锁文件内容：取消实例1后 `pid=47660`（实例1）；取消实例2后 `pid=27280`（实例2）；均保留文件、句柄释放。
- 说明：`attemptBytes=0` 是慢速门闩下 `.part` 尚未刷新到该长度，服务端已发送首块且 `download_resumed ordinal=1` 在取消前未出现，取消前 attempts 始终只有实例1一个目录。

### B（PASS）
- 运行：`update-dual-e2e\run-20261218-040053\B_same_data_lock_holder_killed\`（全量运行时退出码 1，因 D 为预期失败；B 本身所有检查 PASS，耗时 24.2s）
- 证据：实例1强杀前 `lockState=busy pendingExists=False`；强杀进程 51620 后 `lockState=free`、lock 文件仍在且文本 `pid=51620`；实例2无占用提示，确认“发现新版本 1.85.21”后 `download_started total=2`，共享 attempts 下新 attempt=`db82fac3d3134c419f94879a5122663d`、字节 16384、lock=busy；取消后 lock 文本 `pid=27180`，孤儿 attempt=`ae49fa753aae46a4819adde0ccab696e` 保留，实例2自身 attempt 清理。测试结束后孤儿 attempt 已清理，lock 文件按设计保留。

### C（PASS）
- 运行：`update-dual-e2e\run-20261218-040053\C_pending_window_protection\`（全量运行，耗时 26.9s）
- 证据：合成 pending（Version 1.85.22，StartedAt=now，无 marker）；启动 7 秒内对话框 0、HTTP 事件 0、attempts 仅 `synthetic-pending-0001`；更新页 UIA 文本含“另一个 GTBox 进程正在更新，请稍候（安装完成后程序会自动重启）”；手动检查对话框同文案；写 `FAIL 5` 后重启 UI 捕获“上次自动升级到 1.85.22 失败（安装脚本结果：FAIL 5，当前仍是 v1.85.20）。请查看安装日志后手动运行安装包。”；确认后 `pendingExists=False markerExists=False attemptExists=False`；更新页仍含失败结果文本。

## 运行命令与退出码
- 全量（A/B/C/D）：`powershell.exe -NoProfile -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\update-dual-instance-test.ps1` → 退出码 1（B、C PASS；D 为真实缺陷 FAIL；该次 A 因脚本未切到实例1更新页而未点到取消下载，属于测试脚本问题，已在后续修正）
- 修正后仅 A：同上加 `-Only A` → 退出码 0（A PASS，`run-20261218-040415`）
- 单场景可选：`-Only B`、`-Only C`、`-Only D`；可指定 `-AppSourceExe` 指向新构建以复测 D/新 A（脚本中 D 为独立 data 缺陷场景；修复全局锁后 D 应 PASS）

## 局限/未覆盖
- 未验证修复后的全局锁构建（等待主代理新构建后重跑 D 或“独立 data 版 A”）。
- 未让假安装器真正执行/完成安装；A/B 在下载持锁阶段点“取消下载”，C 只到结果标记消费。安装器启动后的重启成功/失败路径沿用现有 E2E 结果，不在本次范围。
- 另一协作者在 `update-ui-e2e` 下的进程未被本脚本触碰；本脚本运行结束后无自启 GTBox/wscript/cmd/python 残留。
