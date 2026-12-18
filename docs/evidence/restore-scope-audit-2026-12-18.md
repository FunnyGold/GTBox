# 「恢复上次版本」备份/恢复范围只读核对（2026-12-18）

## 0. 核对范围与口径

- 只读核对仓库 `E:\Downloads\DeepSeek\GTBox`：列目录、算哈希、读发布配置/源码/既有验收记录；未运行 EXE、安装器、恢复脚本，未构建，未访问 H:。
- 未改源码、脚本、配置或既有文档；本文件为唯一新增文件。
- “当前版本”指 `dist\GTBox-1.85.23-win-x64` 与 `dist\GTBox-1.85.23-Setup.exe` 对应的 1.85.23。

## 1. 结论摘要

**结论：有条件足够，建议扩展。**

| 目标 | 判断 | 说明 |
| --- | --- | --- |
| 让 1.85.20～1.85.23 的旧版 GUI/CLI 重新可启动 | **运行时依赖足够** | 两个 EXE 都是自包含单文件；安装目录没有必须另行回滚的 DLL、`*.deps.json`、`*.runtimeconfig.json`、WebView2Loader 或运行时目录。 |
| 让安装目录整体回到旧版一致状态 | **不够，需扩展** | 成功后 `checksums.txt`、README、docs、tests、安装说明、卸载器/注册版本仍是新版；正常路径下只有两个运行 EXE 回到旧版，属于“程序二进制回滚”，不是完整安装目录回滚。 |
| 保证失败时不留下新旧混杂 | **需加固** | 逐文件 `move /Y` 不是事务；第一份替换成功、第二份失败会留下旧 GUI + 新 CLI，且脚本只重拉 GUI，不回滚第一份。备份 manifest 未要求必须有 CLI，也会留下新 CLI。 |
| 保持用户数据不被覆盖 | **当前实现正确** | 实际恢复脚本不使用备份中的 `settings.json`、`library.json`、`glossary.json` 条目，只处理两个白名单 EXE；`data` 下配置、项目、封面、缓存、备份均不覆盖。三份 JSON 的备份是额外快照，不是已执行的恢复内容。 |

**风险等级：中。** 对 1.85.20～1.85.23 的正常成功路径，运行阻断风险低（自包含、依赖和布局未变、已有跨版本恢复成功记录）；版本混杂、部分替换失败、旧版数据/元数据兼容和审计误判的风险为中。

## 2. 实际发布物证明：运行时是单文件自包含，不是靠旁置 DLL

### 2.1 1.85.23 发布目录实况

`dist\GTBox-1.85.23-win-x64` 共 669 个文件（含测试运行留下的 `data`）：

| 位置 | 文件数 | 实测内容 |
| --- | ---: | --- |
| 根目录 | 4 | `GTBox.exe` 69,494,793 字节（FileVersion 1.85.23.0）；`gtbox-cli.exe` 75,243,945 字节（1.85.23.0）；`checksums.txt` 74,672 字节；`README.md` 15,645 字节。**根目录没有 DLL、JSON 配置、runtimeconfig/deps 清单。** |
| `data` | 10 | 用户/运行数据形态：`settings.json`、`glossary.json`、`glossary.json.bak`、`translation-cache.json`、日志、`pre-update-20261218-044217` 备份（其中含两个旧 EXE）。另有空目录 `backups`、`projects`、`save-backups`、`save-edits`。这是测试/实跑残留，不是干净安装的必备载荷。 |
| `docs` | 632 | 约 129.4 MB；131 个 `.md`、260 个 `.png`、111 个 `.log`、75 个 `.txt`、42 个 `.json` 等，含设计稿、验收证据、运行日志和截图。 |
| `tests` | 23 | 只有 `tests\fixtures` 下 `DemoMv`、`DemoNet`、`GameAsar`、`GameRpa` 合成夹具。 |

