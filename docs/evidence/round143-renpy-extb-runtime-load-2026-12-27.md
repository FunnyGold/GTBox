# H1.88.3 Ren'Py ExtB overlay 生成与 BrokenSky 启动回归（2026-12-27，Round142）

- 目标：验证上轮1.88.3新增的可选ExtB备用字体代码在真实Ren'Py 8副本上生成覆盖层后能被加载，不产生脚本语法/运行时错误；**不声称已用ExtB对话实测字形渲染**（本轮界面没显示ExtB字符）。
- 对象：已有审计副本`r120-other-games\twine-renpy\renpy\games\brokensky`（BrokenSky，Ren'Py8.4.1；未新建/复制游戏；未测魔女；不改原件/真实H/APPDATA）。用H1.88.3安装版 `gtbox-cli --cli renpyoverlay --build --game <副本>`，GTBOX_DATA_DIR隔离到`r143-renpy-extb-build\data`。
- 生成结果：exit0；15477条对白/选项+111界面+254屏幕/输入常量；中文字体复用原`game\gtbox_cjk_font.ttf`（16,558,780B/Noto）；新增`game\gtbox_extb_font.ttf`（21,877,944B SimSun-ExtB；来源Windows Fonts，仅本机复制到审计副本）；`game\gtbox_translations.rpy`2,944,005B，grep确认含`_gtbox_extb="gtbox_extb_font.ttf"`、`_gtbox_has_extb`、`_gtbox_fg.add(_gtbox_extb,0x20000,0x2A6DF)`、trace注释`# GTBox ExtB 备用字体...SimSun-ExtB`。
- 真机启动回归：隔离环境APPDATA/LOCALAPPDATA指向`r143-renpy-extb-build\appdata/localappdata`（不写真实APPDATA），直接启动该副本`BrokenSky.exe`（PID21076）；12s内出现可见窗口(10881008,283,165,1563,915)；截图`r143-renpy-extb-build\brokensky-extb-run.png`（1280x750，18,344B）；RapidOCR读到 `破碎天空`；`log.txt`显示`Running _start`/`Interface start`，无`traceback.txt`/`errors.txt`，日志无Exception/Traceback/SyntaxError；按精确PID tree结束后无BrokenSky残留。→**含ExtB块的生成覆盖层在Ren'Py8真实加载、脚本能编译运行、标题中文正常**；未验证ExtB字形实际绘制（本轮画面未含ExtB字符），未进入具体ExtB文本场景；需下一步用隔离测试对话显示𠀀/𠮷等字符并截图/像素或OCR验证；旧Ren'Py7 FontGroup对>FFFF行为仍未实测。
- 产品未新增改动（H仍1.88.3+d97c85a1）；仅文档/证据归档。未push/未签名；共享任务无in_progress。
