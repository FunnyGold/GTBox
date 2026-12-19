# P1-C 更新发布可追溯性 / 清单单一来源 / 严格解析修复报告（2026-12-19，基于 1.85.34 工作副本）

## 1. 范围与结论

- 对应任务：`task-13`（P1-C，不含工程效率治理；不改签名/平台安全、不改 `tools/push_api.py`、不改 UI/XAML）。
- 本任务只修改发布/构建脚本、更新清单解析、自测与证据；**未实际发布、未访问 GitHub/网络、未提交/推送、未写 H、未构建 GTBox.App**。
- 已落地：
  1. **提交先于构建**：`publish.ps1` 默认要求工作区干净，从 HEAD 取 commit，通过 MSBuild `SourceRevisionId` 把 `+<commit>` 写入 GUI/CLI 的 `ProductVersion`，并在产物根目录生成 `build-info.json`；`build_setup.ps1` 封装安装包前再次核对同一 commit；两套发布脚本（Python / PowerShell）在发版前强制核对绿色版 ZIP 内 **GTBox.exe、gtbox-cli.exe 的 ProductVersion 与 build-info.json 的 sourceCommit、sourceTreeClean、version**。
  2. **notes / 清单单一来源**：唯一 notes 源为 `docs/release-notes-<version>.md`；Python 端负责 UTF-8/LF 规范化与唯一 JSON 序列化；`dist/setup_pkg/publish_release.ps1` 不再自行拼清单，而是调用 `tools/release_github.py --emit-manifest-out`。两套入口对同一组输入产生**逐字节相同**的清单；清单新增 `sourceCommit` 字段。
  3. **严格解析**：`UpdateChecker.Parse` 拒绝 size 缺失/<=0/超 512 MiB/非整数，拒绝 sha256 缺失或非 64 位十六进制，拒绝 `1..2`、`1.+2` 等畸形版本；`DownloadAsync` 与 `MainViewModel.IsUsableUpdate` 对直接构造的 `UpdateInfo` 也独立拒绝 size<=0。已补自测与独立 C# 宿主测试。

> 未执行真实发版，因此 1.85.34 的线上/本地旧产物不会因本次代码修复自动变得可追溯；它们会被新发布脚本拒绝，必须按第 5 节从新提交重新构建、以新版本号发布。

## 2. 修复前实测现状（只读）

基准：HEAD `7217ff4171886a5dc0bad5e4c9785ed6adc2cd98`（提交说明为 1.85.34 自研日区启动）。

| 观测项 | 实测值 | 结论 |
|---|---|---|
| `dist/GTBox-1.85.34-Setup.exe` ProductVersion | `1.85.34` | 安装包外层 PE 仅版本号；无 commit 后缀 |
| `dist/GTBox-1.85.34-win-x64/GTBox.exe` ProductVersion | `1.85.34+af945ffa6ec05bf4b13c3cfb535db0d010bdd0dc` | 内嵌的是父提交 af945ff，不是 HEAD 7217ff4 |
| `dist/GTBox-1.85.34-win-x64/gtbox-cli.exe` ProductVersion | `1.85.34+af945ffa6ec05bf4b13c3cfb535db0d010bdd0dc` | 同父提交 |
| 1.85.34 绿色版 ZIP | 只有 GTBox.exe / gtbox-cli.exe，无 `build-info.json` | 旧发布脚本只比较版本数字前缀，会放行 |
| `dist/gtbox-update.json` | `version=1.85.33`，notes 不是 `docs/release-notes-1.85.34.md` | 本地清单本身已与 1.85.34 产物错位，且为被忽略文件 |

这与审计 `docs/evidence/audit-2026-12-18-update-backup.md` 的 N3/N4/N5 一致；本次以新脚本的拒绝行为覆盖同类未来错误，但**不修改旧 1.85.34 制品/清单**（旧制品不具备可信来源，伪造新版清单只会掩盖问题）。

## 3. 具体改动

### 3.1 可追溯构建与发布门禁（N3）

