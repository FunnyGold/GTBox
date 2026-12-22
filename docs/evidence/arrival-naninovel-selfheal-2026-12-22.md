# Arrival/Naninovel 0 字节 Settings 安全自愈产品化（task-163，2026-12-22）

## 0. 结论

- **已完成最小产品化并通过真实 Debug 端到端**：GTBox 启动前仅当游戏带 Naninovel 标记、且真实 LocalLow 对应产品的 `NaninovelData\Saves\Settings.json` **存在且长度为 0** 时，把该文件原样改名为同目录唯一备份 `Settings.json.gtbox-empty-bak-<yyyyMMdd-HHmmss-fff>`；游戏随后自行重建合法 `Settings.json`（实测 1051B）并到标题页。未删除或改写 `GlobalSave.nson`，未触碰其它文件；任何异常只 `Log.Warn`，不阻塞游戏启动。
- **单测**：新 Debug 隔离数据全量自测 **1501 / 1501 全部通过**（含新增 10 条针对本 helper 的断言；上一轮记录 1491，净增 10）。
- **真实端到端**：新 Debug（`HEAD 9b0ce588` + 本轮改动，SHA256 `669827DBE5C3FB0BBE0597580A83F0A990FBBBAC9ADED88C413AF66B1BF8E655`）以独立数据目录启动，UIA 点击「注入运行」走 `NativeEmbedSession.StartAsync` 嵌入路径，约 1 秒后游戏进程出现，**t24 子窗即出现可读标题页**（luma80.5、646 色，OCR 含 `Press or Click anywhere to Start`）；无空引用，关闭回主窗/残留 0 正常。
- **真实数据安全**：测试前完整备份真实 LocalLow 与该样本注册表键；测试后恢复并逐项校验，原始 4 个文件路径/长度/mtime/SHA256 全等，`Settings.json` 仍为原始 0 字节，注册表同哈希；测试进程全部退出。
- **未测 H1.87.37**：本轮真机用的是新 Debug；测试时安装版仍为 H1.87.36（未改安装版/版本号），供 lead 集成 1.87.37 后复验。真实端到端覆盖嵌入/默认播放路径；外置默认与日区路径已接同一 helper 并通过编译和合成单测，但未单独真机点外置启动按钮。

## 1. 修改清单（均在授权启动相关范围）

| 文件 | 改动 |
|---|---|
| `src\GTBox.Core\Runtime\NaninovelEmptySettingsGuard.cs`（新增） | 唯一窄 helper：`internal static bool TryHeal(string? exePath, string? localLowRoot=null, Action<string>? info=null, Action<string>? warn=null, DateTime? now=null)`；可选 root/回调/时钟供合成分支测试，生产默认 KnownFolder LocalLow + `Log.Info/Warn` |
| `src\GTBox.Core\Runtime\NativeEmbedSession.cs` | `StartAsync` 在接管检查后、启动进程前调用 `NaninovelEmptySettingsGuard.TryHeal(game.ExePath)`（覆盖正常嵌入直启与日区嵌入；第二处日区调用由 OwnLocaleSupport 兜底，幂等） |
| `src\GTBox.Core\Launching\OwnLocaleSupport.cs` | `LaunchProcess` 在权限/工作目录检查通过后、自研日区启动前调用同一 helper（覆盖外置日区/共用日区路径，含 MvMzInjector 调用但非 Naninovel 不会命中） |
| `src\GTBox.App\MainViewModel.cs` | `LaunchGame` 外置默认分支在 `File.Exists(SelectedGame.ExePath)` 后、`new ProcessStartInfo`/`Process.Start` 前调用同一 helper（仅加 1 行） |
| `src\GTBox.App\SelfTest.NaninovelSelfHeal.cs`（新增） | 10 条合成目录断言，覆盖备份/唯一名/幂等/非0/缺失/占用失败只warn/非Naninovel不碰/路径段非法 |
| `src\GTBox.App\SelfTest.cs` | Run 中注册 `TestNaninovelEmptySettingsGuard(root)` |
| `tools\compat-arrival\observe-arrival.ps1`、`run-host-arrival-debug.ps1`、构建/自测日志、轻量证据 | 调查/验证工具与证据（Debug 版观测脚本由现有 triage 脚本复制并仅将 `$hExe` 指向新 Debug） |

未改 `UnityAdapter.cs`、其它引擎路径、产品版本、Release/签名；未 commit/push；未联网。

