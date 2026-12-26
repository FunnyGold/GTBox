# GTBox 1.87.90 更新说明（Round127 续；本地构建，未 push/未 Release）

## CLI 路由补齐
- 继1.87.89修复xunity/renpyoverlay/xunity-serve后，`godotoverlay --check/--build/--run-copy`、`overlay --build/--i18n/--launch`、`inject`也统一调用`ProjectCliAccess.TryBindProject`，从游戏根新`.gtbproj`读取，不再只看legacy data\projects。
- 验证：Debug CLI构建0错；BrokenSky审计副本`overlay --build`成功从21841条项目生成15847译文的外挂包（写入隔离GTB数据目录，不改游戏）；MZ Kingdom副本无项目时`inject`正确提示先extract；CLI路由核心自测仍1616/1616（Debug）/H1.87.90 selftest待补记。

## G2.2 MZ真实载荷证明（仅试点/未产品化）
- 见`docs/evidence/g22-mz-runtime-payload-2026-12-27.md`：真实H1.87.89 GTBox.Core `MvMzInjector.BuildScript`载荷经CDP preload+reload在Kingdom of Collars与Going To The Caves NTR（NW.js0.48.4/Chromium85）均安装：enginePatched/windowBasePatched/bitmapPatched/messageWrapped=true、engineHits=3、Scene_Title；OCR实际读到标题菜单中文`新游戏/继续/选项`。只证明3条标题词典级；未验证全量翻译/字体缺字/动态文本/不同构建；下一步产品化可选MZ CDP运行路径与回退。
- 未push/Release/签名；未改原件/真实H数据；已有audit副本测试，未新复制游戏到H/audit。
