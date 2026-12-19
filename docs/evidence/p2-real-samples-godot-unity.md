# P2-A 真实样本回归：Godot 连续 Prepare + Unity XUnity 端口写回（2026-12-19）

> 范围：1.85.34 + P1 工作副本（未提交改动）的 Core 真实样本验证。
> 约束遵守：**未修改任何生产代码、未 build App、未提交/推送/发布、未碰 `H:`**。只使用现有 Debug 版 `GTBox.exe`（仅 `--cli xunity --install`）与仅引用 `GTBox.Core` 的临时 harness（`tools\p2-real-godot-unity-`，构建 Core + harness，0 警告 0 错误）。
> 真实样本先整目录复制到仓库外隔离目录：`E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-samples\godot\Going Flat`、`...\p2-samples\unity\A Small Village_v0.7`；原样本只读，未在其目录生成任何文件（已核对：原 `Going Flat` 无 `gtbox_overlay.pck`、原 exe SHA-256 不变；原 `A Small Village_v0.7` 无 `BepInEx`）。
> 证据根目录：`E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-real-samples\`（其下 `game-mv` 属其他子任务，不在本报告范围）。

## 1. 结论摘要

| 验证项 | 结果 | 证据级别 |
|---|---|---|
| Godot 真实内嵌 PCK（Going Flat）三轮连续 `RuntimeTranslationPrep.Prepare` 全部成功，`ExtraArgs` 均带 `--main-pack` | **通过** | 真实样本 + 真实 Core 调用；日志在 `p2-real-samples\godot\logs\godot-run.txt` |
| 第二次/第三次 `FindPack` 仍选 `GoingFlat.exe`（内嵌源包），不选 `gtbox_overlay.pck` | **通过**（第 1/2/3 轮均核查） | 真实文件系统；`IsGeneratedOverlayPath=False`、`sameAsExe=True` |
| 覆盖包确实是整包 PCK 且 i18n 6 条译文写入（`ValuesChanged=6`），三轮后大小/哈希一致，原 exe 未变 | **通过** | 真实覆盖包由 `GodotPck.Read` 回读并校验 6 条值；`GodotOverlay.Build` 真实返回“改了 6 处文本” |
| 真实 `GoingFlat.exe --main-pack <overlay>` 三次启动存活到 18 秒（本次会话自己 `taskkill` 结束），第 2/3 轮捕获到 Godot 4.4.1 `--verbose` 输出与隔离 APPDATA 的 `godot.log` | **部分通过** | 真实进程/真实日志；**未取得可核验的渲染画面中文 OCR/截图**（见 1.4） |
| Unity 真实样本（A Small Village v0.7）`PrepareUnity` 读取配置端口、真实占用时退回随机端口、把 `[Google] ServiceUrl` + `[Custom] Url` 写回实际端口并 `BackendVerified=True` | **通过** | 真实 Unity 样本 + 真实文件写回；但命中来自 Prepare 的自检 Probe（进程内真实 HTTP），不是游戏发起的请求 |
| 真实 Unity（BepInEx 5.4.23.2 + XUnity 5.6.1）游戏向写回的新端口发起请求并命中译文 | **未验证（阻塞）** | 游戏真实运行 42 秒、XUnity 加载成功，但后端 `Hits` 仍为 1（仅 Prepare 自检）、`Misses=0`，未观察到游戏请求 |
| 真实游戏画面中文 / OCR | **未验证** | 本轮不声称任何真实画面通过 |

## 2. 环境与 harness

- 样本副本：
  - Godot：`E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-samples\godot\Going Flat\GoingFlat.exe`（682,295,936 字节；SHA-256 `094FA141EC949DAC9D7BAC904C075F15BB0057923E60C5ABBBEB9DA46592B8A2`，与 `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe` 一致）。
  - Unity：`...\p2-samples\unity\A Small Village_v0.7\`（原样本 255.4MB / 186 文件，整目录复制）。
- harness：`tools\p2-real-godot-unity-\P2RealSamples.Tests.csproj` + `Program.cs`（只 `ProjectReference` GTBox.Core，不引用 App）。模式：`probe-godot` / `godot <exe> <dataDir> <appData> <outDir>` / `unity <gameRoot> <dataDir> <outDir> <project|auto> <launchSeconds>`。另 `capture-window.ps1` 为只抓自己 PID 顶层窗口的诊断尝试，未取得有效产物（见 1.4）。
- 构建日志：`p2-real-samples\harness-build.log`（0 警告 0 错误）。命令行：

```powershell
dotnet build E:\Downloads\DeepSeek\GTBox\tools\p2-real-godot-unity-\P2RealSamples.Tests.csproj -v q --nologo
dotnet <...>\P2RealSamples.Tests.dll godot "<隔离副本>\GoingFlat.exe" "<证据>\godot\data" "<证据>\godot\appdata" "<证据>\godot\logs"
```

## 3. Godot（Going Flat，真实内嵌 PCK，隔离副本）

### 3.1 真实样本探测（`probe-godot`，证据 `godot-probe.txt`）

- `SupportsPathOverrides=True`；`FindPack` → `GoingFlat.exe`，`IsEmbedded=True`，`FormatVersion=2`（PCK v2），`GodotVersion=4.4.1`，`PackFlags=2`，`Entries=11663`。
- 目录里 10 份 `i18n/*.json`，`i18n/en.json` 1,337,652 字节、21,388 个键值。
- 关键可见原串均真实存在于 `i18n/en.json`：`148ff617e8fc = Going Flat is an adult story with explicit content.`、`ef067d2bdf75 = Are you 18 or older?`、`8d4c362af826 = Yes, I am 18 or older`、`3d99201816c0 = Before we start`、`b5a70d07e372 = GOING FLAT`、`602b26d9ea14 = New game`。

### 3.2 真实 Extract → 6 条手填【GT测】译文

`GodotAdapter.Extract` 对副本真实执行：`files=143 segments=23451 warnings=2 in 8.9s`，其中 `i18n/en.json segments=21357`（与旧文档条目数一致）。从 `i18n/en.json` 真实条目中选 6 条加译文（`File="i18n/en.json"`，原文为真实键值，中文为本次手填的【GT测】标记，不冒充机器翻译）：

| Locator | 原文（真实） | 填写的译文 |
|---|---|---|
| `148ff617e8fc` | Going Flat is an adult story with explicit content. | 【GT测】这是一部成人向作品，包含露骨内容。 |
| `ef067d2bdf75` | Are you 18 or older? | 【GT测】你已满18岁吗？ |
| `8d4c362af826` | Yes, I am 18 or older | 【GT测】是，我已满18岁 |
| `3d99201816c0` | Before we start | 【GT测】开始之前 |
| `b5a70d07e372` | GOING FLAT | 【GT测】一路平胸 |
| `602b26d9ea14` | New game | 【GT测】新游戏 |

`Build#0 direct`（Prepare 内部同一路径，额外直接调一次以拿到 `ValuesChanged` 文案）：`ok=True in 30.1s`，`i18n/en.json：就地替换 6 条译文`，消息 `已生成 gtbox_overlay.pck（557.6 MB，改了 6 处文本；启动时加 --main-pack 使用…）`。覆盖包 584,670,032 字节，SHA-256 `0B89663A33CF13B0C614F58D7953940643BA34E704DED1AA71F487D9775B0744`。

### 3.3 连续三轮 `RuntimeTranslationPrep.Prepare`（新逻辑，真实样本）

证据：`p2-real-samples\godot\logs\godot-run.txt`、`godot\console.txt`。

| 轮次 | `Prepare` 结果 | 耗时 | `FindPack` 源 | overlay 大小 / SHA-256 |
|---|---|---|---:|---|---|
| 1 | `Failure=None`, `NeedsFileWriteback=False`, `ExtraArgs=--main-pack "…\Going Flat\gtbox_overlay.pck"`, Summary `Godot：已生成覆盖包（原文件不动），启动时带 --main-pack` | 43.8s | `GoingFlat.exe`（`IsGeneratedOverlayPath=False`, `sameAsExe=True`） | 584,670,032 / `0B8966…B0744` |
| 2 | 同上（成功，带 `--main-pack`） | 41.5s | 同上 `GoingFlat.exe` | 584,670,032 / `0B8966…B0744` |
| 3 | 同上（成功，带 `--main-pack`） | 43.1s | 同上 `GoingFlat.exe` | 584,670,032 / `0B8966…B0744` |

- 第 1 轮后目录已存在 `gtbox_overlay.pck`（旧代码的诱因）；第 2、3 轮 `FindPack` 仍返回 exe 内嵌源包，未把覆盖包或备份当源。
- 每轮都用 `ContainsBytes` 检查覆盖包：6 个 UTF-8 译文标记全部存在；同时确认原 exe 在启动前**不含**该标记；每轮结束原 exe SHA-256 仍等于初始值（`unchanged=True`）。
- 每轮用 `GodotPck.Read(overlay)` 直接读回覆盖包内 `i18n/en.json`，6 个 locator 的值与期望译文逐条一致（日志中 `overlay i18n[...] = … expected=…`）。
- 这证明“选择源包 → 构建 → 写回 → 再 Prepare”在真实 650MB 内嵌 PCK 上不再自我覆盖失败；不是合成夹具。

### 3.4 真实启动（三次）与未验证部分

- 每轮 `Prepare` 后真实启动：`GoingFlat.exe --windowed --resolution 1024x576 --main-pack "<隔离副本>\gtbox_overlay.pck" --verbose`，工作目录=隔离副本，`APPDATA` 指向隔离 `p2-real-samples\godot\appdata`（防止写用户真实目录）。等待 18 秒；若仍存活则 `taskkill /PID <本次PID> /T /F` 只结束本次进程树。
- 结果：3 轮启动进程在 18 秒时均存活（`aliveAt18=True`），随后由 harness 结束（helper 状态 `exitCode=1` 为强杀结果，不是游戏自然退出）；无残留 `GoingFlat` 进程。
- 第 2/3 轮 stdout 捕获到真实 Godot 输出（7,551 字节；`Godot Engine v4.4.1.stable.official.49a5bc7b6`、OpenGL/NVIDIA、`Loading resource: res://ui_alt/…`），隔离 APPDATA 写出 `Godot\app_userdata\Going Flat\logs\godot.log` 与带时间戳日志；已复制到 `p2-real-samples\godot\logs\round2-godot-godot.log`、`round3-godot-godot*.log`。第 1 轮未捕获到 stdout/日志文件（进程存活但首轮较慢，无更多可写）；不据此声称首轮已加载画面。
- **未验证**：`--verbose` stdout 中没有打印出 “main pack”/包路径行，因此“进程启动了覆盖包”的直接运行时证据未拿到；也没有可核验的真实窗口截图/OCR（曾尝试整屏截图但画面是无关桌面窗口，截图已删除且不作证据；定向 `PrintWindow` 未在时限内取得有效图）。因此只能确认：真实进程启动并加载 Godot 资源到 `res://ui_alt/…` 阶段，覆盖包内容正确、参数正确；**不能据此宣称“真实画面出现【GT测】中文”**。
- 另：本次没有走 GTBox App 的桌面“运行宿主/嵌入”UI 路径，只走 Core `RuntimeTranslationPrep.Prepare` + 直接启动 exe；App 层宿主集成未测。

## 4. Unity（A Small Village v0.7，隔离副本）

### 4.1 样本可用性与隔离安装

- 隔离副本初始**无** `BepInEx`、`winhttp.dll`、`doorstop_config.ini`（与原样本一致）。用现有 Debug `GTBox.exe` 在隔离副本上执行 CLI 安装（未 build App，未改真实样本）：

```powershell
$env:GTBOX_DATA_DIR='...\p2-real-samples\unity\gtbox-data'
GTBox.exe --cli xunity --install --game "...\p2-samples\unity\A Small Village_v0.7" --port 8791
```

- 安装退出码 0（`p2-real-samples\unity\xunity-install.log`；PowerShell 捕获的 CLI 中文输出有 GBK 乱码，结论以落盘文件为准）：下载/安装 BepInEx 5.4.23.2（622 KB）与 XUnity.AutoTranslator 5.6.1（740 KB），字体 Microsoft YaHei，新建 `BepInEx\config\AutoTranslatorConfig.ini`。
- 安装后事实：`BepInEx\plugins` 下 6 个 XUnity 相关 dll；`winhttp.dll`/`doorstop_config.ini`/`BepInEx\core\BepInEx.dll` 存在；配置为 `Endpoint=GoogleTranslateCompat`、`Language=zh`、`FromLanguage=en`、`[Google] ServiceUrl=http://127.0.0.1:8791/`、`[Custom] Url=http://127.0.0.1:8791/`、`OverrideFont=Microsoft YaHei`。

### 4.2 新 Prepare 端口写回（真实样本、真实文件）

- harness 用 13 条候选英文菜单原文→手填【GT测】中文（`New Game`、`Settings`、`Exit` 等）作为项目；它们是本次手填的候选，不是从本样本真实提取（未做真实 `extract/translate` 项目）。`PrepareUnity` 把 13 条导出到 `BepInEx\Translation\zh\Text\GTBox.txt`。
- 为证明“写回的是实际端口而非原值”，harness 在调用 Prepare 前用 `TcpListener` 占住配置端口 8791（只监听不 accept/不响应）；Prepare 先探测 8791 失败，随后绑定随机端口 **61125**，并把配置写回。
- `p2-real-samples\unity\unity-run.txt` 关键行：
  - `configured port before=8791`
  - `Prepare: Summary=Unity：已导出 13 条到 GTBox.txt（zh）；后端已起 http://127.0.0.1:61125/… ServiceUrl 已写回并校验；实时查询命中；…`
  - `BackendUrl=http://127.0.0.1:61125/ BackendVerified=True ServiceUrlWritten=True Server=http://127.0.0.1:61125/`
  - `config port after=61125`；配置回读：`[Google] ServiceUrl=http://127.0.0.1:61125/`、`[Custom] Url=http://127.0.0.1:61125/`；其它行/节保持（安装时写入的配置）。
  - `before launch: Hits=1 Misses=0 LastHit=New Game`（这 1 次命中是 Prepare 内部对 61125 的自检 HTTP Probe，真实 TCP/HTTP 但由 GTBox 自己发出）。
- 结论：**P1 的 XUnityBackendServer 配置端口写回逻辑在真实 Unity 样本目录与真实配置上有效**；退回随机端口、写回两键、回读校验、释放占位后后端仍监听，均得到日志/文件证据。

### 4.3 真实 Unity 进程启动与“游戏命中”结果

- 释放 8791 占位后，harness 启动真实 `A Small Village.exe`（工作目录=隔离副本），轮询后端 `Hits/Misses` 共 42 秒；进程 42 秒时仍存活，由 harness 结束（`aliveAfter42s=True exitCode=killed`）。
- `BepInEx\LogOutput.log`（20 行，已复制 `unity\logs\bepinex-BepInEx_LogOutput.log`）确认加载成功：`Loading [XUnity Auto Translator 5.6.1]`、`Version of TextMesh Pro: 1.4.0.`、`The default backend for google translate was overwritten.`、`Loaded XUnity.AutoTranslator into Unity [2019.1.0f2] game.`、`Loading [XUnity Resource Redirector 2.1.0]`；无 ERROR/异常行。
- 但游戏运行期间后端计数：`before launch Hits=1 Misses=0` → `after launch Hits=1 Misses=0 LastHit=New Game`。**没有任何来自游戏进程的请求命中或未命中**（若有请求至少 Misses 会递增）。`A Small Village.exe` stdout/stderr 均为 0 字节。
- 因此：**真实 XUnity → GTBox 内嵌后端（新端口）的实时命中未验证**。不能把 Prepare 自检的 Hit=1 写成“游戏内命中”。这是本轮 Unity 的关键残余，不属于合成回归结果（本轮没有合成 HTTP 服务器）。
- 可复现阻塞/不确定点：XUnity 日志仅 20 行，没有翻译请求日志，也无连接失败错误；42 秒内游戏进程可能尚未进入有可翻译 UGUI 文本的场景（或该版本 XUnity 需更久/需要画面操作触发），也可能是 XUnity 未使用改写后的 `GoogleTranslateCompat` 端点。现有证据不足以区分；下一步需延长运行（例如 2–3 分钟）并观察 `BepInEx\LogOutput.log` 中 `AutoTranslator` 的下载/请求行、`_AutoGeneratedTranslations.txt` 变化与后端计数，或在真实界面里进入菜单/点击。未做任何真实 Unity 画面 OCR。

## 5. 证据文件索引（均在 `E:\Downloads\DeepSeek\gtbox-audit-20261218\p2-real-samples\`）

- `harness-build.log`：harness 构建 0 警告 0 错误。
- Godot：
  - `godot-probe.txt`：真实样本 PCK 结构/i18n 探测。
  - `godot\logs\godot-run.txt`、`godot\console.txt`：Extract、Build#0、三轮 Prepare/FindPack/overlay 回读/启动状态完整日志。
  - `godot\logs\round{1,2,3}-status.txt`、`round{1,2,3}-stdout.txt`、`round{1,2,3}-stderr.txt`、`round2/3-godot-godot*.log`：真实进程状态与第 2/3 轮 Godot 输出/隔离日志。
  - `godot\appdata\Godot\app_userdata\Going Flat\logs\`：隔离 APPDATA 中由真实游戏写出的日志。
  - `p2-samples\godot\Going Flat\gtbox_overlay.pck`：最后一轮真实覆盖包；`godot\data\logs\gtbox-20261219.log`。
  - 未保留整屏桌面截图（无关窗口，已删除）；无有效游戏窗口定向截图/OCR，本文不声称画面通过。
- Unity：
  - `unity\xunity-install.log`：Debug GTBox CLI 在隔离副本安装 BepInEx+XUnity 的原始输出（编码有损）。
  - `unity\unity-run.txt`：真实 Prepare 端口写回、阻塞实验、启动 42s 与后端计数完整输出。
  - `unity\logs\bepinex-BepInEx_LogOutput.log` 及 `bepinex-BepInEx_Translation_zh_Text_*`：真实运行后的 BepInEx/XUnity 日志与导出文件副本；`unity\logs\unity-stdout.txt`、`unity-stderr.txt`（均空）。
  - `p2-samples\unity\A Small Village_v0.7\BepInEx\config\AutoTranslatorConfig.ini`：Prepare 后配置（隔离副本）；`BepInEx\Translation\zh\Text\GTBox.txt`（13 条手填）。
- harness 源码：`tools\p2-real-godot-unity-\Program.cs`、`P2RealSamples.Tests.csproj`、`capture-window.ps1`。

## 6. 残余与建议

1. **Unity 真实命中**：未拿到游戏进程对写回端口的请求（Hits 不变）。需更长的真实运行+进入菜单，并用 XUnity 日志/后端计数双重确认；在此之前不要把 H-2 写成“真实 Unity 游戏内已验证”，只能写“真实样本上 Prepare 写回/自检通过，游戏内命中待验”。
2. **Godot 画面**：覆盖包内容、`--main-pack` 参数、三轮 Prepare 与进程存活已验证；真实画面中文仍需隔离副本下的前台启动/定向截图或 OCR（本次未完成，不夸大）。
3. **范围**：只覆盖 Going Flat（Godot 4.4.1 PCK v2）与 A Small Village v0.7（Unity 2019.1 Mono）；未测其他 Godot/Unity 版本、IL2CPP、TMP、App 桌面宿主嵌入/UI 路径；未用真实翻译项目（Unity 的 13 条为手填，Godot 的 6 条为真实键+手填标记）。
4. 进程清理：Godot 与 Unity 均由本次 harness 按 PID 结束，无遗留的本次 `GoingFlat` / `A Small Village` 进程；未操作其他进程。
