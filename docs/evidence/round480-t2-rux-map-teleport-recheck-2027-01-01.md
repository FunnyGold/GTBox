# Round380 证据：H1.89.14 rux 悬浮层“地图”页传送加强复核（40 次 ENTER + OCR 诊断，仍未移动——边界/未通过）

- 日期：2027-01-01
- 轮次：Round380（goal round 379 自动轮；审计 **r509**）
- 结论先行：**rux 地图页传送在加强复核后仍未通过**。本轮在 r506 基础上增加“重新激活宿主 + 40 次真实 ENTER（每 10 次抓游戏 OCR）+ 每 10 次重新置前”，并在干净 run 中确认 X/Y=10/5 输入读回、Toast“已通过 RGSS 注入传送”，但 live-map 与覆盖层玩家仍为 (20,9)（目标 (10,5) 未到达）。**不计为成功**；当前地图页传送成功验收仍只有 sayoko（r505/r508 两轮）。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r509-t2-rgss-rux-map-teleport-18914-focus`（manifest **97** 文件全部一致；含 `run1-hosttimeout/`、`run2-emptysnap/` 与最终干净 run 产物）。

## 1. 最终干净 run（r432-rux-18914-teleportg3，非通过）

| 项 | 值 |
|---|---|
| 样本/地图 | rux「鲁克斯利亚遗迹」；map3「冒険者ギルド」25×20（可通行 285/500；事件 18/可触发 5）；玩家初始 (20,9,d8)；目标 (10,5) 可通行 |
| 导航 | 真实按键 UP+ENTER 新游戏→对话/姓名输入（OCR 命中“決定”点击）→Scene_Map；`hostRestored=true`、`mapReady=true` |
| 对话推进 | 重新 `SetForegroundWindow(host)`；40 次真实 ENTER（0.9s 间隔，每 10 次重新置前）；OCR 抓图：**presses=0 读到“行会职员第一次来这里吗？”**，presses=10/20/30/40 OCR 为空（画面文本消失，疑似离开该消息界面） |
| 操作入口 | GTBox 覆盖层“地图”标签 → 滚轮 6 次 → X Edit（1171,686,48×34）Ctrl+A 输入 `10`，Y Edit（1237,686,48×34）Ctrl+A 输入 `5` → 真实点击「传送到坐标」（1331.5,703） |
| UIA 输入值读回 | `[{'value':'10','isReadOnly':false},{'value':'5','isReadOnly':false}]` |
| Toast/UIA | `已通过 RGSS 注入传送` |
| live-map 传送前 | `f1017ad9dee8dc1ef7fe26fe8d533d65.json`：`player={x:20,y:9,d:8}` |
| live-map 传送后 | **仍为 `player={x:20,y:9,d:8}`**（`movedTo_10_5=false`） |
| 覆盖层 UIA 地图文本（后） | `地图：冒険者ギルド（#3）/ 尺寸：25 × 20 · 可通行 285/500 / 玩家：X 20, Y 9 · 朝向 上 / 事件：18 个，其中当前可触发 5 个` |
| 进程/会话 | host PID **73132**；game PID **72900**（`...\new-engines2\games\rux\Game.exe`，创建 **2027-01-01 22:48:38**）；probe `GTBoxRgssProbe32-0550FE354F4B.dll` base **240,320,512（0x0E530000）**；HMAC 会话 **`ed4ee196e897a706`**；legacy `GTBoxRgssRun` **-2013** |
| 非脚本分支 | 数据目录无 `*.cmd` 文件；无 `Scripts.gtbox.rvdata2`；`bridge-audit.jsonl` 仅 attach 与 disable_skip（会话 ed4ee196e897a706） |
| 关闭 | `hostTestExit=0`、`wmClose=true`、elapsed **246.15s**、无残留进程；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55 |

## 2. 调试现场（r509 内保留）

- **run1-hosttimeout/**：`wait_sec=230` 下 40 次 ENTER/OCR 后玩家仍 (20,9)，但 runner 的 WaitSec 关闭时机与审计 `p.wait(90s)` 发生竞态 → `hostTestExit=None`（宿主由等待脚本关闭、无残留进程）；OCR 0 次/10 次/20 次/30 次/40 次均显示同一段 OCR 噪声文本，未观察迁移。保留现场后换 wait_sec 重跑。
- **run2-emptysnap/**：`wait_sec=190` 时本轮导航较慢（map ready 137.58s，40 次 ENTER/OCR 到 183.55s，覆盖层操作/传送到 206.74s），等待脚本在 after 抓图前自动关闭宿主 → `ValueError: cannot write empty image`；此时 OCR presses=0 为“行会职员第一次来这里吗？”，10/20/30/40 为空；宿主已无残留。
- **最终 run（wait_sec=220，tag teleportg3）**：获得干净终态，`hostTestExit=0`，仍 `movedTo_10_5=false`。
- 以上均为审计等待参数/时序问题或边界现象，非产品崩溃；产品/探针/H 未改。

## 3. 边界分析

- 与 Round377（r506）一致：X/Y 输入真实生效（UIA 值读回 10/5）、Toast 成功（仅表示 `inject.Eval(...)` 返回 0），但 `reserve_transfer(3, 10, 5, direction)` 后 live-map 与覆盖层玩家坐标在 3s 后仍为 (20,9)。
- 本轮新增诊断：OCR 确认初始处于“行会职员第一次来这里吗？”对话，40 次 ENTER 后画面 OCR 变空；但仍未见迁移。**尚不能确定**是对话/事件仍占用 `Game_Player#update`、画面 OCR 空只是黑屏/菜单，还是 `reserve_transfer` 在本场景被清除/覆盖；需要后续在真正自由行走的地图（或更明确的对话结束判定）下再复验。
- 产品侧改进候选（未实施）：`TeleportRgssMapAsync` 成功后核对坐标/地图读回再报成功；对话/事件忙碌或非自由地图时给出明确提示/排队，避免 Toast 误报。
- 对照：sayoko 自由地图 r505/r508 两轮均通过（(1,0)→(8,7)）；HeNTeRia r507 未通过（map221 Skip Intro 0/625 可通行+EV001，仍 (10,13)）；rux r506/r509 均未通过。

## 4. 边界与清理

- 当前地图页传送成功仅 sayoko 两轮；rux/HeNTeRia 需到达真正自由行走地图后再复验；未用网格点击、未跨版本/OS 重启/强杀矩阵、未字体/缺字验收；传送路径不写 `bridge-audit` action、无 stateDigest 签名；未 Release/未签名。
- 清理：`new-engines2/data|home|evidence/rux-h18725-r432-rux-18914-teleport*` 全部清理；`rux\.gtbox\cache\translation-cache.json` 已移除，rux 原件最新写入保持 2026-12-21 13:23；无 `Scripts.gtbox.rvdata2`；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程；非推送节点（下一 Round385）。

## 5. 产物

- `r509/summary.json`（`outcome=boundary_not_moved`）、`rux-map-teleport-result.json`、`host-run.out.txt`、`run.out.txt`、`host-data-log-*.log`、`bridge-audit.jsonl`、`live-map/`、`runner-evidence/`。
- 最终 run：`map-01..05` PNG+UIA、`edit-values-after-type.json`、`dialog-00/10/20/30/40.png`（OCR 诊断）、`nav-*`、`map-scroll-*`；`run1-hosttimeout/`、`run2-emptysnap/` 现场；`rux_map_teleport_audit.py`、`uia-edit-values.ps1`、`uia-dump.ps1`、`run-host-test.ps1`；`manifest-sha256.txt`（97 文件）。
