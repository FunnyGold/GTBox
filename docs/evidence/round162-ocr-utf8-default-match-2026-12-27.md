# G2.5 OCR命令默认UTF-8输出 + 项目匹配路径单测（2026-12-27，Round162）

- 起点H1.88.9/e468b9fe；本地版本1.88.10（未push/Release/签名；未测魔女；未改原件/真实H/APPDATA；无新游戏副本）。
- `OcrCommand.Run`开头尝试 `Console.OutputEncoding = new UTF8Encoding(false)`（catch忽略，无控制台句柄不影响）；`ocr --json` stdout统一UTF-8，不再依赖GBK代码页；`--out`仍UTF-8无BOM文件。
- 抽出`MatchProjectLines(lines, project)`（Report与测试共用）：归一化OCR行后按`NormalizeForMatch(original)==NormalizeForMatch(src)`匹配已翻译Segment，返回pairs+hit；保留未匹配null。新增`SelfTest.OcrCommandOut.cs`1断言：带空格中文OCR行`说 了 这 么 多 ， 你 是 否 已 年 满 18 岁 ， 并 希 望 继 续 ？`能命中项目原文`说了这么多，你是否已年满18岁，并希望继续？`→`EN matched`，未知句null；Debug selftest **1710/1710 PASS**（1709+1）。
- 实测Debug App `GTBox.exe --cli ocr --image tmp-product-main-menu-h195.png --lang zh-Hans-CN --json --out r162-build\ocr-out.json`（subprocess原始字节）：exit0（OCR初始化约30s，最终正常退出）；stdout raw_len1583按UTF-8解码成功、FFFD0、含`新游戏`；out文件1,175B存在；控制台JSON与--out均为UTF-8。
- 边界：不提升OCR识别质量；未做`ocr --game`全流程（启动/截图/词典/--out）真机验收；`--game`和`--image`共用Report/MatchProjectLines/序列化；BrokenSky首/次行误识仍存；未改其它CLI控制台编码。H release/构建见release notes。
