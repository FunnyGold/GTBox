# GTBox 1.88.58 更新说明（Round88；本地构建，未 push/未 Release）

## G3.3/G7：RGSS（VX Ace）F8 面板真实交互验收 + 544×416 布局修复
- 真实 `sayoko` 使用“起始地图即标题画面”的自定义标题（`タイトルカスタマイズ`，`SceneManager.run` 直接进入 `Scene_Map`），因此启动后在标题界面即可按 F8 打开 `Scene_GTBox`。
- 1.88.58 对 VX Ace 作弊面板布局的修复：
  - `Window_GTBoxCommand#item_height`：`28 → 24`（与 sayoko `Window_Base#line_height=24` 一致）
  - 命令窗高度：`12 * 28 + 32 = 368 → 12 * 24 + 32 = 320`
  - 状态窗：`Window_Base.new(0, @cmd.height, 320, 80) → ... 320, 96`
  - 总高 `320 + 96 = 416`，适配 VX Ace 默认 544×416 客户区；sayoko 自定义 `standard_padding=12`、`line_height=24`，状态窗内容高 `96-24=72`，三行（金钱/地图/`GTBox 1.3.0`）完整可见。
  - 修复前在 `sayoko` 544×416 下：命令窗 368 + 状态窗 80 = 448，状态窗第 2 行部分被裁、第 3 行完全不可见。
- 自测：新增“RGSS 作弊：VX Ace F8面板布局适配544x416（item_height 24/命令窗320/状态窗96/三行状态）”断言；Debug **1766/1766 PASS**。

## 真实 `sayoko` F8 面板交互验收（1.88.57 预修复观察 → 1.88.58 复验）
- 环境：`E:\Other\Game\F95Zon\玩一半\sayoko`；`GTBOX_DATA_DIR` / `APPDATA` / `LOCALAPPDATA` 隔离到 `gtbox-audit-20261224\r231-rgss-panel-runtime`；H CLI `cheat --game <sayoko> --apply --god` 安装，`cheat --remove` 卸载。
- 1.88.57 预修复实测（客户区 544×416）：
  - F8 打开面板；2x/裁剪 OCR 读到中文项 `金钱 +10000`、`全员恢复`、`无敌：开`、`穿墙：关`、`不遇敌：关`、`移速：1x`、`物品 / 武器 / 防具`、`技能`、`开关`、`变量`、`传送（地图）`、`关闭`；
  - Enter 加金钱后，状态栏 4x 裁剪英文 OCR 读到 `: 10000`；`无敌：开→关`、`穿墙：关→开`；
  - 开关列表显示 `[ON]/[OFF]` 行（如 `地图重置用 [OFF]`、`移动限制 [ON]`）；
  - Esc 返回主面板、Esc 关闭回标题、F8 可重开；`PostMessageW WM_CLOSE` → 游戏 exit 0；
  - 发现状态窗第 2/3 行在 544×416 下被裁切（见上）。
- 1.88.58 修复后真机复验（安装版 H CLI，隔离 `final-data`/`final-appdata`/`final-localappdata`，客户区 544×416）：
  - F8 面板打开；2x OCR 读到全部 12 项，且状态窗三行完整可见（`金钱：…`、`地图：…`、`GTBox 1.3.0`；数字 OCR 不稳）。
  - Enter 加金钱后状态栏 4x 英文 OCR 读到 `: 10000`；`无敌：关`、`穿墙：开`、`不遇敌：开`、`移速：2x` 状态切换经 OCR 确认；`09-back-main` 汇总 `无敌：关 穿墙：开 不遇敌：开 移速：2x`。
  - 开关列表 `地图重置用 [OFF]` → Enter 后 `[ON]`；变量列表 `主角X = 1` → Enter 后 `主角X = 2`；Esc 返回/关闭、F8 重开保持状态；WM_CLOSE exit 0。
  - 卸载后 `Game.ini`/原 `Scripts.rvdata2` SHA-256 与 4086 文件列表、41 个存档哈希全部一致；`Scripts.gtbox.rvdata2` 删除；隔离标记无残留、APPDATA 0 文件；存档 mtime 保持 2026/12/21 12:44:38。
- 门禁：从干净 HEAD f59e9f33 重建 publish+setup 成功；H 安装 `1.88.58+f59e9f33963a85f66499f0f1ef3aa701bbec3183`；H release selftest **1765/1765 PASS**（Debug **1766/1766**）；本地镜像/dist 同步 1.88.58；GitHub 保持 `6a68b715`（新提交未 push）；未 Release/签名。

## 边界与未验证
- 本次 OCR 证明中文标签与面板在真实 RGSS 运行时可见/可读；未做“无 fallback vs 有 fallback”的像素/缺字 A/B 对比，不能把本次 OCR 单独当作 fallback 修复 ▯ 的因果证明。
- 未验证真实加密包 RGSS 作弊；未验证传送（地图）后的场景切换；未验证存档写入（测试全程未保存，`System\Save*.rvdata2` mtime 保持 2026/12/21）。
- 仍只支持单机离线自有游戏；`sayoko` 测试后恢复原状。
- 1.88.58 H 安装/selftest/安装版 CLI 真机复验/镜像同步待补记。