## 2. Helper 行为与安全边界

1. **窄识别 Naninovel**：仅当 `<exe名>_Data` 下存在 `Managed\Elringus.Naninovel.Runtime.dll` 或 `StreamingAssets\NaninovelData` 目录才继续。实测 Arrival 数据目录无 `StreamingAssets`，但有 `Elringus.Naninovel.Runtime.dll`（1,280,000B）；因此没有硬套“必须 StreamingAssets”的不实前提，同时保留 StreamingAssets 标记分支以兼容其它 Naninovel 布局。普通 Unity/其它引擎没有该标记，直接 return false，不写任何文件。
2. **定位真实用户目录**：读取 `<exe名>_Data\app.info` 前两行 company/product（Arrival 为 `NTRMAN` / `ArrivaloftheGoddess`），拒绝空、`.`、`..`、含非法文件名字符的段，再组合 KnownFolder `FOLDERID_LocalAppDataLow`（`SHGetKnownFolderPath`）→ `company\product\NaninovelData\Saves\Settings.json`。不写死 Arrival 路径/名称。
3. **仅 length == 0**：`FileInfo.Exists && Length == 0` 才处理；非 0、不存在、目录、不可读均在移动前返回 false，不创建/不改写。
4. **可逆备份改名**：`File.Move(original, backup)`，备份放同目录，名称 `Settings.json.gtbox-empty-bak-<yyyyMMdd-HHmmss-fff>`；同名已存在则加 `-2`、`-3`…（实测同毫秒二次调用生成 `...-789-2`）。移动后校验备份存在且长度为 0，否则尝试移回原路径并 warn。**不删除备份、不清理旧备份、不碰 GlobalSave 或其它存档**。
5. **幂等**：第一次改名后原路径不存在，连续第二次调用返回 false 且不再产生备份；游戏重建非 0 后再次启动不再处理。
6. **失败不阻塞**：包括文件占用/权限/IO/路径异常全部 catch，调用 `Log.Warn("[Naninovel自愈] 跳过（不阻塞启动）...")` 并返回 false。调用方均不检查返回值、不改变启动流程。
7. **日志**：成功时 `Log.Info` 同时写原路径和完整备份路径，格式：
   `[Naninovel自愈] 检测到 0 字节设置：<原路径>；已可逆备份为：<备份路径>；游戏将重建 Settings.json（未删除 GlobalSave 或其它文件）。`
8. **已知限制（shortcut）**：只处理“文件恰为 0 字节”的 Naninovel Settings；非 0 但 JSON 损坏、内容截断、ACL 拒绝、目录损坏不自动修复；备份留在玩家 LocalLow 中不会自动清理，也不通过 UI 提示用户（仅 GTBox 日志可见）。若需要清理策略/UI 提示或更广的损坏检测，应另立范围评审。

## 3. 构建与自测

