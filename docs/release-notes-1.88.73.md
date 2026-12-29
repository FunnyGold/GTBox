# GTBox 1.88.73 发布说明（Round108，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（T2：VX Ace **悬浮层作弊工具经注入桥**——按用户需求重定，作弊操作入口必须是 GTBox 自己的悬浮层按钮 → 注入执行 → 真实状态回读；游戏内 F8/脚本安装不计入本项验收）
上次 GitHub 推送：Round105（`a6400f84`）；下次推送节点：Round115。

## 变更（产品提交 `c2df2a11`；功能提交 `ef784e5d` + 修正 `4b6585a7`/`c2df2a11`）

1. **Core 新增 `RgssModifier`（`src/GTBox.Core/Engines/RgssModifier.cs`）**
   - 动作 Ruby 构建：`gold_add_10000` → `$game_party.gain_gold(10000)`（VX Ace `gold` 无写入器）；`toggle_god` / `toggle_wall` / `toggle_no_encounter`（`::GTBoxCheats.god/noclip/no_encounter = !...`）；`speed_set:1/2/4`；`restore_all`；未知/越界动作拒绝。
   - 只读状态查询 Ruby：读真实 `$game_party.gold / ::GTBoxCheats.god? / noclip? / no_encounter? / speed / $game_map.map_id / $data_mapinfos[...].name / $game_player.x,y`，写 JSON（ok/gold/god/wall/noEncounter/speed/mapId/mapName/playerX/playerY/modifiedCount/error）到宿主数据目录。
   - `RuntimeModifierState` 扩展 RGSS 字段（IsRgss/Gold/God/Wall/NoEncounter/Speed/MapId/MapName/PlayerX/PlayerY）。
2. **`RgssInjectionClient.Eval` 串行锁**：探针只有单个脚本缓冲并临时子类化窗口，加入 `lock` 防止状态轮询/按钮动作/地图 hook 并发互踩。
3. **`NativeHostWindow`**：
   - 新增 `ExecuteRgssModifierAsync`（仅 `_rgssInject` 已加载时经 `Eval` 执行；未就绪明确失败，不回退安装脚本；串行、日志 `悬浮层修改器：…已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`）；
   - 新增 `ReadRgssModifierStateAsync`（经 `Eval` 让游戏写状态 JSON → 宿主读取解析；失败/缺失返回可读错误）；
   - `EnsureOverlay` 为 VX Ace 传入 `modifierExecute/modifierState` 并设 `rgssModifier: true`；
   - 能力/文案更新：`OverlayCapabilities` 注入后作弊能力 `运行时注入 ✓（悬浮层修改器）`；`OverlayCheatTextVxAce` 注入/等待文案以悬浮层“修改”页为主入口、F8 降为辅助、脚本安装为兼容备选。
4. **悬浮层 `ConstructivistHostOverlayWindow`**：
   - 新增 `rgssModifier` 模式：修改器区按钮为 `金钱 +10000 / 无敌 / 穿墙 / 不遇敌 / 移速 1× / 移速 2× / 移速 4× / 全部恢复默认`；
   - 状态行显示 `金币 N · 无敌 开/关 · 穿墙 开/关 · 不遇敌 开/关 · 移速 N× · 地图 id name (x,y) · 已修改 N 项`；
   - 状态不可用/未注入时 RGSS 按钮禁用（UIA enabled=False），状态显示可读错误；动作执行后刷新状态。
5. **selftest** 新增 `SelfTest.RgssModifier.cs` 6 项（动作 Ruby、非法动作、状态 Ruby、状态 JSON 解析、失败状态、悬浮层主入口文案/能力）。Debug 1777→**1783**，H 1776→**1782**。
6. 版本号 bump 到 1.88.73（六文件）。

## 真机验收（H 1.88.73+c2df2a11…，隔离 data/APPDATA，junction，无游戏内按键/无脚本安装）

### A. sayoko 宿主嵌入悬浮层按钮作弊（`r108-sayoko-overlay-modifier4`）

