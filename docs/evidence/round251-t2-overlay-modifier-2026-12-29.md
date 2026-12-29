# Round108 证据（注入主线，T2）：VX Ace 悬浮层作弊工具经注入桥生效 + 真实状态回读（1.88.73）

日期：2026-12-29（Asia/Shanghai）
轮次：Round 108（goal round 110；承接 Round107 需求重定；非推送节点，下次 Round115）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r251-t2-overlay-modifier`
版本：**1.88.73**（产品提交 `c2df2a11`；H 安装 `1.88.73+c2df2a11e2081fa89aad8c569e0f7d149e9aad5d`）
本轮性质：**注入主线（T2）**，按用户 2026-12-29 20:xx 需求重定：**作弊测试必须通过 GTBox 自身悬浮层 UI 按钮操作 → 注入桥驱动游戏 → 读回真实状态**；游戏内 F8 面板/脚本安装/外部 audit 只作辅助或非注入分支。

## 1. 需求与验收口径（用户重定）

- 操作入口必须是 **GTBox 悬浮层（“修改/作弊”页）上的真实控件**（真实鼠标点击/UIA 触发）；不接受在游戏内按 F8/方向键操作 Ruby 面板、不接受脚本安装、不接受外部 audit 直接 RGSSEval 作为操作。
- 必须由宿主经已加载的注入探针（`RgssInjectionClient.Eval` → `GTBoxRgssProbe32.dll` `GTBoxRgssRssRun`）在 Game.exe 主线程执行；回读真实游戏状态；记录“操作入口=哪个 UI 控件、注入桥调用证据、真实状态读回值”。

## 2. 实现内容（1.88.73）

- `src/GTBox.Core/Engines/RgssModifier.cs`（新增）：
  - 动作：`gold_add_10000` → `$game_party.gain_gold(10000)`；`toggle_god`/`toggle_wall`/`toggle_no_encounter` → `::GTBoxCheats.god/noclip/no_encounter = !...`；`speed_set:1/2/4` → `::GTBoxCheats.speed = n`；`restore_all` → 关闭 无敌/穿墙/不遇敌、移速=1；未知/越界拒绝。
  - 状态 Ruby：只读 `$game_party.gold`、`::GTBoxCheats.god?/noclip?/no_encounter?/speed`、`$game_map.map_id`、`$data_mapinfos[...].name`、`$game_player.x/y`、`modifiedCount`，写 JSON 到宿主数据目录。
  - `RuntimeModifierState` 扩展 RGSS 字段（IsRgss/Gold/God/Wall/NoEncounter/Speed/MapId/MapName/PlayerX/PlayerY）。
- `src/GTBox.App/RgssInjectionClient.cs`：`Eval` 加串行锁（单脚本缓冲/窗口子类化不可并发）。
- `src/GTBox.App/NativeHostWindow.xaml.cs`：
  - `ExecuteRgssModifierAsync`：仅 `_rgssInject` 已加载时经 `Eval` 执行；未就绪返回“RGSS 注入桥未就绪…（不会回退为安装作弊脚本）”；串行（`_rgssModifierBusy`）；日志 `悬浮层修改器：…已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`。
  - `ReadRgssModifierStateAsync`：经 `Eval` 让游戏写 `data\tmp\rgss-modifier-<gameId>.json` → 宿主读/解析；失败返回可读错误。
  - `EnsureOverlay` 为 VX Ace 传 `modifierExecute/modifierState` + `rgssModifier: true`；文案/能力更新（`运行时注入 ✓（悬浮层修改器）`；F8 降辅助、脚本安装兼容备选）。
- `src/GTBox.App/Views/ConstructivistHostOverlayWindow.cs`：`rgssModifier` 模式按钮（金钱 +10000/无敌/穿墙/不遇敌/移速 1×/2×/4×/全部恢复默认）；状态行（金币/无敌/穿墙/不遇敌/移速/地图/坐标/已修改项数）；未就绪时按钮禁用；状态不可用显示错误。
- `SelfTest.RgssModifier.cs` 6 项新检查；`SelfTest.cs` 注册 `TestRgssModifier()`。
- 1.88.73 bump（六文件）。

## 3. 调试过程（r251 审计目录内 4 次真机 run + 1 次未注入探针）

| 运行 | 结果 | 发现/修复 |
|---|---|---|
| probe-uia（无注入） | UIA 标题找不到 → 改 `FromHandle`；`uia-dump.ps1` 缺 BOM 解析失败 → 加 BOM | 悬浮层 10px 小字 OCR 不可靠 → 用 UIA 元素 Name+屏幕坐标真实点击 |
| run1 | run1 打开悬浮层但 OCR 未找到“修改” tab → 中止，清理残留 | 确认 tab 位于 UIA：`修改` rect(1286,272,22,14) |
| run2 | 已点 金钱/无敌/移速/恢复 但值不变；UIA 状态“修改器状态不可用：NoMethodError: undefined method `name' for #<Game_Map>” → 按钮被禁用 | `$game_map.name` 不存在 → 改用 `$data_mapinfos[$game_map.map_id].name`；提交 `4b6585a7` |
| run3 | 状态 OK、按钮可用；无敌/移速/恢复成功；**金钱仍 0**，日志 RGSSEval=6 | VX Ace `Game_Party#gold` 只读 → 改 `gain_gold(10000)`；提交 `c2df2a11` |
| run4 | **全部成功**（见 §4） | — |
| probe-noinject | `GTBOX_RGSS_INJECT=0`：修改页 8 按钮 UIA `enabled=False`、状态“等待 RGSS 注入桥就绪（GTBOX_RGSS_INJECT=1）”、点击无效果 | 未注入/未就绪不假成功、不回退脚本安装 |

