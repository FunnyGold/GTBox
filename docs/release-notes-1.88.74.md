# GTBox 1.88.74 发布说明（Round109，本地，未推送/未 Release/未签名）

日期：2026-12-30（Round109 跨 2026-12-29 23:xx–12-30 00:xx）
性质：**注入主线**（T2：悬浮层 RGSS 修改器补全真机验证——穿墙/不遇敌 + 标题画面 `inGame` 就绪判定 + rux/HeNTeRia 回归）
上次 GitHub 推送：Round105（`a6400f84`）；下次推送节点：Round115。

## 变更（提交 `e83c7c33`；`dde5131a` → `4be2b98c` → `e83c7c33`）

1. **RGSS 悬浮层修改器增加 `inGame` 就绪判定（`RgssModifier` / `RuntimeModifierState` / 悬浮层）**
   - 状态 Ruby 增加 `inGame`：`$game_map && $game_map.map_id > 0`（VX Ace 启动时 `$game_party/$game_map/$game_player` 空对象已存在，不能用对象存在性判断；标题画面 `map_id=0`）。
   - `ParseState` 读取 `inGame`；悬浮层在 `Ok && InGame` 时才启用 RGSS 修改器按钮；未进入游戏时显示 `等待进入游戏（标题画面/尚未开始游戏）… 进入后可修改 金币/无敌/穿墙/不遇敌/移速`，按钮禁用（防止标题画面点击改到空对象/误导）。
   - selftest 断言同步（仍 6 项：Debug **1783/1783**、H **1782/1782**）。
2. 版本号 bump 到 1.88.74（六文件）。

## 真实验收（H 1.88.74+e83c7c33…，`GTBOX_RGSS_INJECT=1`，`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`，无游戏内按键/无脚本安装）

### A. sayoko：悬浮层全部 8 个按钮真机验证（`r109-sayoko-overlay-modifier`，audit `r252-t2-overlay-modifier2\run`）

基线（独立 RGSSEval 读回）：gold=0、god=false、speed=1、wall=false、noenc=false。
通过 UIA 元素屏幕坐标真实鼠标点击 GTBox 悬浮层按钮：

| 点击的悬浮层按钮（坐标） | 悬浮层状态文本（UIA） | 独立 RGSSEval 读回 |
|---|---|---|
| `金钱 +10000` (1199,355) | `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项` | gold **10000** |
| `无敌` (1263,368) | `金币 10,000 · 无敌 开 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 1 项` | god **true** |
| `移速 2×` (1470,368) | `金币 10,000 · 无敌 开 · 穿墙 关 · 不遇敌 关 · 移速 2× · … · 已修改 2 项` | speed **2**, god=true |
| `穿墙` (1306,368) | `金币 10,000 · 无敌 开 · 穿墙 开 · 不遇敌 关 · 移速 2× · … · 已修改 3 项` | wall **true** |
| `不遇敌` (1354,368) | `金币 10,000 · 无敌 开 · 穿墙 开 · 不遇敌 开 · 移速 2× · … · 已修改 4 项` | noenc **true**, wall=true |
| `全部恢复默认` (1199,398) | `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 0 项` | gold **10000 保留**, god=false, speed=1, wall=false, noenc=false |

- 落盘日志 6 条 `悬浮层修改器：…已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`（金钱/无敌开关/移速 2×/穿墙开关/不遇敌开关/全部恢复默认）。
- host-test exit 0；无残留；无 Scripts/Game.ini 改动；sayoko 完整清单 **4086/450,027,368B same=true**。

### B. rux / HeNTeRia 回归 + 标题画面就绪判定

- **rux**（`r109-rux-title-state2`）：注入桥已加载（loadedAtSec=81.1）；悬浮层“修改”页 8 个按钮 UIA 全部 `enabled=False`，状态 `等待进入游戏（标题画面/尚未开始游戏）… 进入后可修改 金币/无敌/穿墙/不遇敌/移速`；exit 0、无残留。
- **HeNTeRia**（`r109-hent-title-state`）：注入桥已加载（loadedAtSec=78.3）；同样 8 按钮禁用 + 等待进入游戏提示；exit 0、无残留。
- 说明：首次 rux 对照（`r109-rux-title-state`，修 `inGame` 前）在标题画面按钮为 enabled 且状态 `金币 0 · … · 地图 0 (0,0)`——原因是 VX Ace 启动时已有空 `$game_party/$game_map/$game_player` 对象；改为 `map_id > 0` 后正确禁用。

### C. 清单与门禁
- 三游戏完整清单逐文件一致：sayoko **4086/450,027,368B**、rux **1965/518,701,725B**、HeNTeRia **292/274,799,599B**（`r252-t2-overlay-modifier2\*-manifest-compare-after-round109.json`，均 same=true）。
- Debug selftest **1783/1783 PASS**（`r252-t2-overlay-modifier2\selftest-debug2\logs\selftest-20261229-235514.log`）。
- H selftest **1782/1782 PASS**（`r252-t2-overlay-modifier2\verify\h-selftest\logs\selftest-20261230-000331.log`）。
- H CLI bridge：PID 18520、`echo:h-r109`、targetExit 0、301ms。
- H 安装：`1.88.74+e83c7c333826cf63e527a219e14400afaf205511`；E dist 保留 **1.88.70–1.88.74 五版**（移除 1.88.69）；G/E 同步 clean；未 push（远端 main 仍 `a6400f84…`，下次 Round115）。

## 边界

- sayoko 全部 8 个悬浮层按钮已真机点击验收；rux/HeNTeRia 本轮真机只验证“注入加载 + 标题画面修改器禁用/等待进入游戏”，未进入实际游戏流程点击修改器按钮。
- 仍走 `RgssInjectionClient.Eval` + 状态 JSON 文件回读；未接统一 G1 桥/会话 token/HMAC 审计；`RgssInjectionClient` 无卸载路径；看门狗“探针导致黑屏”未真实触发。
- 未 Release、未签名、未推送（下次 Round115）。
