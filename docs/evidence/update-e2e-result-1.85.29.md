# GTBox 自动更新隔离 E2E 结果

- RunId: 20261218-070350
- 总体结果: **FAIL**（退出码 1）
- 目标版本: 1.85.29（Setup: E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.29-Setup.exe）
- 旧版来源: E:\Downloads\DeepSeek\GTBox-1.85.10-installtest（GTBox 1.85.10）
- 仓库 HEAD: c142aca631dbe77bc477918b91bb62bb98a1db29（工作区脏: 否）
- 结果 JSON: E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\result.json

## [PASS] S1_old_ascii_update — 旧版 1.85.10 更新器：ASCII 路径真实自动更新

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S1_old_ascii_update\evidence
- 耗时: 54.6s
- 备注: 旧版 1.85.10 更新器在 ASCII 路径下完整链路：GUI 确认→下载校验→wscript→cmd→Inno→重启新版→成功提示/pending 清除。

- [x] 旧版启动版本为 1.85.10 — AppExe 初始版本=1.85.10
- [x] 发现新版并点击“确定” — 发现新版本 1.85.29（约 186.6 MB） /  / E2E S1 旧版 ASCII 路径 /  / 点「是」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200 — GET /GTBox-1.85.29-Setup.exe 200=True
- [x] 旧进程在安排更新后退出 — oldPid=52648 exited=True timedOut=False
- [x] 更新链观测到 cmd.exe — 观测到: GTBox.exe#36296, cmd.exe#40724, GTBox-1.85.29-Setup.exe#32664, GTBox.exe#52648
- [x] 更新链观测到真实 Setup 安装器进程 — 观测到: GTBox.exe#36296, cmd.exe#40724, GTBox-1.85.29-Setup.exe#32664, GTBox.exe#52648
- [x] update.log 位于预期路径且记录 installer exit code 0 — exists=True log=[2026/12/18 ����  7:04:10.73] waiting for GTBox to exit  | [2026/12/18 ����  7:04:11.18] installing 1.85.29  | [2026/12/18 ����  7:04:33.37] installer exit code 0  | [2026/12/18 ����  7:04:35.13] relaunching GTBox  | 
- [x] Inno 安装日志记录 Installation process succeeded — exists=True size=254040 path=E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S1_old_ascii_update\Old-ASCII 1.85.10\data\logs\update.log.install.log
- [x] 安装目录 GTBox.exe 版本已变为目标版本 — installed=1.85.29 expected=1.85.29
- [x] 重启后的新版 GTBox 进程在运行 — newPid=36296 alive=True
- [x] 新版启动后报告升级成功且 pending.json 已清除 — pendingExists=False appLogHasSuccess=True
- [x] 升级后用户设置保留（Concurrency/RetryCount/窗口尺寸/UpdateFeedUrl） — settings.after.selected.json

## [FAIL] S2_old_chinese_path_update — 旧版 1.85.10 更新器：中文和空格路径真实自动更新

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S2_old_chinese_path_update\evidence
- 耗时: 33.4s
- 备注: 旧版 1.85.10 在含中文和空格的路径下未完成自动更新：pending/apply-update 脚本已写入且下载成功，但旧版把 UTF-8 批处理中的中文路径直接写进 cmd（未用 Unicode 环境变量传递），cmd 找不到 setup/日志路径，未执行安装、未重启，pending.json 残留。证据：app 日志、updates 目录脚本、HTTP 日志与缺失的 update.log。当前源码已改为 VBS Process 环境变量传递，见 S3。

- [x] 旧版启动版本为 1.85.10 — AppExe 初始版本=1.85.10，工作目录=E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S2_old_chinese_path_update\旧版 测试
- [x] 发现新版并点击“确定” — 发现新版本 1.85.29（约 186.6 MB） /  / E2E S2 旧版 中文路径 /  / 点「是」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200（下载成功） — GET /GTBox-1.85.29-Setup.exe 200=True
- [ ] update.log 在中文预期路径生成且记录 installer exit code 0 — exists=False log=
- [ ] Inno 安装日志记录 Installation process succeeded — exists=False size=0
- [ ] 安装目录 GTBox.exe 版本已变为目标版本 — installed=1.85.10 expected=1.85.29
- [ ] 重启后的新版 GTBox 进程在运行 — newPid=0 alive=False
- [ ] 新版启动后报告升级成功且 pending.json 已清除 — pendingExists=True appLogHasSuccess=False

