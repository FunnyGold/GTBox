# Round376 证据：H1.89.14 sayoko 悬浮层“地图”页传送真实 GTBox UI 验收（X/Y→传送到坐标→live-map (1,0)→(8,7)）

- 日期：2027-01-01
- 轮次：Round376（goal round 375 自动轮；审计 **r505**）
- 性质：**T2 真实 GTBox UI 作弊验收（新增控件：覆盖层“地图”页传送）**；操作入口=GTBox 覆盖层“地图”页的真实 X/Y 输入与「传送到坐标」点击；注入桥=宿主 `TeleportRgssMapAsync` → `RgssInjectionClient.Eval("$game_player.reserve_transfer($game_map.map_id, x, y, $game_player.direction)")`；真实状态读回=覆盖层 UIA 地图文本 + live-map JSON 玩家坐标；非 F8/非脚本安装。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r505-t2-rgss-sayoko-map-teleport-18914`（manifest **43** 文件全部一致；含 `fail1/` 脚本事件参数调试现场、`map-01..05` PNG+UIA、live-map、runner-evidence、日志）。

## 1. 结论

在当前 H1.89.14 的隔离 sayoko（map96「D 标题」，17×13，初始玩家 (1,0)）上，经 **GTBox 覆盖层“地图”页**完成真实传送：
1. 真实点击覆盖层悬浮球展开（1148,194–1578,754），点击“地图”标签；
2. 在覆盖层内真实滚轮 4 次，露出 X / Y 文本框与「传送到坐标」按钮（UIA 确认 `offscreen=false`、位于窗口内）；
3. 真实点击 X 文本框（ControlType.Edit，1171,693,48×34）Ctrl+A 输入 `8`，点击 Y 文本框（1237,693,48×34）Ctrl+A 输入 `7`；
4. 真实点击「传送到坐标」（中心 1331.5,710）→ 覆盖层出现 **“已通过 RGSS 注入传送”** Toast；
5. 读回：**覆盖层 UIA 地图文本“玩家：X 8, Y 7 · 朝向 下 … 可通行 136/221”**；**live-map JSON 玩家由 (1,0) 变为 (8,7)**（朝向 d=2 保持）；`hostTestExit=0`、无残留进程。

## 2. 操作入口、注入桥与真实读回证据

- **操作入口**：GTBox 覆盖层窗口 `GTBox 覆盖层` → “地图”页 → X/Y 文本框与「传送到坐标」；全部为真实鼠标/键盘事件（`SetCursorPos`+`mouse_event`、`keybd_event`），未使用 `GTBoxRgssRun` 等外部入口执行传送。
- **注入桥**：产品 `NativeHostWindow.TeleportRgssMapAsync(x,y)`（`src/GTBox.App/NativeHostWindow.xaml.cs` L544–561）在 `_rgssInject` 存在时执行 `inject.Eval("$game_player.reserve_transfer($game_map.map_id, 8, 7, $game_player.direction)")`；成功返回 Toast `已通过 RGSS 注入传送`（非注入脚本分支才会返回 `已发送到 RGSS 脚本`）。
- **运行/注入证据**：host PID **62356**（`H:\Game\Other\GTBox\GTBox.exe`）；game PID **69684**（隔离副本 `...\new-engines2\games\sayoko\Game.exe`，创建 **2027-01-01 21:13:49**）；probe `GTBoxRgssProbe32-0550FE354F4B.dll` base **247,005,184（0x0EB90000）**；HMAC-SHA256 会话 **`59497699e4a69cca`**；日志“嵌入首帧等待完成：15074ms（luma=202.9）”“探针已附加（gameHwnd=0x312C4，RGSS300/301 双库探针，HMAC-SHA256 会话 59497699e4a69cca）”“30s 稳定等待完成 luma=204.3”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）”；外部 legacy `GTBoxRgssRun` rc **-2013**。
- **读回值**：
  - live-map 文件 `617f7ce957be3f6082badfd04c981bb8.json`：传送前 `player={x:1,y:0,d:2}`、传送后 `player={x:8,y:7,d:2}`；`id=96,name=D 标题,width=17,height=13,waiting=false,ok=true`。
  - 覆盖层 UIA 地图文本（传送后）：`地图：D 标题（#96）\r\n尺寸：17 × 13 · 可通行 136/221\r\n玩家：X 8, Y 7 · 朝向 下\r\n事件：8 个，其中当前可触发 8 个`。
  - Toast/UIA 文本命中：`['传送到坐标', '新覆盖层 · 实时状态/动作/日志 · 地图网格/事件筛选/传送 · 快速修改器 · 小地图与首次引导已接', '已通过 RGSS 注入传送']`。
