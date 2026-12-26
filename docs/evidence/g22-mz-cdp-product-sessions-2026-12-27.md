# G2.2 产品会话验收（第二样本 Caves）——2026-12-27

- 在 H1.87.91 同一代码（Debug GTBox.Core/`r128-build/mz-session-harness`）下，对已有旧审计副本 `r123-newgames\nw-rpg\copies\cavesntr`（Going To The Caves NTR，NW.js0.48.4）再次调用真实产品 `ElectronRuntimeSession.StartAsync/InjectAsync/StatsAsync/ScreenshotAsync/StopAsync/DisposeAsync`；未新复制游戏、未用正在被其它代理使用的 r127 Caves副本、隔离 USERPROFILE/APPDATA/LOCALAPPDATA/TEMP/GTBOX_DATA_DIR。
- 结果：StartAsync port50939 1.585s，pid22292，PageUrl=`chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html`；注入3条词典（New Game→新游戏/Continue→继续/Options→选项）10s后 stats：installed=true/enabled=true/enginePatchRequested=true/scriptVersion=p0-3；enginePatched=true/windowBasePatched=true/bitmapPatched=true/messageWrapped=true；engineHits=3；hits=0；looks=26/misses=26；Scene_Title。截图 RapidOCR：`RTR / Going / Caves / 新游戏 / 继续 / 选项`。StopAsync(false)后 pid22292 alive=True；DisposeAsync后 alive=False；无Game残留。
- 轻证据：`tools/compat-other-games-r127/evidence/caves-product-session-after.png`、`caves-product-session-after-ocr.json`；audit完整`r128-build/mz-session-harness/out-caves/`。
- 边界：同Round128；Kingdom/Caves 两样本的产品会话均通过，但真实 GUI 弹窗/工具栏 UIA 仍待另测（见 r129-gui-mz 结果）；仅3条标题词典级；MV未开放。
