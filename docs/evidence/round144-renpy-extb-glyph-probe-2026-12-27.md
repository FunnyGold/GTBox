# Ren'Py ExtB 字形探针尝试（2026-12-27，Round142；未完成字形验证）

- 目标：在已有BrokenSky审计副本（H1.88.3 ExtB overlay已生成、`gtbox_extb_font.ttf` SimSun-ExtB存在）尝试显示ExtB测试字符，验证FontGroup>U+FFFF实际绘制，而不是仅确认overlay能加载。
- 方法：临时加入`game/zz_gtbox_extb_probe.rpy`（`config.overlay_screens.append("gtbox_extb_probe")`显示顶部白字ExtB探针`U+20000/U+20BB7/U+2A6A5`）；APPDATA/LOCALAPPDATA隔离到`r143-renpy-extb-build\appdata/localappdata`；启动BrokenSky后发送按键/点击推进。测试结束已删除探针`.rpy/.rpyc`，无BrokenSky残留；未改产品/原件/真实APPDATA/H数据；未测魔女；未push。
- 结果：游戏真实启动至**首次运行警告/通知页**（标题`破碎天空/nyGold/及北宅/*重要通知`）；按键Enter/Space无效；鼠标点击底部约50%,93%可逐页推进，OCR逐帧读到警告页0–9（例如“请年满18岁并希望继续？”）；探针screen在警告页未显示（overlay_screens在提示流程前不可见或未到主菜单）；截图顶部亮像素计数0。第9次点击后仍停在年龄确认提示，未进入主菜单；因此**ExtB字形实际绘制未验证**，不能声称ExtB真机渲染通过。
- 证据：`H:\File\DeepSeek\gtbox-audit-20261224\r143-renpy-extb-build\brokensky-adv-*.png/.ocr.json`、`brokensky-click-*.png/.ocr.json`、`brokensky-extb-probe*.png/.ocr.json`；BrokenSky副本`log.txt` `Running _start/Interface start`，无traceback/errors文件（启动成功）。这些OCR同时显示警告页中文已正常翻译（ExtB不参与，属原中文字体范围）。
- 下一步：需先完成年龄确认进入主菜单后观察探针screen，或用更小可控的Ren'Py测试项目（不经首次警告对话）显示ExtB；同时对探针像素做字形簇比较（三个ExtB应不同轮廓而非同豆腐块）。当前1.88.3 ExtB备用字体仍只有代码/单测/overlay加载回归，没有字形真机证据。