## [PASS] S3_new_updater_chinese_success — 当前源码构建的新更新器（降版本基线）：中文路径真实自动更新成功

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S3_new_updater_chinese_success\evidence
- 耗时: 64.4s
- 备注: 当前源码快照（指纹 97c8f7adabc8，HEAD c142aca631dbe77bc477918b91bb62bb98a1db29，含未提交改动）构建为版本号 1.85.28 的更新器基线，在中文+空格路径下真实走完：VBS Unicode env→cmd→Inno→重启→OK 标记→成功提示/pending 清除。

- [x] 基线 exe 是当前源码构建且版本已降为基线版 — runningBase=1.85.28 buildVersion=1.85.28 target=1.85.29
- [x] 发现新版并点击“确定” — 发现新版本 1.85.29（约 186.6 MB） /  / E2E S3 新更新器 中文路径 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200 — GET /GTBox-1.85.29-Setup.exe 200=True
- [x] 旧进程在安排更新后退出 — oldPid=22888 exited=True timedOut=False
- [x] 更新链观测到 cmd.exe 与真实 Setup 安装器进程 — 观测到: GTBox-1.85.29-Setup.exe#9316, GTBox.exe#22888, GTBox.exe#1080, cmd.exe#41196
- [x] 新脚本用 Unicode 环境变量传递路径（VBS Process env + cmd 读取） — vbsHasEnv=True cmdUsesEnv=True
- [x] update.log 位于中文预期路径且记录 installer exit code 0 — exists=True log=[2026/12/18 ����  7:08:22.76] waiting for GTBox to exit (install dir only: "E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S3_new_updater_chinese_success\�°������ ���� ·��\GTBox.exe"; pid=22888)  | [2026/12/18 ����  7:08:23.73] target GTBox exited, installing 1.85.29  | [2026/12/18 ����  7:08:45.36] installer exit code 0  | [2026/12/18 ����  7:08:45.36] relaunching GTBox  | 
- [x] Inno 安装日志记录 Installation process succeeded — exists=True size=268591 path=E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S3_new_updater_chinese_success\新版更新器 中文 路径\data\logs\update.log.install.log
- [x] 安装目录 GTBox.exe 版本已变为目标版本 — installed=1.85.29 expected=1.85.29
- [x] 重启后的新版 GTBox 进程在运行 — newPid=1080 alive=True
- [x] 安装脚本结果标记 update-result.txt 捕获到 OK — capturedMarker=[OK]
- [x] 新版启动后报告升级成功且 pending.json 已清除 — pendingExists=False appLogHasSuccess=True
- [x] TakePendingReport 消费后 attempts 目录无本次残留 — leftoverAttemptDirs=0
- [x] 升级后用户设置保留 — settings.after.selected.json
- [x] 升级前自动备份目录存在且含 settings.json — pre-update-backups.json

## [PASS] S4_new_updater_version_mismatch — 正式新版更新器：真实 Inno 成功但版本号不匹配时不得误报成功

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S4_new_updater_version_mismatch\evidence
- 耗时: 69.4s
- 备注: 合成版本错配场景：运行的是 1.85.29 正式新版更新器，本地清单声称 1.85.30 并指向真实 1.85.29 Inno Setup（内容与哈希/大小一致）。真实安装到中文路径成功、exit 0、标记 OK、重启后实际版本仍为 1.85.29 < 1.85.30，因此更新器必须提示失败而不是报成功。

- [x] 基线为正式新版可执行文件 — runningBase=1.85.29 feedTarget=1.85.30 payloadSetupVersion=1.85.29
- [x] 发现新版并点击“确定” — 发现新版本 1.85.30（约 186.6 MB） /  / E2E S4 清单版本 1.85.30 / Setup 实际为 1.85.29 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200 — GET /GTBox-1.85.30-Setup.exe 200=True
- [x] 旧进程退出并出现重启后的新版进程 — oldExited=True newPid=50652
- [x] 真实 Inno 安装成功：update.log 记录 installer exit code 0 且 Inno 日志 succeeded — update.log=[2026/12/18 ����  7:09:28.01] waiting for GTBox to exit (install dir only: "E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S4_new_updater_version_mismatch\��ʽ�°� ���� ·��\GTBox.exe"; pid=46828)  | [2026/12/18 ����  7:09:29.02] target GTBox exited, installing 1.85.30  | [2026/12/18 ����  7:09:51.83] installer exit code 0  | [2026/12/18 ����  7:09:51.83] relaunching GTBox  |  innoSuccess=True
- [x] 安装后 exe 版本确实达到源 Setup 的真实版本 — installed=1.85.29 sourceSetupVersion=1.85.29
- [x] 脚本结果标记 update-result.txt 捕获到 OK（或失败对话框明确称安装器报告成功） — capturedMarker=[OK]
- [x] 重启后明确提示失败/未确认升级（含当前版本与目标版本），未误报成功 — failureDialog=True falseSuccessLog=False msg=安装器报告成功，但当前仍是 v1.85.29，未能确认升级到 1.85.30。请查看安装日志后手动安装。
- [x] 提示处理完成后 pending.json 与 update-result.txt 均已清除 — pendingExists=False resultExists=False
- [x] TakePendingReport 消费后 attempts 目录无本次残留 — leftoverAttemptDirs=0
- [x] 提示后应用进程仍正常运行 — newPid=50652 alive=True

