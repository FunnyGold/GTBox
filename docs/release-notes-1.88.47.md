# GTBox 1.88.47 更新说明（Round76；本地构建，未 push/未 Release）

## G7：字体布局/缺字探针 `fontlayout`
- `TrueTypeFont` 扩展（`src/GTBox.Core/Fonts/TrueTypeFont.cs`）：
  - 新增解析 `head`（unitsPerEm）、`hhea`（ascender/descender/lineGap/numberOfHMetrics）、`hmtx`（advance width）；支持 TTF/OTF/TTC（首 face）与 Godot `.fontdata` 解包后的 sfnt。
  - 新增 `TryGetGlyphId`（cmap format 4/6/12）与 `GetAdvanceWidth(glyphId)`；原有 cmap 覆盖判定保持。
- 新增 `FontLayoutProbe`（`Fonts/FontLayoutProbe.cs`）：
  - 按字体 advance width 估算文本宽度；CJK/emoji 逐字、英文按词、按 `--width` 贪心换行；行高默认来自 `(ascender-descender+lineGap)/unitsPerEm`，可用 `--line-height` 覆盖。
  - 输出行数/行宽/宽高/溢出 X/Y/建议缩放（min(1, 框宽/宽, 框高/高)）/缺字次数与缺失码点；`MetricsAvailable` 标记 hmtx 是否存在。
  - 仅度量与缺字诊断；不渲染、不解析轮廓、不做 kerning/复杂 shaping，不代表引擎最终像素布局。
- 新增 CLI `fontlayout --font <字体.ttf|.ttc|.otf> [--text <文本>|--text-file <UTF8文件>] [--size 24] [--width 0] [--height 0] [--line-height 0] [--json]`：
  - 无 `--text/--text-file` 时用内置样例：`常用汉字：你好，世界！生僻字：𠮷𠀀𪚥；假名：こんにちは；emoji：😀🎮✔★`。
  - 缺 `--font`/参数越界 exit2；字体缺失/不可解析 exit1；帮助更新为 44 个子命令。
- 新增 `SelfTest.FontLayout.cs` 2 条断言（真实系统 SimHei/msyh 与 Arial；无中文字体时诚实跳过）。

## 实测
- Debug selftest **1752/1752 PASS**（`r217-font-layout\selftest-debug\logs\selftest-20261228-183044.log`）。
- `fontlayout --font C:\Windows\Fonts\simhei.ttf`（24px，默认样例）：`SimHei / unitsPerEm=256 / 行高=27.38px / hmtx=True`；`1 行；宽 852px，高 27.38px`；`缺字：6 处（6 种）：U+2714 U+1F3AE U+1F600 U+20000 U+20BB7 U+2A6A5`。
- 换行/溢出：`--text 你好你好你好你好 --size 24 --width 72 --height 60` → `3 行；宽 72px，高 82.13px；溢出 X=False，Y=True；建议缩放=0.731`；行宽 `72 / 72 / 48`，行 `你好你/好你好/你好`。
- JSON：`--text 你好😀𠮷世界 --size 24 --width 80 --height 40 --json` → `Width=72, Height=54.75, LineCount=2, OverflowX=false, OverflowY=true, MissingGlyphCount=2 (U+1F600,U+20BB7), SuggestedScale=0.731`。
- Arial 中文：`缺字：4 处（4 种）：U+4E2D U+6587 U+6D4B U+8BD5`；宽 72 高 27.6。
- 错误路径：缺 `--font` 用法 exit2；字体不存在退出 1；`--size 0` 退出 2。
- 边界：仅离线度量，不渲染/不改游戏；CJK 逐字、英文按词换行，无 kerning/shaping/双向文本/标点挤压；行高/宽度为 hmtx 估算；缺字仅基于 cmap，不等同 TMP/图集缓存/位图字问题；未接引擎布局 hook；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。证据：`docs/evidence/round217-font-layout-2026-12-28.md`。

## 最终门禁/安装补记
- 从干净HEAD e51b608d重建publish+setup成功；H安装`1.88.47+e51b608d3cd76ddbc491cdb238748bc56aea2d3c`；H release selftest **1751/1751 PASS**（含字体布局断言；日志r217-font-layout\\h-selftest\\logs\\selftest-20261228-183932.log）；Debug selftest **1752/1752**；安装版H CLI复核fontlayout文本/JSON（SimHei换行/溢出/缺字码点）通过；本地镜像/dist同步1.88.47；GitHub保持45d74f8f（新提交未push）；未Release/签名。
