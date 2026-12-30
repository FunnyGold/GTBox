# Round140 证据（注入主线，T4-C/T4-B GUI）：主壳“一键准备”按钮真机通过 + 修复 Busy 按钮禁用与 `--cli` 输出乱码（1.88.89 → 1.88.91）

日期：2026-12-30 13:5x–14:3x（Asia/Shanghai）
轮次：Round 140（goal round 143；承接 Round139；非推送节点，下一节点 **Round145**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r284-t4c-gui-prepare`
产品：**1.88.89**（`6a1db56612cdd1e770e92cdbc8a1756dcdd5c158`）→ **1.88.90**（`b2c55dbd13e65a980fbcbd5bddfc8d83b902958b`）→ **1.88.91**（`e7a88273c4e7d272522b1a0c8fbce2b8bfb07ba7`）；H 安装 `1.88.91+e7a88273c4e7d272522b1a0c8fbce2b8bfb07ba7`
性质：**注入主线（T4-C/T4-B GUI 产品化）**：把 CLI 的 `xunity --prepare` 接进 GTBox 新主壳“设置 → 运行参数”的 Unity/XUnity 安装区（按钮+确认框+真实 CLI 子进程+复用状态/日志/取消）；真机 UIA 实点过程中发现并修复两个真实缺陷（Busy 后按钮不刷新；`GTBox.exe --cli` 输出 GBK 导致 GUI 日志乱码）。

## 1. 产品变更
### 1.88.89（`6a1db566`）GUI 一键准备
- `XUnityInstallRunner`：`BuildCliArguments(..., string verb = "--install")`、`BuildPlan(..., bool isIl2Cpp = false, string? hostExeOverride = null, string verb = "--install")`；verb 可替换 `xunity` 动作，保留 `--game/--port/--font/--tmp-font/--il2cpp-auto|--no-il2cpp-auto` 与自身宿主解析。
- `MainViewModel.XUnityInstall.cs`：`PrepareXUnityCommand`、`CanPrepareXUnity`、`PrepareXUnityAsync`、`BuildXUnityPrepareConfirmText`；`BuildXUnityInstallPlan(..., verb)`；`InstallXUnityAsync`/`PrepareXUnityAsync` 共用 `RunXUnityVerbAsync(verb, …)`（同一 `XUnityInstallBusy`/`AcquireBusy`/取消/日志尾行；成功文案“XUnity 一键准备完成，可启动游戏”）。确认框列出 ①事务安装/配置（游戏内 `_gtbox_backup\xunity-<时间戳>`；失败回滚）②导出 `BepInEx\Translation\<语言>\Text\GTBox.txt` ③健康检查摘要；不启动游戏/后端；下载 zip SHA-256；IL2CPP 默认关闭会被拒绝不写盘。
- `ConstructivistShellWindow.XUnity.cs`：`OnPrepareXUnityClick`（不可用原因提示 → `Ui.Confirm` → `PrepareXUnityAsync`）；XAML 设置页 Unity 区新增按钮 `一键准备（安装 + 导出译文 + 健康检查）…`（`AutomationProperties.Name="一键准备XUnity汉化包"`，绑定 `CanPrepareXUnity`）。
- 自测：`[PASS] XUnity 安装/准备参数：默认 --install；--prepare 时替换为 xunity --prepare 且保留 --game/--port/--font/--no-il2cpp-auto`（Debug **1789/1789**、H **1788/1788**）。

### 1.88.90（`b2c55dbd`）按钮 Busy 刷新修复
- GUI 真机发现：选中 Bastion 卡片后项目加载期间 `Busy=true` 使 `安装/更新` 与 `一键准备` 按钮禁用；加载完成 `Busy=false` 后没有刷新 `CanInstallXUnity/CanPrepareXUnity`，按钮保持禁用（UIA 显示 `enabled=false`，禁用原因文本仍为“请先选择一个游戏…”或空）。
- 修复：`OnXUnityInstallPropertyChanged` 增加 `case nameof(Busy)` → `OnPropertyChanged(CanInstallXUnity/CanPrepareXUnity/XUnityInstallBlockReason)` + 两个命令 `RaiseCanExecuteChanged()`（不清空安装状态/日志）。
- 修复后真机：选中 Bastion → 项目加载完成 → “一键准备XUnity汉化包” `enabled=true`。

### 1.88.91（`e7a88273`）`GTBox.exe --cli` 输出 UTF-8
- GUI 真机发现：`XUnityInstallLogTail` 的 CLI 输出呈乱码（`�� Ϸ ��…`）。对比原始字节：`GTBox.exe --cli xunity --health` stdout 以 `bd a1 bf b5 …`（GBK/cp936）开头，按 utf-8 解码失败；独立 `gtbox-cli.exe` 输出以 `e5 81 a5 …`（UTF-8）。GUI runner 已设 `StandardOutputEncoding = UTF8`，故 `GTBox.exe --cli` 侧统一编码即可。
- 修复：`GTBox.App/Program.cs` 的 `--cli` 分支入口 `try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }`。修复后原始字节 `e5 81 a5…`，utf-8 解码 `Unity 健康检查：…` 正常。

## 2. 最终 GUI 真机（`r284-t4c-gui-prepare`，H `1.88.91+…`；隔离 GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE；主壳 `GTBox.exe`；Bastion 工作副本=复制 `bastion-run`；`library.json` 仅 1 个 unity 条目；audit 30.7s）
- 主窗口 `GTBox — 游戏翻译工作台` hwnd 17761064 / rect [320,110,1600,970]。
- **操作入口（GTBox UI 控件）**：点击游戏库 Bastion 卡片文字（选中后 UIA 出现 `当前选中 Bastion · 翻译中心正在使用此游戏`、`✓ 已选中`）→ 点击左栏 `设置` → 点击 `运行参数` → 点击按钮 **“一键准备（安装 + 导出译文 + 健康检查）…”**（UIA `AutomationProperties.Name=一键准备XUnity汉化包`，坐标 x750 y882 w288 h36，`enabled=true`）→ 弹出确认框（顶层窗口标题 `GTBox` [680,208,1240,872]；UIA 文本 `GTBOX · 通知`、`确认一键准备 XUnity 汉化包`、完整步骤/命令/`确认继续一键准备吗？`；按钮 `取消`/`确定`）→ 点击 **`确定`**。
- 确认框内命令预览：`GTBox.exe --cli xunity --prepare --game G:\…\r284-t4c-gui-prepare\work\game --port 8971 --no-il2cpp-auto`。
- 执行结果（data 日志 `gtbox-gtbox-20261230.log`，evidence 有副本）：
  - `XUnity 一键准备开始：Bastion → …\work\game（GTBox.exe，Mono/未定）`
  - `XUnity 一键准备命令：H:\Game\Other\GTBox\GTBox.exe --cli xunity --prepare --game … --port 8971 --no-il2cpp-auto`
  - `XUnity 一键准备完成：安装完成：BepInEx + XUnity.AutoTranslator 已就绪，请重启游戏（或从 GTBox 启动游戏）使配置生效。（游戏：Bastion，退出码 0）`
- 文件系统结果：备份 `work\game\_gtbox_backup\xunity-20261230-143406-277`；`BepInEx\Translation\zh\Text\GTBox.txt` SHA-256 `b46013f8f81338551e0ea4e1f57a479dc5bcaf671eba3ffc90658e56419eb2e6` → **`753f9453…`**（导出 16 条更新）；`BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll` SHA-256 `9eef8cf876ae6f83b6a8f0997ed2e9fab0d1b8742e28411c3fed048a037fc3d8`；`font-path.txt`=`C:\Windows\Fonts\NotoSansCJK-Regular.otf`（自动找到并部署 TMP fallback）。
- **日志尾部中文正常**：UIA 抓取 `XUnityInstallLogTail` 文本含 `[gtbox] 开始一键准备：Bastion`、`[gtbox] GTBox.exe --cli xunity --prepare …`、`== ① 安装/配置（事务化，失败自动回滚） ==`、`游戏：G:\…`、`备份：…`、`TMP中文字体fallback：已部署…`、`== ② 导出译文… ==`、`== ③ 健康检查 ==` 等，`garbled? False`（1.88.91 修复后复测）。
- 收尾：主壳 WM_CLOSE **exit 0**；`GTBox.exe`/`gtbox-cli.exe`/`Bastion.exe` 残留 0；工作副本与隔离 data 删除；原 `r127-unity\copies\bastion-run` 未动（仅复制）。
- 证据文件（`r284-t4c-gui-prepare\evidence\`）：`01-main-uia.json`、`01b-game-selected-uia.json`、`02-settings-uia.json`、`03-runparams-uia.json`、`05-dialog-uia.json`、`06-after-uia.json`、`01-settings-prepare-button.png`、`02-confirm-dialog.png`、`03-after-prepare.png`、`gtbox-gtbox-20261230.log`、`main-run.out.txt`；结果 `gui-prepare-result.json`。（修复前/乱码阶段的证据保留在 `evidence-before-utf8` 等目录，不用于最终结论。）

## 3. 踩坑 / 边界
- 真机过程三处脚本/UI 陷阱：①先点`设置`会看到按钮禁用（原因“请先选择一个游戏…”），需先在游戏库点击 Bastion 卡片选中；②修复 1.88.90 前即使选中，项目加载完成后按钮仍禁用——真实产品缺陷，已修；③确认框顶层窗口标题是 `GTBox`（非“确认…”），按非主窗新顶层窗口识别；1.88.91 前日志尾部乱码——真实产品缺陷，已修。
- 边界：GUI 真机只在**已装 BepInEx/XUnity 的 Bastion 副本**验证（`--prepare` 的安装步骤为“已装跳过”，未走 GUI 下载/离线源路径；下载/失败回滚仍由 CLI 证据覆盖）；GUI 取消按钮/全部失败路径、GUI 全新未装游戏路径、GUI `--play` 一键启动入口未做；IL2CPP 默认关闭未真机；单样本、单次；本轮未改 CLI 行为（除 `GTBox.exe --cli` 输出编码）。

## 4. 门禁与状态
- Debug selftest **1789/1789**（`selftest-debug3\logs\selftest-20261230-142853.log`，`[PASS] XUnity 安装/准备参数…`）；H selftest **1788/1788**（`verify\h-selftest\logs\selftest-20261230-143622.log`）。
- H CLI bridge：PID 31672、`echo:h-r140`、exit 0、299ms（`verify\cli-bridge.out.txt`）；三游戏清单一致（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B。
- H 安装 `1.88.91+e7a88273c4e7d272522b1a0c8fbce2b8bfb07ba7`；E dist **1.88.87–1.88.91**（保留最近 5 版）；G/E 提交同步后 clean；**未 push**（远端 main `57380a426a4e01a2e712f47a166017292abf0fc7`；提交后本地/E 领先 **12** 提交；下一节点 **Round145**）；无残留进程；共享任务无 in_progress。
- 文档：本证据、`release-notes-1.88.89.md`/`1.88.90.md`/`1.88.91.md`、`计划-T4-UnityMono-2026-12-30.md` §17；README/交接/目标 §5.61/路线图/P0/主计划 §55。

## 5. 下一步（Round141）
- GUI 余项：`--play` 一键启动 GUI 入口（含进程/后端状态与关闭）、GUI 取消/失败真机、未装游戏的 GUI 全流程（离线源或下载）；TMP fallback 旧 Unity（2019.1）无运行日志原因调查；T5 Godot 原生桥/字体规划起步。下一推送节点 Round145。