## 4. 真机验收 A：sayoko 宿主嵌入悬浮层按钮作弊（`r108-sayoko-overlay-modifier4`）

条件：H1.88.73+c2df2a11…、`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`、隔离 data/APPDATA、junction；**全程无游戏内按键、无脚本安装**。

操作与结果（`run4\overlay-modifier-result.json`、`run4\ov-*.png`、`run4\overlay-uia.json`、`overlay-modifier4.out.txt`）：

1. **打开悬浮层**：实点悬浮球中心 (1546,216)（rect 1514,194,1578,238）→ 覆盖层展开 rect 1148,194,1578,754（430×560）。
2. **点“修改”tab**：UIA 元素 `修改` 中心 (1297,279) 真实点击；UIA 读取修改页：`QUICK MODIFIER · 快速修改`、状态 `金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项`、按钮 `金钱 +10000 / 无敌 / 穿墙 / 不遇敌 / 移速 1× / 移速 2× / 移速 4× / 全部恢复默认`。
3. **独立基线（RGSSEval 只读 marker，仅核验）**：gold=0、god=false、speed=1。
4. **点 `金钱 +10000`**（UIA 元素中心 (1199,355)）：
   - 悬浮层状态文本：`金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项`；
   - 独立读回：**gold=10000**；日志：`悬浮层修改器：金钱 +10000 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`。
5. **点 `无敌`**（1263,368）：状态 `金币 10,000 · 无敌 开 · … · 已修改 1 项`；独立读回 **god=true**；日志“无敌开关 已执行…RGSSEval=0”。
6. **点 `移速 2×`**（1470,368）：状态 `金币 10,000 · 无敌 开 · … · 移速 2× · … · 已修改 2 项`；独立读回 **speed=2, god=true**；日志“移速 2× 已执行…RGSSEval=0”。
7. **点 `全部恢复默认`**（1199,398）：状态 `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 0 项`；独立读回 **gold=10000（保留）, god=false, speed=1**；日志“全部恢复默认（无敌/穿墙/不遇敌/移速） 已执行…RGSSEval=0”。
8. **结束**：WM_CLOSE 宿主 → host-test exit 0；无残留进程；无脚本文件写入（Scripts.rvdata2/Game.ini 不动；sayoko 完整清单 4086 文件/450,027,368B `same=true`，`sayoko-manifest-compare-after-round108.json`）。

落盘日志摘录（data logs）：
```
[22:20:14] RGSS: 嵌入首帧等待完成：15072ms 后 luma=205.3（纯等待期未采样/未发送输入，游戏自行渲染）
[22:20:49] RGSS: 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）
[22:21:00] RGSS: 悬浮层修改器：金钱 +10000 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）
[22:21:06] RGSS: 悬浮层修改器：无敌开关 已执行（…RGSSEval=0；未写脚本）
[22:21:11] RGSS: 悬浮层修改器：移速 2× 已执行（…RGSSEval=0；未写脚本）
[22:21:16] RGSS: 悬浮层修改器：全部恢复默认（无敌/穿墙/不遇敌/移速） 已执行（…RGSSEval=0；未写脚本）
```

