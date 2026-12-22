# Arrival #14 自愈复验：H1.87.37 实际安装版（task-167，2026-12-22）

## 0. 结论

- **通过：H1.87.37 实际安装版经真实 UIA「注入运行」→ `NativeEmbedSession.StartAsync` 嵌入路径，对隔离 Arrival 副本成功触发 0 字节 Settings 自愈并到可读标题页。**
  - H 实际进程路径 `H:\Game\Other\GTBox\GTBox.exe`（**不是 Debug 副本**）；FileVersion **1.87.37.0**，ProductVersion **1.87.37+de5d8df9d04c492ebbfd5f3461ba61443e0ed7ef**，SHA256 `0A068852301C499D462FF984E9AB8DDC881ED50496704CAE31D08A94905A3711`。仓库 HEAD `e565b9fe`；本轮未改产品/版本/原件/H 真实库数据。
  - H 日志记录自愈：`[Naninovel自愈] 检测到 0 字节设置：C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess\NaninovelData\Saves\Settings.json；已可逆备份为：...\Settings.json.gtbox-empty-bak-20261222-234148-902；...`。
  - 运行后：备份 **0B**；游戏重建 `Settings.json` **1051B**（SHA256 `FBB30D37...85569F3`）；`GlobalSave.nson` 保持 **2103B / SHA256 `852E5728...D531B8B`** 原哈希不变；新 `Player.log` **3199B**，有 `Audio Refreshed`/`refresh audio done`、资源加载统计，**无 `NullReferenceException`**。
  - 画面：t10 仍为暗过渡；**t16 子窗已可读**（luma21.19/std29.47/dark0.0526/117色，OCR 含 `press ... or Click angwhere tO Start`）；**t24 稳定标题页**（luma46.62/std35.27/dark0.0092/255色，子窗及整窗 OCR 均含 `Press or Click anywhere to Start`，并有 `Language: ... English`、`Arrival of the Goddess`）；t32/t38 保持标题页，luma 46.39/46.24、243/248色，t32 子窗 OCR 再含 `press or Click anywhere tO Start`。
  - 关闭：`gameGoneMs=1512`、`hostGoneMs=1512`、`mainForegroundMs=1512`；`returnedToMain=True`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、`finally.killedGamePids=[]`。本轮 1512ms 略高于上轮 Debug 的 921ms（未调查差异），仍正常返回主窗且残留 0。
- **真实 LocalLow 与注册表已原样还原并校验**：4 个原始文件路径/长度/mtime/SHA256 全部等于测试前基线；真实 `Settings.json` 仍为 **0 字节**；真实 Saves 下 `.gtbox-empty-bak-*` 数量 **0**；注册表导出哈希同基线；无剩余 H/Arrival 进程。
- **外置默认 `LaunchGame` 真机路径未验**：只读核查当前主界面没有暴露/绑定该命令的控件（详见 §5），因此无法在不改产品/不绕 UIA 的前提下用真实 H 点击验证；该分支仍只有上轮编译+同一 helper 合成单测覆盖，不冒称已实测。

## 1. 被测对象与环境

