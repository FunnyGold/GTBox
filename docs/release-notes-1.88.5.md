# GTBox 1.88.5 更新说明（Round150；本地构建，未 push/未 Release）

## G7：`fontprobe --json` 结构化诊断输出
- `fontprobe`新增`--json`：单行JSON（fontPath/familyHint/计数/missingCodepoints/unknownCodepoints）；配合`--find-fallbacks`附fallbackCandidates（familyHint/coveredCount/missingCount/missingCodepoints）；码点U+XXXX，中文/加号不转义；退出码保持0/2/1语义；只读cmap。
- 新增2自测（缺失U+10FFFF JSON字段、Segoe UI Emoji fallback结构）；Debug selftest **1702/1702**；H release selftest见最终补记。仍无引擎回退接线；未push/未签名。
