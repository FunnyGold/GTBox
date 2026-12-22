# Arrival of the Goddess v1.05（#14）暗屏根因调查（task-160，2026-12-22）

## 0. 结论摘要

- **根因已由日志与受控对照证实：隔离副本本身可正常启动；阻断来自本机玩家配置 `C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess\NaninovelData\Saves\Settings.json` 为 0 字节。** 该文件在本轮调查前已存在（mtime `2026-12-15 05:18:13`，SHA256 为空串哈希 `E3B0C442...7852B855`），并非 H 或本轮生成。
- 坏配置下 Unity/显卡/输入正常初始化，但 Naninovel 在加载设置时抛 `NullReferenceException`（`Naninovel.CameraManager.LoadServiceStateAsync` ← `StateManager.LoadSettingsAsync` ← `Engine.InitializeAsync` ← `RuntimeInitializer.InitializeAsync` ← `Naninovel_Init.Start`），**初始化链中断**，窗口停在暗背景。进程仍 Responding、主循环延时缓慢吃 CPU、内存平台化，所以看起来像“加载很慢”，实际不是。
- **对照结果**（同一副本、同一裸启参数 `-screen-fullscreen 0 -screen-width 1264 -screen-height 711`，仅改该样本 LocalLow 用户数据，不启动 H）：
  1. 原始坏配置：复现暗屏，t18~t30 恒 luma9.66/43色，OCR 仅窗口标题；日志再次出现同一空引用。
  2. **仅保留原 `GlobalSave.nson`（2103B），去掉 0 字节 `Settings.json`**：游戏在启动时重建合法 `Settings.json`（1051B），**t=24.625s 出现可读标题页**（luma47.57→47.84、346→364色；t32.5 起 OCR 含 `Press or Click anywhere to Start`）。
  3. **全新用户数据**：**t=24.422s 出现可读标题页**（luma46.26→46.40、241~272色；OCR 含 `Language: ... English`、`Arrival ...`、`Press or Click anywhere to Start`、`NTRMAN`、`Copyright ©2024-2025 NTRMAN`）。
- **因此：不是极慢加载，不需等 3–5 分钟；不是 H 独有；也无需先试 `-force-glcore`/`-force-d3d11`/改窗口模式/联网。** 仅到标题页（未点击进入主菜单）；该坏配置对裸启与 H 是共同上游阻断，可以解释 H1.87.34 r3 与裸启两轮同样的暗屏/CPU缓升。
- **恢复/重测建议**：先备份该样本目录，再关闭游戏、移走/改名这个 0 字节 `Settings.json`（如需保留存档可保留原 `GlobalSave.nson`），直接启动裸启或 H，让游戏自行重建合法设置即可。**当前真实 LocalLow 已原样还原成原始坏状态（仍是 0 字节），直接重跑仍会暗屏；重测前必须执行上述修复。**
- **边界**：本轮未以修复后的配置重跑 H1.87.35；H1.87.35 是否可判通过需在备份/重建 Settings 后另跑干净 H 轮确认。调查期间未改产品/隔离副本文件、未 commit/push、未联网。

## 1. 对象与本机初始状态（只读核查）