核对：
- `build_setup.ps1:21-25` 组装安装 payload 时明确排除 `data`、`selftest-work` 和顶层 `*.log`；`GTBox.iss:40-45` 只装 `payload\*`（排除 `*.log`）及 `安装说明.txt`，`data` 仅作为不随卸载删除的目录创建。因此干净安装版不携带上述 `data` 内容。
- 当前绿色 zip（`GTBox-1.85.23-win-x64.zip`）只读枚举为 665 个条目，`data/` 条目为 0；但确实带 `docs`、`tests`。`publish.ps1:60` 是直接压缩整个输出目录；若发布时 `data` 已生成则 zip 也会带入，发布卫生需另行处理。
- `publish.ps1:20-22`：GUI 使用 `-c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:EnableCompressionInSingleFile=true`。`publish.ps1:27-31`：CLI 另行 `--self-contained true` + `PublishSingleFile=true`，最后只把 `gtbox-cli.exe` 复制回发布根。
- 工程确实引用过外部形式提供的库，但不等于要求旁置：`GTBox.App.csproj:27-44` 引用 WebView2 Core/Wpf、`WebView2Loader.dll`（复制到输出）、`System.Drawing.Common`，并嵌入 `GTBoxRgssProbe32.dll`；`GTBox.Core.csproj:16-20` 引用 `ZstdSharp.Port 0.9.1` 并嵌入 `GTBoxAgent32.dll`。发布时这些都被单文件打包吸收。
- 对两份 1.85.23 EXE 的只读二进制探测：均存在 .NET 单文件 bundle 标记以及 `GTBox.Core.dll`、`ZstdSharp.dll` 名称；GUI 内另有 `WebView2Loader.dll`、`Microsoft.Web.WebView2.Core.dll`、`Microsoft.Web.WebView2.Wpf.dll` 名称。PE 导入表覆盖到的仅系统 DLL（KERNEL32/ADVAPI32/USER32/ole32 等及 Windows API/MSVC 运行库转发名），没有要求安装目录提供 `WebView2Loader.dll` 的静态导入。

**判断：** GUI 的 WebView2Loader/managed 依赖、CLI 的运行时和库均在各自 EXE 内；无需为当前发布系列额外备份旁置 DLL。若使用 WebView2 宿主，系统级 WebView2 Runtime 是另一层前置，不属于安装目录文件，也不随本回滚变化。

### 2.2 与旧版的布局/依赖比较

- `dist\GTBox-1.85.20-win-x64`、`1.85.21`、`1.85.22`、`1.85.23` 的顶层都只有 `GTBox.exe`、`gtbox-cli.exe`、`checksums.txt`、`README.md` 加 `data/docs/tests` 目录；四版都没有旁置运行 DLL/依赖清单。
- 对 `cea28bd`（1.85.20 提交）到当前 `HEAD` 的只读 diff：三个 csproj 仅版本号变更，依赖项/目标框架未变；`GTBox.Core` 只改 `GTBox.Core.csproj`、`Updates/UpdateChecker.cs`，没有数据模型/存储层改动；主要源码变化集中在更新、锁、RuntimeHost 和自测。因此 1.85.20～1.85.23 之间没有观察到原生依赖/打包布局的不兼容。

## 3. 备份、校验与恢复的实际行为

### 3.1 备份什么、校验什么

- `UpdateService.cs:39-46`：备份目录 `data\pre-update-*`；可回滚二进制白名单只有 `GTBox.exe`、`gtbox-cli.exe`。
- `UpdateService.cs:113-133`：存在才复制 `settings.json`、`library.json`、`glossary.json`，再复制上述两个 EXE（存在才复制）；每个文件写大小与 SHA-256 到 `manifest.json`。`1.85.21` 才新增旧 EXE 备份；`git show cea28bd:...UpdateService.cs` 显示 1.85.20 只备份三份 JSON，未生成 manifest/二进制。
- `UpdateService.cs:216-256`（`TryValidateBackup`）：要求 manifest 可解析、Schema=1、Kind=`gtbox-pre-update`、有效时间/版本、条目路径不越界、**manifest 列出的每个文件**存在且大小/SHA-256 一致，并至少含 `bin/GTBox.exe`。它不验证配置内容/向前兼容性，也不要求 manifest 内必须有 CLI 条目。
- 当前 dist 中实际 manifest（`data\pre-update-20261218-044217\manifest.json`）是 `FromVersion=1.85.21`，只列 `settings.json`、`glossary.json`、`bin/GTBox.exe`、`bin/gtbox-cli.exe`；本机没有 `library.json`，所以未备份它。该样本来自更新 E2E 的隔离目录。

### 3.2 恢复到底替换什么

- `UpdateService.cs:569-578`：`BuildRestoreScript` 仅从 manifest 中按 `RollbackBinaryNames` 找两个 EXE 的条目；JSON 条目即使存在也不会进入替换队列。
- 脚本动作（`UpdateService.cs:595-654`）：先对备份源 EXE 做 SHA-256 校验 → 只等待本安装目录 `GTBox.exe` 退出（PID + 路径）→ 两个 EXE 先复制到同目录 `*.gtbox-restore` 暂存 → 逐个 `move /Y` 覆盖同名 EXE → 对目标 EXE 再做 SHA-256 校验 → 写 `OK v<旧版>` 并重启 → 成功退出 0。
- 直接证据：`docs\evidence\update-restore-runtime-e2e-1.85.22-20261218-0435\data_pre-update-20261218-043500_manifest.json` 只列两个 EXE，不含任何 JSON；对应 `summary.txt` 记录恢复 `OK v1.85.20`、两份 EXE 哈希与旧版一致、旧版 `--version` 退出 0、窗口重启。说明没有 JSON 也能完成当前恢复路径。反过来，三份 JSON 从未被写回。
- 因此“恢复会恢复两个 EXE + 三份 JSON”的表述不准确（`docs\边界清零-平台限制与代码签名评估.md:13,57,72` 仍如此写）；应以代码实际行为为准，并区分“三份 JSON 被备份”与“被恢复”。

