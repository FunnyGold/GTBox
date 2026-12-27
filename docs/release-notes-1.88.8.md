# GTBox 1.88.8 更新说明（Round158；本地构建，未 push/未 release）

## G2.5：`ocr` CLI词典匹配/`--click`接入CJK空白归一化
- 真实截图发现Windows OCR中文常带字间空格，旧`ocr` CLI词典精确匹配/`--click`直接使用原始文本导致matched0/中文点击失败；复用已有`OcrTextNormalizer`：`NormalizeForMatch`（CJK行再收拢剩余空白、纯英文保留词间空格）与`LineContains`；`Report`归一化显示/匹配，`--click`改归一化包含；JSON结构保持。
- 新增3自测（中文OCR空格+数字；英文I AGREE与any/anykey边界；null/空安全）；Debug selftest **1708/1708**；H release selftest见最终补记。
- 边界：真实BrokenSky截图产品OCR原始文本含U+FFFD（同图RapidOCR可读），空白归一化不恢复U+FFFD，真实matched0仍可能；不提升Windows OCR识别/编码质量，未换OCR引擎。未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 536c2e29重建publish+setup成功；H安装`1.88.8+536c2e29e4ceed4a4192da183522d57cfb799e24`；H release selftest **1707/1707 PASS**；Debug selftest **1708/1708**；H/镜像dist同步为1.88.8；未push/Release/签名。