`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；先实点悬浮球打开覆盖层（rect 1514,194,64,44 → 1148,194,430,560），点“修改”tab（UIA：`修改` rect 1286,272,22,14，点击中心 1297,279），再用 UIA 元素坐标真实鼠标点击按钮：

| 操作（悬浮层按钮） | 悬浮层状态文本（UIA） | 独立 RGSSEval 回读真实变量 |
|---|---|---|
| 初始（注入后） | `金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项` | gold=**0**, god=**false**, speed=**1** |
| 点 `金钱 +10000`（1199,355） | `金币 10,000 · 无敌 关 · … · 已修改 0 项` | gold=**10000** |
| 点 `无敌`（1263,368） | `金币 10,000 · 无敌 开 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 1 项` | god=**true** |
| 点 `移速 2×`（1470,368） | `金币 10,000 · 无敌 开 · … · 移速 2× · … · 已修改 2 项` | speed=**2**, god=**true** |
| 点 `全部恢复默认`（1199,398） | `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 0 项` | gold=**10000**, god=**false**, speed=**1** |

- 落盘日志（data logs）：
  ```
  [22:20:14] RGSS: 嵌入首帧等待完成：15072ms 后 luma=205.3（纯等待期未采样/未发送输入，游戏自行渲染）
  [22:20:49] RGSS: 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）
  [22:21:00] RGSS: 悬浮层修改器：金钱 +10000 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）
  [22:21:06] RGSS: 悬浮层修改器：无敌开关 已执行（…RGSSEval=0；未写脚本）
  [22:21:11] RGSS: 悬浮层修改器：移速 2× 已执行（…RGSSEval=0；未写脚本）
  [22:21:16] RGSS: 悬浮层修改器：全部恢复默认（无敌/穿墙/不遇敌/移速） 已执行（…RGSSEval=0；未写脚本）
  ```
- 关闭：host-test exit 0；无残留进程；**无脚本安装/无 Scripts.rvdata2/Game.ini 改动**；sayoko 完整清单 **4086/450,027,368B same=true**。
- 独立读回仅用于核验（外部 audit 用已注入探针写 marker）；操作入口全部为 GTBox 悬浮层控件（UIA 真实点击）。

### B. 未注入/未就绪对照（`r108-overlay-noinject`，`GTBOX_RGSS_INJECT=0`）

- 打开悬浮层→“修改”页：状态文本 `修改器状态不可用：等待 RGSS 注入桥就绪（GTBOX_RGSS_INJECT=1）`；
- 8 个修改器按钮 UIA 全部 `enabled=False`（金钱 +10000/无敌/穿墙/不遇敌/移速 1×/2×/4×/全部恢复默认）；点击已禁用“金钱 +10000”后状态仍为不可用（不假成功）；
- 作弊说明文案已改为：启用后使用 GTBox 悬浮层“修改”页，无需游戏内按 F8；脚本安装为“非注入兼容备选”。

### C. 门禁与状态
- Debug selftest **1783/1783 PASS**（`r251-t2-overlay-modifier\selftest-debug2\logs\selftest-20261229-222901.log`）；
- H selftest **1782/1782 PASS**（`...\verify\h-selftest\logs\selftest-20261229-222514.log`）；
- H CLI bridge：PID 49008、`echo:h-r108`、targetExit 0、358ms；
- H 安装：`1.88.73+c2df2a11e2081fa89aad8c569e0f7d149e9aad5d`；E dist 保留 **1.88.69–1.88.73 五版**（移除 1.88.68）；G/E 同步 clean；未 push（远端 main 仍 `a6400f84…`，下次 Round115）。

## 调试踩坑记录（本轮已修）
1. 悬浮层 10px 小字 OCR 不可靠 → 改用 **UIAutomation（FromHandle）** 取 Name+屏幕坐标真实点击；无边框透明悬浮窗 UIA Name 为空，必须按 HWND。
2. VX Ace `Game_Map` 没有 `name` 方法（状态查询报 NoMethodError）→ 地图名改用 `$data_mapinfos[$game_map.map_id].name`。
3. VX Ace `Game_Party#gold` 只有读取器（`$game_party.gold += 10000` → RGSSEval=6）→ 加钱改 `gain_gold(10000)`（与 RgssCheats F8 面板一致）。

## 边界
- 本轮真机验收仅 sayoko（悬浮层修改器 + 状态回读 + 未注入对照）；rux/HeNTeRia 未跑（回归基线沿用 Round106/107，后续可抽查）。
- 仍走 `RgssInjectionClient.Eval` + 状态文件回读（非统一 G1/HMAC 通道）；探针/客户端卸载未实现；看门狗“探针导致黑屏”未真实触发。
- 悬浮层按钮的“穿墙/不遇敌”本轮未真机点击验证（仅金钱/无敌/移速/恢复验证；对应 Ruby 动作已由 selftest 覆盖）。
- 未 Release、未签名、未推送（下次 Round115）。