### 3.3 会不会新旧混杂/缺运行文件

1. **正常运行的成功路径**：若升级前两个 EXE 都在（1.85.20～1.85.23 官方包都满足），两个运行程序成对回旧版；因单文件自包含，没有发现缺少 DLL/运行时清单导致不能启动的问题。其余发布伴随文件仍是新版，见第 4 节。
2. **manifest 无 CLI 条目**：校验只硬性要求 GTBox.exe；`BuildRestoreScript` 会跳过缺席的 CLI。若当前新版有 CLI，它保持新版，形成“旧 GUI + 新 CLI”。现有 1.85.20～1.85.23 自动备份通常同时抓到两个（若当时 CLI 存在），但这是白名单/校验的放宽边界。
3. **逐文件替换非事务**：暂存阶段失败时确实尚未改现有 EXE；但两个 `move /Y` 分别执行。若 GTBox.exe 替换成功而 gtbox-cli.exe 被占用/拒绝替换，流程进 `move_fail`，只清暂存并重拉旧 GUI，不恢复已换上的 GTBox.exe；`verify_fail` 同样不回退已替换文件。这是实际可触发的新旧混杂/半完成状态。
4. **等待对象不完整**：脚本只等目标目录的 `GTBox.exe`，不等同目录 `gtbox-cli.exe`。恢复期间独立运行或被其他进程调用的 CLI 可能占用目标文件，正触发上一项部分替换失败；脚本也检测不到遗留 CLI 进程继续执行新版。
5. **未备份其他运行部件不是当前风险根因**：当前没有外部 DLL 可回滚；真正应补的是“两个 EXE 必须成对原子/可回滚”、辅助元数据的一致性策略和失败恢复，而非把整套 `data` 纳入覆盖。

## 4. `data` 分类与辅助文件影响

### 4.1 `data`：均属运行期/用户数据，不是程序运行前置

依据 `AppEnvironment.cs:12-21,62-65`（默认 `<exe dir>\data`，可由 `GTBOX_DATA_DIR` 改位置）：

