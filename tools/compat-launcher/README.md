# compat-launcher：NativeEmbedSession 启动器→子进程接管/清理回归工具

本目录仅用于验证 `src\GTBox.Core\Runtime\NativeEmbedSession.cs` 的 launcher 修复，不参与产品打包。
所有游戏副本/数据/临时环境均在外部 scratch 或本目录 `runtime\` 下；不读写 H 安装与真实用户数据。

## 目录

- `fake\`：WinForms 假游戏/假启动器（`FakeLauncher.exe`）。支持 root 自出窗、root 退出后同 exe 子进程/子目录 exe 子进程/更晚出现的 `--spawner` 子进程出窗、无窗僵尸子进程、`exit0`/`exit7` 无子进程。
- `tests\`：直接调用 `NativeEmbedSession.StartAsync/Embed/Stop/Dispose` 的进程级测试（10 组、45 项断言）。
- `run-real.ps1`：真实 GTBox 主窗 UIA「注入运行」→宿主/嵌入/OCR→关游戏或关宿主→回主窗验收。Windows PowerShell 5.1 需保留 UTF-8 BOM。
- `build\src-snapshot\`：隔离源码快照及 Debug 构建输出（非源码真源；真源是仓库 `src\`）。快照不写共用 `src\...\bin/obj`。
- `evidence\`：紧凑证据（unit-summary、selftest.log、real\<key>-<tag>\ 截图/OCR/日志/result.json）。

## 构建（隔离，不覆盖共用 bin/obj）

快照必须包含 App/Core 源码、`third_party`、`native\locale\bin`、`tests\fixtures`，以及用于 selftest 的 `dist\setup_pkg\GTBox.iss`：

```powershell
$repo = 'E:\Downloads\DeepSeek\GTBox'
$base = Join-Path $repo 'tools\compat-launcher'
$snap = Join-Path $base 'build\src-snapshot'
# 将 $repo\src\GTBox.App、src\GTBox.Core、third_party、native\locale、tests 复制到 $snap 对应位置（排除 bin/obj）
# 再从 $repo\native\locale\bin 复制到 $snap\native\locale\bin；从 $repo\dist\setup_pkg\GTBox.iss 复制到 $snap\dist\setup_pkg\
$env:GTBOX_DATA_DIR = Join-Path $base 'build\data'
dotnet build (Join-Path $snap 'src\GTBox.App\GTBox.App.csproj') -c Debug --nologo
dotnet build (Join-Path $base 'fake\FakeLauncher.csproj') -c Release --nologo
dotnet build (Join-Path $base 'tests\LauncherEmbedTests.csproj') -c Release --nologo
```

测试项目通过 `HintPath` 引用上面快照 Debug 输出里的 `GTBox.Core.dll`。改了 `NativeEmbedSession.cs` 后要先把文件同步到快照再重编 App 与 tests。

## 运行

```powershell
$base = 'E:\Downloads\DeepSeek\GTBox\tools\compat-launcher'
$runtime = Join-Path $base 'runtime\unit'
& (Join-Path $base 'tests\bin\Release\net10.0-windows\LauncherEmbedTests.exe') `
  "--fake=$(Join-Path $base 'fake\bin\Release\net10.0-windows\FakeLauncher.exe')" `
  "--root=$runtime" "--evidence=$(Join-Path $base 'evidence')"

powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $base 'run-real.ps1') `
  -Key kiri-hero4 -Tag host1 -CloseMode host -WaitSec 45 -ObserveSec 8
powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $base 'run-real.ps1') `
  -Key vxace-sayoko -Tag real1 -CloseMode game -WaitSec 60 -ObserveSec 8
```

`run-real.ps1` 使用外部隔离游戏副本 `E:\Downloads\DeepSeek\gtbox-compat-20261221\launcher-embed-fix\runtime\games\<key>`，每次重建独立 `GTBOX_DATA_DIR`，结果写到 `evidence\real\<key>-<tag>\`，退出码 0 表示 PASS（或 KeepOpen 时已嵌入）。

selftest（在快照输出目录执行，独立数据目录）：

```powershell
$out = Join-Path $base 'build\src-snapshot\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0'
$env:GTBOX_DATA_DIR = Join-Path $base 'runtime\selftest-data-fresh'
$p = Start-Process -FilePath (Join-Path $out 'GTBox.exe') -ArgumentList '--selftest' -WorkingDirectory $out -PassThru -Wait
Get-Content (Join-Path $out 'selftest.log') -Tail 4
```

## 验收口径

- kiri-hero4（被侵犯的勇者IV）关宿主：kiri 的 `TTVPWindowForm` 主窗带 owner，`PickGameWindow` 原严格过滤会漏掉；修复对启动器子进程放宽 owner（仍要求可见顶层/非工具窗/面积 >10000 像素²）。验收看宿主 `03-running-snapshot.json` 里有游戏真实的 `TTVPWindowForm` 子窗、OCR 有 START/OPT/GAME END 菜单、日志有“接管为会话真正的游戏进程”、无“重试启动已发出”，关宿主后 `aliveGamePidsAfter=[]`、`returnedToMain=true`。
- sayoko / LonaRPG：root 自出窗，日志无接管/重试，关游戏后 `gameGoneMs/hostGoneMs/mainForegroundMs` 均有值且无残留。
- 详细结果见 `docs\evidence\launcher-embed-fix-2026-12-21.md`。