## [PASS] S5_new_updater_installer_nonzero — 正式新版更新器：假安装器返回 5 → FAIL 标记 → 重启提示失败

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S5_new_updater_installer_nonzero\evidence
- 耗时: 34.4s
- 备注: 失败路径：Setup 由真实可执行 FakeSetup.exe 替代（清单哈希/大小正确，实际被 cmd 启动，返回 5 并在 updates\fake-setup.log 记录收到的参数；不是 Inno 安装包，因此本场景只证明非零退出处理，不证明 Inno 失败语义）。真实 Inno 成功路径由 S1/S3/S4 覆盖。

- [x] 假安装器为真实可执行文件且清单哈希/大小与实际一致 — sha=c4d89dbbeb8f… size=4096
- [x] 发现新版并点击“确定” — 发现新版本 1.85.30（约 0.0 MB） /  / E2E S5 假安装器返回 5 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回假 Setup 200 — GET /GTBox-1.85.30-Setup.exe 200=True
- [x] 旧进程退出并出现重启后的进程 — oldExited=True newPid=36780
- [x] 假安装器真实被启动，参数含 /VERYSILENT、/DIR 中文路径与 /LOG — fakeLog: 2026-12-18T07:10:26.2249913+08:00 argv: /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS /DIR=E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S5_new_updater_installer_nonzero\安装失败 中文 路径 /LOG=E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S5_new_updater_installer_nonzero\安装失败 中文 路径\data\logs\update.log.install.log | 
- [x] update.log 位于中文预期路径且记录 installer exit code 5 — exists=True log=[2026/12/18 ����  7:10:25.11] waiting for GTBox to exit (install dir only: "E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S5_new_updater_installer_nonzero\��װʧ�� ���� ·��\GTBox.exe"; pid=9940)  | [2026/12/18 ����  7:10:26.12] target GTBox exited, installing 1.85.30  | [2026/12/18 ����  7:10:26.24] installer exit code 5  | [2026/12/18 ����  7:10:26.24] installer failed, still restarting existing GTBox if present  | 
- [x] 更新脚本结果标记 update-result.txt 捕获到 FAIL 5 — capturedMarker=[FAIL 5]
- [x] 重启后明确提示失败（含目标版本、FAIL 5 与当前版本），未误报成功 — failureDialog=True falseSuccessLog=False msg=上次自动升级到 1.85.30 失败（安装脚本结果：FAIL 5，当前仍是 v1.85.29）。 /  / 请查看安装日志后手动运行安装包。
- [x] 提示处理完成后 pending.json 与 update-result.txt 均已清除 — pendingExists=False resultExists=False
- [x] TakePendingReport 消费后 attempts 目录无本次残留 — leftoverAttemptDirs=0
- [x] 提示后应用仍为原版本并可正常运行 — alive=True installed=1.85.29

## [PASS] S6_new_updater_bad_sha256 — 正式新版更新器：清单 sha256 错误 → 拒绝校验并明确报错，不产生 pending

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S6_new_updater_bad_sha256\evidence
- 耗时: 32.3s
- 备注: 失败路径：清单 sha256 全 0（与实际真实 Setup 的 SHA-256 不符），大小正确。真实下载后校验失败、删除坏包、提示错误并留在原版本，不产生 pending、不进入安装脚本。

