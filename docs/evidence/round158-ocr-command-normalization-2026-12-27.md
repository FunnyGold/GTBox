# G2.5 OCR CLI 中文空白归一化修复（2026-12-27，Round158；含真实截图诊断与限制）

- 起点H1.88.7/72d0e285；本地版本1.88.8（未push/Release/签名；未测魔女；未改原件/真实H/APPDATA；无新游戏副本）。
- 真实截图诊断：用H1.88.7安装版`GTBox.exe --cli ocr --image <BrokenSky年龄确认截图r143-renpy-extb-build\brokensky-adv-9.png> --lang zh-Hans-CN --json`（隔离GTBOX_DATA_DIR=r158-ocr-smoke\data）：exit0；产品内置OCR返回3行、matched0；输出文本表现出Windows OCR把中文逐字加空格（如“说 了 这 么 多 …”）且该截图产品OCR原始文本不少字符已是U+FFFD替换符（原始stdout字节`ef bf bd`；同图Python RapidOCR能读完整中文→不能把此次U+FFFD简单归为截图无字；可能WinRT中文引擎识别/编码问题，本轮未查明）。仅靠空白归一化不能恢复U+FFFD，真实截图仍可能查不到译文；这是G2.5产品OCR的已知限制。
- 代码根因/修复：项目已有`OcrTextNormalizer`（ScreenOcrService曾用），但旧`OcrCommand.Report`词典精确匹配及`--click`都直接用`l.Text`，中文OCR字间空格使匹配/中文点击失效。1.88.8在`OcrCommand`接入：
  - `NormalizeForMatch(text)`：先`OcrTextNormalizer.NormalizeText`并Trim；若结果含CJK/全角字符则再去掉剩余空白（使“说 了 这 么 多 ， 18 岁”与“说了这么多，18岁”匹配）；纯英文保留词间空格（any不会被anykey误命中）。
  - `LineContains(ocrLine,want)`：双方归一化后不区分大小写包含；`--click`目标查找改用此函数。
  - `Report`：每行先归一化用于显示/词典匹配（原文也按同一函数归一化）；保留原JSON字段title/lines(text,translated)/total/matched，matched按归一化匹配计数；U+FFFD无法恢复，不伪造。
- 新增`SelfTest.OcrCommandMatch.cs`3断言（中文OCR空格+中文数字归一化匹配；英文I AGREE大小写/空白/保留词间空格；空期望/null安全）；修复初版NormalizeForMatch未收拢数字旁空格导致测试失败后重跑Debug selftest **1708/1708 PASS**（1705+3）；H release/构建见release notes。
- 边界：这是匹配/点击层修复，不提升Windows OCR识别质量/编码；真实BrokenSky截图U+FFFD导致仍无法查词；未替换/重选OCR引擎，未做实时悬浮/多轮真机OCR；OcrTextNormalizer成熟规则来自已有实现，仅CLI接用。后续：调查产品OCR U+FFFD原因（字符编码/语言包/截图色彩/缩放）或CLI切换到已有更好的OCR引擎（如RapidOCR外置）并保留归一化。