- 构建命令：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --nologo -v:m` → **0 错误**，50 个既有警告（详见 `tools\compat-arrival\build-debug-arrival-selfheal.log`）。
- 自测命令：`$env:GTBOX_DATA_DIR='...\library5\selftest-arrival-selfheal-20261222'; <Debug GTBox.exe> --selftest`（独立数据目录，不指向真实 H 数据）。报告：`...\selftest-arrival-selfheal-20261222\logs\selftest-20261222-225848.log`；仓库轻量副本 `tools\compat-arrival\selftest-debug-arrival-selfheal.log`。
- 结果：**通过 1501 / 1501，0 失败**。新增 10 条全部 PASS：
  1. 0 字节 Settings → 备份为预期唯一名 `Settings.json.gtbox-empty-bak-20261222-123456-789`、原路径消失、备份 0B、`GlobalSave.nson`/其它文件内容保留、日志含完整备份路径；
  2. 连续第二次调用幂等，不新增备份；
  3. 游戏重建非 0 Settings 后再次启动不处理、内容不变；
  4. Settings 缺失时不处理、不创建；
  5. 原始非 0 Settings 绝不改名（长度/内容不变、无备份）；
  6. 同时间戳备份已存在时自动 `-2`；
  7. 文件被独占占用导致 `File.Move` 抛 `IOException` 时只 warn、不抛出、原 0B 文件仍在、无备份；
  8. 无 Naninovel 标记的普通 Unity 目录即使同名 Settings 为 0B 也绝不碰（无 info/warn/备份）；
  9. 仅 `StreamingAssets\NaninovelData` 标记（无 Runtime DLL）也能识别并备份；
  10. `app.info` 为 `.. / ..` 路径段时直接跳过。

## 4. 真实 Debug 端到端（隔离 Arrival，独立 GTBox 数据）

- 观测脚本：`tools\compat-arrival\run-host-arrival-debug.ps1`（复制现有 triage 宿主脚本，仅把 `$hExe` 替换为新 Debug 路径；它打印的“验收 H 安装版”字样沿用旧模板，实际可执行见 `00-executable.json`/`result.json`）。
- Debug：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`；ProductVersion `1.87.36+9b0ce588...`（工作树修改，未升版本），SHA256 `669827DBE5C3FB0BBE0597580A83F0A990FBBBAC9ADED88C413AF66B1BF8E655`。
- 独立数据/证据：`library5\data\arrival-h18736-selfheal-debug`、`library5\home\arrival-h18736-selfheal-debug`、`library5\evidence\arrival-h18736-selfheal-debug`；真实 LocalLow 保留在活动路径以验证对玩家坏文件的直接自愈（事先已备份）。
- 操作：UIA 点击主窗「注入运行」→ `NativeEmbedSession.StartAsync`。时间线（2026-12-22）：
  - `23:03:15.939` UIA 点击成功；`23:03:16.467` GTBox 日志出现 `[Naninovel自愈] 检测到 0 字节设置：C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess\NaninovelData\Saves\Settings.json；已可逆备份为：...\Settings.json.gtbox-empty-bak-20261222-230316-467；...`。
  - `23:03:17.523` 游戏 `ArrivaloftheGoddess.exe` PID 13280 出现（`-screen-fullscreen 0 -screen-width 1264 -screen-height 711`）；UnityCrashHandler64 PID 26728。
  - 运行后持久化文件：`Settings.json` **1051B**（SHA256 `FBB30D3751E41F3BF3AFDA3C67F930FC0531C38F5ACDA6EB123BA728185569F3`，合法重建）；`Settings.json.gtbox-empty-bak-20261222-230316-467` **0B**（可逆备份）；`GlobalSave.nson` 2103B、SHA256 仍 `852E5728131FFD49F4FB36E8FF639270962B42A4829633CBAEC697054D531B8B`；`Player.log` 3199B，含 `Audio Refreshed`、`refresh audio done`，**无 `NullReferenceException`**。
- 各时点画面（子窗 `UnityWndClass title='ArrivaloftheGoddess' rect=328,195,1264,711 client=1264×711`）：

| 时点（日志阶段） | 子窗 luma/std/dark/色数 | 子窗 OCR(en)摘要 | 游戏 Responding/CPU/WS/线程 |
|---|---:|---|---|
| t10 | 7.16 / 3.17 / 0.9966 / 8 | 空（启动暗过渡） | True / 1.62s / 151.5MB / 93 |
| t16 | 0.19 / 3.53 / 0.9967 / 7 | 空（加载过渡） | True / 3.31s / 288.5MB / 98 |
| **t24** | **80.50 / 43.65 / 0.0029 / 646** | **`Arrival of the Goddess vl.OS Language: Build VI .05 Arrival Goddesg Press or Click anywhere to Start ... O2024-2025`**（整窗 OCR 亦含 Start 提示） | True / 3.94s / 313.2MB / 98 |
| t32 | 81.33 / 44.20 / 0.0035 / 649 | 含 `Press or Click anywhere to Start`（子窗 OCR；整窗 OCR 亦包含） | True / 4.55s / 294.8MB / 96 |
| t38 | 80.12 / 43.23 / 0.0030 / 628 | 标题页仍稳定（本帧 OCR 漏读 Start 片段，前序两张可见） | True / 4.94s / 294.7MB / 94 |

  - 注：`vl.OS`/`Goddesg`/`O2024` 为 OCR 原始误读，原文应为 v1.05/of the Goddess/©2024；完整原文见证据 OCR 文件与 timeline。GTBox 主窗 t24~t38 luma 约 105.7~106.1、610~662 色。
- 关闭：UIA 关闭主窗后 `gameGoneMs=921`、`hostGoneMs=921`、`mainForegroundMs=921`；`returnedToMain=true`、`foregroundAfterIsOwnPid=true`、`after.residualGameProcesses=[]`、`finally.killedGamePids=[]`；脚本最后仅清理本次 Debug GTBox PID 26436。真实端到端结果：**通过到可读标题页**（未点击 Start 进入主菜单/正文）。