- **未走脚本/命令文件分支**：数据目录递归检查 **无 `*.cmd` 文件**；无 `Scripts.gtbox.rvdata2`；`GTBOX_RGSS_INJECT=1` 且注入桥已加载。`bridge-audit.jsonl` 仅 2 行（attach + disable_skip，会话 `59497699e4a69cca`）——传送路径当前不写 action 审计（产品代码事实），本轮存在证据为 Toast + overlay UIA 地图文本 + live-map 坐标变化。

## 3. 控件与流程记录

- 滚动：4 次滚轮（每次 -360）后 `传送到坐标` 变为可见且两个 Edit 控件进入窗口内；前 3 次 `targetFound=true,targetVisible=false,editsVisible=0`。
- 控件 UIA 矩形（屏幕坐标）：X Edit `x=1171,y=693,w=48,h=34`；Y Edit `x=1237,y=693,w=48,h=34`；`传送到坐标` `x=1305,y=699,w=53,h=22`（中心 1331.5,710）。
- 输入后点击传送：见 `map-03-values.png`、`map-04-after-click.png`（含 Toast）、`map-05-after-teleport.png` 及各 `-uia.json`；OCR 对数字/中文有噪声，最终以 UIA 文本与 live-map JSON 为准。
- 关闭：`wmClose=true`、`hostTestExit=0`、elapsed **175.83s**、无残留；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55。

## 4. 调试记录（非产品问题）

- `fail1/`：首轮脚本在打开 UI 前中止，`TypeError: main.<locals>.ev() got multiple values for argument 'name'`（`ev('live-map before', **lm0)` 中 live-map 的 `name` 字段与函数参数冲突）；当时探针已附加/legacy -2013、live-map 玩家 (1,0)。已关闭残留宿主、清理隔离目录并修正事件参数（`map=lm0`）+ 异常时发送 WM_CLOSE，随后用新标签 `r432-sayoko-18914-teleportb` 重跑成功。fail1 现场保留。

## 5. 边界

- 本轮仅验证 **sayoko map96 的地图页传送（X/Y 输入 → 传送到坐标 → (8,7)）**一次；未在 rux/HeNTeRia 上复验传送，未做多轮重复/跨版本/OS 重启/强杀矩阵；未点击地图网格选格（使用可编辑 X/Y 文本控件，UIA 界面级真实点击）。
- 传送不写 `bridge-audit` action、无 stateDigest 签名；真实读回由覆盖层 UIA 文本与游戏 MapProbe 输出的 live-map JSON 双证；传送到 (8,7) 后未继续行走/事件触发/战斗验证。
- 未做字体/缺字验收；未 Release/未签名；未改产品/探针/H；本轮非推送节点（推送记录提交后本地领先，下一推送节点 **Round385**）。

## 6. 产物

- `r505/summary.json`、`sayoko-map-teleport-result.json`、`host-run.out.txt`、`run.out.txt`、`host-data-log-*.log`、`bridge-audit.jsonl`。
- `map-01-open`、`map-02-map-tab`、`map-03-values`、`map-04-after-click`、`map-05-after-teleport` 的 PNG + UIA JSON；`map-scroll-01..04-uia.json`。
- `live-map/617f7ce957be3f6082badfd04c981bb8.json`、`runner-evidence/`、`sayoko_map_teleport_audit.py`、`run-host-test.ps1`、`uia-dump.ps1`、`fail1/`；`manifest-sha256.txt`（43 文件）。
