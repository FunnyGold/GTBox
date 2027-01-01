# Round377 证据：H1.89.14 rux 悬浮层“地图”页传送尝试与边界（开场对话/事件占用下玩家坐标未变化）

- 日期：2027-01-01
- 轮次：Round377（goal round 376 自动轮；审计 **r506**）
- 结论先行：**本轮 rux 地图页传送未通过（玩家坐标未变化），按边界/未通过记录**。操作入口与注入桥调用均为真实 UI 路径（X/Y 输入 10/5 经 UIA 值读回确认、Toast“已通过 RGSS 注入传送”），但 rux 新游戏开场对话/事件占用状态下 `reserve_transfer(3,10,5,direction)` 后玩家仍为 (20,9)。**不把 rux 传送计为成功**；当前已通过的传送验收仅 sayoko（Round376/r505）。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r506-t2-rgss-rux-map-teleport-18914`（manifest **91** 文件全部一致；含 `fail1..fail4` 调试现场、最终 run 产物、live-map、runner-evidence）。

## 1. 最终 run 结果（r432-rux-18914-teleportf，非通过）

| 项 | 值 |
|---|---|
| 样本/地图 | rux 「鲁克斯利亚遗迹」RPG Maker VX Ace；map3「冒険者ギルド」25×20（可通行 285/500；事件 18 个/可触发 5 个） |
| 操作入口 | GTBox 覆盖层“地图”标签 → 滚轮 6 次 → X Edit（ControlType.Edit，1171,686,48×34）Ctrl+A 输入 `10`，Y Edit（1237,686,48×34）Ctrl+A 输入 `5` → 真实点击「传送到坐标」（中心 1331.5,703） |
| UIA 输入值读回 | `[{'value':'10','isReadOnly':false,'x':1171,'y':686,'offscreen':false},{'value':'5','isReadOnly':false,'x':1237,'y':686,'offscreen':false}]` |
| Toast/UIA | `已通过 RGSS 注入传送`（UIA 命中标题、footer、Toast 三项） |
| live-map 传送前 | `id=3,name=冒険者ギルド,width=25,height=20,player={x:20,y:9,d:8},waiting=false,ok=true`（`f1017ad9…json`） |
| live-map 传送后 | **仍为 `player={x:20,y:9,d:8}`**（点击后 3s 读取；`movedTo_10_5=false`） |
| 覆盖层 UIA 地图文本（后） | `地图：冒険者ギルド（#3） / 尺寸：25 × 20 · 可通行 285/500 / 玩家：X 20, Y 9 · 朝向 上 / 事件：18 个，其中当前可触发 5 个` |
| 进程/会话 | host PID **71784**（`H:\Game\Other\GTBox\GTBox.exe`）；game PID **38244**（`...\new-engines2\games\rux\Game.exe`，创建 **2027-01-01 21:55:28**）；probe `GTBoxRgssProbe32-0550FE354F4B.dll` base **240,386,048（0x0E540000）**；HMAC 会话 **`7c9b846d248d079f`**；legacy `GTBoxRgssRun` rc **-2013** |
| 注入日志 | “嵌入首帧等待 15077ms（luma=126.3）”“注入桥开始（PID 38244）”“画面稳定检测 luma=126.3 streak=2 waitMs=570”“探针已附加（gameHwnd=0x91350，RGSS300/301 双库探针，HMAC-SHA256 会话 7c9b846d248d079f）”“30s 稳定等待完成 luma=126.1”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）” |
| 非脚本分支 | 数据目录无 `*.cmd` 文件；无 `Scripts.gtbox.rvdata2`；`bridge-audit.jsonl` 仅 attach 与 disable_skip（会话 7c9b846d248d079f；传送不写 action 审计） |
| 关闭 | `hostTestExit=0`、`wmClose=true`、elapsed **245.21s**、无残留进程；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55 |

## 2. 现象与边界分析

