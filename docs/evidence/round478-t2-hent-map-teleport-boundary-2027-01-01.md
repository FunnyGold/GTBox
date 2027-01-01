# Round378 证据：H1.89.14 HeNTeRia 悬浮层“地图”页传送尝试与边界（map221 Skip Intro 0/625 可通行、EV001 自动事件，玩家坐标未变化）

- 日期：2027-01-01
- 轮次：Round378（goal round 377 自动轮；审计 **r507**）
- 结论先行：**本轮 HeNTeRia 地图页传送未通过（玩家坐标未变化），按边界/未通过记录**。操作入口和注入桥调用均为真实 UI 路径（X/Y 输入 12/12 经 UIA ValuePattern 读回确认、Toast 显示“已通过 RGSS 注入传送”），但 HeNTeRia 新游戏到达的 map221「Skip Intro」是 25×25、**可通行 0/625**、玩家位置 (10,13) 有 **EV001 自动事件**，并非自由行走地图；传送后 live-map 与覆盖层仍为 (10,13)。**不把 HeNTeRia 传送计为成功**；当前传送验收仅 sayoko（Round376/r505）通过。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r507-t2-rgss-hent-map-teleport-18914`（manifest **39** 文件全部一致）。

## 1. 运行结果（非通过）

| 项 | 值 |
|---|---|
| 样本/地图 | HeNTeRia Chronicles；map221「Skip Intro」25×25（可通行 **0/625**；事件 1 个：EV001 (10,13) 自动执行，可触发） |
| 导航 | 无存档标题默认 New Game，**仅真实 ENTER**；真实 ENTER 推进至 map221；`hostRestored=true`、`mapReady=true` |
| 操作入口 | GTBox 覆盖层“地图”标签 → 滚轮 1 次 → X Edit（ControlType.Edit，1171,686,48×34）Ctrl+A 输入 `12`，Y Edit（1237,686,48×34）Ctrl+A 输入 `12` → 真实点击「传送到坐标」（中心 1331.5,703） |
| UIA 输入值读回 | `[{'value':'12','isReadOnly':false,'x':1171,'y':686,'offscreen':false},{'value':'12','isReadOnly':false,'x':1237,'y':686,'offscreen':false}]` |
| Toast/UIA | 命中 `传送到坐标`、footer、**`已通过 RGSS 注入传送`** |
| live-map 传送前 | `27bc78576065818bfca3bff0ca9eceae.json`：`id=221,name=Skip Intro,width=25,height=25,player={x:10,y:13,d:2},waiting=false,ok=true` |
| live-map 传送后 | **仍为 `player={x:10,y:13,d:2}`**（点击后 3s；`movedTo_12_12=false`） |
| 覆盖层 UIA 地图文本（后） | `地图：Skip Intro（#221） / 尺寸：25 × 25 · 可通行 0/625 / 玩家：X 10, Y 13 · 朝向 下 / 事件：1 个，其中当前可触发 1 个` |
| 进程/会话 | host PID **65700**（`H:\Game\Other\GTBox\GTBox.exe`）；game PID **64572**（`...\new-engines2\games\hent\Game.exe`，创建 **2027-01-01 22:11:27**）；probe `GTBoxRgssProbe32-0550FE354F4B.dll` base **245,563,392（0x0EA30000）**；HMAC 会话 **`e16505753bd82a0d`**；legacy `GTBoxRgssRun` rc **-2013** |
| 注入日志 | “嵌入首帧等待 15078ms（luma=177.4）”“注入桥开始（HeNTeRia Chronicles，PID 64572）”“画面稳定检测 luma=177.5 streak=2 waitMs=571”“探针已附加（gameHwnd=0x1811FE，RGSS300/301 双库探针，HMAC-SHA256 会话 e16505753bd82a0d）”“30s 稳定等待完成 luma=177.3”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）” |
| 非脚本分支 | 数据目录无 `*.cmd` 文件；无 `Scripts.gtbox.rvdata2`；`bridge-audit.jsonl` 仅 attach 与 disable_skip（会话 e16505753bd82a0d；传送不写 action 审计） |
| 关闭 | `hostTestExit=0`、`wmClose=true`、elapsed **185.71s**、无残留进程；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55 |