| 项目 | 结果 |
|---|---|
| 副本 | `E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\games\arrival`（`ArrivaloftheGoddess.exe` 650,752B，`UnityPlayer.dll` 26,173,064B，`ArrivaloftheGoddess_Data`、`MonoBleedingEdge`） |
| Unity 引擎 | `UnityPlayer.dll` FileVersion `2019.4.40.16762411`（Raw `2019.4.40.50731`）；`globalgamemanagers` 头为 `2019.4.40f1`；日志 `Initialize engine version: 2019.4.40f1 (ffc62b691db5)` |
| `app.info` | `NTRMAN` / `ArrivaloftheGoddess` |
| `boot.config` | `wait-for-native-debugger=0`、`vr-enabled=0`、`hdr-display-enabled=0` |
| 图形（日志） | Direct3D 11.0 [level 11.1]、NVIDIA Tesla P4、VRAM 8058MB、Driver `31.0.15.3956`；Mono reload 0.18~0.21s，输入与触摸初始化成功 |
| 数据资源 | `ArrivaloftheGoddess_Data` 含 `level0..level84`、`resources.assets`（97.7MB）+ `resources.assets.resS`（248.7MB）+ `resources.resource`（299.6MB）及大量 `sharedassets*`；`Managed`、`Plugins\x86_64`、`Resources` 齐全 |
| 隔离副本根目录日志 | 无 `output_log*.txt` / `*.log`；Unity 日志实际写到真实 LocalLow（已知文件夹） |
| 初始 LocalLow 样本目录 | `NTRMAN\ArrivaloftheGoddess\Player.log` 5456B（mtime `2026-12-22 20:30:02`）；`Player-prev.log` 5456B（`20:28:38`）；`NaninovelData\Saves\GlobalSave.nson` 2103B（mtime `2024-08-15 10:40:03`，SHA256 `852E5728...D531B8B`）；**`NaninovelData\Saves\Settings.json` 0 字节**（mtime `2026-12-15 05:18:13`，SHA256 `E3B0C442...7852B855`） |
| 注册表（只读） | `HKCU\Software\NTRMAN\ArrivaloftheGoddess` 有 Unity Screenmanager（宽1264/高711、全屏模式3=窗口化、位置等）、`UnityGraphicsQuality=2`、session 计数；无证据表明注册表坏值引发本次异常 |
| 隔离 home 对照 | 上轮 `library5\home\bare-arrival-h18728-args*` 仅创建了 NVIDIA DXCache/Intel ShaderCache；未隔离掉 LocalLow 的 Naninovel 存档 |

> `Player.log` 的 `Mono path` 指向隔离副本；上轮 args/args2 两次裸启（20:28:25、20:29:51 起）留下了这两份日志（日志在游戏启动约 11~12s 写到 5456B 后不再增长）。日志 mtime 与 args2 启动时间吻合。

## 2. 根因证据一：坏配置日志明确报初始化空引用

原始 `Player.log`（已备份到外部 `baseline-logs\Player.log`）及本轮坏配置复现日志 `baseline-badprofile\Player.log.final` 一致，关键片段：

```text
Initialize engine version: 2019.4.40f1 (ffc62b691db5)
Direct3D:
    Version:  Direct3D 11.0 [level 11.1]
    Renderer: NVIDIA Tesla P4 (ID=0x1bb3)
...
[RI] Input initialized.
[RI] Initialized touch support.
UnloadTime: 1.635700 ms
WARNING: Shader Unsupported: 'Hidden/BlendModes/LwrpSpritesDefault/Framebuffer' - All passes removed
WARNING: Shader Did you use #pragma only_renderers and omit this platform?
NullReferenceException: Object reference not set to an instance of an object
  at Naninovel.CameraManager.LoadServiceStateAsync (Naninovel.SettingsStateMap stateMap) ...
  at Naninovel.StateManager+<LoadAllServicesFromStateAsync>...MoveNext () ...
  at Naninovel.StateManager+<<PerformPostEngineInitializationTasks>g__LoadSettingsAsync|92_0>d.MoveNext () ...
  at Naninovel.Engine+<InitializeAsync>d__44.MoveNext () ...
  at Naninovel.RuntimeInitializer+<InitializeAsync>d__3.MoveNext () ...
  at Naninovel_Init+<Start>d__4.MoveNext () ...
```

- 本轮坏配置复现：21:40:12.593 启动，`Player.log` 到 21:40:23.663（t≈11.1s）已写满 5456B 的上述异常栈，之后到 35s 不再增长；期间游戏始终暗屏。
- 正常对照（全干净）：`clean-profile-100s\Player.log.final` 为 2852B，**无 `NullReferenceException`**，有 `Audio Refreshed`、资源卸载/加载统计（“Loaded Objects now: 32870/38982”）、`refresh audio done`；仅有可继续的脚本自定义变量提示（`Custom variable 'ending'...`）。
- 两种配置都会出现 `Shader Unsupported` 着色器警告，但正常对照照样进入标题页，故该警告不是阻断原因；也没有缺 DLL、资源损坏或网络超时报错。

