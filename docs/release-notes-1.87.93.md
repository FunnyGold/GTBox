# GTBox 1.87.93 更新说明（Round130；本地构建，未 push/未 Release）

## G3.2 MZ CDP 产品路径接入作弊面板（不写 plugins.js）
- 在MZ「启动游戏后附加运行（实验）」产品路径：翻译注入后等待Game_Battler/Game_Player/SceneManager就绪（最多12s），按现有MvMzInjector产品做法把 `MvMzCheats.BuildInlineScript()` 分块≤3000字符 evaluate入页面；核对 `window.__gtboxCheatInstalled=true`。失败不影响翻译。不写游戏`plugins.js`/`GTBoxCheats.js`，不改游戏文件。
- MZ工具栏详情/作弊说明：能力行显示作弊面板✓（F8）或—并写状态；说明F8打开/关闭现有GTBox修改器面板（无敌/穿墙/不遇敌/始终冲刺/移速等，默认关闭用户手动切换）；仅单机离线自有游戏，实际效果随游戏/版本而异；实时地图仍未接入。Electron路径/文案不变。
- 实测（Debug GTBox.Core + 已有Caves审计副本，audit harness）：StartAsync成功；`InjectCheatAsync` ok=True（17168字符）；F8前panel display none/open false → CDP真实F8后open true/display block，面板读取“GTBox 修改器/金钱/设置/+1000/全员恢复/物品/道具/…”；stats cheatInstalled=true/cheatPanelOpened=true、engineHits=3；StopAsync(false)后game存活，Dispose后退出无残留。
- 边界：Core级标题画面实测；真实GUI工具栏文案未UIA复测；未实玩地图/战斗/遇敌/存档；详见`docs/evidence/g32-mz-cheat-product-integration-2026-12-27.md`。未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 57efa924重建publish+setup成功；H安装`1.87.93+57efa924883ff92511fb9aa0173e262ad516037e`；H release selftest **1622/1622 PASS**；Debug selftest **1623/1623**；未push/Release/签名。
