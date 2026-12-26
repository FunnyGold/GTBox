# Round131（目标第9轮）：G7 Ren'Py 8 默认优先宽字库（Noto/Source Han）+ 环境变量覆盖仍最高优先

- 起点H1.87.93/commit79a306bb；改动`src/GTBox.Core/Engines/RenpyTranslationOverlay.cs`、`src/GTBox.App/SelfTest.RenpyOverlay.cs`；本地版本1.87.94（未push/Release/签名）。
- 背景：G7基线发现原Ren'Py覆盖层运行时复制Windows SimHei；SimHei常用中文100%但缺274/1347（生僻/emoji/半角假名/部分符号）。上一轮实测BrokenSky（Ren'Py 8.4.1.25071908）FontGroup可加载Noto Sans CJK OTF（16,558,780B）并真实渲染中文；但默认仍SimHei，需要用户设`GTBOX_CJK_FONT`才用Noto。
- 改动：
  1) 新增`ShouldPreferWideCjkFont(gameDir)`：仅当游戏根存在`renpy/vc_version.py`且`version`主版本≥8时，默认候选先`NotoSansCJK-Regular.otf`、`SourceHanSansCN-Regular.otf`；Ren'Py7/无版本文件保持SimHei/Deng/msyh/simsun/simfang优先，再Noto/SourceHan；`GTBOX_CJK_FONT`环境变量仍最高优先；已有`game\gtbox_cjk_font.ttf`仍先复用（不强制改动已有旧游戏字体，除非删除/覆盖其字体文件；用户可在游戏文件夹内自行备份如需）。
  2) 默认候选不再把Noto重复列两次；未打包/复制任何字体二进制到repo/安装包；仍只运行时从本机系统字体目录本地复制。
  3) 自测`SelfTest.RenpyOverlay`新增版本策略断言：8.x→优先宽字库 true；7.6.3→false；无版本文件→false。Debug selftest **1624/1624**（原1623+1）。
- 实测（已有BrokenSky审计副本，不设GTBOX_CJK_FONT环境变量）：删除审计副本`game\gtbox_cjk_font.ttf`后Debug CLI `renpyoverlay --build --game <brokensky audit copy>` exit0；回执显示`中文字体：NotoSansCJK-Regular.otf（本机系统字体候选）`；目标字体大小16,558,780B；覆盖层末尾`# GTBox CJK 字体：NotoSansCJK-Regular.otf`；Ren'Py实际版本8.4.1.25071908。上一轮已用同一Noto副本启动BrokenSky并截图OCR`破碎天空 / *重要通知*`，本轮未重复长启动；默认选择路径+实际文件/注释已验证。
- 边界：默认优先仅Ren'Py8且系统确有Noto/SourceHan；其他系统回退SimHei；Noto仍不含emoji与部分增补平面生僻字；Ren'Py7不自动换；未改其他引擎字体fallback（Unity TMP/Godot/MV-MZ/Electron/RGSS/Win32仍后续）；未改原件/真实H数据/APPDATA；未新复制游戏到H/audit；未push。