### 2.1 为什么是空 `Settings.json`

正常首次启动生成的有效 `Settings.json`（1051B，SHA256 `FBB30D37...85569F3`）是 Naninovel 的设置状态表，顶层 `objectJsonMap.keys` 第一项即：

```text
Naninovel.CameraManager+Settings, Elringus.Naninovel.Runtime, Version=0.0.0.0, ...
```

配套还有 Localization、ScriptPlayer、TextPrinter、Audio、UI 等 6 个服务设置项（例如 Camera 的值为 `{"QualityLevel":2}`）。原始文件为 **0 字节**，无法提供任何服务状态条目，启动加载设置时在 `CameraManager.LoadServiceStateAsync` 触发空引用并使初始化未完成——与日志调用栈完全对应。后用“保留原 GlobalSave、仅缺 Settings”对照成功，进一步把阻断范围锁定为这一个 0 字节设置文件，而非整份旧存档或游戏数据。

## 3. 实测方法与隔离

- 新脚本：`tools\compat-arrival\observe-arrival.ps1`（只启 `library5\games\arrival\ArrivaloftheGoddess.exe`，仅清理本副本路径下的自身进程；对自身窗口激活后用 `CopyFromScreen` 截整窗，`WinProbe.Stats` 统计 luma/std/dark/colors，`OcrRead.exe` 做 `zh-Hans-CN`/`en-US` 整窗 OCR，同时记录窗口 rect/client/style、CPU、WS、Private、线程、句柄、Responding、IO Read/Write、PageFaults、`Player.log` 长度）。
- 启动参数与上轮裸启相同：`-screen-fullscreen 0 -screen-width 1264 -screen-height 711`；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE 指向外部 `library5\home\arrival-triage-<tag>`；窗口 rect 恒 `320,165,1280,750`、client `1264×711`，与上轮裸启一致。
- **LocalLow 处理**：Unity 仍使用真实 `C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess`。调查前先整目录复制备份并导出该样本注册表键到外部 `baseline-profile-backup\`、`baseline-registry-ArrivaloftheGoddess.reg`；对照时把原目录原子改名移开，仅在活动路径放入指定测试资料（或让游戏在空目录首建），每轮结束把游戏生成的测试资料归档到外部证据后移走，再恢复原目录。全程未接触 `NTRMAN` 下其它游戏目录，未运行 H，未联网。
- 三组实测：
  1. `baseline-badprofile`：原始 LocalLow 原样（含 0 字节 Settings）。
  2. `clean-profile-100s`：活动路径无该游戏目录（全干净首启，100s）。
  3. `hybrid-original-save-no-settings`：新建活动路径只放原 `GlobalSave.nson` 2103B（保持 mtime/哈希），**不放 Settings、不放日志**（60s）。

## 4. 实测数据

### 4.1 原始坏配置（复现，35s；游戏 PID 10296）

| shot | t(s) | 整窗 luma/std/dark | 色数 | CPU(s) | WS/私有(MB) | 线程 | Responding | OCR(en) |
|---:|---:|---|---:|---:|---|---:|---|---|
| 1 | 8.14 | 6.79 / 18.84 / 0.8583 | 60 | 1.109 | 131.30 / 230.36 | 93 | True | 仅 `ArrivaloftheGoddess` |
| 2 | 18.32 | 9.66 / 12.36 / 0.9234 | 43 | 2.219 | 153.75 / 247.51 | 96 | True | 仅 `ArrivaloftheGoddess` |
| 3 | 30.18 | 9.66 / 12.36 / 0.9234 | 43 | 2.766 | 157.77 / 247.48 | 95 | True | 仅 `ArrivaloftheGoddess` |

- IO Read：16.546→18.361→18.361MB 已完全停增；`Player.log` 停在 5456B 的 NRE 栈；t35.48 仍存活，由脚本清理 PID 10296 与 `UnityCrashHandler64` 11868。暗屏与 CPU 缓升、WS 平台、Responding=True 均复现了上轮观察。

### 4.2 全干净用户数据（首启；游戏 PID 25272）

| shot | t(s) | 整窗 luma/std/dark | 色数 | CPU(s) | WS/私有(MB) | 线程 | IO Read(MB) | OCR(en)摘要 |
|---:|---:|---|---:|---:|---|---:|---:|---|
| 1 | 8.33 | 6.79 / 18.84 / 0.8583 | 60 | 1.875 | 137.39 / 236.05 | 93 | 16.50 | 仅标题 |
| 2 | 16.47 | 3.19 / 13.81 / 0.9235 | 43 | 4.531 | 294.55 / 401.39 | 97 | 178.23 | 仅标题（加载过渡） |
| 3 | **24.42** | **46.26 / 35.10 / 0.0096** | **241** | 5.797 | 298.88 / 456.12 | 96 | 222.24 | **标题页**：`Language: ... English` / `Arrival ...` / `Press or Click anywhere to Start` / `NTRMAN` / copyright |
| 4 | 32.13 | 46.37 / 35.26 / 0.0088 | 241 | 7.031 | 298.63 / 455.84 | 95 | 222.24 | 同上，含 Start 提示 |
| 5 | 45.60 | 46.40 / 35.48 / 0.0080 | 272 | 8.531 | 298.63 / 455.81 | 94 | 222.24 | 同上，含 Start 提示 |
| 6 | 60.16 | 46.25 / 34.78 / 0.0086 | 252 | 10.109 | 298.58 / 455.72 | 91 | 222.24 | 同上，含 Start 提示 |
| 7 | 75.27 | 46.25 / 35.13 / 0.0081 | 237 | 11.844 | 298.54 / 455.64 | 89 | 222.24 | 同上，含 Start 提示 |
| 8 | 90.30 | 45.80 / 34.42 / 0.0085 | 234 | 14.109 | 298.56 / 455.64 | 89 | 222.24 | 标题页仍稳定（本次 OCR 漏读 Start 提示，前序shot可见） |

- OCR 原始噪声例：`Language: Build VI .05 English Arrival O F T HE Goddesg Press or Click anywhere to Start NTRMAN copyright 02024-2025 NIRMAN`（`VI .05`/`O F T HE`/`NIRMAN` 为 OCR 误读，结合多帧稳定可读为 Language/English、Arrival of the Goddess、v1.05、Press or Click anywhere to Start、NTRMAN）。完整原始中英文 OCR 在证据目录。
- 成功加载时 IO Read 在 t16 已 178MB、t24 达 222MB 后平台；WS 达 ~298.6MB；之后标题页空闲渲染 CPU 仍缓增（5.8→14.1s/90s），但画面/OCR 自 t24.42 起稳定，证明“CPU 缓增”并非区分加载与卡死的充分条件。
- 生成的有效文件：`Settings.json` 1051B，`GlobalSave.nson` 43B（新档）；后者说明正常首启可自行建新档。

### 4.3 原 GlobalSave + 无 Settings（锁定坏设置唯一性；游戏 PID 6268）

| shot | t(s) | 整窗 luma/std/dark | 色数 | CPU(s) | WS/私有(MB) | 线程 | IO Read(MB) | OCR(en)摘要 |
|---:|---:|---|---:|---:|---|---:|---:|---|
| 1 | 8.41 | 8.36 / 23.47 / 0.8584 | 192 | 1.734 | 134.59 / 231.79 | 93 | 16.50 | 仅标题 |
| 2 | 16.49 | 4.67 / 19.46 / 0.9236 | 154 | 4.562 | 296.58 / 405.30 | 97 | 178.23 | 仅标题 |
| 3 | **24.62** | **47.57 / 35.64 / 0.0086** | **346** | 5.406 | 296.32 / 455.34 | 97 | 222.24 | **标题页**：`Language: Build VI .05 English` / `Arrival O F T HE Goddesg` / `NTRMAN` / copyright |
| 4 | 32.53 | 47.71 / 35.89 / 0.0090 | 364 | 6.016 | 296.30 / 455.25 | 95 | 222.24 | 同上 + `Press or Click anywhere to Start` |
| 5 | 45.50 | 47.84 / 35.89 / 0.0076 | 357 | 6.812 | 296.22 / 455.14 | 93 | 222.24 | 同上 + Start 提示 |
| 6 | 60.38 | 47.80 / 36.04 / 0.0083 | 359 | 7.812 | 296.19 / 455.05 | 90 | 222.24 | 同上 + Start 提示 |

- 游戏自行重建了 `Settings.json`（1051B，SHA256 `FBB30D37...85569F3`）；测试后 `GlobalSave.nson` 仍为 2103B、SHA256 与原始 `852E5728...D531B8B` 完全一致（未动原档）。`Player.log.final` 为 2852B，无空引用。
- 与 4.1 的坏配置相比，唯一改动是移除了 0 字节 Settings；与 4.2 相比保留了原 GlobalSave。两组都 24s 左右到标题页，锁定 `Settings.json` 是阻断根因。

## 5. 判定、修复建议与边界

### 5.1 判定

- **样本自身并没有“慢到 3–5 分钟才加载”的问题**：只要 Settings 有效/缺失可重建，裸启约 **24.4~24.6s** 即出标题页和 Start 提示。坏配置下此前 110s 仍暗屏是因为初始化在设置加载阶段已失败，不是等待时间不够。
- **不是 H1.87.34 r3 独有**：H 与裸启共用同一 Unity exe 与同一真实 LocalLow；坏配置裸启稳定复现同样的暗屏/NRE，H r3 的暗屏、CPU 缓升、Responding=True 与之吻合。根因在本机预存的损坏玩家配置，非 H 注入导致，也不是缺依赖/窗口参数/网络问题。
- **只到标题页**：本轮没有点击 Start、没有进入主菜单/游戏正文、没有验证翻译/存档/缩放。标题页 OCR 与稳定亮度足以证明启动成功，但不能代替完整可玩性验收。
- **H 通过判定尚未闭环**：未以修复后配置重跑 H1.87.35；H1.87.34 r3 自身也没有留存 Player.log（已被后续裸启日志轮转）。因此覆盖状态不应仅凭本报告直接改成“H 通过”，应补一轮修复后的 H 干净验证。

### 5.2 重测/恢复步骤（只动玩家样本配置，需先备份）

1. 完全退出 H 及 Arrival 进程。
2. 备份 `%USERPROFILE%\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess\`（至少备份 `NaninovelData\Saves\Settings.json`；如需保留原进度连同 `GlobalSave.nson` 备份）。
3. 将 0 字节 `NaninovelData\Saves\Settings.json` 重命名/移出该目录（不要保留空文件占位；保持 `GlobalSave.nson` 可保留原档）。也可仅在测试环境改用干净用户数据。
4. 直接启动样本或 H（常规窗口参数即可）；游戏会自动重建约 1051B 合法 `Settings.json`，约 24s 出现标题页与 Start 提示。
5. 如拟作为正式修复，建议先仅清坏设置文件而非删除整份存档；若仍异常再从备份恢复。**注意：本调查报告完成后已还原原始数据，当前仍为坏 0 字节 Settings，勿在未修复状态下直接把 H 再次暗屏当回归。**
6. 建议补测：H1.87.35 在上述修复状态下跑干净轮，时点 `10,16,24,32` 秒，预期 t24~t32 可读到标题页 `Press or Click anywhere to Start`；若要判“可玩”，再单独点 Start 验证主菜单/正文。

### 5.3 限制

- 未以修复后配置重跑 H；未点击 Start/主菜单；未验证游戏内正文、存档兼容性、翻译、缩放；未反编译 Naninovel 代码（空引用具体空对象由栈+有效 Settings 结构+受控实验间接锁定）。
- 未在坏配置下空等 3–5 分钟：NRE 在启动约 11s 即已记录且之后日志/画面完全不变，上轮裸启已等待 110.66s；对照 24s 即可成功，继续空等无诊断价值。
- 未试 `-force-glcore`/`-force-d3d11`/管理员/改注册表：根因已由日志与对照确定，无需这些变更。
- 全程未修改产品、版本、隔离副本文件、其它游戏数据或原件；未 commit/push/Release/sign；未联网；仅新增 `tools\compat-arrival\` 下诊断脚本与轻量文本证据、本报告及外部 `library5\` 下测试截图/备份。

## 6. 还原校验与证据索引

### 6.1 本机真实数据还原

- 调查开始前（21:35:53）已把原 LocalLow 样本目录完整备份到外部 `library5\evidence\arrival-triage-20261222\baseline-profile-backup\ArrivaloftheGoddess`，并导出原注册表键到 `baseline-registry-ArrivaloftheGoddess.reg`；清单 `baseline-profile-manifest.json`。
- 测试结束后从备份镜像还原到 `C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess`。`restored-profile-manifest.json` 与原始清单逐文件比较（路径/大小/mtime/SHA256）**全部一致**：原 `Player.log` 5456B SHA256 `560C86CC...57187FE`、`Player-prev.log` 5456B `BDF4A877...8DA4134E2`、`GlobalSave.nson` 2103B `852E5728...D531B8B`、`Settings.json` 0B `E3B0C442...7852B855` mtime `2026-12-15T05:18:13.3827113+08:00`。仅目录 mtime 为备份副本复制时间，四个文件本体与时间戳均还原。
- 注册表：删除调查中变化后的样本键并从基线 .reg 导入；再导出哈希与基线导出相同（`REGISTRY_RESTORED_IDENTICAL`）。其它 `NTRMAN\*` 游戏未改动。
- 调查自启的 Arrival/UnityCrashHandler 进程均已退出，残留 Arrival 隔离进程 0；`GTBox.exe` 未被本调查启动。`tools\compat-arrival\evidence\restore-verification.txt` 有摘要。

### 6.2 外部证据（完整截图/日志/备份，位于 `E:\Downloads\DeepSeek\gtbox-compat-20261221\library5\evidence\arrival-triage-20261222\`）

| 目录/文件 | 内容 |
|---|---|
| `baseline-logs\` | 调查前原始 `Player.log`、`Player-prev.log` |
| `baseline-badprofile\` | 坏配置实测 35s：`shot-001..003.png`、中英 OCR、`timeline.txt`、`samples.json`、`Player.log.final`（5456B NRE）、`Player-prev.log.final` |
| `clean-profile-100s\` | 全干净实测 100s：`shot-001..008.png`（标题页大图从 shot-003 起）、OCR、`timeline.txt`、`samples.json`、`Player.log.final`（2852B 正常） |
| `clean-profile-generated\` | 干净首启生成的用户数据，`Settings.json` 1051B、`GlobalSave.nson` 43B、`Player.log` |
| `hybrid-original-save-no-settings\` | 保留原档仅缺 Settings 的实测 60s：截图 6 张、OCR、`timeline.txt`、`samples.json`、`Player.log.final`（2852B 正常） |
| `hybrid-generated-profile\` | 杂交首启生成的用户数据：原 `GlobalSave.nson` 2103B 未变（同哈希），新 `Settings.json` 1051B |
| `baseline-profile-backup\`、`baseline-*manifest.json`、`baseline-registry-*.reg`、`original-GlobalSave.nson`、`restored-*.json/.reg` | 备份、还原校验原件 |
| 仓库轻量文本副本 `tools\compat-arrival\evidence\` | 三组 `timeline.txt`、`samples.json`、`Player.log.final`、英文 OCR 文本、还原校验摘要，共 27 个文本文件约 61KB（无图片） |

### 6.3 工具

- `tools\compat-arrival\observe-arrival.ps1`：裸启 Arrival 的观测脚本（被调用方需先备份/切换真实 LocalLow；脚本本身不会自动修复或恢复用户数据）。用法示例（须先备份并暂时移走/改名坏 Settings，结束后手工还原）：
  `powershell -NoProfile -File tools\compat-arrival\observe-arrival.ps1 -WaitSec 60 -ShotTimes '8,16,24,32,45,60' -Tag repair-check`
- 复用只读 `tools\compat-triage\WinProbe.cs`、外部 `OcrRead.exe`；无新产品代码改动。
