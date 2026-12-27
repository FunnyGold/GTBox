# GTBox 1.88.5 更新说明（Round150；本地构建，未 push/未 Release）

## G7：`fontprobe --json` 结构化诊断输出
- `fontprobe`新增`--json`：单行JSON（fontPath/familyHint/计数/missingCodepoints/unknownCodepoints）；配合`--find-fallbacks`附fallbackCandidates（familyHint/coveredCount/missingCount/missingCodepoints）；码点U+XXXX，中文/加号不转义；退出码保持0/2/1语义；只读cmap。
- 新增2自测（缺失U+10FFFF JSON字段、Segoe UI Emoji fallback结构）；Debug selftest **1702/1702**；H release selftest见最终补记。仍无引擎回退接线；未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD c3542e29重建publish+setup成功；H安装`1.88.5+c3542e295d776bd7bed15d7cc99e5dcef6bf4c0c`；H release selftest **1701/1701 PASS**；Debug selftest **1702/1702**；安装版`fontprobe --sample --find-fallbacks --json`输出单行JSON（U+/中文不转义；60/54/6/0；fallbackCandidates12项）exit2；H/镜像dist同步为1.88.5；未push/Release/签名。