| 项目 | 实测值 |
|---|---|
| H 安装版 | `H:\Game\Other\GTBox\GTBox.exe`，长度 72,137,125B，mtime `2026-12-22 23:19:32`，FileVersion `1.87.37.0`，ProductVersion `1.87.37+de5d8df9...`，SHA256 `0A068852301C499D462FF984E9AB8DDC881ED50496704CAE31D08A94905A3711` |
| 启动运行进程 | PID **28656**，`path='H:\Game\Other\GTBox\GTBox.exe'`，SHA256 同 H；`pathIsHInstall=True`（`00-executable.json`/`timeline.txt`/`result.json`） |
| 隔离数据 | GTBox data=`library5\data\arrival-h18737-selfheal`；home=`library5\home\arrival-h18737-selfheal`（独立 APPDATA/LOCALAPPDATA/TEMP/USERPROFILE）；不指向 H 真实库数据 |
| 游戏副本 | `library5\games\arrival\ArrivaloftheGoddess.exe`（隔离副本，未改原件） |
| 操作 | 真实 UIA 主窗按钮「注入运行」→ `OnCardInjectRunClick` → `InjectRunAsync` → `NativeHostWindow` → `NativeEmbedSession.StartAsync`；24 个主窗按钮中 UIA 命中并点击成功 |
| 观测脚本 | `tools\compat-arrival\run-host-arrival-h18737.ps1`（由既有 triage 脚本复制，沿用真实 H 路径；将 data/home/evidence 标签改为 `h18737`；未改产品） |
| 证据目录 | 外部 `library5\evidence\arrival-h18737-selfheal\`（完整截图/OCR/result/timeline/gtbox-final.log）；备份与还原校验 `library5\evidence\arrival-h18737-verify-20261222\` |

## 2. 真实运行时间线

- `23:41:42.914` 真实 H PID 28656 启动，独立 data/home 环境；SHA256 校验通过（实际安装路径）。
- `23:41:48.360` UIA 点击「注入运行」=True。
- `23:41:48`（备份文件时间戳 `23:41:48.902`）GTBox 日志出现 `[Naninovel自愈]`，把 0 字节 `Settings.json` 改名为 `Settings.json.gtbox-empty-bak-20261222-234148-902`（0B）并打印完整备份路径；`GlobalSave.nson` 未被移动/删除。
- `23:41:50.001`（点击后 t+1.33s）游戏 `ArrivaloftheGoddess.exe` **PID 10956** 出现，父 PID 28656，cmd `"...\ArrivaloftheGoddess.exe" -screen-fullscreen 0 -screen-width 1264 -screen-height 711`；`UnityCrashHandler64.exe` PID 3772 随附。
- 游戏窗口：`UnityWndClass title='ArrivaloftheGoddess' rect=328,195,1264,711 client=1264×711 winAspect=1.7778`，嵌入成功（H 主窗操作未见外部窗口冲突）；所有时点 `foreignGtbox=0`、H/游戏 `Responding=True`。

### 2.1 各时点画面前后

| 时点（t 标签） | 时间 | 子窗 luma / std / dark / white / colors | 子窗 OCR(en)（原始噪声） | 游戏 CPU / WS / 私有 / 线程 |
|---|---:|---|---|---|
| t10 | 23:42:03.710 | 0.19 / 3.53 / 0.9967 / 0 / 7 | 空（启动暗过渡） | 1.52s / 150.7MB / 247.8MB / 93 |
| **t16** | 23:42:08.196 | **21.19 / 29.47 / 0.0526 / 0.0098 / 117** | `Larpuage. T H E Arrival Goddesg press 0 or Click angwhere tO Start Build vl ． 05 NTR Copyright @2024．2025 NTRMAN`（标题淡入中，已可读 Start 提示） | 3.36s / 290.2MB / 403.1MB / 98 |
| **t24** | 23:42:16.581 | **46.62 / 35.27 / 0.0092 / 0.0106 / 255** | `Larguage: Build vl ． 05 T H E Arrival Goddesg press 0 Click anywhere tO Start NTR Copyright @2024．2025 NTRMAN`；整窗 OCR：`Arrival of the Goddess vl.OS Language: Build VI .05 English Arrival O F T HE Goddesg Press or Click anywhere to Start NTRL--T-- Copyright 02024-2025 NTRMAN` | 4.16s / 297.9MB / 457.1MB / 97 |
| t32 | 23:42:24.760 | 46.39 / 34.56 / 0.0097 / 0.0100 / 243 | 子窗：`Larguage: Build vl ． 05 T H E Arrival Goddesg press 0 or Click angwhere tO Start NTR Copyright @2024．2025 NTRMAN`（整窗本帧漏读 Start，但标题/English仍在） | 4.64s / 297.6MB / 456.7MB / 95 |
| t38 | 23:42:31.213 | 46.24 / 34.01 / 0.0093 / 0.0100 / 248 | 子窗：`T H E Arrival Goddesg Build vl ． 05 ... Copyright @2024．2025 NTRMAN`（本帧漏读 Start，标题仍稳定）；整窗 OCR 含 `Press or Click anywhere to Start` | 5.08s / 297.6MB / 456.7MB / 95 |

- OCR 说明：`vl.OS`/`vl ． 05`=v1.05，`Goddesg`=Goddess，`angwhere`=anywhere，`02024`/`@2024`=©2024 的 OCR 误读；完整原文见外部 `03-t*.en.ocr.txt`/`03-t*.zh.ocr.txt`，仓库轻量副本见 `tools\compat-arrival\evidence\selfheal-h18737\`。t16 就出现 Start 提示说明这次比上轮更快（可能与缓存/首启差异有关，本轮不推断原因）。
- H 进程：CPU 6.47→6.48s，WS 252.8→250.6MB，线程 22→18，全程 Responding=True；UnityCrashHandler64 CPU 0s、WS 9.1MB。游戏加载期 WS 150.7→290.2→297.9MB、CPU 1.52→5.08s，说明是正常加载而非上轮坏配置的空转。
- 未点击 Start 进入主菜单/正文；只到标题页。

### 2.2 产物与日志（游戏退出后从真实 LocalLow 归档到外部 `after-run-profile`）

| 文件 | 大小 | SHA256 | 说明 |
|---|---:|---|---|
| `Settings.json` | **1051B** | `FBB30D3751E41F3BF3AFDA3C67F930FC0531C38F5ACDA6EB123BA728185569F3` | 游戏重建的合法设置（非 0、含 objectJsonMap） |
| `Settings.json.gtbox-empty-bak-20261222-234148-902` | **0B** | `E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855` | H 自愈留下的可逆备份，原名已位移 |
| `GlobalSave.nson` | **2103B** | `852E5728131FFD49F4FB36E8FF639270962B42A4829633CBAEC697054D531B8B` | 与测试前原档哈希完全一致，未触碰 |
| `Player.log` | 3199B | `258BFD09D30DF0D51FF33A83710167E57676FFA025044DCECD315DD45C5A0FB5` | 含 `Audio Refreshed`、`Loaded Objects now: 32870/38982`、`refresh audio done`；无 `NullReferenceException`/`CameraManager.LoadServiceStateAsync` |
| `Player-prev.log` | 5456B | `560C86CC418C16775FE104832B069B5C78D2132AA5210381BC74BB89057187FE` | 上一轮原始日志保留 |

- H 日志 `gtbox-final.log` 关键行：
  `[23:41:48] INFO  [Naninovel自愈] 检测到 0 字节设置：C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess\NaninovelData\Saves\Settings.json；已可逆备份为：C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess\NaninovelData\Saves\Settings.json.gtbox-empty-bak-20261222-234148-902；游戏将重建 Settings.json（未删除 GlobalSave 或其它文件）。`
  另有 `嵌入宽高比：客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理`、启动器追踪等正常日志。

## 3. 关闭与残留

- `23:42:36.953` 关闭后最终：`appAlive=True`（主窗仍开）、`hostVisibleTitles=[]`、`residualGamePids=[]`、`mainAfter.visible=True`、`mainAfter.iconic=False`、`mainFg=True`、`fg='GTBox — 游戏翻译工作台' pid=28656`。
- `gameGoneMs=1512`、`hostGoneMs=1512`、`mainForegroundMs=1512`；`returnedToMain=True`、`foregroundAfterIsOwnPid=True`、`residualGameProcesses=[]`、`finally.killedGamePids=[]`、`finally.killedAppPid=28656`。
- `result.json`：`status="observed"`、`clickedInjectRun=true`。关闭毫秒比上轮 Debug 的 921ms 高约 591ms，但同轮游戏退出、宿主关闭、主窗回前台均正常且无残留；本轮如实记录 1512ms，不把它写成 921ms。

## 4. 真实 LocalLow 备份、恢复与校验

- 测试前（约 23:40）备份：`library5\evidence\arrival-h18737-verify-20261222\baseline-profile-backup\ArrivaloftheGoddess\`；记录 `baseline-profile-manifest.json`（4 文件长度/mtime/SHA256）与 `baseline-registry-ArrivaloftheGoddess.reg`。测试前 `Saves` 下 `.gtbox-empty-bak-*` 数量=0。
- 测试后先把运行中生成的用户数据复制到外部 `after-run-profile`（证明自愈产物：1051B Settings、0B 备份、同哈希 GlobalSave），然后删除活动测试目录、从基线镜像还原（`robocopy /MIR /COPY:DAT /DCOPY:T`）、删除本样本注册表键并从基线 `.reg` 导入。未触碰 `NTRMAN` 下其它游戏目录或 H 真实库数据。
- `restore-verification.txt` 最终结果：
  - `Player-prev.log` equal=True：5456B，mtime `2026-12-22T20:28:38.0526659+08:00`，SHA256 `BDF4A877...8DA4134E2`；
  - `Player.log` equal=True：5456B，mtime `2026-12-22T20:30:02.0864806+08:00`，SHA256 `560C86CC...57187FE`；
  - `GlobalSave.nson` equal=True：2103B，mtime `2024-08-15T10:40:03.8279826+08:00`，SHA256 `852E5728...D531B8B`；
  - `Settings.json` equal=True：**0B**，mtime `2026-12-15T05:18:13.3827113+08:00`，SHA256 `E3B0C442...7852B855`；
  - `FILES_ALL_IDENTICAL=True`、`FILE_COUNT_BASELINE=4 AFTER=4`、`SETTINGS_BYTES=0`、`BAK_FILES_IN_REAL_LOCALLOW=0`、`REGISTRY_IDENTICAL=True`、`REMAINING_ARRIVAL_PROCS=0`、`REMAINING_GTBOX_H=0`。
- 独立复检：真实 `Saves` 下当前只有 `GlobalSave.nson` 与 0B `Settings.json`，无备份残留；无 H/Arrival 进程运行。**注意：真实环境仍保留原始坏 0B Settings，这是任务要求的还原终态；若要用户实际游玩，需产品再次启动自愈或人工重建，当前未替用户永久清理。**

## 5. 外置默认「启动」路径（未真机验，静态观察）

- 本轮通过只读 `grep` 核查 H 当前壳：
  - `MainViewModel.cs` 有 `LaunchCommand = new RelayCommand(LaunchGame, ...)`（L82、L549）及 `LaunchGame`（L2003，含 `NaninovelEmptySettingsGuard.TryHeal` 调用）；
  - 但 `LaunchCommand` 在 `src\GTBox.App` 下无任何 XAML 绑定或 `.Execute` 调用点；
  - `ConstructivistShellWindow.xaml.cs` 的 `OnCardRunClick`（L1361）是私有方法，XAML 中无引用；主界面卡片目前只暴露 `注入运行`（`OnCardInjectRunClick`）与 `开始翻译` 两个按钮（XAML L615-620）。
- 因此未执行外置默认路径的真实 UIA 测试：在不改产品/不绕过 UI 的只读验证范围内，没有可点击的该入口。该路径的产品代码调用已在上一轮接入并通过编译与 helper 合成自测（覆盖同一逻辑），但本次 H1.87.37 真机只验证了「注入运行」嵌入路径，不冒称外置路径已验证。若产品预期用户使用外置默认启动，需要 lead 另行确认该入口的接线/可达性。

## 6. 判定与限制

- **H1.87.37 实际安装版嵌入路径：通过**（真实 UIA、实际安装 exe、真实 LocalLow 0B 自愈成功、标题页 OCR 可读、日志/重建/GlobalSave 不变/无 NRE/关回无残留均证实）。
- 未验：外置默认 `LaunchGame` 真机入口（当前 UI 未见可达）、日区启动路径、Start 后主菜单/正文/翻译/存档/缩放；未重跑其它 Naninovel/非 Naninovel 样本（上一轮已有 helper 合成单测 1501/1501 与 Debug 真机嵌入）；未对 0B 之外的损坏做修复。
- 风险：旧备份 `Settings.json.gtbox-empty-bak-*` 会留在玩家 LocalLow，需用户自行清理（或后续另立策略）；只处理长度严格为 0 的 Naninovel Settings。

## 7. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `docs\evidence\arrival-h18737-verify-2026-12-22.md` |
| 复验脚本 | `tools\compat-arrival\run-host-arrival-h18737.ps1`（由现有 triage 脚本复制并替换 h18737 标签；实际 H 路径原样） |
| H 真实端到端完整证据 | `E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\evidence\arrival-h18737-selfheal\`（`result.json`、`timeline.txt`、`gtbox-final.log`、`00-executable.json`、`00-runtime-process.json`、`03-t10..t38` 截图/OCR、`data-logs\`） |
| 真实数据备份/运行后副本/恢复校验 | `...\library5\evidence\arrival-h18737-verify-20261222\`（`baseline-profile-backup\`、`after-run-profile\`、`baseline-registry-*.reg`、`restored-registry-*.reg`、`restore-verification.txt`） |
| 仓库轻量证据 | `tools\compat-arrival\evidence\selfheal-h18737\`（25 个文本文件约 25.6KB：timeline、gtbox-final.log、OCR、重建 Settings、after-heal Player.log、close-summary.json、还原校验等；无图片） |
| 上轮产品化报告 | `docs\evidence\arrival-naninovel-selfheal-2026-12-22.md` |
