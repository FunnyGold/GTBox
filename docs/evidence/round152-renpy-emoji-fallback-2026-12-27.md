# Ren'Py Emoji/符号备用字体（2026-12-27，Round152；含最小真机彩色字形验证）

- 起点H1.88.5/c3542e29；本地版本1.88.6（未push/Release/签名；未测魔女；未改原件/真实H数据/APPDATA；未新增游戏副本）。
- 先做最小Ren'Py8.4.1合成工程试验（audit`r145-renpy-extb-mini`，复用已有BrokenSky审计副本运行库junction，非游戏内容）：FontGroup.add("seguiemj.ttf",0x1F000,0x1FAFF)+add("seguisym.ttf",0x2600,0x27BF)+add("DejaVuSans.ttf",None,None)，72px白字，`chr(0x1F600)+chr(0x1F3AE)+chr(0x2714)`即😀🎮✔；隔离APPDATA启动可见816x639窗口，无errors/traceback；截图bright10848像素、chromatic(最大通道差>30)5799像素；彩色非白像素区域x399–483(5459彩色像素,含😀🎮并排)与x538–561(203彩色像素,✔)等，OCR读到`A Ren'Py Game / Emoji:`（emoji未被OCR识别但真实彩色轮廓存在）。→**Ren'Py8.4.1 FontGroup可加载Segoe UI Emoji彩色字形/Segoe UI Symbol并真实绘制，非豆腐块**（仅本机Windows系统字体，本机Ren'Py8.4.1；不代表Ren'Py7/其它平台/所有emoji全支持）。
- 产品1.88.6：`RenpyTranslationOverlay`新增`EmojiFontName="gtbox_emoji_font.ttf"`/`SymbolFontName="gtbox_symbol_font.ttf"`；`EnsureEmojiFonts(gameDir)`从本机Windows Fonts可选复制`seguiemj.ttf`/`seguisym.ttf`（>100KB，已有复用，失败各自返回空）；不把字体二进制放仓库/安装包，仅本机运行时复制到游戏目录；Windows系统字体不承诺可分发。FontGroup在原有CJK主字体/CJK安全范围/可选ExtB之后、原游戏字体fallback之前新增独立try/except fail-open块：
  - `_gtbox_fg.add(_gtbox_emoji, 0x1F000, 0x1FAFF)`
  - `_gtbox_fg.add(_gtbox_symbol, 0x2600, 0x27BF)`
  保留既有CJK安全范围优先（不改变原已覆盖符号样式）；每块单独异常处理，旧版不支持/缺字体自动跳过；trace追加emoji/symbol注释；`Remove`同时清理这两个受管字体。
- 新增`SelfTest.RenpyEmoji.cs`3断言（复制Segoe Emoji/Symbol大小/名字；PlanForProject含两个独立块+保留CJK/ExtB；Remove同时删四个受管字体文件）；Debug selftest **1705/1705 PASS**（1702+3）；H release/构建见release notes。
- 边界：仅Ren'Py overlay路径；范围0x2600–0x27BF/0x1F000–0x1FAFF为宽区段，未逐一验证每码点覆盖；若字体缺失对应码点仍可能显示原字体/缺字；未验证BrokenSky正式游戏内emoji/符号对话；未验证Ren'Py7（Python2）与其它平台；系统字体许可仅本机试验，不随GTBox分发。