- [x] 发现新版并点击“确定” — 发现新版本 1.85.30（约 186.6 MB） /  / E2E S6 错误 sha256 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] HTTP 更新源确实返回了 Setup 200（下载发生后校验拒绝） — GET /GTBox-1.85.30-Setup.exe 200=True
- [x] 明确弹出“下载/校验 v<目标> 失败”错误并点击“知道了” — dialog=下载/校验 1.85.30 失败： / SHA-256 或文件大小校验不通过（可能下载被代理改写或文件不完整） /  / 可以稍后重试；如果一直失败，用浏览器打开下面的地址手动下载安装包： / http://127.0.0.1:57756/GTBox-1.85.30-Setup.exe
- [x] 错误对话框说明哈希/大小校验不通过 — msg=下载/校验 1.85.30 失败： / SHA-256 或文件大小校验不通过（可能下载被代理改写或文件不完整） /  / 可以稍后重试；如果一直失败，用浏览器打开下面的地址手动下载安装包： / http://127.0.0.1:57756/GTBox-1.85.30-Setup.exe
- [x] 坏安装包已被删除（最终文件与 .part 均不存在） — finalExists=False partExists=False
- [x] 未产生 pending.json / update-result.txt — pendingExists=False resultExists=False
- [x] 校验失败后本次 attempt 目录已清理且无 .part 残留 — leftoverAttemptDirs=0 leftoverPartFiles=0
- [x] 未启动 wscript/cmd/Setup 安装链（观测进程只有 GTBox 自身） — 观测到: GTBox.exe#25624
- [x] 应用仍为原版本且进程存活，未误报升级成功 — alive=True installed=1.85.29 successLog=False

## [PASS] S8_gc_orphan_attempt_protection — 孤儿 attempts 24h GC：删除超龄孤儿、保留 pending 引用的当前 attempt

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S8_gc_orphan_attempt_protection\evidence
- 耗时: 18.9s
- 备注: 真实启动 1.85.23 应用（UpdateAutoCheck=false），预置两个 LastWriteTime=25 小时前的 attempt 目录：一个未被 pending 引用（旧孤儿），一个被 pending.AttemptDir/ResultPath 引用且 StartedAt=当前-3秒、无结果标记（处于 10 分钟升级窗口内，目标 1.85.24 > 当前 1.85.23）。启动 TakePendingReport 在窗口内不清理 pending，并调用 CleanupOrphanAttempts：旧孤儿被删除，被引用 attempt（超 24h 也保留）与 pending.json 均保留，无结果标记被误写/误消费。

- [x] 应用启动后进程存活（已暂停自动检查） — pid=25220 alive=True
- [x] 超龄(25h前)且无 pending 引用的孤儿 attempt 被启动 GC 删除 — oldOrphanExists=False logHasGc=True
- [x] 即使 mtime 超过 24h，被 pending.AttemptDir/ResultPath 引用的当前 attempt 仍保留且内容完整 — keepDirExists=True cmdExists=True
- [x] GC 后 pending.json 仍存在且 AttemptDir/Version 未被改写 — pendingExists=True contentOk=True
- [x] 当前 attempt 未被误消费：不产生结果标记，升级窗口内不误报失败 — unexpectedResultFile=False

## [FAIL] S7_official_1.85.28_to_1.85.29 — 官方构建 1.85.28 → 1.85.29：中文路径真实自动更新

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S7_official_1.85.28_to_1.85.29\evidence
- 耗时: 93.1s
- 备注: 官方构建基线 1.85.28（来自 dist）在中文+空格路径下自动更新到 1.85.29 成功。

- [x] 运行基线为官方构建 1.85.28 — oldVer=1.85.28 exe=E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.28-win-x64\GTBox.exe
- [x] 发现新版并点击“确定” — 发现新版本 1.85.29（约 186.6 MB） /  / E2E S7 官方 1.85.28 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200 — GET /GTBox-1.85.29-Setup.exe 200=True
- [x] 旧进程退出并出现重启后的新版进程 — oldExited=True newPid=41220
- [ ] update.log 位于中文预期路径且记录 installer exit code 0 — exists=True log=[2026/12/18 ����  7:12:22.95] waiting for GTBox to exit (install dir only: "E:\Downloads\DeepSeek\update-e2e\runs\20261218-070350\S7_official_1.85.28_to_1.85.29\�ٷ����� ���� ·��\GTBox.exe"; pid=13892)  | [2026/12/18 ����  7:12:24.04] target GTBox exited, installing 1.85.29  | [2026/12/18 ����  7:12:31.00] installer exit code 5  | [2026/12/18 ����  7:12:31.00] installer failed, still restarting existing GTBox if present  | 
- [x] Inno 安装日志记录 Installation process succeeded — exists=True size=2871
- [ ] 安装目录 GTBox.exe 版本已变为目标版本 — installed=1.85.28 expected=1.85.29
- [x] 重启后的新版 GTBox 进程在运行 — newPid=41220 alive=True
- [ ] 安装脚本结果标记 update-result.txt 捕获到 OK — capturedMarker=[FAIL 5]
- [ ] 新版启动后报告升级成功且 pending.json 已清除 — pendingExists=False appLogHasSuccess=False
- [x] 升级后用户设置保留 — settings.after.selected.json