**`publish.ps1`**
- 版本号先按发布/客户端同一口径校验（2–3 段、无前导零、非 `v` 前缀）。
- 取 `git rev-parse --verify HEAD^{commit}`；`git status --porcelain` 非空默认直接失败，提示先提交源码与 `docs/release-notes-<version>.md`。仅本地实验可显式 `-AllowDirtyBuild`，但生成的 `build-info.json` 中 `sourceTreeClean=false`，发布脚本必然拒绝。
- GUI 与 CLI 的 `dotnet publish` 都显式传：
  `-p:SourceRevisionId=$commit -p:IncludeSourceRevisionInInformationalVersion=true`
  （CLI 同时显式传 `-p:FileVersion=$Version.0`）；SDK 默认把 `SourceRevisionId` 追加到 `InformationalVersion`，成品 `ProductVersion` 形如 `1.85.35+<40位 commit>`。
- 构建后写 `dist/GTBox-<version>-win-x64/build-info.json`（schemaVersion=1、product、version、sourceCommit、sourceTreeClean、builtAtUtc、configuration、runtime），并立刻读取两个 EXE 的 `ProductVersion`，不等于 `<Version>+$commit` 就构建失败。
- **无哈希自指**：`dist/` 下构建产物被 `.gitignore` 忽略、不提交；commit 在构建前已经确定，构建只把该 commit 写入产物，发布清单再由脚本生成，不需要“把产物哈希塞回产生它的提交”。

**`dist/setup_pkg/build_setup.ps1`**
- 封装前必须存在 `build-info.json`，且：
  - `version` 等于 `GTBox.iss` 的 AppVersion；
  - `sourceCommit` 等于当前 HEAD；
  - `sourceTreeClean` 严格为 true；
  - 当前 `git status --porcelain` 为空；
  - `GTBox.exe`、`gtbox-cli.exe` 的 `ProductVersion` 都等于 `<AppVersion>+<HEAD>`。
- 上述任一不满足即拒绝封装（防止拿旧绿色版目录重新打 Setup）。

**`tools/release_github.py`**
- 读取 ZIP 根目录的 `build-info.json` 和两个 EXE 的版本资源（新增 `read_zip_release_info`）。
- 在算哈希/生成清单前：
  - 数字版本仍按原口径校验（Setup、GTBox.exe、gtbox-cli.exe）；
  - `GTBox.exe` 与 `gtbox-cli.exe` 的 `ProductVersion` 的 `+` 后必须是完整 40 位 commit，且等于本地 HEAD/显式目标 commit；旧提交、缺元数据、短 SHA、非十六进制、附加后缀全部拒绝；
  - `build-info.json` 的 schemaVersion/product/version/sourceCommit/builtAtUtc 必须匹配，`sourceTreeClean` 必须严格为 JSON true；脏构建永不可发布（`--allow-dirty` 只放宽发布时工作区检查，不放宽构建来源）。
- `resolve_commit` 仍要求目标提交等于当前 HEAD；清单新增 `sourceCommit`。
- 真实发布路径的 draft→上传→回查→公开原子流程未改；仅前置门禁增强。

**`dist/setup_pkg/publish_release.ps1`**
- 与 Python 端同口径：`Get-EmbeddedCommit` / `Assert-EmbeddedCommit` / `Assert-ZipBuildInfo` / `Get-EmbeddedZipReleaseInfo`。
- 绿色版 ZIP 内两个 EXE 的 ProductVersion 必须带 `+$commit`；build-info.json 的 version/sourceCommit 必须匹配、sourceTreeClean 必须是布尔 true（拒绝字符串 "true" 或旧式缺字段）；不匹配在 `-DryRun` 与正式发布路径都直接失败。
- 实际在仓库中的 PowerShell 发布脚本是 `dist/setup_pkg/publish_release.ps1`（`tools/publish_release.ps1` 不存在）；两处都已更新。

