# GTBox 自动更新隔离 E2E 结果

- RunId: 20261218-043415
- 总体结果: **FAIL**（退出码 1）
- 目标版本: 1.85.22（Setup: E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.22-Setup.exe）
- 旧版来源: E:\Downloads\DeepSeek\GTBox-1.85.10-installtest（GTBox 1.85.10）
- 仓库 HEAD: 8bdcb23f4191be9d4c8e920547bf231cb4a6c429（工作区脏: 否）
- 结果 JSON: E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\result.json

## [PASS] S1_old_ascii_update — 旧版 1.85.10 更新器：ASCII 路径真实自动更新

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S1_old_ascii_update\evidence
- 耗时: 65.5s
- 备注: 旧版 1.85.10 更新器在 ASCII 路径下完整链路：GUI 确认→下载校验→wscript→cmd→Inno→重启新版→成功提示/pending 清除。

- [x] 旧版启动版本为 1.85.10 — AppExe 初始版本=1.85.10
- [x] 发现新版并点击“确定” — 发现新版本 1.85.22（约 186.4 MB） /  / E2E S1 旧版 ASCII 路径 /  / 点「是」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200 — GET /GTBox-1.85.22-Setup.exe 200=True
- [x] 旧进程在安排更新后退出 — oldPid=52308 exited=True timedOut=False
- [x] 更新链观测到 cmd.exe — 观测到: GTBox-1.85.22-Setup.exe#18808, GTBox.exe#52308, GTBox.exe#50676, cmd.exe#6664
- [x] 更新链观测到真实 Setup 安装器进程 — 观测到: GTBox-1.85.22-Setup.exe#18808, GTBox.exe#52308, GTBox.exe#50676, cmd.exe#6664
- [x] update.log 位于预期路径且记录 installer exit code 0 — exists=True log=[2026/12/18 ����  4:36:13.67] waiting for GTBox to exit  | [2026/12/18 ����  4:36:14.11] installing 1.85.22  | [2026/12/18 ����  4:36:39.26] installer exit code 0  | [2026/12/18 ����  4:36:41.12] relaunching GTBox  | 
- [x] Inno 安装日志记录 Installation process succeeded — exists=True size=227808 path=E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S1_old_ascii_update\Old-ASCII 1.85.10\data\logs\update.log.install.log
- [x] 安装目录 GTBox.exe 版本已变为目标版本 — installed=1.85.22 expected=1.85.22
- [x] 重启后的新版 GTBox 进程在运行 — newPid=50676 alive=True
- [x] 新版启动后报告升级成功且 pending.json 已清除 — pendingExists=False appLogHasSuccess=True
- [x] 升级后用户设置保留（Concurrency/RetryCount/窗口尺寸/UpdateFeedUrl） — settings.after.selected.json

## [FAIL] S2_old_chinese_path_update — 旧版 1.85.10 更新器：中文和空格路径真实自动更新

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S2_old_chinese_path_update\evidence
- 耗时: 35.2s
- 备注: 旧版 1.85.10 在含中文和空格的路径下未完成自动更新：pending/apply-update 脚本已写入且下载成功，但旧版把 UTF-8 批处理中的中文路径直接写进 cmd（未用 Unicode 环境变量传递），cmd 找不到 setup/日志路径，未执行安装、未重启，pending.json 残留。证据：app 日志、updates 目录脚本、HTTP 日志与缺失的 update.log。当前源码已改为 VBS Process 环境变量传递，见 S3。

- [x] 旧版启动版本为 1.85.10 — AppExe 初始版本=1.85.10，工作目录=E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S2_old_chinese_path_update\旧版 测试
- [x] 发现新版并点击“确定” — 发现新版本 1.85.22（约 186.4 MB） /  / E2E S2 旧版 中文路径 /  / 点「是」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200（下载成功） — GET /GTBox-1.85.22-Setup.exe 200=True
- [ ] update.log 在中文预期路径生成且记录 installer exit code 0 — exists=False log=
- [ ] Inno 安装日志记录 Installation process succeeded — exists=False size=0
- [ ] 安装目录 GTBox.exe 版本已变为目标版本 — installed=1.85.10 expected=1.85.22
- [ ] 重启后的新版 GTBox 进程在运行 — newPid=0 alive=False
- [ ] 新版启动后报告升级成功且 pending.json 已清除 — pendingExists=True appLogHasSuccess=False

