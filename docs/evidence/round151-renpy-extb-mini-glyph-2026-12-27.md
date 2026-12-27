# Ren'Py ExtB 字形真机验证：最小可控工程成功显示𠀀𠮷𪚥（2026-12-27，Round151）

- 目标：绕开BrokenSky首次运行警告页，使用已有Ren'Py8.4.1运行库创建**最小合成测试工程**，验证1.88.3的FontGroup ExtB备用字体U+20000–U+2A6DF能真实绘制增补平面汉字而非相同豆腐块。未改产品/原件/真实H数据/APPDATA；未测魔女；未push。
- 测试工程（audit `r145-renpy-extb-mini`）：复制small`BrokenSky.exe`/`BrokenSky.py`（Ren'Py启动器）；`lib`、`renpy`为指向已有BrokenSky审计副本的junction（未复制整份运行库/游戏）；`game/gtbox_extb_font.ttf`21,877,944B（之前从本机SimSun-ExtB复制到审计副本的同一字体）；`game/script.rpy`合成测试脚本（无游戏内容/无警告页）：
  - init -10 python: `_gtbox_fg=FontGroup(); _gtbox_fg.add("gtbox_extb_font.ttf",0x20000,0x2A6DF); _gtbox_fg.add("DejaVuSans.ttf",None,None)`；设置独立style `gtbox_extb_text` font=_gtbox_fg size72 white。
  - label start: `scene black`; `$ _gtbox_test_str = "ExtB: " + chr(0x20000)+chr(0x20BB7)+chr(0x2A6A5)`；`show expression Text(_gtbox_test_str,style="gtbox_extb_text") at truecenter`；`renpy.pause(40,hard=True)`。
  - 说明：Ren'Py脚本词法不接受字面ExtB字符/`\\U`转义（errors.txt报end of line expected）；改用Python `chr()`在运行时构造才通过；该发现仅影响测试脚本，产品GTBox rpy未使用ExtB字面量。
- 运行：隔离APPDATA/LOCALAPPDATA；启动`BrokenSky.exe`（PID27428）12s内有可见窗口(816x639)，截图`mini-extb.png`；无errors.txt/traceback.txt；日志`Running _start`/`Interface start`。按精确PID结束，无BrokenSky残留。
- **渲染验证**：截图白字分割（阈值>180）位于y~297–362：`ExtB:`文本簇后有三组显著不同轮廓/哈希：ExtB glyph区域像素簇x410–473(w64, 591像素, md5 14216399c788)、x482–618(w137, 2360像素, md5 64f52be67496，两个增补平面字符紧邻)；总亮像素6290；不是相同方形豆腐块重复。RapidOCR识别该行为 `ExtB：吉`（score0.7181）与 `龍龍`（score0.5163）——OCR把罕见增补平面字识别成近形/近似字，足以证明存在真实复杂字形；不代表OCR字符识别为正确字面映射。`fontprobe`已核对SimSun-ExtB cmap覆盖U+20000/U+20BB7/U+2A6A5。
- 结论：**FontGroup ExtB备用字体在Ren'Py 8.4.1 最小真机工程中实际绘制增补平面汉字成功（不同真实轮廓、非豆腐块）；1.88.3 ExtB备用字体得到字形级真机验证**。边界：只验证该最小合成工程/本机SimSun-ExtB/Ren'Py8.4.1；未验证BrokenSky正式游戏内ExtB对话、Ren'Py7或全部ExtB/ExtC-G/彩色emoji；Windows系统字体仅本机运行时复制，不承诺可分发。先前BrokenSky警告页未验证的缺口由本测试补上。
- 证据：audit`r145-renpy-extb-mini\{mini-extb.png,mini-extb.ocr.json,mini-extb-crop.png,log.txt,game\script.rpy}`；产品未改（H仍1.88.5+c3542e29）；未push。
