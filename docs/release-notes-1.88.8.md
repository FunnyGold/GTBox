# GTBox 1.88.8 更新说明（Round158；本地构建，未 push/未 release）

## G2.5：`ocr` CLI词典匹配/`--click`接入CJK空白归一化
- 真实截图发现Windows OCR中文常带字间空格，旧`ocr` CLI词典精确匹配/`--click`直接使用原始文本导致matched0/中文点击失败；复用已有`OcrTextNormalizer`：`NormalizeForMatch`（CJK行再收拢剩余空白、纯英文保留词间空格）与`LineContains`；`Report`归一化显示/匹配，`--click`改归一化包含；JSON结构保持。
- 新增3自测（中文OCR空格+数字；英文I AGREE与any/anykey边界；null/空安全）；Debug selftest **1708/1708**；H release selftest见最终补记。
- 边界：真实BrokenSky截图产品OCR原始文本含U+FFFD（同图RapidOCR可读），空白归一化不恢复U+FFFD，真实matched0仍可能；不提升Windows OCR识别/编码质量，未换OCR引擎。未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 536c2e29重建publish+setup成功；H安装`1.88.8+536c2e29e4ceed4a4192da183522d57cfb799e24`；H release selftest **1707/1707 PASS**；Debug selftest **1708/1708**；H/镜像dist同步为1.88.8；未push/Release/签名。


## 重要更正（2026-12-27 21:20，Round159）：产品OCR并非输出U+FFFD；是GBK控制台编码被误按UTF-8解码
- 复核方式：Python subprocess直接捕获原始stdout字节并按GBK/GB18030解码（不先按UTF-8解码）。结果U+FFFD计数0；中文完整。
- Unity菜单截图（tmp-product-main-menu-h195.png，1920x1080）产品内置OCR 14行，实际读出：新游戏 / The looming… / 显示模式： / 退出 / 全屏窗口 / 画廊 / 高分榜 / 制作人员 / v6d等；中文均正确，无替换符/乱码。证据audit`r158-ocr-smoke\unity-rawgbk.txt`。
- BrokenSky警告页截图（brokensky-adv-9.png，1755x1017）产品内置OCR 3行：`破碎天`（首行错/漏字，疑装饰字体/识别）；第二行若干误识；第三行完整正确`说了这么多，你是否已年满 18 岁，并希望继续？`（仅数字18两侧有空格）；无U+FFFD。证据`r158-ocr-smoke\broken-rawgbk.txt`。
- 结论更正：**1.88.8修复依然必要且有效**——产品OCR正确返回中文，但Windows OCR在大多数中文字之间插入空格（数字/ASCII旁保留空格），旧OcrCommand直接精确匹配→matched0/中文--click失败；新NormalizeForMatch把含CJK行的剩余空白收拢为`说了这么多，你是否已年满18岁，并希望继续？`，与项目原文匹配；纯英文空格仍保留。真实截图`ocr --image`不加载项目，所以matched=0属正常（无项目），不是OCR没认出中文。
- 需注意：产品CLI `--json`目前按控制台GBK输出（非UTF-8流）；UTF-8管道读取会得到替换符/错误解码，这是输出编码约定问题而非OCR文本损坏。后续可考虑`--json`强制控制台UTF-8或提供`--out <utf8.json>`，本轮未改输出编码行为，避免破坏现有管道；使用方应设置`chcp 65001`/`Console.OutputEncoding`或按GBK解码。
- 因此上轮“产品OCR原始U+FFFD/识别质量限制”的叙述作废；实际限制是：装饰字体首行可误识、GBK控制台编码约定、--image不匹配项目、未做真实--game匹配实玩。
