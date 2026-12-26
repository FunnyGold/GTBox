# GTBox 1.87.89 更新说明（Round127 第一波；本地构建，未 push/未 Release）

## 修复
- **CLI 独立命令新 `.gtbproj` 路由**：`xunity --check/--export auto/--import`、`xunity-serve`、`renpyoverlay --check/--build` 等此前直接用 `ProjectStore.Load(gameId)`，而 H1.87.88 CLI `extract` 把权威工程写在游戏根 `*.gtbproj`，导致误报“还没提取/先跑 extract”。新增 `ProjectCliAccess.TryBindProject(game, targetLang)`：RegisterGame + SetActiveGame + ResolveActive（AutoUse/Remembered/External 绑定；NeedsChoice/Corrupt 非交互拒绝并打印；legacy 未迁移保持旧路径并警告）；`Cli.Resolve` 与上述命令共用。修复5文件+新增自测断言。
- **验证**：Debug build 0 errors；Debug selftest **1616/1616**（原1614+新断言；Debug含既有额外1条）；已有隔离 Unity/Bastion 副本 `xunity --check` 从“没提取”变 0/226、写入1条测试译文后 `xunity --export auto` exit0 导出1条；BrokenSky隔离副本 `renpyoverlay --check` 读 21841/21841 条已译。未改真实H数据/原件；旧audit副本为先前已存在（用户新规则后未新建备份到H）。

## 本轮仅试点/审计（非产品全量）
- **G2.2 MZ CDP 试点**：Kingdom of Collars / Going To The Caves NTR 均 NW.js0.48.4/Chromium85；原Game.exe带`--remote-debugging-port`启动成功，CDP eval/DOM/SceneManager写回、preload+reload都成功（截图像素复核）；未实测GTBox真实译文脚本/词典/Canvas显示；报告`docs/evidence/g22-mz-cdp-pilot-2026-12-27.md`+证据`tools/compat-other-games-r127/`。
- **G7 字体基线**：当前Ren'Py `gtbox_cjk_font.ttf`为运行时复制Windows SimHei；BrokenSky覆盖层2970字符缺失0(1空白)；通用1347测试字符SimHei缺274（生僻/emoji/半角假名/部分符号）；Noto Sans CJK/SourceHan覆盖更广；FontGroup仅14样式且范围有限；报告`docs/evidence/g7-font-baseline-2026-12-27.md`+`tools/compat-font-r127/`。尚未改字体fallback产品代码。
- **Round127进展**：`docs/evidence/round127-progress-2026-12-27.md`；未push/Release/签名；目标继续active。

## 最终安装/门禁补记
- 发布构建Setup/zip成功（commit ec9e6dee）；安装H→`1.87.89+ec9e6dee9cad97056e772c1b79e925e6e7dd136c`；H release级selftest **1615/1615 PASS**（原1614+新CLI路由断言1条；Debug另有1条既有debug-only测试所以1616）。
- 安装版CLI `renpyoverlay --check --game <BrokenSky审计副本>` exit0，读回项目21841/21841已译；同一路由代码在Debug CLI对Unity Bastion实测check0/226、写入1条测试译后export auto exit0导出1条。
- 本地未push/未Release/未签名；H安装1.87.89；H dist清理为仅最新；镜像同步；第127轮证据/探针/报告见审计与tools。