## 5. 回归与真实数据还原

- **非 Naninovel 回归**：自测第 8 条合成普通 Unity 数据目录（无 Runtime DLL、无 StreamingAssets/NaninovelData）且人为放 0B Settings → helper 返回 false，未产生备份/日志；另实际检查 `library5\games` 中 `adelaideinn/immortal/ruralhome/phereon*` 等 Unity 副本无 `Elringus.Naninovel.Runtime.dll`（Arrival、Chona、RH2 等为 Naninovel 标记样本）。为不写其它游戏真实 LocalLow，本轮未单独启动另一个真实 Unity 样本，只做合成回归 + 真实副本静态标记核查。
- **备份**：`library5\evidence\arrival-selfheal-20261222\baseline-profile-backup\ArrivaloftheGoddess`、`baseline-profile-manifest.json`、`baseline-registry-ArrivaloftheGoddess.reg`（调查/测试前 23:03）。
- **测试后恢复**：删除测试产生的活动路径改动，从备份镜像还原；`restore-verification.txt` 逐文件比较结果：`Player-prev.log` 5456B（mtime 20:28:38.0526659，SHA256 `BDF4A877...8DA4134E2`）、`Player.log` 5456B（20:30:02.0864806，`560C86CC...57187FE`）、`GlobalSave.nson` 2103B（2024-08-15 10:40:03.8279826，`852E5728...D531B8B`）、`Settings.json` **0B**（2026-12-15 05:18:13.3827113，`E3B0C442...7852B855`）全部 **equal=True / FILES_ALL_IDENTICAL=True**。测试中生成的 1051B Settings、0B 备份、新 Player.log 仅保存在 `after-run-profile` 证据副本中，不在真实 LocalLow。
- 注册表：从基线 `.reg` 恢复后重新导出哈希一致（`REGISTRY_IDENTICAL=True`）；`REMAINING_ARRIVAL_PROCESSES=0`、`REMAINING_DEBUG_GTBOX=0`。
- 因此当前真实 LocalLow 仍是用户的原始坏状态（0 字节 Settings）；安装版 H 亦未改。lead 集成到 1.87.37 后可据此重跑至标题并再决定覆盖状态。

## 6. 证据索引

| 项目 | 位置 |
|---|---|
| 本报告 | `docs\evidence\arrival-naninovel-selfheal-2026-12-22.md` |
| 新 helper / 调用点 / 自测 | `src\GTBox.Core\Runtime\NaninovelEmptySettingsGuard.cs`、`NativeEmbedSession.cs`、`Launching\OwnLocaleSupport.cs`、`src\GTBox.App\MainViewModel.cs`、`SelfTest.NaninovelSelfHeal.cs`、`SelfTest.cs` |
| 构建日志 | `tools\compat-arrival\build-debug-arrival-selfheal.log` |
| 全量自测日志（1501/1501） | `tools\compat-arrival\selftest-debug-arrival-selfheal.log`；外部 `library5\selftest-arrival-selfheal-20261222\logs\selftest-20261222-225848.log` |
| 真实 Debug 端到端完整截图/结果 | `library5\evidence\arrival-h18736-selfheal-debug\`（`result.json` status=observed、`timeline.txt`、`03-t24/t32/t38*.png` 与 OCR、`gtbox-final.log`） |
| 仓库轻量端到端证据 | `tools\compat-arrival\evidence\selfheal-debug\`（`timeline.txt`、`gtbox-final.log`、`Player.log.after-heal`、`Settings.json.rebuilt`、`03-t*.en.ocr.txt`、`restore-verification.txt`） |
| 备份/还原与原始文件 | `library5\evidence\arrival-selfheal-20261222\baseline-profile-backup\`、`baseline-*manifest.json`、`baseline-registry-*.reg`、`restored-registry-*.reg`、`after-run-profile\`、`restore-verification.txt` |

**未验/风险**：未在 H1.87.37 安装版上复跑；未真机点外置默认/日区按钮（代码调用已接入）；未点 Start 进主菜单或验游戏内翻译/存档；仅修 0 字节 Naninovel Settings，不自动清旧备份/不修其它损坏；未单独启动其它真实 Unity 样本以保护其 LocalLow。