**已知边界（诚实说明）**：Inno Setup 外层 `Setup.exe` 的 `ProductVersion` 仍是 `1.85.35` 这类纯数字（Inno 版本资源限制，不写 `+commit`）；Setup 内的 `build-info.json` 来自同一干净构建的 payload，且只有通过上面 `build_setup.ps1` 门禁才能生成。发布脚本无法仅凭 Setup 外层 PE 反解 commit；因此 Setup 的提交链由“同一提交、干净构建 → build_setup 校验 → 同批产物 → 发布脚本核对 ZIP 元数据”保证；审计时可在安装目录读取随附 `build-info.json` 及已安装 EXE 的 ProductVersion 复核。

### 3.2 notes / 清单单一来源（N4）

- 唯一发布说明源：`docs/release-notes-<version>.md`。
  - Python 的 notes 位置参数改为可选；省略即取该 canonical 文件，显式给出 `notes-file` 时**必须解析为同一个文件**，否则拒绝（不再接受发布时临时 notes 文本）。
  - PowerShell 的 `-NotesFile` 同样可省略，显式给出只能指向该文件；找不到即失败，不再回退 `GTBox $Version`。
  - 文本统一：`utf-8-sig` 读取、CRLF/CR→LF、strip 两端空白、以一个 `\n` 结尾。
- 清单序列化唯一实现：`release_github.py` 的 `build_manifest`（`ensure_ascii=False, indent=2`，末尾 LF）。
  - 新增内部入口 `--emit-manifest-out` + `--setup-sha256/--setup-size/--zip-sha256/--zip-size/--source-commit`，由 PowerShell 发布脚本在自身产物哈希/提交校验全部通过后调用，读回生成字节再做回读校验。
  - PowerShell 端删除了自建 `$manifest = [ordered]@{...}` 与 `ConvertTo-Json` 生成清单路径；两套入口不再各写一套 JSON。
- 新增 `sourceCommit` 清单字段（客户端忽略未知字段；`UpdateInfo` 不依赖它）。旧 `dist/gtbox-update.json`（1.85.33）未更新，不能用于下一次发布；正式发布由脚本原子写入新清单。

### 3.3 更新清单严格解析（N5）

**`src/GTBox.Core/Updates/UpdateChecker.cs`**
- `ParseVersion`：不再使用 `StringSplitOptions.RemoveEmptyEntries` / `Trim` / `TrimStart('v','V')` 的宽松组合。
  - 仅接受 2–3 段；每段必须非空、全 ASCII 数字、无前导零（`0` 除外）、在 `int` 范围；拒绝 `1..2`、`1.+2`、`1.2.`、`01.2`、`1.02`、`+1.2`、`-1.2`、`1.2+build`、四段、前后空白、`vv1.2` 等。
  - 为兼容旧清单，保留单个 `v/V` 前缀（发布脚本本身仍只生成无前缀版本）。
- `Parse`：
  - `version` 必须合法；`url` 必须非空字符串；
  - `sha256` 必须字符串且恰好 64 位十六进制（`IsValidSha256`，不做 trim）；缺失/短/非十六进制直接返回 null；
  - `size` 必须存在、JSON 数字、可转为 `long`，且 `0 < size <= MaxDownloadBytes`（512 MiB）；缺失不再默认为 0；
  - `notes` / `page` 保持可选（绿色版发布页缺失仍按默认页回落；不把非下载必需字段强加为坏清单）。
- `DownloadAsync`：在发请求/建文件前独立拒绝 `info.Size <= 0 || info.Size > MaxDownloadBytes`，不依赖 `Parse`（防止直接构造 `UpdateInfo` 绕过）。
- `MainViewModel.Update.cs`：安装版可用性判断增加 `info.Size <= 0` 拒绝（原因“更新清单缺少有效的安装包大小，无法自动更新”）；绿色版仍只看实际会打开的发布页，不因安装包 size 为 0 被误拒。

### 3.4 自测新增

