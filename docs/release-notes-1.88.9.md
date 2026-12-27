# GTBox 1.88.9 更新说明（Round160；本地构建，未 push/未 Release）

## G2.5：`ocr --out <UTF8 JSON文件>`
- `ocr`（--image/--game）新增`--out <file>`：以UTF-8无BOM写入结构化JSON（title/lines[text,translated]/total/matched，中文不转义）；解决GBK控制台stdout在UTF-8管道中乱码的约定问题；未给--out时行为不变；`--json`可与--out同用；写入失败返回1并打印原因。
- 新增1断言（SerializeOcrJson结构/中文）；Debug selftest **1709/1709**；H release selftest见最终补记。不提升OCR识别质量；未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD e468b9fe重建publish+setup成功；H安装`1.88.9+e468b9fe5b2f2fe9ab1b51301360e352d08ccfa1`；H release selftest **1708/1708 PASS**；Debug selftest **1709/1709**；Debug GTBox.exe --cli ocr --json --out实测Unity截图：文件1,175B/UTF8无BOM/中文正确(新游戏/显示模式等)/FFFD0/total14；H/镜像dist同步为1.88.9；未push/Release/签名。
