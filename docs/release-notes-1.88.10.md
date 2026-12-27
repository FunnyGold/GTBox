# GTBox 1.88.10 更新说明（Round162；本地构建，未 push/未 Release）

## G2.5：ocr默认UTF-8控制台输出 + 项目匹配路径单测
- `ocr`命令开头设置Console.OutputEncoding=UTF-8（catch失败不阻断）：`--json` stdout直接用UTF-8读取，不再依赖GBK代码页；`--out`仍写UTF-8无BOM JSON；实测Unity真实截图stdout raw UTF8/FFFD0/含“新游戏”，--out 1,175B正常。
- 抽出`MatchProjectLines`，新增1断言验证带空格中文OCR行（含数字18）归一化后可命中项目原文译文、未知句保留null；Debug selftest **1710/1710**；H release selftest见最终补记。未提升OCR识别；未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 09833090重建publish+setup成功；H安装`1.88.10+0983309059f4f16688c8b98bb5be640c3b50b999`；H release selftest **1709/1709 PASS**；Debug selftest **1710/1710**；Debug GTBox.exe --cli ocr --json实测stdout raw UTF8(FFFD0/含新游戏)+--out 1,175B正常；H/镜像dist同步为1.88.10；未push/Release/签名。