**`src/GTBox.App/SelfTest.Updates.cs`**
- 版本解析新增非法样例（`1..2`、`1.+2`、前导零、空白、符号、四段等）。
- 清单解析改用合法 64 位 sha256 样例；新增 16 个严格坏清单断言（缺 size、size<=0、超限、非整数、字符串、缺/短/非十六进制 sha、畸形版本、缺/空 url）。
- `IsUsableUpdate` 新增安装版拒绝 size=0/-1、绿色版仍可用的断言。
- `DownloadAsync` 新增直接构造 size=0/-1/超上限时的拒绝断言。
- 说明：按任务约束**未构建 GTBox.App / 未运行完整 App selftest**；这些自测需要在下一版从新提交构建后的 `GTBox.exe --selftest` 中执行。更新清单解析本体另由独立 C# 宿主编译同一 `UpdateChecker.cs` 实测通过（见第 4 节）。

## 4. 验证证据（均在本机离线执行）

测试文件：
- `tools/update-trace-p1-tests/test_release_traceability.py`
- `tools/update-trace-p1-tests/UpdateCheckerHarness.csproj` + `Program.cs`
- `tools/update-trace-p1-tests/positive-dryrun-fixture.ps1`

| 验证 | 命令/方法 | 结果 |
|---|---|---|
| Python 单元测试 | `python -m unittest discover -s tools\update-trace-p1-tests -p "test_*.py" -v` | **7/7 OK**（notes canonical、拒绝非 canonical notes、清单逐字节一致、emit 路径与 build_manifest 字节相同、坏 sha/size/commit 拒绝、内嵌版本/commit 校验、build-info 校验、脚本接线静态检查、仓库 1.85.34 说明可读） |
| C# 严格解析宿主 | `dotnet run --project tools\update-trace-p1-tests\UpdateCheckerHarness.csproj -c Release --nologo`（链接真实 `UpdateChecker.cs`，不联网） | **6/6 PASS**：版本合法/非法样例、19 个坏清单全部返回 null、6 个直接构造的非法 `UpdateInfo` 在发起请求/落盘前被 `DownloadAsync` 拒绝、合法清单字段保持 |
| 隔离正例全链路 dry-run | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools\update-trace-p1-tests\positive-dryrun-fixture.ps1` | 临时 git 仓库提交后，用极小 EXE（**不是 GTBox App**）以同一 `SourceRevisionId` 构建、伪造 build-info/zip，Python 与 PowerShell 两套脚本 `-DryRun` 均通过；两者清单字节相同（一次运行：673 字节，SHA-256 `68a8b1ea830ff891183ad6d96ae8c5809a2dcb61724a51cc76610eb8a01d9890`） |
| 篡改 build-info 负例 | 同上夹具，改 `sourceCommit` 为另一 40 位 SHA 后重打 zip | Python `--dry-run` exit 1；PowerShell `-DryRun` exit 1，报 sourceCommit 与目标提交不一致 |
| 旧的真实 1.85.34 产物负例 | `python tools\release_github.py 1.85.34 --dry-run --allow-dirty` | exit 1：绿色版 ZIP 根目录 build-info.json 实际 0 个（旧产物缺构建来源元数据，被拒绝） |
| 旧的真实 1.85.34 产物负例（PS） | `powershell.exe -NoProfile -ExecutionPolicy Bypass -File dist\setup_pkg\publish_release.ps1 -Version 1.85.34 -DryRun -AllowDirty` | exit 1：绿色版 ZIP 根目录必须恰有一个 build-info.json（实际 0 个） |
| PowerShell 语法 | `[System.Management.Automation.Language.Parser]::ParseFile(...)` 对 `publish.ps1`、`dist\setup_pkg\publish_release.ps1`、`dist\setup_pkg\build_setup.ps1`、夹具脚本 | 四个均 **0 parser errors**（脚本保持/补齐 UTF-8 BOM，兼容 Windows PowerShell 5.1 读取中文） |
| Python 语法 | `python -m py_compile tools\release_github.py` | OK |

补充说明：上述“正例夹具”验证的是发布脚本自身（版本/来源元数据校验 + 清单生成 + 两套入口字节一致）；它不声称 GTBox.App 实际构建成功，也不替代下一版的完整 `GTBox.exe --selftest` 与真实安装包验收。

## 5. 下一版发版操作步骤（给主代理）

前提：当前 `7217ff4` 对应的 1.85.34 已带旧产物问题且版本已存在；下一版应使用**新版本号**（下例 `1.85.35`，实际以主代理决定的版本为准）。所有步骤由主代理在确认其他 P1 改动合并完成后执行；本子任务不代为提交/发布。

### 5.1 先提交（构建前）

1. 同步版本号（至少）：
   - `src/GTBox.App/GTBox.App.csproj` 的 `<Version>`/`<FileVersion>`；
   - `src/GTBox.Cli/GTBox.Cli.csproj`、`src/GTBox.Core/GTBox.Core.csproj`；
   - `dist/setup_pkg/GTBox.iss` 的 `#define AppVersion`（`build_setup.ps1` 从这里读版本；必须与 `-Version` 相同）；
   - `publish.ps1` 默认 `$Version`（可选，命令行显式传 `-Version` 即可覆盖）；
   - `src/GTBox.App/Views/ConstructivistShellWindow.xaml` 侧栏版本文本、README 中版本号/文件名；
   - 可用 `git grep -n "1.85.34" -- src publish.ps1 dist/setup_pkg README.md` 查全。