- **导航**：真实按键 UP+ENTER 进新游戏 → 姓名输入（点击「決定」）→ 进入 Scene_Map（map3）；`hostRestored=true`、`mapReady=true`。历史与产品记录显示 rux 新游戏后处于**开场长对话**（“行会职员第一次来这里吗？”等）且 `$game_message.busy?`。
- **尝试推进**：在 UIA 输入前分别用真实 ENTER 推进 **12 次**（fail4）与 **30 次**（最终 run，每次 0.9s）；两次结果显示输入值正确（10/5）、Toast 成功，但 live-map/overlay 玩家坐标均保持 **(20,9)**，没有迁移到 (10,5)，也没有迁移到其它坐标。
- **结论边界**：`TeleportRgssMapAsync` 的 Toast “已通过 RGSS 注入传送”仅由 `inject.Eval(...)` 返回 0 决定（`NativeHostWindow.xaml.cs` L544–561）；它**不代表 `reserve_transfer` 已完成场景迁移**。在 rux 当前开场对话/事件占用状态下，传送请求未产生可见坐标变化（未能确认是对话页数不足、事件 busy 阻止 `Game_Player#update`，还是其它游戏状态原因）。因此：
  - **rux 地图页传送：未通过/待后续验证**；
  - **可改进点（产品侧，未实施）**：传送后核对真实状态（坐标/地图读回）再报成功，或在事件忙碌时明确提示/排队；当前 Toast 语义会让人误以为已传送。本轮未改产品代码。
- 对照：Round376 的 sayoko map96（启动即自由地图、无开场事件占用）用同一套 UI 路径成功从 (1,0) 传送到 (8,7)；说明 UI 操作、X/Y 输入与传送注入链本身可用，rux 的失败属于游戏当前场景状态导致的边界。

## 3. 调试现场（fail1–fail4，均非产品崩溃）

- `fail1/`：注入检测循环在 rux 标题画面等待 live-map（标题不会生成）直到超时，随后宿主 WaitSec 到期自动关闭 → `overlay not found`；已改为检测到“注入桥已加载”即进入导航。
- `fail2/`：修复后完成 8/8 地图页操作，Toast 成功但玩家未动（启动怀疑开场对话占用；当时尚未读回 Edit 值）。
- `fail3/`：首次真实点击悬浮球后覆盖层仍折叠（rect 1514..1578）→ `地图 tab not found`；已增加最多 4 次展开重试（后续 run 第 2 次展开成功）。
- `fail4/`：读回 X/Y Edit 值 `10/5`、Toast 成功、12 次 ENTER 后玩家仍 (20,9)。
- **最终 run**：30 次 ENTER 后仍 (20,9)，`hostTestExit=0` 干净关闭；保留完整 `rux-map-teleport-result.json`、`map-*.png/uia.json`、`map-scroll-*-uia.json`、`edit-values-after-type.json`、`nav-*`、`bridge-audit.jsonl`、`host-data-log-*.log`、`live-map/`、`runner-evidence/`。
- 新增辅助脚本 `uia-edit-values.ps1`（读取 WPF Edit 的 UIA ValuePattern 值，用于证明 X/Y 输入真实生效）。

## 4. 边界与清理

- 本轮未完成 rux 地图页传送的成功验收；**当前仅 sayoko 的传送成功计入通过**，rux 记为边界/未通过；HeNTeRia 传送未尝试。
- 传送到 (10,5) 的目标格已确认可通行（r498 live-map cells='1'）；失败不是越界/不可通行。
- 清理：`new-engines2/data|home|evidence/rux-h18725-r432-rux-18914-teleport*` 全部清理；`rux\.gtbox\cache\translation-cache.json` 已移除，原件最新写入保持 2026-12-21 13:23；无 `Scripts.gtbox.rvdata2`；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 本轮未改产品/探针/H；未 Release/未签名；非推送节点（下一 Round385）。

## 5. 产物

- `r506/summary.json`（`outcome=boundary_not_moved`）、`rux-map-teleport-result.json`、`host-run.out.txt`、`run.out.txt`、`host-data-log-*.log`、`bridge-audit.jsonl`、`live-map/`、`runner-evidence/`。
- 最终 run 的 `map-01-open`、`map-02-map-tab`、`map-03-values`、`map-04-after-click`、`map-05-after-teleport` PNG+UIA；`map-scroll-01..06-uia.json`；`edit-values-after-type.json`；`nav-*`；`fail1..fail4/`。
- `rux_map_teleport_audit.py`、`uia-edit-values.ps1`、`run-host-test.ps1`、`uia-dump.ps1`；`manifest-sha256.txt`（91 文件）。
