# launcher → 子进程原生嵌入修复报告（2026-12-21）

任务：task-82。范围：只在 `src\GTBox.Core\Runtime\NativeEmbedSession.cs` 做保守健壮修复；新增 `tools\compat-launcher\` 回归工具与本报告。未修改 `NativeHostWindow`、版本号、Release、签名；未 commit/push；未读取或改写 H 真实数据；未联网。

## 1. 根因与修复结论

### 根因（与 triage 证据一致）

以 Kirikiri「被侵犯的勇者IV」为例：游戏 exe 其实是启动器壳。GTBox `Process.Start` 得到的 root（例：PID 6128 / triage 中 28836、26064）约 0.7s 后 `exit=0`，真正的游戏是它稍后产生的同目录子进程（同 exe 路径、命令行带 `-debugwin=no`，例：PID 23448 / triage 中 28884、21628、27060）。旧 `NativeEmbedSession` 只轮询 root：看到 root 退出就当成“单实例锁未释放”，等 3s 再启动一次，于是又产生第二轮 root+child；两轮 child 都没被接管，宿主空白，关闭宿主时也清理不到它们。

本次复跑还发现第二个实际阻塞点：该游戏子进程的主窗类 `TTVPWindowForm` 是**带 owner 的可见顶层窗口**（triage `direct\result.json` 中 `owner=0x1D0954`；本次运行宿主快照 `0x6808F8`）。旧 `PickGameWindow` 一律排除 `GW_OWNER != 0`，所以即使找到子进程也永远等不到“可见主窗”。只放宽 owner 仍会漏，最终修复对**启动器新产生的同根子进程**才允许 owner 放宽（仍要求可见顶层、非工具窗、面积 >10000 像素²）。

### 修复实现（`NativeEmbedSession.cs`，+724/-59）

1. **启动前快照**：`CaptureLaunchSnapshot` 通过 Toolhelp32 枚举可见进程，记录 `PID → 创建时间(FILETIME UTC)`（用 `OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)+QueryFullProcessImageNameW+GetProcessTimes` 读完整路径/创建时间/父 PID）。快照里的既有进程永远不算本次候选。
2. **启动器归属账本** `LaunchState.Owned`：root 启动后登记 `PID+创建时间`；root 存活期间只登记本次新出现的同根进程，不抢先接管。root 退出（exit=0 或非 0 一样处理）后进入 **10 秒宽限**（每 350–400ms 扫一次）。候选必须同时满足：不在启动前快照（同 PID 只有创建时间不同才算 PID 复用后的新进程）、不在上一轮退役名单、完整路径在同一游戏根目录（含子目录，不区分大小写）、创建时间不早于本次 root 启动前 2 秒余量。
3. **强/弱归属与接管**：
   - 强归属：候选是 root 的后代（沿父 PID 链向上；root 已退出也不影响直接 `ParentPid==rootPid`），或与 root 是同一个完整 exe 路径。
   - 弱归属：既非后代也不同 exe，但确实是本次新出现、同根、可读路径的进程；只有**没有任何强归属候选且它已有可见窗口**时才接管。
   - 有可见窗的强候选优先，其次无窗但存活的强候选（锁定并继续等窗口到整体 deadline），再退到弱归属。接管时创建新的 `Process` 对象并再次核对 PID 创建时间防复用；`session.Process`、`GameHwnd` 均指向真实子进程/窗口，`TookOverLauncherChild=true`、`LauncherPid=原启动器PID`、`RetriedLaunch` 记录是否重试。
4. **单次重试门禁**：只有 root `exit=0`、**整个宽限内确认没有任何存活候选**、并清理本次已产生的候选后才等 3s 重试一次（`RetriedLaunch=true`，新快照、旧账本退役）。`exit≠0` 且无候选不重试，报告真实退出码。重试后仍失败有明确错误并清理本次全部进程。
5. **清理安全**：
   - `Stop(killGame=true)`：先按原逻辑向会话目标窗口发 `WM_CLOSE` 等 2.5s，不退出再 `Kill(entireProcessTree:true)`；随后 `CleanupOwnedRemaining` 结束账本里剩余的启动器/辅助进程/未出窗候选。root 正常响应 `WM_CLOSE` 自行退出时也不会漏掉辅助子进程：清理前 `TrackOwnedDescendants` 再用“当前进程父链能追到账本内 PID 且创建时间匹配”补齐后代登记。
   - `Dispose`、`StartAsync` catch（失败/超时/取消）同样清理 `state.Owned`；`CleanupOwnedForFailure` 先结束当前目标树，再清剩余账本。
   - 逐个进程只按 `PID+创建时间` 精确结束，不按进程名/目录批量杀；启动前已有同根进程不会进账本；`AdoptedExisting` 即使 `Stop(true)`/`Dispose()` 也绝不结束。
   - `WatchGameProcess(session.Process)` 现监听被接管的子进程；子进程退出会触发 `Exited`，宿主可自动关闭返回主窗。
6. **日区启动**：`RunInJapanese` 的自研注入回执路径不接管 launcher 子进程（子进程不继承回执/ACP 校验保证），保留原 exit=0 时完整重做注入+回执校验行为。

## 2. 最终真实 GUI 复跑（自建隔离 Debug）

构建：把当前工作副本复制到隔离源码快照 `tools\compat-launcher\build\src-snapshot\`（不写共用 `src\...\bin/obj`），在快照内 `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug`。最终源码快照与仓库 `NativeEmbedSession.cs` SHA-256 同为 `DE70B6B4C4F0EC08CAEEF41CDB865BBBFA5F9437D0260C5218D1E323B37293DC`。

隔离 Debug 输出：`tools\compat-launcher\build\src-snapshot\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\`

| 文件 | 大小 | SHA-256 |
|---|---|---|
| GTBox.exe | 195072 | D5AAA3F78233DCC002BC96ACED961CA382783D0F7DFC015952AEB65AF51AA78A |
| GTBox.dll | 2288640 | 1DC0369D80492C991878BB1583A928DAC9E872F934EE1641BE442FE050E90FFF |
| GTBox.Core.dll | 1925632 | 1C5EA98688F424ABD7D915E5570E0DB0A83B4EF07BFEDF176EBAE31B5AE9D5DC |

运行方式：`tools\compat-launcher\run-real.ps1`。游戏来自外部隔离副本 `E:\Downloads\DeepSeek\gtbox-compat-20261221\launcher-embed-fix\runtime\games\<key>`；每次新建独立 `GTBOX_DATA_DIR`、APPDATA/LOCALAPPDATA/TEMP/USERPROFILE；不写 triage 目录或 H 原数据。真实 Win32 鼠标键盘不改写，点击用 UI Automation `InvokePattern` 对「注入运行」/「关闭」按钮。

### 2.1 kiri-hero4「被侵犯的勇者IV」— **PASS**

证据目录：`tools\compat-launcher\evidence\real\kiri-hero4-host1\`（`result.json`、`timeline.txt`、`03-host.png`、`03-host.ocr.txt`、`03-host.uia.json`、`03-running-snapshot.json`、`04-before-close.processes.json`、`gtbox-full.log`、`05-after-close.png`）。

- 09:21:18.654 UIA 点击「注入运行」=True；宿主 `GTBox · [汉化] 被侵犯的勇者IV…` t+1.12s 出现（hwnd 0x3F0B58）。
- 实际游戏进程仅 **1 个**：PID 23448，`cmd="…\犯され勇者Ⅳ～another story～.exe" -debugwin=no`，其 CIM `ParentProcessId=6128`；GTBox 日志记录启动器 PID 6128 `exit=0`。运行期间没有第二个子进程 PID。
- GTBox 日志（节选）：
  - `[09:21:19] INFO [启动器追踪] 发现本次新出现的同根进程 PID=23448 parent=6128 路径=…\kiri-hero4\犯され勇者Ⅳ～ANOTHER STORY～.exe → 计入本次启动归属（用于接管/清理）`
  - `[09:21:20] INFO [启动器追踪] 启动器 PID=6128 已退出（exit=0）：先查本次新出现且位于同根目录的子进程，不当作单实例失败立即重试`
  - `[09:21:20] INFO [启动器追踪] 已锁定启动器子进程 PID=23448（parent=6128，同根且为本次启动器产生），尚未出现可见主窗口，继续等窗口到超时…`
  - `[09:21:21] INFO 检测到启动器子进程 PID=23448（parent=6128，路径=…）已有可见窗口 HWND=0x6808F8；启动器 PID=6128 已退出（exit=0）→ 接管为会话真正的游戏进程`
  - 无「重试启动已发出」/「宽限内没有发现」/「等 3 秒重试一次」日志；`RetriedLaunch=false`。
- 嵌入证据：`03-running-snapshot.json` 的 `hostChildren` 包含宿主 `Static` 子窗 `0x240BAE`，其下是游戏真实顶层主窗 `TTVPWindowForm`（hwnd `0x6808F8`、pid 23448、title `被侵犯的勇者Ⅳ～ANOTHER STORY～ 黑猫汉化`、rect `[412,140,1096,822]`）及其子 `TScrollBox`。宿主 UIA 文本 = `GT | [汉化] 被侵犯的勇者IV… | 已嵌入（父窗口 0x240BAE）`（不再是等待提示页）。宿主截图 `meanLuma=98.2, std=93.78, darkRatio=0.2591, colors=2978`；旧缺陷空白宿主截图为 `meanLuma=234.14, std=30.91, colors=82`。截图 OCR 含 `…OSTART …LOAD …OPT …GAME END •EXTRA`，即 Kirikiri 标题菜单已实际渲染。详见 `03-host.png` / `03-host.ocr.txt`。
- 关闭验证（真实 UIA 点宿主「关闭」= host1 运行）：`gameGoneMs=2606`、`hostGoneMs=2777`、`mainForegroundMs=2777`；`aliveGamePidsAfter=[]`、`hostStillAlive=false`、`mainAfter.visible=true/isForeground=true`、前台窗口为 `GTBox — 游戏翻译工作台`（主窗 pid 25744），主窗按钮 18。root 6128 + child 23448 均无残留；`leftPidsByFinally=[]`（finally 无需兜底杀）。

**中间踩坑留档（非最终结果）**：`evidence\real\kiri-hero4-hostreal\` 是用“仍排除 owner 的严格 PickGameWindow”跑出的中间失败：子进程 PID 19124 已被锁定/归属，但窗口始终选不到，宿主 8s 后仍为空白提示页；说明只加子进程跟踪还不够，最终通过“候选窗口允许带 owner 的可见顶层主窗”修复。该中间目录可作回归证据保留。

### 2.2 正常引擎回归（真实 GUI）

| 样本 / 运行 | 结论 | 进程/窗口证据 | 关闭后 |
|---|---|---|---|
| `vxace-sayoko` / `real1`，关游戏 | **PASS** | root PID 17676（parent 17628=GTBox）自出窗；宿主内 `RGSS Player` 子窗 pid 17676 title `Sayoko ~ The Summer we Wished Upon the Stars ~`，rect `[422,140,1075,822]`；宿主 UIA 文本 `GT｜sayoko｜已嵌入（父窗口 0xA60BAC）`；日志无启动器接管/重试 | WM_CLOSE 游戏：`gameGoneMs=69`、`hostGoneMs=258`、`mainForegroundMs=258`；`aliveGamePidsAfter=[]`、`hostStillAlive=false`、主窗回前台按钮 18 |
| `vxace-lonarpg` / `real2`，关游戏 | **PASS** | root PID 21764（parent 28840=GTBox）自出窗；宿主内 `RGSS Player` 子窗 pid 29580 title `B.0.10.4.1`，OCR 有 `LonaRPG`；日志无启动器接管/重试（最后一次干净计时运行） | `gameGoneMs=283`、`hostGoneMs=332`、`mainForegroundMs=332`；`aliveGamePidsAfter=[]`、`hostStillAlive=false`、主窗回前台按钮 18 |
| `mv-nursery` / `real1`，关游戏 | **PASS（整体回归，非 NativeEmbedSession 路径）** | 该样本实际走 `本地静态服务` + WebView2，宿主内子窗为 `msedgewebview2` `/ Intermediate D3D Window`，不是原生 SetParent 路径；OCR 有 `A Nursery Tale Story` 与「新游戏/继续游戏/回想」菜单，截图 meanLuma=65.75/colors=702 | 脚本因无原生游戏子窗改点宿主「关闭」：hostGoneMs=408，mainForegroundMs=215，最终 aliveGamePids=[]/hostStillAlive=false/回主窗；仅说明 MV 静态服务路径未受本次改动影响 |

正常引擎证据目录：`evidence\real\vxace-sayoko-real1\`、`evidence\real\vxace-lonarpg-real2\`、`evidence\real\mv-nursery-real1\`（各含 result.json/timeline/OCR/截图/日志）。`vxace-lonarpg-real1` 为计时脚本修正前留档，结论同为 PASS（仅 `hostGoneMs` 因采样双读提前 break 记成 -1；`hostStillAlive=false`、主窗回前台为真），以 `real2` 为准。

## 3. 进程级回归（自建 FakeLauncher，最终构建）

命令：`LauncherEmbedTests.exe --fake=…\FakeLauncher.exe --root=…\runtime\unit --evidence=…\evidence`；证据 `tools\compat-launcher\evidence\unit-summary.txt` 与 `evidence\unit\<test>.fake.log/.gtbox.log`。最终 **45 / 45 通过**（10 组，51.2s）：

| 用例 | 验证点 |
|---|---|
| launcher-same-exe-embed-close | root 退出、同 exe 子进程 0.8s 后出窗被接管；`LauncherPid=root`、`Process=child`、HWND 属于 child；root 只调用 1 次、恰 1 个子进程；`Embed` SetParent 成功；向游戏窗口 WM_CLOSE 触发被接管子进程 `Exited` 事件（宿主 WatchGameProcess 可自动关）；无残留 |
| launcher-subdir-child-stop-tree | 子进程位于同根 `lib\win\FakeLauncher.exe`（不同 exe 路径），靠 root 后代强归属接管；`Stop(true)` 199ms 清空进程树 |
| launcher-child-appears-after-root-exit | root 退出后经无窗 spawner 等约 1.7s 才拉起真正子进程；root=1、spawner=1、child=1，wall 2.77s；session.Process/HWND 指向后出现 child；Stop 清空三者 |
| normal-engine-root-keeps-own-window | root 自出窗 + 同根 helper 子进程；不接管（TookOver=false、LauncherPid=0），Process 仍是 root；Stop(true) 对正常关闭的 root 也清掉 helper（验证 Stop 补扫后代） |
| alive-child-without-window-times-out-and-cleans | 子进程存活但无窗：整体 timeout=6s 时抛 `TimeoutException: 启动器子进程已运行（PID=…）…`；root=1/child=1 不重试；超时后 child 被清理 |
| exit0-no-child-single-retry | 无任何候选时 root 恰好启动 2 次（一次原始+一次重试）；错误含 exit=0/宽限内未发现；无残留 |
| exit7-no-child-no-retry | exit=7 无候选只启动 1 次、报 exit=7；无残留 |
| preexisting-same-root-bystander-untouched | 启动前同根 `bystander\FakeLauncher.exe` 存活；接管新 child 并 Stop 后仅原有 bystander 仍在（不误杀） |
| adopted-existing-never-killed | 已运行的同 exe 游戏走 `AdoptedExisting=true`；`Stop(true)`/`Dispose` 后既有进程仍存活，未额外启动 root |
| cancel-while-waiting-child-window-cleans | 等待子进程出窗期间取消 → `TaskCanceledException`；本次 root+child 均清理、未重试 |

## 4. 自测与构建说明

- **selftest：最终通过 1401 / 1401（exit=0）**，`tools\compat-launcher\evidence\selftest.log` 为最终日志（`结果：通过 1401 / 1401 ✔ 全部通过`）。在隔离快照 Debug 输出上运行 `GTBox.exe --selftest`，使用独立 `runtime\selftest-data3`。
- 过程说明：首轮快照未带 `dist\setup_pkg\GTBox.iss`，`SelfTest.Bugfix1691` 走“找不到 iss，跳过”分支，得到 1400/1400 全过；补入该 iss 后，新数据目录重跑通过 1401/1401。中途一次重跑在旧数据目录遇 `glossary.json` 被其它进程占用的瞬时 `IOException`（381/382），换全新数据目录通过；与 NativeEmbedSession 改动无关，如实留档。
- 构建未使用共用 `src\...\bin/obj`；本报告的文件均在 task-82 写作用域：`NativeEmbedSession.cs`、`tools/compat-launcher\`、本报告。`tools/compat-launcher\build\src-snapshot` 是包含并行工作副本当时状态的构建快照，不是交付源码；共用源码仅 `NativeEmbedSession.cs` 被本子任务修改。

## 5. 保守边界与未验/残余风险（交集成时决策）

1. **未改 NativeHostWindow**：若用户在 `StartAsync` 尚未返回（仍在等子进程出窗）时直接关闭宿主窗口，`NativeHostWindow` 没有把取消令牌传给 `StartAsync`，`_session` 还是 null，因此不会立刻清理；要在整体 deadline（宿主传 120s）到期/出窗后才走成功或失败清理。本次 kiri 正常路径约 2s 已返回 session 并嵌入，关闭宿主/关游戏路径均实测无残留；`StartAsync(cancelToken)` 的取消清理已由 unit cancel 用例验证。若要加强“等窗期间关宿主立即撤销”，需要 NativeHostWindow 加一个小 CTS（`OnClosing` 时 Cancel 并等待等待任务），超出本次只改 NativeEmbedSession 的授权，未改。
2. **弱归属误接管/误清风险**：启动器 root 存活/宽限期极短窗口内，若用户恰好手动启动了同根目录新进程，且它带可见窗口、又没有更强的后代候选，会按“本次新出现同根”被弱归属接管；失败清理时也会把它计入本次同根新进程。保持启动前 PID+创建时间快照、创建时间下限、优先强归属、只接受可读完整路径且同根；不按名字或目录批量杀，启动前已有进程（bystander 用例）与 `AdoptedExisting` 已实测不误杀。跨目录子进程（父链断且不在同根）保守不接管、不清理。
3. **隐藏启动器不退出**：只处理 root 退出后的交接；若某个启动器长期驻留无窗、由子进程单独出窗，不会抢先接管（root 存活期间只登记归属），会保持原 90/120s 等主窗行为。HeroPartyMustFall 同型 launcher→`lib\windows-i686\HeroPartyMustFall.exe` 子进程已通过子目录用例建模；其自身子进程长期无窗问题不在本次修复范围，未做真实 HeroParty GUI 验证。
4. **自研日区启动**不接管子进程（保留回执/ACP 证明边界）；其原单次重试语义保留但本次未做真实日区 GUI 复跑。
5. **未重新验证 H 安装版/Release/签名包**：按约束只构建/运行隔离源码快照 Debug；原 H 1.87.21 未写入。主代理集成 1.87.22 后建议再用同样 `run-real.ps1` 指向新安装版/产物跑 kiri-hero4 host 关闭 + sayoko/lonarpg 关游戏两条烟测。

## 6. 复现入口

- 工具说明：`tools\compat-launcher\README.md`
- 真实 kiri 成功证据：`tools\compat-launcher\evidence\real\kiri-hero4-host1\result.json`（`verdict=PASS`）
- 进程级测试汇总：`tools\compat-launcher\evidence\unit-summary.txt`（45/45）
- selftest：`tools\compat-launcher\evidence\selftest.log`（1401/1401）
- 本轮关键运行日志：`tools\compat-launcher\evidence\real-kiri-host-fixed1.console.txt`、`real-sayoko-game1.console.txt`、`real-lonarpg-game2.console.txt`、`real-mv-nursery-game1.console.txt`
