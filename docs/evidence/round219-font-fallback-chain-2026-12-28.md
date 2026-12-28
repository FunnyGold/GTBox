# G7 字体布局 fallback 链（2026-12-28，Round77）

- 起点：H 安装 1.88.48+d361052eeb9ea02fa6928a5b2d2e8db7e1cdde18（commit d361052e）；本轮产品推进到 1.88.49（本地，未 push/未 Release/未签名）。
- 目标：让布局/缺字探针支持多字体 fallback 链，真实检查 CJK+ExtB+Emoji 组合覆盖与各字体度量。

## 1. 代码改动
- `src/GTBox.Core/Fonts/FontLayoutProbe.cs`
  - 新增 `FontUsage(Path, Family, Glyphs)`；`FontLayoutResult` 末尾新增 `FontUsages`、`FallbackPaths`。
  - 新增内部 `FontChain`：按字体顺序 `TryGetGlyphId` 取首个有字形字体，用该字体 `UnitsPerEm/hmtx` 缩放宽度；`Measure` 统计用量与缺失；全缺时用主字体 notdef/0.5em 近似。
  - `Analyze(fontPath, text, fontSize, boxWidth, boxHeight, lineHeightPx, fallbackFonts=null)`：加载主字体（失败返回 null）与 fallback（不存在/不可解析的 fallback 被忽略，CLI 预先校验存在）；Tokenize/Layout 改用 FontChain；行高仍用主字体 hhea；输出 `FontUsages`/`FallbackPaths`。
- `src/GTBox.Core/CommandLine/FontLayoutCommand.cs`
  - 新增可重复 `--fallback <字体>`；校验每个备用字体存在（缺失 exit1）；调用 Analyze 传入列表；文本新增“字形来源”行；帮助更新。
- `src/GTBox.App/SelfTest.FontLayout.cs`：新增 fallback 链断言（系统有 simsunb.ttf+seguiemj.ttf 时：默认样例缺字 0、FontUsages>=2、有 fallback 用量>0、FallbackPaths=2；没有则跳过）。

## 2. 验证
- Debug build CLI/App exit0；Debug selftest **1754/1754 PASS**（`r219-font-fallback-chain\selftest-debug\logs\selftest-20261228-191400.log`）。
- 探针断言：`CJK hmtx/换行/溢出/建议缩放` PASS；`缺字码点/计数` PASS；`fallback 链` PASS：`missing=0 usages=SimHei=32/SimSun-ExtB=3/Segoe UI Emoji=3 width=878.859`。
- CLI fallback 链（`simhei.ttf` + `simsunb.ttf` + `seguiemj.ttf`，24px，默认样例）：`1 行；宽 878.86px，高 27.38px；缺字：0 处（0 种）`；`字形来源：SimHei=32 / SimSun-ExtB=3 / Segoe UI Emoji=3（已加载 fallback 2 个）`。
- CLI 链+框 JSON（80? 实为 `--size 24 --width 400 --height 60 --json`）：`Width=384, Height=82.125, LineCount=3, Lines=3, LineWidths=[384,372,122.859], OverflowX=false, OverflowY=true, MissingGlyphCount=0, MissingCodepoints=[] , SuggestedScale=0.731, MetricsAvailable=true, FontUsages=[SimHei32,SimSun-ExtB3,Segoe UI Emoji3], FallbackPaths=[simsunb.ttf,seguiemj.ttf]`。
- 错误：缺失备用字体 `找不到备用字体文件：...` exit1。
- H 安装/selftest/镜像同步待补记。

## 3. 最终门禁（已收尾）
- 从干净 HEAD 993cd2ca 重建 publish+setup 成功；H 安装 `1.88.49+993cd2caeb8d5b4e7478fa39d428bfeb604ef760`（GTBox/CLI 一致）；H release selftest **1753/1753 PASS**（`r219-font-fallback-chain\h-selftest\logs\selftest-20261228-192219.log`，含 fallback 链断言 `missing=0 usages=SimHei=32/SimSun-ExtB=3/Segoe UI Emoji=3 width=878.859`）；Debug selftest **1754/1754 PASS**。
- 安装版 H CLI 复核：`fontlayout --font simhei.ttf --fallback simsunb.ttf --fallback seguiemj.ttf --size 24 --width 400 --height 60` → `字形来源：SimHei=32 / SimSun-ExtB=3 / Segoe UI Emoji=3（已加载 fallback 2 个）`；`3 行；宽 384px，高 82.13px；溢出 X=False，Y=True；建议缩放=0.731；缺字 0`；行宽 `384 / 372 / 122.86`；exit0；JSON `FontUsages`/`FallbackPaths` 正确，exit0。
- 本地镜像/dist 同步 1.88.49；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 离线度量诊断，不渲染/不改游戏；fallback 仅基于 cmap/advance 估算，不代表引擎实际字体链渲染；不同字体基线/行高/字形尺寸差异未建模（行高只用主字体 hhea）。
- 无 kerning/shaping/双向文本/标点挤压/位图字体；未接引擎布局 hook；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
