# compat-aspect — Kirikiri 嵌入比例修复的隔离验证工具（2026-12-21）

配套报告：[kiri-aspect-fix-2026-12-21.md](file:///E:/Downloads/DeepSeek/GTBox/docs/evidence/kiri-aspect-fix-2026-12-21.md)。
对象：`src\GTBox.Core\Runtime\NativeEmbedSession.cs` 的 Kirikiri 选窗 + 原生 4:3 居中修复（task-84）。
不参与产品打包；所有游戏副本/数据/环境在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\aspect-fix\` 与本目录
`build\` / `evidence\` 下；不读写 H 安装、真实用户数据或 `E:\Other\Game` 原件。

## 文件

| 文件 | 用途 |
|---|---|
| `WinAspect.cs` | 窗口树探针（C# 5，供 PowerShell 5.1 `Add-Type`）：按 PID 枚举全部顶层窗口 + `EnumChildWindows` 后代（含隐藏、`TTVPWindowForm`/`TApplication`/`TScrollBox`），描述 `owner/parent/rootOwner/style/exStyle/rect/client/clientOrigin/visible/iconic/zoomed/depth` |
| `probe-direct.ps1` | 裸启动（无参数）时间线：每 ~120ms 采样窗口树，尺寸/可见性变化即写 `windows-NNN.txt` 与 `timeline.txt`；离屏/截屏 + Windows.Media.Ocr；发 WM_CLOSE 记录确认框；最后强杀本次 PID。产物 `window.png/.ocr.txt`、`screen.png/.ocr.txt`、`windows.log`、`result.json` |
| `run-real.ps1` | 真实 GTBox 主窗（隔离 data）UIA 点「注入运行」→ 跟踪游戏进程全部窗口树变化 → 宿主/容器/游戏窗几何 + 截图 OCR + UIA 文本 → 可选 `-StressResize`（最大化→还原→缩到1100×760→恢复，逐阶段 json/png/ocr）→ 退出确认框记录（`exitDialogs`）→ 关游戏优先 WM_CLOSE 到 `TTVPWindowForm`，失败则第二轮关宿主 → 回主窗/无残留 verdict |
| `evidence\` | 报告引用的全部截图/OCR/几何 JSON/时间线/日志/源码 diff/selftest 日志 |
| `build\src-snapshot\` | 自有源码快照与 Debug 输出（非真源；真源为仓库 `src\`）。不写共用 `src\...\bin/obj` |
| `build\selftest-data\` | selftest 独立 `GTBOX_DATA_DIR` |

## 构建（隔离）

```powershell
$repo = 'E:\Downloads\DeepSeek\GTBox'
$snap = Join-Path $repo 'tools\compat-aspect\build\src-snapshot'
# 首次：复制 src\GTBox.App、src\GTBox.Core、third_party、tests、native\locale、dist\setup_pkg\GTBox.iss 到快照（排除 bin/obj）
# 之后只同步改过的源码：
Copy-Item "$repo\src\GTBox.Core\Runtime\NativeEmbedSession.cs" "$snap\src\GTBox.Core\Runtime\NativeEmbedSession.cs" -Force
dotnet build "$snap\src\GTBox.App\GTBox.App.csproj" -c Debug --nologo
```

输出：`tools\compat-aspect\build\src-snapshot\src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`。
复用 `..\compat-triage\WinProbe.cs`（截图/像素统计/Stats/UIA 辅助）与 `..\compat-triage\ocr-box\bin\Release\...\OcrRead.exe`。

## 运行

```powershell
# 裸启动双窗探针（需先把 triage 的 kiri-taimanin 副本 robocopy 到 aspect-fix\games\kiri-taimanin）
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-aspect\probe-direct.ps1 `
  -ExePath 'E:\Downloads\DeepSeek\gtbox-compat-20261221\aspect-fix\games\kiri-taimanin\Taimanin_Yukikaze.exe' `
  -OutDir 'E:\Downloads\DeepSeek\gtbox-compat-20261221\aspect-fix\evidence\direct-before' -ObserveSec 11

# 真实 GUI：对魔忍（含最大化/缩放）+ 关宿主清理
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-aspect\run-real.ps1 `
  -Key kiri-taimanin -Tag fix2 -WaitSec 32 -ObserveSec 8 -StressResize -CloseMode game
# 回归：kiri-hero4 launcher / sayoko
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-aspect\run-real.ps1 -Key kiri-hero4 -Tag fix2 -WaitSec 50 -ObserveSec 8 -CloseMode host
powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-aspect\run-real.ps1 -Key vxace-sayoko -Tag fix2 -WaitSec 65 -ObserveSec 6 -CloseMode game
```

- 隔离区：`aspect-fix\games\<key>`（副本）、`aspect-fix\runtime\data\<key>-<tag>`（每次从零重建最小离线 settings/library）、`aspect-fix\runtime\home\<key>-<tag>`（独立 APPDATA/LOCALAPPDATA/TEMP）。
- `-Key` 支持 `kiri-taimanin`、`kiri-hero4`、`vxace-sayoko`、`vxace-lonarpg`、`mv-nursery`（`run-real.ps1` 的 `$samples`）；Twine/HTML 无 exe，脚本不适用。
- 证据输出到 `tools\compat-aspect\evidence\real\<key>-<tag>\`；verdict=`PASS` 退出码 0。
- `run-real.ps1` 已保存为 UTF-8 with BOM（Windows PowerShell 5.1 需要）。

## 验收口径（本次结果见报告）

- 对魔忍：宿主子树 `Static(1264×822) → TTVPWindowForm → TScrollBox`；默认窗口 `TTVPWindowForm rect=446,165,1028×772 client=1028×772=1.3316`，容器内左右 118 / 上下 25 对称居中；最大化/还原/regrown 保持 1028×772 居中；缩到容器 1084×722 时水平居中、上下各居中裁 25px。OCR 仍读语言选择，文字框尺寸/相对坐标与裸启动相同（303×15 …）。日志含「Kirikiri 原生客户区 1028×772…」与「嵌入宽高比：客户区 1.332…按原生比例等比」。关宿主：`gameGoneMs/hostGoneMs/mainForegroundMs` 有值、`aliveGamePidsAfter=[]`、`returnedToMain=true`。
- kiri-hero4：日志有「接管为会话真正的游戏进程」、TTVPWindowForm 1024×768 居中于 1264×822、OCR 有 START/OPTION/GAME END、关宿主清理后无残留 PASS。
- sayoko：RGSS Player client 1075×822≈1.308 走原 FitAspect 路径、关游戏 317/321/324ms 返回主窗 PASS。
- 未在本子代理实测：LonaRPG、MV nursery、Twine、嵌入态退出确认框“是”按钮点击（详见报告 §5.5）。
