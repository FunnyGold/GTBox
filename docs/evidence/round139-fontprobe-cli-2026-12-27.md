# G7 字体缺字探针产品化：fontprobe CLI（2026-12-27，Round138）

- 起点H1.88.0/commit d622835d；本地版本1.88.1（未push/Release/签名；未测魔女；未改原件/真实H数据；无新游戏副本）。把既有Python探针能力产品化为内置CLI，方便每引擎字体/翻译验收时只读诊断“缺字形 vs 其它显示问题”。
- 新增`src/GTBox.Core/Fonts/FontCoverageProbe.cs`：按Unicode码点去重（正确代理对合并为增补平面码点、孤立代理忽略、控制字符不算）；`Probe(fontPath,text)`调用TrueTypeFont只读cmap得到有/缺失/无法判断计数及码点列表；`DefaultSample`含常用/生僻汉字(𠮷𠀀𪚥㐀㐁龘靐齉爩鱻麤灪籲)、标点、平/片假名、符号、emoji😀🎮、占位符▯□；`Describe`输出Unicode类别/字符。
- 扩展`TrueTypeFont`：新增`HasGlyph(int codepoint)`支持增补平面；格式4/6对>FFFF返回false，格式12按uint32范围；`HasGlyph(char)`委托；不改变既有行为。
- 新增`src/GTBox.Core/CommandLine/FontProbeCommand.cs`+`Cli.cs`接入`fontprobe`：`fontprobe --font <ttf|otf|ttc> [--text ... | --text-file <UTF8> | --sample]`；只读cmap；未给文本用内置样本；退出码0=全部有字形，2=有缺失/无法判断，1=参数/字体读取失败；明确不判断实际渲染、许可、图集、排版裁切或位图字。
- 新增`SelfTest.FontProbe.cs`+6断言：代理对去重/孤立代理；Noto简体常用汉字/ASCII/箭头全部有字形；摘要报缺失U+10FFFF并保留A（修复测试字面量`\\u10FFFF`仅4位导致误解析，改char.ConvertFromUtf32）；增补平面汉字由cmap format12判定不误报unknown；不存在字体返回null不崩；内置样本可统计（Noto样本60唯一码点，有字形54，缺失6）。
- 实测 Debug CLI `gtbox-cli fontprobe --font C:\Windows\Fonts\NotoSansCJK-Regular.otf`：唯一码点60；有字形54；缺失6；无法判断0；缺失码点：**U+20000、U+2A6A5、U+2714 ✔、U+1F600、U+1F3AE、U+25AF ▯**（Noto Sans CJK Regular本机样本文本覆盖结果；不宣称所有字重/所有Noto版本一致；支持TTF/OTF/TTC首face cmap format4/12/6，不做glyph轮廓/渲染验证/布局，不处理WOFF/WOFF2/位图字/加密字体）。→提醒：即使Ren'Py/TMP使用Noto/SourceHan，emoji、部分ExtB生僻字和符号仍可能缺字形，需单独验证/额外fallback。
- 门禁：Debug selftest **1693/1693 PASS**（1687+6）；H release selftest/构建见release notes。未改字体文件/不打包字体；未推送。
