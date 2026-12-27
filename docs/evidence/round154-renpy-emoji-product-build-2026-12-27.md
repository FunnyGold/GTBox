# H1.88.6 Ren'Py Emoji/Symbol overlay 产品生成与 BrokenSky 启动回归（2026-12-27，Round154）

- 目标：验证1.88.6产品`renpyoverlay --build`在真实BrokenSky审计副本生成含Emoji/Symbol块的覆盖层，复制系统字体，且Ren'Py8能加载无脚本错误（字形彩色验证已由最小合成工程round152提供）。
- 执行：H1.88.6安装版`gtbox-cli --cli renpyoverlay --build --game <brokensky audit copy>`，GTBOX_DATA_DIR隔离audit`r154-renpy-emoji-build\data`；exit0；回执15477对白/选项+111界面+254屏幕常量，中文字体复用`gtbox_cjk_font.ttf`。
- 生成文件（仅audit副本）：`gtbox_cjk_font.ttf`16,558,780B、`gtbox_extb_font.ttf`21,877,944B、`gtbox_emoji_font.ttf`12,417,712B（Segoe UI Emoji，本机Windows Fonts运行时复制）、`gtbox_symbol_font.ttf`2,454,728B（Segoe UI Symbol）；`gtbox_translations.rpy`中grep到`_gtbox_emoji`/`_gtbox_symbol`/`_gtbox_has_emoji`/`_gtbox_has_symbol`、`_gtbox_fg.add(_gtbox_emoji,0x1F000,0x1FAFF)`、`_gtbox_fg.add(_gtbox_symbol,0x2600,0x27BF)`、trace注释`# GTBox Emoji/Symbol 备用字体...`。
- 真机启动回归：APPDATA/LOCALAPPDATA隔离audit`appdata/localappdata`，直接启动副本BrokenSky.exe PID2004；12s有可见窗口(283,165,1563,915)；截图`emoji-overlay-start.png`(1280x750)；无traceback.txt/errors.txt；按精确PID结束、无BrokenSky残留。→产品生成的含CJK/ExtB/Emoji/Symbol完整overlay在Ren'Py8.4.1脚本编译与启动正常，未出现新语法/运行时错误；未在此画面观察emoji字形（最小工程round152已有彩色像素证据）。
- 边界：字体二进制仅在本机审计副本运行时复制，未进仓库/安装包；Windows系统字体不承诺可分发；本轮仅验证产品overlay生成+启动，不宣称BrokenSky正式游戏内emoji/符号对话逐项验证。未改原件/真实APPDATA/H数据；未测魔女；产品未新增改动（H1.88.6+195e0fda）；未push。