> 说明：独立 RGSSEval marker 仅作为第三方核验真实游戏变量；**操作入口全部是 GTBox 悬浮层控件**（UIA 元素坐标 + 真实鼠标点击），注入桥执行日志来自 GTBox 自身。

## 5. 真机验收 B：未注入对照（`r108-overlay-noinject`，`GTBOX_RGSS_INJECT=0`）

- 打开悬浮层→点“修改”tab：UIA 读到状态 `修改器状态不可用：等待 RGSS 注入桥就绪（GTBOX_RGSS_INJECT=1）`；
- 8 个修改器按钮 UIA 均为 `enabled=False`；脚本尝试点击已禁用的“金钱 +10000”后状态保持不可用（不假成功）；
- 作弊说明文案：`…如需修改器/实时地图，请显式设置环境变量 GTBOX_RGSS_INJECT=1 后重启游戏（启用后使用 GTBox 悬浮层“修改”页，无需游戏内按 F8）；或安装下方“作弊脚本”（非注入兼容备选）。`
- 证据：`probe-noinject\uia-probe-result.json`、`probe-noinject\ov-uia-probe.png`、`probe-noinject.out.txt`。

## 6. 门禁与状态

- Debug selftest **1783/1783 PASS**（`r251-t2-overlay-modifier\selftest-debug2\logs\selftest-20261229-222901.log`；新增 6 项 RGSS 悬浮层修改器检查）。
- H1.88.73 selftest **1782/1782 PASS**（`...\verify\h-selftest\logs\selftest-20261229-222514.log`）。
- H CLI bridge：PID 49008、`echo:h-r108`、targetExit 0、358ms（`verify\cli-bridge.out.txt`）。
- H 安装：`1.88.73+c2df2a11e2081fa89aad8c569e0f7d149e9aad5d`。
- 产品提交：`ef784e5d`（功能+selftest）→ `4b6585a7`（地图名）→ `c2df2a11`（gain_gold）。
- E dist：复制 1.88.73（Setup/zip/win-x64），移除 1.88.68，保留 **1.88.69–1.88.73 五版**。
- 非推送节点：远端 main 仍 `a6400f84c568523216a32fc67860ab730f0dab64`；下次 Round115。

## 7. 边界与下一步

- 本轮真机仅 sayoko；rux/HeNTeRia 未重跑（沿用 Round106 回归基线）。悬浮层“穿墙/不遇敌”按钮本轮未真机点击（Ruby 动作由 selftest 覆盖）；“金钱/无敌/移速/全部恢复默认”已真机验收。
- 仍走 `RgssInjectionClient.Eval` + 状态文件回读；未接统一 G1 桥/会话 token/HMAC 审计；`RgssInjectionClient` 无卸载路径；看门狗“探针黑屏”未真实触发。
- 下一步 Round109：①补测悬浮层“穿墙/不遇敌”按钮与 rux/HeNTeRia 回归（或选一轮做 rux 可操作 Scene_Map 的悬浮层修改器）；②T2 收尾：RGSS 桥接统一 G1 桥/会话 token/HMAC 审计、卸载边界评估、看门狗真实触发评估；③T3（MZ CDP 完整产品 + G4.1）规划；④每轮更新 docs/证据/交接/目标/路线图/计划与 Goal objective；⑤Round115 推送。

## 8. 证据文件清单

- 审计根 `G:\AI\DeepSeek\gtbox-audit-20261224\r251-t2-overlay-modifier\`：
  - `run4\overlay-modifier-result.json`、`run4\ov-00-before.png`、`ov-01-open.png`…`ov-06-restore-after-click.png`、`run4\markers\*.txt`
  - `overlay-modifier4.out.txt`、`run4\host-run.out.txt`
  - `probe-noinject\uia-probe-result.json`、`probe-noinject\ov-uia-probe.png`、`probe-noinject.out.txt`
  - `selftest-debug2\logs\selftest-20261229-222901.log`、`verify\h-selftest\logs\selftest-20261229-222514.log`、`verify\cli-bridge.out.txt`
  - `sayoko-manifest-compare-after-round108.json`、`publish*.log`、`setup*.log`
- 宿主证据：`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\evidence\sayoko-h18725-r108-sayoko-overlay-modifier4\`（timeline/result/PNG/OCR/log）与 `...\sayoko-h18725-r108-overlay-noinject\`
- 数据日志：`...\data\sayoko-h18725-r108-sayoko-overlay-modifier4\logs\gtbox-20261229.log`（含悬浮层修改器执行日志）
