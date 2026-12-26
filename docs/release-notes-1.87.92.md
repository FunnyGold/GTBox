# GTBox 1.87.92 更新说明（Round129；本地构建，未 push/未 Release）

- 修复MZ/MV作弊插件脚本移速下拉：原代码先`persist()`再更新`live.speed`，切回×1时localStorage仍写旧×2，重开面板会回滚；现改为先更新`live.speed`再持久化。`SelfTest.Cheat`新增回归断言；Debug selftest1623/1623。其余行为不变。
- 验收补充（1.87.92同代码、1.87.91已实测）：MZ CDP真实GUI/UIA通过——运行弹窗MZ LaunchAttach实验项启用、弹窗说明诚实；点击后Game.exe带`--remote-debugging-port --remote-debugging-address=127.0.0.1 --user-data-dir="<GTBox数据>
w-cdp\<id>"`启动；Kingdom窗口RapidOCR实读中文`新游戏/继续/选项`；GT悬浮工具栏显示`MV/MZ 原窗口 · CDP 注入（实验）`；关闭工具栏确认后Game根PID仍存活（只断开CDP）。
- Caves产品Core会话通过（engineHits3、OCR新游戏/继续/选项、Stop(false)不杀/Dispose清理）。
- G3.2作弊试点：MZ原exe经CDP不写plugins.js注入现有MvMzCheats脚本；**仅NewDocument预加载不够（面板有、被动hook未安装）**；按现有“reload后分块Runtime.evaluate”通过，F8面板可开关、合成对象功能探针五项由开到关可恢复；未做真实地图/战斗/遇敌/存档验收，不夸大。报告`docs/evidence/g32-mz-cheat-cdp-pilot-2026-12-27.md`、`round129-mz-gui-cheat-product-2026-12-27.md`。
- 本地构建/安装H/镜像同步；未push/Release/签名；未改原件；无新H/audit游戏副本。

## 最终门禁/安装补记
- 从干净HEAD 8b097ef1重建publish+setup成功；H安装`1.87.92+8b097ef1ce551fd44d2ac213d8cfc6bf3390347e`；H release selftest **1622/1622 PASS**；Debug selftest **1623/1623**（新增移速顺序断言1条）；未push/Release/签名。
