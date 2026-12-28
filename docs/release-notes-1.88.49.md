# GTBox 1.88.49 更新说明（Round77；本地构建，未 push/未 Release）

## G7：字体布局 fallback 链
- `FontLayoutProbe`（`src/GTBox.Core/Fonts/FontLayoutProbe.cs`）：
  - `Analyze(..., IReadOnlyList<string>? fallbackFonts = null)`：主字体 + 备用字体链；每个码点按顺序取首个包含字形的字体，按该字体自己的 `UnitsPerEm` 与 `hmtx` advance 度量宽度；全部缺字才计缺失（用主字体 notdef 或 0.5em 近似）。
  - 新增 `FontUsage(Path, Family, Glyphs)`、`FontLayoutResult.FontUsages` 与 `FallbackPaths`；行高仍取主字体 hhea；换行/溢出/建议缩放与之前一致。
- CLI `fontlayout` 新增可重复 `--fallback <备用字体>`：校验备用字体存在（缺失 exit1）；文本输出“字形来源：Family=Glyphs / …（已加载 fallback N 个）”，JSON 输出 `FontUsages`/`FallbackPaths`；帮助更新。
- 自测新增 fallback 链断言（SimHei + SimSun-ExtB + Segoe UI Emoji，默认样例缺字 0、统计 fallback 用量）。

## 实测
- Debug selftest **1754/1754 PASS**（`r219-font-fallback-chain\selftest-debug\logs\selftest-20261228-191400.log`）；新增断言：`missing=0 usages=SimHei=32/SimSun-ExtB=3/Segoe UI Emoji=3 width=878.859`。
- `fontlayout --font simhei.ttf --fallback simsunb.ttf --fallback seguiemj.ttf`（24px，默认样例）：
  - `字形来源：SimHei=32 / SimSun-ExtB=3 / Segoe UI Emoji=3（已加载 fallback 2 个）`
  - `1 行；宽 878.86px，高 27.38px`；`缺字：0 处（0 种）`（单 SimHei 时缺 6 种：U+2714/U+1F3AE/U+1F600/U+20000/U+20BB7/U+2A6A5）。
- 同链 + `--size 24 --width 400 --height 60 --json`：`Width=384, Height=82.125, LineCount=3, LineWidths=[384,372,122.859], OverflowX=false, OverflowY=true, MissingGlyphCount=0, SuggestedScale=0.731, FallbackPaths=[simsunb.ttf,seguiemj.ttf]`；`FontUsages` 为 `SimHei=32/SimSun-ExtB=3/Segoe UI Emoji=3`。
- 缺失 fallback：`找不到备用字体文件：…` exit1。
- 边界：离线度量诊断，不渲染/不改游戏；fallback 仅按 cmap/advance 估算，不代表引擎字体链实际渲染（不同字体基线/行高/字形尺寸可能不一致；行高仍用主字体 hhea）；无 kerning/shaping/位图字；未接引擎布局 hook；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。证据：`docs/evidence/round219-font-fallback-chain-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD 993cd2ca重建publish+setup成功；H安装`1.88.49+993cd2caeb8d5b4e7478fa39d428bfeb604ef760`；H release selftest **1753/1753 PASS**（含fallback链断言；日志r219-font-fallback-chain\\h-selftest\\logs\\selftest-20261228-192219.log）；Debug selftest **1754/1754**；安装版H CLI复核fontlayout fallback链文本/JSON通过；本地镜像/dist同步1.88.49；GitHub保持45d74f8f（新提交未push）；未Release/签名。
