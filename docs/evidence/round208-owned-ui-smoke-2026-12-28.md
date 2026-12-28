# 真实 UI 冒烟：OwnedLaunch 默认启用（关闭宿主杀游戏 / 脱离窗口保留游戏）（2026-12-28，Round67）

- 起点/被测产品：H 安装 `1.88.38+92bf9e5cf623b35fc28ece239650b69de0091bad`（commit 92bf9e5c）；本轮无产品代码改动/无版本 bump。
- 目标：补齐 Round207 边界的最后缺口——真实 GTBox WPF UI（主界面 `RunModeButton` → 运行方式弹窗嵌入模式 → 以所选方式运行 → 宿主/覆盖层）验证默认 OwnedLaunch 的关闭/脱离行为。
- 环境：隔离数据目录 `H:\File\DeepSeek\gtbox-compat-20261221\embed\owned-default-{close,detach}\data`；游戏原文 GoingFlat 4.4.1（`E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe`）；不设 `GTBOX_OWNED_LAUNCH`（验证默认启用）；测试需要打开悬浮面板时设置 `GTBOX_NEW_OVERLAY_OPEN=1`（覆盖层测试钩子）；未触碰 H 真实数据/APPDATA，未点击游戏内按钮/存档。
- 脚本：`tools/owned-embed-ui-smoke/owned-ui-smoke.ps1`（审计目录副本 `H:\File\DeepSeek\gtbox-audit-20261224\r208-owned-ui\owned-ui-smoke.ps1`）；依赖 `tools/compat-embed/common.ps1` 的隔离数据、NativeProbe、UIA/真实点击函数。

## 1. 真实 UI 流程（close 模式）
- 启动 H GTBox（隔离 data）→ 主窗 `RunModeButton`（名称“运行”）→ 弹窗 `运行 · Going Flat Owned UI`，默认选中嵌入模式（`RunModeEmbedButton`）→ 点击 `以所选方式运行`。
- 出现 `GTBox · 启动加载`，随后宿主 `GTBox · Going Flat Owned UI` 可见（`rect=320,110,1280,860`），游戏子窗口嵌入 `rect=328,195,1264,711`。
- 最新运行结果（`owned-default-close.result.json`）：
  - app PID 4592；宿主 hwnd 18615160；游戏 PID 36208、hwnd 6950264、rect 328,195,1264,711；
  - UIA 点击宿主“关闭”后：`hostGone=True`、`gameGone=True`；
  - `gameDirUnchanged=True`、`ownedJobLogCount=1`；脚本测后清理，`procs=none`。
- 更早一次同脚本运行（app 1872 / 游戏 15800）亦 `hostGone=True gameGone=True gameDirUnchanged=True ownedJobLogCount=1`。

## 2. 真实 UI 流程（detach 模式）
- 同样启动并嵌入；打开悬浮面板（`GTBOX_NEW_OVERLAY_OPEN=1`）后可见 `GTBox 覆盖层` 窗口。
- 覆盖层动作按钮是自绘控件，UIA 树中暴露为 Text（不是 Button）：`name='脱离窗口'`、`rect=1414,360,96,22`、`type=Text`。
- 使用仓库现有真实鼠标点击（屏幕坐标 1462,371）点击“脱离窗口”：
  - `detach 后 stillChild=False alive=True`（游戏已脱离宿主窗口且进程仍存活）；
  - 随后 UIA 点击宿主“关闭”：`detach 后 hostGone=True aliveAfterHostClose=True`（宿主关闭后游戏仍存活）；
  - `gameDirUnchanged=True`、`ownedJobLogCount=2`；脚本 finally 显式结束测试游戏 PID，`procs=none`。
- 结果文件：`owned-default-detach.result.json`；完整时间线在 result JSON 的 `timeline`。
- 过程记录：首次 detach 尝试因覆盖层面板默认折叠找不到按钮；设置 `GTBOX_NEW_OVERLAY_OPEN=1` 后找到 `GTBox 覆盖层`，但按钮为自绘 Text（无 UIA Invoke），改用真实鼠标点击；这是测试路径问题，不是产品缺陷。

## 3. 检查
- 两次运行均：游戏目录文件（名称/大小/mtime ticks）前后一致；没有写回/游戏内交互/存档改动；隔离 data 下日志包含 `G1 OwnedJob` 行（close 1 条、detach 2 条）。
- 测后无 GoingFlat/GTBox 残留，真实 H/APPDATA 未触碰；未测「魔女」。

## 4. 边界
- 仅 GoingFlat 4.4.1 + 空项目（无译文，未检查翻译覆盖层效果）；仅默认嵌入模式；只覆盖主界面运行弹窗→宿主→关闭/脱离路径，未覆盖其它引擎/启动器/缩放/作弊/多屏/DPI。
- `GTBOX_NEW_OVERLAY_OPEN=1` 是覆盖层测试钩子；正常用户也可在覆盖层中打开动作面板后点击“脱离窗口”（按钮名称/位置已由 UIA 验证）。
- 真实点击会移动系统鼠标；仅在本机测试会话使用。
- 无产品代码变化；版本保持 1.88.38。