## [PASS] S3_new_updater_chinese_success — 当前源码构建的新更新器（降版本基线）：中文路径真实自动更新成功

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S3_new_updater_chinese_success\evidence
- 耗时: 72.6s
- 备注: 当前源码快照（指纹 68445367df79，HEAD 8bdcb23f4191be9d4c8e920547bf231cb4a6c429，含未提交改动）构建为版本号 1.85.21 的更新器基线，在中文+空格路径下真实走完：VBS Unicode env→cmd→Inno→重启→OK 标记→成功提示/pending 清除。

- [x] 基线 exe 是当前源码构建且版本已降为基线版 — runningBase=1.85.21 buildVersion=1.85.21 target=1.85.22
- [x] 发现新版并点击“确定” — 发现新版本 1.85.22（约 186.4 MB） /  / E2E S3 新更新器 中文路径 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200 — GET /GTBox-1.85.22-Setup.exe 200=True
- [x] 旧进程在安排更新后退出 — oldPid=49508 exited=True timedOut=False
- [x] 更新链观测到 cmd.exe 与真实 Setup 安装器进程 — 观测到: GTBox-1.85.22-Setup.exe#53212, GTBox.exe#49508, GTBox.exe#45428, cmd.exe#47908
- [x] 新脚本用 Unicode 环境变量传递路径（VBS Process env + cmd 读取） — vbsHasEnv=True cmdUsesEnv=True
- [x] update.log 位于中文预期路径且记录 installer exit code 0 — exists=True log=[2026/12/18 ����  4:38:53.92] waiting for GTBox to exit (install dir only: "E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S3_new_updater_chinese_success\�°������ ���� ·��\GTBox.exe"; pid=49508)  | [2026/12/18 ����  4:38:55.00] target GTBox exited, installing 1.85.22  | [2026/12/18 ����  4:39:25.06] installer exit code 0  | [2026/12/18 ����  4:39:25.06] relaunching GTBox  | 
- [x] Inno 安装日志记录 Installation process succeeded — exists=True size=241167 path=E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S3_new_updater_chinese_success\新版更新器 中文 路径\data\logs\update.log.install.log
- [x] 安装目录 GTBox.exe 版本已变为目标版本 — installed=1.85.22 expected=1.85.22
- [x] 重启后的新版 GTBox 进程在运行 — newPid=45428 alive=True
- [x] 安装脚本结果标记 update-result.txt 捕获到 OK — capturedMarker=[OK]
- [x] 新版启动后报告升级成功且 pending.json 已清除 — pendingExists=False appLogHasSuccess=True
- [x] TakePendingReport 消费后 attempts 目录无本次残留 — leftoverAttemptDirs=0
- [x] 升级后用户设置保留 — settings.after.selected.json
- [x] 升级前自动备份目录存在且含 settings.json — pre-update-backups.json

## [PASS] S4_new_updater_version_mismatch — 正式新版更新器：真实 Inno 成功但版本号不匹配时不得误报成功

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S4_new_updater_version_mismatch\evidence
- 耗时: 72.3s
- 备注: 合成版本错配场景：运行的是 1.85.22 正式新版更新器，本地清单声称 1.85.23 并指向真实 1.85.22 Inno Setup（内容与哈希/大小一致）。真实安装到中文路径成功、exit 0、标记 OK、重启后实际版本仍为 1.85.22 < 1.85.23，因此更新器必须提示失败而不是报成功。