2. 准备**完整**的 `docs/release-notes-1.85.35.md`（这是更新清单 notes 与 GitHub Release 正文的唯一来源；不要再准备第二份临时 notes 文件）。
3. 提交源码、脚本和 notes；确认工作区干净：
   ```powershell
   cd E:\Downloads\DeepSeek\GTBox
   $next = '1.85.35'
   git status --short            # 应为空（dist 产物被忽略）
   git rev-parse HEAD            # 记下 $commit = 该 40 位 SHA
   ```
   注意：此时还没有可发布的新产物；**不要**把构建产物提交进 Git（`dist/` 被忽略，提交它会造成自指/污染）。

### 5.2 从该 HEAD 干净构建与封装（提交后）

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\publish.ps1 -Version $next
# 成功条件：gui / cli ProductVersion 均为 "$next+$(git rev-parse HEAD)"；
#          dist\GTBox-$next-win-x64\build-info.json 的 sourceCommit == HEAD 且 sourceTreeClean=true；
#          生成 dist\GTBox-$next-win-x64.zip（内含 build-info.json）

powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\dist\setup_pkg\build_setup.ps1
# 封装前会再次核对 build-info、当前 HEAD 干净、EXEs ProductVersion；成功后得到 dist\GTBox-$next-Setup.exe
```
核验示例：
```powershell
$c = (git rev-parse HEAD).Trim()
$bi = Get-Content -Raw -Encoding UTF8 ".\dist\GTBox-$next-win-x64\build-info.json" | ConvertFrom-Json
if ($bi.sourceCommit -ne $c -or $bi.sourceTreeClean -ne $true) { throw 'build-info 与 HEAD 不一致' }
```
若在构建后有任何源码变动（包括 notes/脚本），必须重新 `git commit` 并从头重新构建，不能继续发布旧产物。

### 5.3 只读 dry-run 预检（不访问网络）

```powershell
# Python 入口（notes 可省略，默认唯一来源 docs\release-notes-$next.md）
python tools\release_github.py $next --dry-run

# PowerShell 入口（与 Python 共用 notes/清单生成；-DryRun 不读令牌、不联网）
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\dist\setup_pkg\publish_release.ps1 -Version $next -DryRun
# 若需对比两套 dry-run 字节，可分别加 --manifest-out / -ManifestOut 到不同的临时/忽略路径后比对 SHA-256；
# 正例夹具已验证两套入口对相同输入输出逐字节一致。
```
预期：两个入口均通过版本、ProductVersion `+commit`、build-info、sourceCommit 校验；如果任一处拒绝，**不要发布**，按报错重新提交/构建。

### 5.4 正式发布与推送（二选一发布入口；不会自动 `git push`）

```powershell
# 方式 A（Python）：
python tools\release_github.py $next
# 或方式 B（PowerShell）：powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\dist\setup_pkg\publish_release.ps1 -Version $next