| 路径 | 类别 | 恢复时应如何处理 |
| --- | --- | --- |
| `settings.json`、`library.json`、`glossary.json`、`glossary.json.bak` | 用户设置、游戏库、术语表（可能还有历史副本） | **保留当前文件，不覆盖**。备份里的副本可用于人工补救，但自动回滚不应回灌旧设置/术语。 |
| `projects\`、`covers\`、`backups\`、`save-backups\`、`save-edits\` | 翻译项目、游戏封面、游戏回写备份/存档改写数据 | **绝不覆盖、绝不整目录替换**；也不在本次“程序回滚”备份范围内。 |
| `translation-cache.json` | 可重建的翻译缓存 | 保留现状；无需回滚。 |
| `logs\`、`updates\`（含 `pending.json`、attempts、脚本、下载包、结果标记） | 诊断与更新事务状态 | 保留；`restore-last.cmd`、`restore-result.txt` 等本身也位于 `data\updates`，不能整目录回滚。 |
| `pre-update-*\` | 升级前备份（配置副本、EXE、manifest） | 是恢复来源，不可作为新发布数据覆盖。 |

结论：三份 JSON 的备份对“让旧 EXE 运行”不是必需，对“完整备份用户数据”又不够且当前不执行恢复。**建议明确产品承诺为“程序回滚、用户数据原地保留”，不要把 `data` 做成回滚目标。**

### 4.2 伴随文件与卸载器

| 项目 | 恢复后的状态 | 运行/卸载影响 |
| --- | --- | --- |
| `checksums.txt` | 仍为 1.85.23；其中 `GTBox.exe`/`gtbox-cli.exe` 两行与恢复后的实际文件不符（实测当前 658 行覆盖全部非 `data` 文件，当前 EXE 哈希与清单一致；`data` 下 10 文件不在清单内）。 | 产品源码未读取该文件，**不影响所审运行时路径**；但会误导完整性质检/用户校验。若保留，应在回滚成功后重建或明确标注不能代表当前安装，不应拿它证明整目录未变。 |
| `README.md`、`docs\`、`tests\fixtures\` | 仍为新版。 | 产品源码无运行期引用；不影响启动。但 README/发布说明/截图/自测日志会显示新版内容，验收证据混杂；tests 是合成夹具，不是生产资源。备份全部约 129 MB 的 docs 会显著放大三份保留备份且无运行收益，不建议整体纳入；更合理是生产安装包不带开发文档/测试夹具，或明确它们不随程序回滚。 |
| `安装说明.txt`、`unins000.exe`、`unins000.dat`、卸载注册项 | 恢复脚本未触碰，仍是安装 1.85.23 时写入的版本。 | 卸载器仍按安装记录删除同名 EXE/附带文件，`data` 仍保留（`GTBox.iss:41-45,58` 及 `data` 的 `uninsneveruninstall`），不会因两 EXE 回旧内容而失效；但“应用和功能”的版本、卸载图标/说明仍标 1.85.23，与程序自身报 1.85.20 不一致。`UpdateService.IsInstalled` 仅看 `unins000.exe`，仍判为安装版。以上为脚本/安装配置推断，未读取或操作 H: 的真实安装/注册表。 |

## 5. 跨版本兼容性与证据边界

- **1.85.20～1.85.23**：布局相同、单文件发布开关相同、依赖引用无变化，属于兼容风险最低区间。仓库已有实际运行期恢复记录：`update-restore-runtime-e2e-1.85.22-20261218-0435\summary.txt` 为从 1.85.22 恢复到备份的 1.85.20，两份 EXE 哈希匹配旧发布、旧版 `--version` 退出 0、自动重启出现窗口；该测试的旧版备份是**人工按 manifest 布置**的 1.85.20 两 EXE，不是 1.85.20 自己升级时生成的自动备份。
- **1.85.20 自身生成的自动备份不能用于新版恢复入口**：1.85.20 只写配置目录，没有 `manifest.json`/`bin`；当前 `FindLatestValidBackup`/`TryValidateBackup` 会忽略它。因此“1.85.20→1.85.23 后一键恢复 1.85.20”不在真实自动备份能力内；需要旧版两 EXE + 合规 manifest（如既有 E2E 手工布置）。自动二进制备份从 1.85.21 起可用；当前样本 manifest 为 `FromVersion=1.85.21`。已有 1.85.22→1.85.20 成功说明**旧客户端二进制兼容**，但备份来源能力边界要如实说明。
- **1.85.20 以前/任意未来版本**：未核对，不可外推。更早版本的打包布局、数据格式或安装器可能不同；一旦升级伴随 .NET/原生依赖、服务、驱动或资源文件变更，仅回滚两 EXE 不保证（可能无法启动或读到不兼容的较新数据/状态）。当前没有版本兼容矩阵或最低可回退版本检查，建议至少限定并显示已验证支持区间。
- 恢复只回退程序，不回退新版可能已改写的项目/设置/缓存。在 1.85.20～1.85.23 核心模型未变降低了风险，但旧程序读新版数据不是普遍保证；不要把“旧 EXE 能启动”当作全功能兼容验证。

## 6. 建议（按优先级）

1. **保留“只替换两个 EXE、绝不覆盖 data”的边界。** 用户配置、项目、封面、术语、保存备份、缓存、日志和更新状态全部原地保留；不要因补齐回滚而把 `data` 纳入替换。
2. **把双 EXE 变成强成对、可回滚的小事务。** 备份时要求回滚集合完整（当前发布应同时含 GTBox.exe 与 gtbox-cli.exe；若旧版确实无 CLI，manifest 显式记录“应不存在”并在恢复时移除/隔离当前 CLI，不能静默留新版 CLI）。替换前先校验暂存文件；替换前把当前新版两 EXE 保留为临时回退副本，任一 move/verify 失败则恢复原对并报错；同时等待/阻断目标目录的 CLI 运行，或检测占用后不改任何文件。记录每个文件的结果和版本，避免“已验证”只覆盖一份。
3. **给一致性定级并据此扩展伴随文件。**
   - 轻量方案：明确定位为“仅回退程序二进制”，UI/状态/文档写清“用户数据保留当前；校验清单、文档、测试夹具、卸载信息保持当前安装版本”；保留已有小体积 `checksums.txt` 的版本快照并在成功后更新/标记其已不再代表安装目录，或干脆生产安装包不安装开发文档/测试夹具/发布校验清单。
   - 完整方案：若要整体回到旧版，备份/可重新取得旧发布包的伴随元数据（`README.md`、`checksums.txt`、安装说明、docs/tests 的旧版），成功后统一切换；卸载器/注册信息应通过旧版安装包修复/重装更新，不能手工只拷两个 EXE 就宣称完整回滚。优先把安装 payload 收敛为运行所需文件，减少需要同步的伴随物。
4. **修正文档/验收口径。** 删除或改写“恢复两个 EXE + 三份 JSON”的说法；写明实际仅替换 EXE、JSON 仅备份不回灌、非完整安装目录回滚、自动二进制备份始于 1.85.21、不保证任意版本互降级。
5. **发布卫生（附带发现）。** 当前 Setup 配置会携带 docs/tests 的非日志内容；绿色目录已有测试 `data`，虽然当前 zip 无 `data` 条目，但 `publish.ps1` 直接压整个输出目录存在夹带风险。建议安装/压缩用白名单只收运行必需文件与用户说明，避免开发证据、日志、测试夹具和测试数据进入生产包或升级备份视野。

## 7. 建议测试

1. **恢复范围单测**：三份 JSON 已改内容时执行恢复，断言其字节/哈希不变；manifest 仅列 GTBox.exe 时确认当前行为并改为新策略（成对恢复或明确移除新 CLI）；1.85.20 配置-only 旧备份应被忽略/给出明确不可恢复原因；伪造 `FromVersion` 与真实 EXE FileVersion 不符时提示或拒绝。
2. **安装版真实 E2E（中文+空格路径）**：1.85.22 自动升级前生成真实备份 → 升 1.85.23 → 恢复；断言两 EXE 哈希/FileVersion 匹配 1.85.22、CLI `--version` 与 GUI 实际版本一致、原 `data` 各文件哈希不变；记录并断言 checksums/docs/卸载版本仍是 1.85.23 或按新方案同步。
3. **部分失败注入**：恢复时单独占用 `gtbox-cli.exe`（GUI 已退）使第二个 move 失败；分别模拟首个 move 后失败、暂存损坏/目标哈希不符；断言最终两 EXE 要么都旧、要么都保持恢复前版本，无“旧 GUI+新 CLI”半成品且结果标记/日志与实际一致。另验证恢复仅等待目标目录、旁观实例不阻塞、CLI 在跑时安全拒绝。
4. **边界版本**：1.85.20→1.85.23→恢复（手工合规 manifest）除启动外，抽查项目加载/保存、设置读取、术语、写回备份与 CLI 主要命令；对低于 1.85.20 的备份验证被拒绝并提示最低支持版本；对旧版缺少 CLI 的合成场景验证不遗留新 CLI。
5. **卸载/覆盖安装**：回滚后运行卸载器确认能移除 EXE/伴随文件且保留 `data`；回滚后再跑新版安装/更新确认能覆盖并回到一致状态；把注册表/卸载器显示版本记录为已知偏差或纳入完整方案验证。

## 8. 关键证据索引

- 发布产物：`dist\GTBox-1.85.23-win-x64\`（根目录、`data`、`docs`、`tests` 实列）；`dist\GTBox-1.85.23-win-x64\checksums.txt`；`dist\GTBox-1.85.23-win-x64.zip` 条目枚举。
- 发布/打包：`publish.ps1:20-31,34-60`；`dist\setup_pkg\build_setup.ps1:21-25`；`dist\setup_pkg\GTBox.iss:4,11-12,18,22,40-45,58`；`src\GTBox.App\GTBox.App.csproj:5,27-44`；`src\GTBox.Core\GTBox.Core.csproj:4,16-20`。
- 备份/校验/恢复：`src\GTBox.App\UpdateService.cs:39-46,103-173,176-256,266-289,560-700,709-765`；数据路径：`src\GTBox.Core\AppEnvironment.cs:9-21,59-79`。
- 既有恢复证据：`docs\evidence\update-restore-runtime-e2e-1.85.22-20261218-0435\summary.txt` 与同目录 manifest；`docs\evidence\update-restore-runtime-e2e-20261218-0418\summary.txt`；`docs\边界清零-平台限制与代码签名评估.md:13,57,72`（旧口径，需修正）；`docs\release-notes-1.85.21.md:4`。
- Git 只读核对：`git diff --stat cea28bd..HEAD -- src publish.ps1 dist/setup_pkg`；`git diff cea28bd..HEAD -- 'src/**/*.csproj' publish.ps1 dist/setup_pkg/GTBox.iss dist/setup_pkg/build_setup.ps1`；`git show cea28bd:src/GTBox.App/UpdateService.cs`（1.85.20 仅三份 JSON 备份）。
