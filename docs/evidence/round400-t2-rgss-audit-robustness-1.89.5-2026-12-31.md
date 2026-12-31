# Round303 证据：T2 Stage 1 审计健壮性（4MB 轮转 + 写失败吞掉）自测 + H 1.89.5 发布/冒烟

日期：2026-12-31；轮次：Round303；产品/H **1.89.5**（源码 `8b5586bbe36c8b5ead38ad54ee91b96d8cd00d1d`）；注入主线 T2（宿主审计健壮性；未接 G1 命名管道）；审计 `r400-t2-rgss-audit-robustness-1895`、`r401-t2-rgss-audit-smoke-1895`。本轮**非作弊 UI 验收**（无按钮点击；仅正常关闭冒烟）。

## 1. 实现（源码提交 `8b5586bb`）
- `src/GTBox.Core/Injection/RgssAudit.cs`：
  - 新增 `public static void WriteTo(string logsDir, ...)`；`Write(...)` 委托 `WriteTo(AppPaths.LogsDir, ...)`，生产路径 `AppData/logs/bridge-audit.jsonl` 与字段/轮转/吞异常语义完全不变；
  - `WriteTo` 在指定目录创建/追加 `bridge-audit.jsonl`，`>=4MB` 时旧文件改名 `.1`；任何 I/O/序列化异常仍吞掉，不影响注入/按钮/关闭主流程。
- `src/GTBox.App/SelfTest.RgssProbe.cs` 新增 `TestRgssAuditRobustness`，并在 `SelfTest.cs` 注册：
  - 轮转：在 `AppPaths.DataDir/tmp/rgss-audit-selftest-<guid>/logs` 预置 4,194,304B（4MB）`bridge-audit.jsonl`，`WriteTo` 后断言旧文件为 `.1` 且 4,194,304B、新文件仅 1 行且是本次 `rotate_probe`/session `selftest`；
  - 写失败：把 logs 目录路径设为一个已存在文件 `blocker`，`WriteTo` 必须不抛出且 blocker 保持不变；
  - 隔离目录在 finally 清理；不触碰真实 logs/审计或 APPDATA。
- 版本六文件升 **1.89.5**（App/Cli/Core csproj、publish.ps1、GTBox.iss、README release-notes 链接）；新增 `docs/release-notes-1.89.5.md`。

## 2. 构建/自测/安装（`r400`）
- Debug 构建 0 错误；Debug 自测 **1802/1802**（`selftest-debug-1802.log`）：新增两条均 PASS：
  - `T2 RGSS审计：4MB轮转生成.1且新文件仅一行新事件 — rotated=True rotatedBytes=4194304 newLines=1 action=rotate_probe`
  - `T2 RGSS审计：日志目录不可建时写失败不抛出、不影响主流程 — threw=False blockerPreserved=True`
- 发布：`publish.ps1 -Version 1.89.5` exit0；commit `8b5586bbe36c8b5ead38ad54ee91b96d8cd00d1d`（sourceTreeClean=True）；zip `dist\GTBox-1.89.5-win-x64.zip` **112,904,244B** SHA-256 `DA98AB1042590F4F448DCD87E6EA518AAF2B2F2DAC670F5B0BC8865B182B08C0`；`build_setup.ps1` exit0；`dist\GTBox-1.89.5-Setup.exe` **100,629,424B** SHA-256 `2FAD002B55BD77243DA5BADB52C8D71EB536222695ED4B44955587E84D3D7FFC`。
- H 静默安装 exit0：`1.89.5+8b5586bbe36c8b5ead38ad54ee91b96d8cd00d1d`；H `GTBox.exe` 74,700,377B SHA `E811EAB002FD83C3F5BDC8D60E348BB45634045D6F257DE03865A76BDFE8043B`，`gtbox-cli.exe` 76,555,170B SHA `8F927EB33335FC220417213B5AF0669222B2F1362F0080894762DCD740CE4FDA`；`H-build-info.json` sourceTreeClean=true。
- H 自测 **1801/1801** 全部通过（`selftest-h-1801.log`，两条新断言 PASS）。Debug 比 H 多 1 为既有 Debug-only 自测差异。
- 探针未改：`GTBoxRgssProbe32.dll` 40,960B SHA-256 `0550FE354F4B341FF0499427E5AFD3382133FFE5FFF084A3255859CF8A0DA909`。

## 3. 真机冒烟（`r401`，H 1.89.5，sayoko，WaitSec70，非作弊 UI）
- `GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；runner_exit=0；无残留进程。
- 宿主日志：13:46:52 `注入桥开始（sayoko，PID 27988）`、`画面稳定检测 luma=202.9 streak=2 waitMs=570`、`探针已附加（HMAC-SHA256 会话 f0829996a645608f）`；13:47:23 `等待期间宿主关闭/游戏退出，放弃后续 Ruby 执行` + `RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）`；无 WARN。
- `bridge-audit.jsonl`（480B）2 行，同一 sessionId **`f0829996a645608f`**：`attach`（auto:attach，ok，probeVersion=`0550fe354f4b`，pid27988）→ `disable_skip`（auto:dispose，result=target_exited，probeVersion=`0550fe354f4b`）。无 action（WaitSec70 在准备执行 Ruby 前即关闭，符合预期）。
- 结论：`WriteTo` 重构后生产路径/字段/关闭审计仍正常；本轮不涉及作弊按钮验收。

## 4. 数据保护/清理/边界
- r400 隔离 selftest `data`/`h-data` 已清理，保留日志归档、publish/setup 输出、H-build-info、artifacts-sha256、manifest（6 文件）。
- r401 runner tag `sayoko-h18725-r401h1895` 的 data/home/evidence 已清理，保留 bridge-audit.jsonl、host-data-log、host-run.out、run.out、normal_close.py、run-host-test.ps1、runner-evidence、manifest（20 文件）。
- 无残留进程；真实 `%APPDATA%\Godot` 最新写入仍 2026-12-30 17:55。
- **边界**：轮转测试用 4MB 预置文件 + `WriteTo` 隔离目录（等价触达 `>=RotateBytes` 分支），非真实长期跑满 4MB 后轮转；写失败注入通过 logs 路径为已存在文件触发，覆盖 I/O 失败不抛出，未覆盖磁盘满/权限拒绝等所有 OS 错误；本节未做作弊 UI action 真机（1.89.4 已做 rux 8 按钮 action 真机）。