## 2. 现象与边界分析

- **HeNTeRia 的 Skip Intro 地图不是自由地图**：r501/r503 到达的 map221 中，`cells` 全为 `'0'`（可通行 0/625），且玩家位置 (10,13) 存在自动事件 EV001（`trigger=3`、`pages=1`、可触发）；它更像引导/跳过开场用的专用事件地图。
- 本轮 X/Y=12/12 已真实写入并读回，Toast 显示“已通过 RGSS 注入传送”（`inject.Eval(...)` 返回 0），但 live-map 与覆盖层仍为 (10,13)，目标 (12,12) 并未到达。该结果与 Round377 的 rux（开场对话/事件占用）同类：**注入调用成功 ≠ 玩家真实迁移完成**；且 map221 连可通行格都没有，不能作为传送成功的正常地图状态。
- 未进一步判定 `reserve_transfer` 是被自动事件阻塞，还是被地图/事件逻辑覆盖/清除；也未尝试其它可自由行走的 HeNTeRia 地图。本轮不将 HeNTeRia 传送记为通过。

## 3. 与其他样本对照

| 样本 | 地图/状态 | 真实 UI 操作 | 结果 |
|---|---|---|---|
| sayoko（r505） | map96「D 标题」，启动即自由地图，17×13 可通行 136/221，初始 (1,0) | 地图页 X/Y=8/7 → 点击传送到坐标 | **通过**：Toast 成功、overlay UIA“X 8, Y 7”、live-map (1,0)→(8,7) |
| rux（r506） | map3「冒険者ギルド」，开场长对话/事件占用，初始 (20,9) | 地图页 X/Y=10/5 → 点击传送到坐标；ENTER 12/30 次尝试推进 | **未通过**：Toast 成功但玩家仍 (20,9) |
| HeNTeRia（r507，本轮） | map221「Skip Intro」，0/625 可通行、EV001 自动事件，初始 (10,13) | 地图页 X/Y=12/12 → 点击传送到坐标 | **未通过**：Toast 成功但玩家仍 (10,13) |

- 结论：当前 GTBox 地图页传送的**成功验收仅覆盖 sayoko 自由地图一次**；rux/HeNTeRia 的启动/开场流程尚未到达可自由行走的正常地图状态，需后续先到达自由地图后再复验传送。
- 待评估的产品侧改进（未实施，承接 Round377）：`TeleportRgssMapAsync` 的 Toast 成功仅依据 `inject.Eval` 返回 0；建议增加坐标/地图读回核对、事件忙碌或非自由地图时的明确提示/排队，避免误导。

## 4. 产物与清理

- `r507/summary.json`（`outcome=boundary_not_moved`）、`hent-map-teleport-result.json`、`host-run.out.txt`、`run.out.txt`、`host-data-log-*.log`、`bridge-audit.jsonl`、`live-map/27bc7857…json`、`runner-evidence/`。
- `map-01-open`、`map-02-map-tab`、`map-03-values`、`map-04-after-click`、`map-05-after-teleport` PNG+UIA；`map-scroll-01-uia.json`；`edit-values-after-type.json`；`nav-*`；`hent_map_teleport_audit.py`、`uia-edit-values.ps1`、`run-host-test.ps1`、`uia-dump.ps1`、`manifest-sha256.txt`（39 文件）。
- 清理：`new-engines2/data|home|evidence/hent-h18725-r432-hent-18914-teleport` 已清理；HeNTeRia 副本由游戏自身更新 `Game.ini` 时间戳（原配置不变），GTBox 空缓存 `{}` 已移除；无 `Scripts.gtbox.rvdata2`；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 本轮未改产品/探针/H；未 Release/未签名；非推送节点（下一 Round385）。