- [x] 基线为正式新版可执行文件 — runningBase=1.85.22 feedTarget=1.85.23 payloadSetupVersion=1.85.22
- [x] 发现新版并点击“确定” — 发现新版本 1.85.23（约 186.4 MB） /  / E2E S4 清单版本 1.85.23 / Setup 实际为 1.85.22 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200 — GET /GTBox-1.85.23-Setup.exe 200=True
- [x] 旧进程退出并出现重启后的新版进程 — oldExited=True newPid=32172
- [x] 真实 Inno 安装成功：update.log 记录 installer exit code 0 且 Inno 日志 succeeded — update.log=[2026/12/18 ����  4:40:04.18] waiting for GTBox to exit (install dir only: "E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S4_new_updater_version_mismatch\��ʽ�°� ���� ·��\GTBox.exe"; pid=15424)  | [2026/12/18 ����  4:40:05.19] target GTBox exited, installing 1.85.23  | [2026/12/18 ����  4:40:33.99] installer exit code 0  | [2026/12/18 ����  4:40:33.99] relaunching GTBox  |  innoSuccess=True
- [x] 安装后 exe 版本确实达到源 Setup 的真实版本 — installed=1.85.22 sourceSetupVersion=1.85.22
- [x] 脚本结果标记 update-result.txt 捕获到 OK（或失败对话框明确称安装器报告成功） — capturedMarker=[OK]
- [x] 重启后明确提示失败/未确认升级（含当前版本与目标版本），未误报成功 — failureDialog=True falseSuccessLog=False msg=安装器报告成功，但当前仍是 v1.85.22，未能确认升级到 1.85.23。请查看安装日志后手动安装。
- [x] 提示处理完成后 pending.json 与 update-result.txt 均已清除 — pendingExists=False resultExists=False
- [x] TakePendingReport 消费后 attempts 目录无本次残留 — leftoverAttemptDirs=0
- [x] 提示后应用进程仍正常运行 — newPid=32172 alive=True

## [PASS] S5_new_updater_installer_nonzero — 正式新版更新器：假安装器返回 5 → FAIL 标记 → 重启提示失败

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S5_new_updater_installer_nonzero\evidence
- 耗时: 34.9s
- 备注: 失败路径：Setup 由真实可执行 FakeSetup.exe 替代（清单哈希/大小正确，实际被 cmd 启动，返回 5 并在 updates\fake-setup.log 记录收到的参数；不是 Inno 安装包，因此本场景只证明非零退出处理，不证明 Inno 失败语义）。真实 Inno 成功路径由 S1/S3/S4 覆盖。

- [x] 假安装器为真实可执行文件且清单哈希/大小与实际一致 — sha=f6b376323bb9… size=4096
- [x] 发现新版并点击“确定” — 发现新版本 1.85.23（约 0.0 MB） /  / E2E S5 假安装器返回 5 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回假 Setup 200 — GET /GTBox-1.85.23-Setup.exe 200=True
- [x] 旧进程退出并出现重启后的进程 — oldExited=True newPid=15380
- [x] 假安装器真实被启动，参数含 /VERYSILENT、/DIR 中文路径与 /LOG — fakeLog: 2026-12-18T04:41:10.3183297+08:00 argv: /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS /DIR=E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S5_new_updater_installer_nonzero\安装失败 中文 路径 /LOG=E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S5_new_updater_installer_nonzero\安装失败 中文 路径\data\logs\update.log.install.log | 
- [x] update.log 位于中文预期路径且记录 installer exit code 5 — exists=True log=[2026/12/18 ����  4:41:09.21] waiting for GTBox to exit (install dir only: "E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S5_new_updater_installer_nonzero\��װʧ�� ���� ·��\GTBox.exe"; pid=13984)  | [2026/12/18 ����  4:41:10.22] target GTBox exited, installing 1.85.23  | [2026/12/18 ����  4:41:10.33] installer exit code 5  | [2026/12/18 ����  4:41:10.33] installer failed, still restarting existing GTBox if present  | 
- [x] 更新脚本结果标记 update-result.txt 捕获到 FAIL 5 — capturedMarker=[FAIL 5]
- [x] 重启后明确提示失败（含目标版本、FAIL 5 与当前版本），未误报成功 — failureDialog=True falseSuccessLog=False msg=上次自动升级到 1.85.23 失败（安装脚本结果：FAIL 5，当前仍是 v1.85.22）。 /  / 请查看安装日志后手动运行安装包。
- [x] 提示处理完成后 pending.json 与 update-result.txt 均已清除 — pendingExists=False resultExists=False
- [x] TakePendingReport 消费后 attempts 目录无本次残留 — leftoverAttemptDirs=0
- [x] 提示后应用仍为原版本并可正常运行 — alive=True installed=1.85.22

