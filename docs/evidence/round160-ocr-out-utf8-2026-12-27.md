# G2.5 `ocr --out <UTF8 JSON文件>`（2026-12-27，Round160）

- 起点H1.88.8/536c2e29；本地版本1.88.9（未push/Release/签名；未测魔女；未改原件/真实H/APPDATA；无新游戏副本）。
- 背景：H1.88.8产品OCR原始stdout是GBK控制台编码（已核实中文完整、无U+FFFD）；UTF-8管道直接读stdout会误解码。本轮增加 `ocr ... --out <file>`，JSON以UTF-8无BOM写盘，不再依赖控制台编码；不改变未指定--out时的已有控制台输出行为。
- `OcrCommand.cs`：解析`--out`并传递`--image`与`--game`两分支的`Report`；`SerializeOcrJson(title,pairs,matched)`统一JSON（title/lines[text,translated]/total/matched，UnsafeRelaxedJsonEscaping中文不转义）；当`--out`给出时创建父目录、`File.WriteAllText(full,json,new UTF8Encoding(false))`写盘并打印“已写入 UTF-8 JSON：<path>”，失败打印原因返回1；`--json`仍同时打印控制台JSON；用法文案更新含`--out <UTF8 JSON文件>`。新增`SelfTest.OcrCommandOut.cs`1断言（JSON title/lines/total/matched/中文不转义）。
- 实测Debug App入口（GTBox.exe --cli ocr，非gtbox-cli；gtbox-cli是Core CLI不含App-only ocr）：`--image tmp-product-main-menu-h195.png --lang zh-Hans-CN --json --out r160-build\ocr-out.json`；exit成功产生`ocr-out.json`1,175B、BOM false、UTF-8解码中文正确（新游戏/显示模式：/退出/全屏窗口/画廊/高分榜/制作人员；FFFD0；total14/matched0因--image不加载项目）；控制台JSON同时保留。
- 门禁：Debug selftest **1709/1709 PASS**（1708+1）；H release/构建见release notes。边界：--out仅写JSON；不改善OCR识别本身（BrokenSky警告页第1/2行误识仍存）；matched需要`ocr --game`加载项目；未新增测试--out游戏分支，但共用同一Report/序列化路径。
