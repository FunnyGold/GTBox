# Round379 证据：H1.89.14 sayoko 悬浮层“地图”页传送第二轮独立进程真实 GTBox UI 验收（r508 vs r505，均 (1,0)→(8,7)）

- 日期：2027-01-01
- 轮次：Round379（goal round 378 自动轮；审计 **r508**）
- 性质：**T2 真实 GTBox UI 作弊验收第二轮（sayoko “地图”页传送控件）**；操作入口=GTBox 覆盖层“地图”页 X/Y 输入与「传送到坐标」真实点击；注入桥=`TeleportRgssMapAsync` → `RgssInjectionClient.Eval("$game_player.reserve_transfer($game_map.map_id, 8, 7, $game_player.direction)")`；真实状态读回=Toast + 覆盖层 UIA 地图文本 + live-map JSON 玩家坐标；非 F8/非脚本安装。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r508-t2-rgss-sayoko-map-teleport-18914-run2`（manifest **40** 文件全部一致）。

## 1. 结论

在 H1.89.14 上用新的独立宿主/游戏进程、独立数据目录和新的 HMAC 会话复验 sayoko 悬浮层“地图”页传送：**X/Y 输入 8/7 → 真实点击「传送到坐标」→ Toast“已通过 RGSS 注入传送” → live-map 玩家 (1,0) → (8,7) → 覆盖层 UIA 文本“玩家：X 8, Y 7”**；`hostTestExit=0`、`wmClose=true`、elapsed **175.54s**、无残留。与 r505 首轮前后坐标、Toast、移动结果完全一致（`same_before_after_and_toast=True`）。

## 2. 环境与操作入口

- H1.89.14；隔离副本 `new-engines2\games\sayoko`；数据/证据/home 标签 `r432-sayoko-18914-teleport2`（隔离，已清理）；`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；sayoko 启动即位于 map96「D 标题」17×13（可通行 136/221，初始玩家 (1,0)，朝向 d=2）。
- 操作入口：**GTBox 覆盖层窗口“地图”页**（真实鼠标/键盘事件）：点击悬浮球展开 → 点击“地图”标签 → 滚轮 4 次露出 X/Y Edit 与「传送到坐标」→ 点击 X Edit（ControlType.Edit，1171,693,48×34）Ctrl+A 输入 `8`，点击 Y Edit（1237,693,48×34）Ctrl+A 输入 `7` → 真实点击「传送到坐标」（中心 1331.5,710）。
- 注入证据：probe `GTBoxRgssProbe32-0550FE354F4B.dll`、base **247,005,184（0x0EB90000）**；HMAC-SHA256 会话 **`cf209aae1cc6ea2c`**；外部 legacy `GTBoxRgssRun` rc **-2013**；`bridge-audit.jsonl` 为 attach + disable_skip（传送路径不写 action 审计）。
- 进程：host PID **70568**（`H:\Game\Other\GTBox\GTBox.exe`）；game PID **70596**（`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\games\sayoko\Game.exe`，创建 **2027-01-01 22:25:48**）。

## 3. 真实状态读回

| 项 | 值 |
|---|---|
| 传送前 live-map | `617f7ce957be3f6082badfd04c981bb8.json`：`id=96,name=D 标题,width=17,height=13,player={x:1,y:0,d:2},waiting=false,ok=true` |
| 传送后 live-map | **`player={x:8,y:7,d:2}`**（`movedTo_8_7=true`） |
| Toast/UIA 命中 | `['传送到坐标','新覆盖层 · 实时状态/动作/日志 · 地图网格/事件筛选/传送 · 快速修改器 · 小地图与首次引导已接','已通过 RGSS 注入传送']` |
| 覆盖层 UIA 地图文本（后） | `地图：D 标题（#96）\r\n尺寸：17 × 13 · 可通行 136/221\r\n玩家：X 8, Y 7 · 朝向 下\r\n事件：8 个，其中当前可触发 8 个` |
| 控制台/退出 | `hostTestExit=0`、`wmClose=true`、elapsed **175.54s**；无 `.cmd` 文件、无 `Scripts.gtbox.rvdata2`；无残留进程 |

## 4. sayoko 两轮传送对比（r505 / r508，同为 H1.89.14）

| 项 | r505（Round376） | **r508（Round379）** | 一致 |
|---|---|---|---|
| host PID | 51992 | **70568** | 不同（独立宿主） |
| game PID | 69180 | **70596** | 不同（独立游戏进程） |
| game 创建时间 | 2027-01-01 21:13:49 | **2027-01-01 22:25:48** | 不同（新启动） |
| probe base | 0x0EB90000 (247,005,184) | **0x0EB90000 (247,005,184)** | 相同 |
| HMAC 会话 | `59497699e4a69cca` | **`cf209aae1cc6ea2c`** | 不同（独立会话） |
| X/Y 目标 | 8 / 7 | **8 / 7** | 是 |
| 玩家 before → after | (1,0) → (8,7) | **(1,0) → (8,7)** | 是 |
| Toast | 已通过 RGSS 注入传送 | **相同** | 是 |
| hostTestExit / elapsed | 0 / 175.83s | **0 / 175.54s** | 均干净 |

## 5. 三样本传送对照现状

- **sayoko**：r505、r508 两轮独立进程/会话均通过（自由地图 map96，(1,0)→(8,7)）。
- **rux**（r506）：边界未通过——map3 开场对话/事件占用，X/Y=10/5 输入读回正确、Toast 成功，但玩家仍 (20,9)（12/30 次 ENTER 推进后未变）。
- **HeNTeRia**（r507）：边界未通过——map221「Skip Intro」0/625 可通行、EV001 自动事件，X/Y=12/12 输入读回正确、Toast 成功，但玩家仍 (10,13)。
- 共同发现的边界（承接 r506/r507，未实施产品改动）：`TeleportRgssMapAsync` Toast 成功仅由 `inject.Eval` 返回 0 决定，不代表 `reserve_transfer` 已完成迁移；后续产品侧可评估传送后坐标/地图读回核对、事件忙碌/非自由地图提示或排队。

## 6. 边界与清理

- 传送成功验收仅覆盖 sayoko 自由地图两轮；rux/HeNTeRia 需到达真正自由行走地图后再复验；未做传送跨版本/多轮 OS 重启/强杀矩阵；未点击地图网格选格（用可编辑 X/Y 控件）；传送路径无 `bridge-audit` action 与 stateDigest 签名；未做字体/缺字验收；未 Release/未签名。
- 清理：`sayoko-h18725-r432-sayoko-18914-teleport2` 隔离目录已删；sayoko 副本无写入（最新 2026-12-29 01:47 `Game.ini`）、无 `Scripts.gtbox.rvdata2`；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 本轮未改产品/探针/H；非推送节点（下一 Round385）。

## 7. 产物

- `r508/summary.json`、`sayoko-map-teleport-result.json`、`host-run.out.txt`、`run.out.txt`、`host-data-log-*.log`、`bridge-audit.jsonl`、`live-map/`、`runner-evidence/`。
- `map-01-open`、`map-02-map-tab`、`map-03-values`、`map-04-after-click`、`map-05-after-teleport` PNG+UIA；`map-scroll-01..04-uia.json`；`sayoko_map_teleport_audit.py`、`run-host-test.ps1`、`uia-dump.ps1`、`manifest-sha256.txt`（40 文件）。