## [PASS] S6_new_updater_bad_sha256 — 正式新版更新器：清单 sha256 错误 → 拒绝校验并明确报错，不产生 pending

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S6_new_updater_bad_sha256\evidence
- 耗时: 31.2s
- 备注: 失败路径：清单 sha256 全 0（与实际真实 Setup 的 SHA-256 不符），大小正确。真实下载后校验失败、删除坏包、提示错误并留在原版本，不产生 pending、不进入安装脚本。

- [x] 发现新版并点击“确定” — 发现新版本 1.85.23（约 186.4 MB） /  / E2E S6 错误 sha256 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] HTTP 更新源确实返回了 Setup 200（下载发生后校验拒绝） — GET /GTBox-1.85.23-Setup.exe 200=True
- [x] 明确弹出“下载/校验 v<目标> 失败”错误并点击“知道了” — dialog=下载/校验 1.85.23 失败： / SHA-256 或文件大小校验不通过（可能下载被代理改写或文件不完整） /  / 可以稍后重试；如果一直失败，用浏览器打开下面的地址手动下载安装包： / http://127.0.0.1:62317/GTBox-1.85.23-Setup.exe
- [x] 错误对话框说明哈希/大小校验不通过 — msg=下载/校验 1.85.23 失败： / SHA-256 或文件大小校验不通过（可能下载被代理改写或文件不完整） /  / 可以稍后重试；如果一直失败，用浏览器打开下面的地址手动下载安装包： / http://127.0.0.1:62317/GTBox-1.85.23-Setup.exe
- [x] 坏安装包已被删除（最终文件与 .part 均不存在） — finalExists=False partExists=False
- [x] 未产生 pending.json / update-result.txt — pendingExists=False resultExists=False
- [x] 校验失败后本次 attempt 目录已清理且无 .part 残留 — leftoverAttemptDirs=0 leftoverPartFiles=0
- [x] 未启动 wscript/cmd/Setup 安装链（观测进程只有 GTBox 自身） — 观测到: GTBox.exe#42412
- [x] 应用仍为原版本且进程存活，未误报升级成功 — alive=True installed=1.85.22 successLog=False

## [PASS] S7_official_1.85.21_to_1.85.22 — 官方构建 1.85.21 → 1.85.22：中文路径真实自动更新

- 证据目录: E:\Downloads\DeepSeek\update-e2e\runs\20261218-043415\S7_official_1.85.21_to_1.85.22\evidence
- 耗时: 63.1s
- 备注: 官方构建基线 1.85.21（来自 dist）在中文+空格路径下自动更新到 1.85.22 成功。

- [x] 运行基线为官方构建 1.85.21 — oldVer=1.85.21 exe=E:\Downloads\DeepSeek\GTBox\dist\GTBox-1.85.21-win-x64\GTBox.exe
- [x] 发现新版并点击“确定” — 发现新版本 1.85.22（约 186.4 MB） /  / E2E S7 官方 1.85.21 /  / 点「确定」下载并静默升级，装完自动重启（升级前会自动备份 settings.json 等配置）。点「取消」将跳过此版本。 /  / 现在更新吗？
- [x] 点击“知道了”确认下载并校验完成 — 下载并校验完成，程序会关闭并自动安装新版本，装完自动打开。
- [x] HTTP 更新源真实返回 Setup 200 — GET /GTBox-1.85.22-Setup.exe 200=True
- [x] 旧进程退出并出现重启后的新版进程 — oldExited=True newPid=3352
- [x] update.log 位于中文预期路径且记录 installer exit code 0 — exists=True log=[2026/12/18 ����  4:42:19.47] waiting for GTBox to exit  | [2026/12/18 ����  4:42:19.91] installing 1.85.22  | [2026/12/18 ����  4:42:47.31] installer exit code 0  | [2026/12/18 ����  4:42:47.31] relaunching GTBox  | 
- [x] Inno 安装日志记录 Installation process succeeded — exists=True size=239211
- [x] 安装目录 GTBox.exe 版本已变为目标版本 — installed=1.85.22 expected=1.85.22
- [x] 重启后的新版 GTBox 进程在运行 — newPid=3352 alive=True
- [x] 安装脚本结果标记 update-result.txt 捕获到 OK — capturedMarker=[OK]
- [x] 新版启动后报告升级成功且 pending.json 已清除 — pendingExists=False appLogHasSuccess=True
- [x] 升级后用户设置保留 — settings.after.selected.json

