# G7 字体布局/缺字探针（2026-12-28，Round76）

- 起点：H 安装 1.88.46+93d1907ff303f674b0c5c4eff600e937d604a8ec（commit 93d1907f）；本轮产品推进到 1.88.47（本地，未 push/未 Release/未签名）。
- 目标：补 G7 “布局中文度量/换行/缩字号/行距”诊断维度；基于真实字体 hmtx 度量，区分缺字与布局溢出。

## 1. 代码改动
- `src/GTBox.Core/Fonts/TrueTypeFont.cs`
  - 新增 `_hmtxOffset/_hmtxLength/_numHMetrics`；`UnitsPerEm/Ascender/Descender/LineGap/HasHorizontalMetrics`。
  - `Load` 扫描所有表（cmap/head/hhea/hmtx），校验 faceOffset；构造器解析 head/hhea/hmtx 元数据。
  - 新增 `TryGetGlyphId`（cmap format 4/6/12）与 `GetAdvanceWidth(glyphId)`（glyph >= numberOfHMetrics 用最后一条 advance）；原有 `HasGlyph` 保持。
- 新增 `src/GTBox.Core/Fonts/FontLayoutProbe.cs`
  - `FontLayoutResult`（FontPath/Family/UnitsPerEm/FontSize/LineHeightPx/BoxWidth/BoxHeight/Width/Height/LineCount/Lines/LineWidths/OverflowX/OverflowY/MissingGlyphCount/MissingCodepoints/SuggestedScale/MetricsAvailable）。
  - `Analyze(fontPath, text, fontSize, boxWidth, boxHeight, lineHeightPx)`：hmtx advance 估算；Tokenize（CJK/emoji 逐字、ASCII 按词、空格/换行）；贪心按框宽换行；单词超宽逐字断开；行高默认 hhea；溢出/建议缩放/缺字计数与码点去重；不存在/不可解析返回 null；默认样例 `DefaultSample`。
- 新增 `src/GTBox.Core/CommandLine/FontLayoutCommand.cs`
  - 解析 `--font/--text/--text-file/--size/--width/--height/--line-height/--json`；无 text 用样例；缺参数/越界 exit2；字体缺失/不可解析 exit1；文本/JSON 输出。
- `src/GTBox.Core/CommandLine/Cli.cs`：新增 `fontlayout` case；帮助 43→44 个子命令。
- 新增 `src/GTBox.App/SelfTest.FontLayout.cs` 并在 `SelfTest.cs` 注册：2 条断言（CJK hmtx/换行/溢出/缩放；缺字码点与不存在字体返回 null；系统字体缺失时跳过）。

## 2. 验证
- Debug build CLI/App exit0；Debug selftest **1752/1752 PASS**（`r217-font-layout\selftest-debug\logs\selftest-20261228-183044.log`）。
- `fontlayout --font C:\Windows\Fonts\simhei.ttf`（默认样例）：`SimHei / unitsPerEm=256 / 字号=24px / 行高=27.38px / hmtx=True`；`1 行；宽 852px，高 27.38px`；`缺字：6 处（6 种）：U+2714 U+1F3AE U+1F600 U+20000 U+20BB7 U+2A6A5`。
- 换行/溢出：`--text 你好你好你好你好 --size 24 --width 72 --height 60` → `3 行；宽 72px，高 82.13px；溢出 X=False，Y=True；建议缩放=0.731`；行宽 `72 / 72 / 48`；行 `你好你` / `好你好` / `你好`；缺字 0。
- JSON（`--text 你好😀𠮷世界 --size 24 --width 80 --height 40 --json`）：`FontPath=C:\Windows\Fonts\simhei.ttf, Family=SimHei, UnitsPerEm=256, FontSize=24, LineHeightPx=27.375, Width=72, Height=54.75, LineCount=2, Lines=["你好😀","𠮷世界"], LineWidths=[72,72], OverflowX=false, OverflowY=true, MissingGlyphCount=2, MissingCodepoints=[128512,134071], SuggestedScale=0.731, MetricsAvailable=true`。
- Arial（`C:\Windows\Fonts\arial.ttf`, 24px, `中文测试`）：`Arial / unitsPerEm=2048 / 行高=27.6px`；宽 72px，高 27.6px；`缺字：4 处（4 种）：U+4E2D U+6587 U+6D4B U+8BD5`。
- 错误路径：缺 `--font` → 用法 exit2；字体缺失 → `找不到字体文件` exit1；`--size 0` → 参数越界 exit2。

## 3. 最终门禁（已收尾）
- 从干净 HEAD e51b608d 重建 publish+setup 成功；H 安装 `1.88.47+e51b608d3cd76ddbc491cdb238748bc56aea2d3c`（GTBox/CLI 一致）；H release selftest **1751/1751 PASS**（`r217-font-layout\h-selftest\logs\selftest-20261228-183932.log`）；Debug selftest **1752/1752 PASS**。
- 安装版 H CLI 复核：`fontlayout --font simhei.ttf --text 你好你好你好你好 --size 24 --width 72 --height 60` → `3 行；宽 72px，高 82.13px；溢出 X=False，Y=True；建议缩放=0.731`，行宽 `72/72/48`，exit0；`--json`（`中文😀𠮷`，80×40）→ `Width=72, Height=54.75, OverflowY=true, MissingGlyphCount=2 (128512,134071), SuggestedScale=0.731, MetricsAvailable=true`，exit0。
- 本地镜像/dist 同步 1.88.47；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 离线度量工具，不渲染、不改游戏；不解析 glyph 轮廓；无 kerning/shaping/双向文本/标点挤压；CJK 逐字、英文按词贪心换行（仅近似）。
- 缺字仅基于 cmap；不能区分 TMP/图集缓存未重建、位图字体或编码问题；行高/宽度为 hmtx 估算，不等同引擎最终像素布局。
- 尚未接入引擎布局 hook（Godot/Ren'Py/MV-MZ 等）；仅作为诊断工具；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
