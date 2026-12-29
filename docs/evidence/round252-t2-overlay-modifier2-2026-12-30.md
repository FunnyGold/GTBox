# Round109 证据（注入主线，T2）：悬浮层 RGSS 修改器全按钮真机验收 + inGame 就绪判定 + rux/HeNTeRia 回归（1.88.74）

日期：2026-12-29 23:xx–2026-12-30 00:xx（Asia/Shanghai）
轮次：Round 109（goal round 111；承接 Round108；非推送节点，下次 Round115）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r252-t2-overlay-modifier2`
版本：**1.88.74**（产品提交 `e83c7c33`；H 安装 `1.88.74+e83c7c333826cf63e527a219e14400afaf205511`）
本轮性质：**注入主线（T2）**，用户重定口径不变：作弊验收必须经 GTBox 悬浮层 UI 按钮 → 注入桥 → 真实状态回读；游戏内 F8/脚本安装不计入。

## 1. 本轮目标与实现

目标：①补测 Round108 未真机点击的悬浮层“穿墙/不遇敌”按钮；②补齐标题画面/未进入游戏时的就绪判定，防 rux/HeNTeRia 标题画面按钮可点但改空对象；③rux/HeNTeRia 回归。

实现（1.88.74，提交 `dde5131a` → `4be2b98c` → `e83c7c33`，最终 `e83c7c33`）：
- `RgssModifier.BuildStateRuby` 增加 `inGame` 字段：`_ingame = (_map && _mid > 0 ? true : false)`。
  - 踩坑：VX Ace 启动时 `$game_party/$game_map/$game_player` 空对象已存在，不能用对象存在性判断；标题画面 `$game_map.map_id=0` 才是可靠判据（首版 `dde5131a` 用对象存在性，rux 标题画面仍 inGame=true → `4be2b98c` 改用 map_id>0）。
- `ParseState` 读取 `inGame`；`RuntimeModifierState` 新增 `InGame`。
- 悬浮层 `RefreshModifierStateAsync`：`Ok && InGame` 才启用 RGSS 按钮；`InGame=false` 时显示 `等待进入游戏（标题画面/尚未开始游戏）… 进入后可修改 金币/无敌/穿墙/不遇敌/移速` 并禁用按钮。
- `SelfTest.RgssModifier.cs` 同步断言（`inGame` 字段、`_mid > 0`、title 状态 inGame=false）；`e83c7c33` 修正断言（曾误写 `map_id.to_i > 0`）。
- 版本 bump 1.88.74（六文件）。

## 2. 真机验收 A：sayoko 悬浮层全部 8 按钮（`r109-sayoko-overlay-modifier`，H 1.88.74+4be2b98c…，inject=1，无游戏内按键/无脚本安装）

条件：`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`、隔离 data/APPDATA、junction；实点悬浮球(1546,216)→UIA 点“修改”tab(1297,279)；UIA 元素坐标真实鼠标点击各按钮。

| 步骤 | 点击按钮（坐标） | 悬浮层状态文本（UIA） | 独立 RGSSEval 读回真实变量 |
|---|---|---|---|
| 基线 | — | `金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项` | gold=0, god=false, speed=1, wall=false, noenc=false |
| 1 | `金钱 +10000` (1199,355) | `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 0 项` | **gold=10000** |
| 2 | `无敌` (1263,368) | `金币 10,000 · 无敌 开 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 1 项` | **god=true** |
| 3 | `移速 2×` (1470,368) | `金币 10,000 · 无敌 开 · 穿墙 关 · 不遇敌 关 · 移速 2× · … · 已修改 2 项` | **speed=2**, god=true |
| 4 | `穿墙` (1306,368) | `金币 10,000 · 无敌 开 · 穿墙 开 · 不遇敌 关 · 移速 2× · … · 已修改 3 项` | **wall=true** |
| 5 | `不遇敌` (1354,368) | `金币 10,000 · 无敌 开 · 穿墙 开 · 不遇敌 开 · 移速 2× · … · 已修改 4 项` | **noenc=true**, wall=true |
| 6 | `全部恢复默认` (1199,398) | `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 0 项` | **gold=10000 保留**, god=false, speed=1, wall=false, noenc=false |

- 落盘日志（data logs）：
  ```
  RGSS: 悬浮层修改器：金钱 +10000 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）
  RGSS: 悬浮层修改器：无敌开关 已执行（…RGSSEval=0；未写脚本）
  RGSS: 悬浮层修改器：移速 2× 已执行（…RGSSEval=0；未写脚本）
  RGSS: 悬浮层修改器：穿墙开关 已执行（…RGSSEval=0；未写脚本）
  RGSS: 悬浮层修改器：不遇敌开关 已执行（…RGSSEval=0；未写脚本）
  RGSS: 悬浮层修改器：全部恢复默认（无敌/穿墙/不遇敌/移速） 已执行（…RGSSEval=0；未写脚本）
  ```
- host-test exit 0；无残留；无 Scripts/Game.ini 改动；sayoko 清单 4086 文件/450,027,368B `same=true`（`sayoko-manifest-compare-after-round109.json`）。
- 证据：`r252-t2-overlay-modifier2\run\overlay-modifier-result.json`、`run\ov-*.png`、`run\markers\*.txt`、`overlay-modifier.out.txt`、宿主证据 `...\evidence\sayoko-h18725-r109-sayoko-overlay-modifier\`。

## 3. 真机验收 B：rux / HeNTeRia 回归 + 标题画面 inGame 判定

### rux（`r109-rux-title-state2`，audit `r252-t2-overlay-modifier2\rux-title2`）
- `injectionLoaded=true`，`loadedAtSec=81.1`（注入桥正常加载，首帧等待/回归正常）；实点悬浮球→点“修改”tab；
- UIA：8 个按钮（金钱 +10000/无敌/穿墙/不遇敌/移速 1×/2×/4×/全部恢复默认）全部 `enabled=false`；
- 状态文本：`等待进入游戏（标题画面/尚未开始游戏）… 进入后可修改 金币/无敌/穿墙/不遇敌/移速`；exit 0、无残留。
- 修复前对照（`r109-rux-title-state`，`dde5131a`）：标题画面显示 `金币 0 · … · 地图 0 (0,0) · 已修改 0 项` 且按钮 enabled=true（空 Game 对象误判）→ 已修为 map_id>0。

### HeNTeRia（`r109-hent-title-state`，audit `r252-t2-overlay-modifier2\hent-title`）
- `injectionLoaded=true`，`loadedAtSec=78.3`；UIA 8 个按钮全部 `enabled=false`；状态 `等待进入游戏（标题画面/尚未开始游戏）…`；exit 0、无残留。

## 4. 清单、门禁与状态

- 三游戏完整清单逐文件一致：sayoko **4086/450,027,368B**、rux **1965/518,701,725B**、HeNTeRia **292/274,799,599B**（`r252-t2-overlay-modifier2\*-manifest-compare-after-round109.json`，均 same=true）。
- Debug selftest **1783/1783 PASS**（`r252-t2-overlay-modifier2\selftest-debug2\logs\selftest-20261229-235514.log`）。
- H selftest **1782/1782 PASS**（`r252-t2-overlay-modifier2\verify\h-selftest\logs\selftest-20261230-000331.log`）。
- H CLI bridge：PID 18520、`echo:h-r109`、targetExit 0、301ms（`verify\cli-bridge.out.txt`）。
- H 安装：`1.88.74+e83c7c333826cf63e527a219e14400afaf205511`；E dist 复制 1.88.74、移除 1.88.69，保留 **1.88.70–1.88.74 五版**。
- 产品提交：`dde5131a` → `4be2b98c` → `e83c7c33`；非推送节点：远端 main 仍 `a6400f84c568523216a32fc67860ab730f0dab64`；下次 Round115。

## 5. 边界与下一步

- 本轮 sayoko 全部 8 个悬浮层按钮真机验收通过；rux/HeNTeRia 只验证“注入加载 + 标题画面按钮禁用/等待进入游戏”，尚未进入实际游戏流程点击修改器按钮（rux 开场命名/对话 busy 仍未打通可操作 Scene_Map 的宿主/悬浮层验收）。
- 仍走 `RgssInjectionClient.Eval` + 状态 JSON 回读；未接统一 G1 桥/会话 token/HMAC 审计；`RgssInjectionClient` 无卸载；看门狗“探针导致黑屏”未真实触发。
- 下一步 Round110（T2 收尾方向）：①评估/设计 RGSS 桥接统一 G1 桥/会话 token/HMAC 审计（把 `RgssInjectionClient` 的 Eval/状态回读纳入 G1 会话或明确边界）；②`RgssInjectionClient` 卸载边界评估；③看门狗真实触发路径；④rux 进入可操作 Scene_Map 后的悬浮层修改器验收；⑤T3（MZ CDP + G4.1）规划；⑥Round115 推送前保持 G/E clean、ff 同步与收尾。

## 6. 证据文件清单

- 审计根 `G:\AI\DeepSeek\gtbox-audit-20261224\r252-t2-overlay-modifier2\`：
  - `run\overlay-modifier-result.json`、`run\ov-*.png`、`run\markers\*.txt`、`overlay-modifier.out.txt`、`run\host-run.out.txt`
  - `rux-title2\title-state-result.json`、`rux-title2\uia-2.json`、`rux-title2\ov-open.png`、`rux-title2.out.txt`
  - `hent-title\title-state-result.json`、`hent-title\uia-2.json`、`hent-title\ov-open.png`、`hent-title.out.txt`
  - `selftest-debug2\logs\selftest-20261229-235514.log`、`verify\h-selftest\logs\selftest-20261230-000331.log`、`verify\cli-bridge.out.txt`
  - `{sayoko,rux,hent}-manifest-compare-after-round109.json`、`publish*.log`、`setup*.log`
- 宿主证据：`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\evidence\sayoko-h18725-r109-sayoko-overlay-modifier\`、`rux-h18725-r109-rux-title-state2\`、`hent-h18725-r109-hent-title-state\`
- 数据日志：`...\data\sayoko-h18725-r109-sayoko-overlay-modifier\logs\gtbox-20261229.log`（悬浮层修改器 6 条执行日志）