# 推送（本任务未改 push_api；先 --dry-run 查看将推内容）
python tools\push_api.py --dry-run
python tools\push_api.py
```
顺序遵循“**先提交 → 再构建 → 再 setup → dry-run → release/push**”。发布脚本自身不执行 `git push`。

### 5.5 远端 SHA 对齐注意（必须知晓的残余边界）

- 现有 `tools/push_api.py` 用 Git Data API 从本地树新建一个远端 commit；该 commit 的父提交/提交信息与本地 HEAD 可能不同，因此**远端新 commit SHA 不一定等于本地 HEAD 的 SHA**。本次任务明确要求 `push_api.py` 只读，所以未改它。
- 产物与 `release_github.py` 的 `target_commitish` 都绑定本地 HEAD；若主代理采用现有“release → push_api”顺序，务必在发布后核对 GitHub Release 的 tag 指向提交与 `build-info.json.sourceCommit` 是否为同一 SHA。若 `push_api` 产生的远端 SHA 不同，则只能证明“产物对应本地提交的树”，不能声称“远端 tag 的 commit SHA == 产物内嵌 commit”；需要在发布流程层另行解决远端 SHA 对齐（例如网络允许时先正常 `git push` 该提交，或让推送端保留/映射到同一 SHA；后者超出本任务只读 `push_api.py` 的范围）。
- 推荐：若 `git push` 网络可用，先推送该提交并确认远端分支指向 `$commit`，再运行发布脚本（此时 `target_commitish` 在远端已存在且等于产物来源）。若只能走 `push_api.py`，请把上述核对记录进发版报告，不要省略。

## 6. 改动文件清单

- `publish.ps1`
- `dist/setup_pkg/build_setup.ps1`
- `dist/setup_pkg/publish_release.ps1`
- `tools/release_github.py`
- `src/GTBox.Core/Updates/UpdateChecker.cs`
- `src/GTBox.App/MainViewModel.Update.cs`
- `src/GTBox.App/SelfTest.Updates.cs`
- 新增 `tools/update-trace-p1-tests/UpdateCheckerHarness.csproj`
- 新增 `tools/update-trace-p1-tests/Program.cs`
- 新增 `tools/update-trace-p1-tests/test_release_traceability.py`
- 新增 `tools/update-trace-p1-tests/positive-dryrun-fixture.ps1`
- 本报告：`docs/evidence/p1-update-traceability-fixes.md`

未改：`tools/push_api.py`、签名/Inno 平台安全配置、UI/XAML、旧文档治理、`dist/gtbox-update.json`（旧清单保留不动，等待下一版由脚本生成覆盖）。

## 7. 未完成/未验证项（诚实边界）

- 未构建 GTBox.App、未运行完整 `GTBox.exe --selftest`；`SelfTest.Updates.cs` 新增用例仅经代码审阅，没有在完整 App 中执行。解析核心由独立 C# 宿主实际编译运行并全过。
- 未运行 `publish.ps1` / `build_setup.ps1` 的真实构建与 Inno 封装（任务明确禁止 build App）；因此自研 `SourceRevisionId` 构建链只在隔离极小 EXE 上实测通过，GTBox 两项目采用同一 SDK property，待主代理下一版首次构建验证。
- 未实际发布/推送；旧 1.85.34 产物和 `dist/gtbox-update.json`（1.85.33）未修复，旧产物被新脚本拒绝是预期行为。
- 远端 SHA 对齐见 5.5；在未解决前，不要把 `push_api` 之后的远端 commit SHA 与产物 `sourceCommit` 宣称为自动相等。
