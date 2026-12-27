# G7 Ren'Py FontGroup ExtB 备用字体（2026-12-27，Round141）

- 起点H1.88.2/commit90c8d24e；本地版本1.88.3（未push/Release/签名；未测魔女；未改原件/真实H数据/无新游戏副本）。依据上轮fontprobe：Noto缺ExtB U+20000/U+2A6A5；本机SimSun-ExtB（simsunb.ttf）可覆盖二者。
- `RenpyTranslationOverlay`：新增`ExtbFontName="gtbox_extb_font.ttf"`；`EnsureExtbFont(gameDir)`在写入overlay时从本机Windows Fonts按序找`simsunb.ttf`/`mingliub.ttc`（>100KB）复制为`game/gtbox_extb_font.ttf`（已有复用；失败返回空，不影响原CJK回退）；**不把字体二进制放仓库/安装包**，仅像现有CJK字体那样本机运行时复制到游戏目录；许可/可再分发未变（Windows系统字体只本机用，不承诺分发）。
- 生成rpy的FontGroup新增：`_gtbox_extb`/`_gtbox_has_extb`；若存在ExtB文件，在`try/except Exception: pass`内 `_gtbox_fg.add(_gtbox_extb,0x20000,0x2A6DF)`；随后仍`_gtbox_fg.add(_gtbox_of,None,None)`；原有CJK主字体和`_gtbox_cjk_extra`安全范围完全保留；若旧版Ren'Py FontGroup不支持增补平面，异常被局部吞掉，CJK回退仍工作（fail-open）。覆盖层末尾追加`# GTBox ExtB 备用字体：...`注释；Remove同时删除gtbox_extb_font.ttf。
- 未做：未给emoji/符号/其它ExtC-G接fallback（仅ExtB U+20000–U+2A6DF）；未验证Ren'Py 7/8真实渲染ExtB（FontGroup对>FFFF支持/图集/字体加载只由生成代码+单测覆盖）；未实际启动BrokenSky/任何Ren'Py游戏，因此不能宣称“ExtB真机无豆腐”；功能默认启用但仅当本机存在SimSun-ExtB且游戏出现ExtB时生效，若旧Ren'Py抛错应自动退回原字体/CJK。
- 测试：新增`SelfTest.RenpyExtb.cs`3断言（EnsureExtbFont复制SimSun-ExtB到game/gtbox_extb_font.ttf且大小一致；PlanForProject内容含0x20000–0x2A6DF ExtB FontGroup块+异常fail-open+原CJK范围；Remove同时删overlay+extb文件）。更新`SelfTest.RenpyOverlayCombos`原“不含0x20000”断言为允许可选ExtB块并仍禁止0x1F600自动加入。Lead修复Build调用（需PlanForProject生成完整FontGroup）后Debug selftest **1700/1700 PASS**（1697+3）；H release selftest/构建见release notes。
- 结论等级：代码/单测/生成的overlay内容验证；**无真机渲染验证**。下一步：在隔离Ren'Py副本用含ExtB的测试对话实际跑图/OCR，确认FontGroup>FFFF正常；再接emoji/Segoe UI Emoji/U+1F600等（需评估彩色/单色字体和许可）。
