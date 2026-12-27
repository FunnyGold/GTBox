# GTBox 1.88.2 更新说明（Round140；本地构建，未 push/未 Release）

## G7：`fontprobe --find-fallbacks` 后备字体建议
- 新增FontFallbackFinder与`fontprobe --find-fallbacks`：只读扫描本机Windows Fonts，对主字体缺失码点列出Top12可能覆盖的候选（覆盖/仍缺数+字体族名）；不改字体/注册表/配置，不打包或分发字体。
- 本机Noto Regular样本缺6码点；Segoe UI Emoji/Symbol各覆盖4/6（emoji/符号），SimSun-ExtB等覆盖2/6（ExtB U+20000/U+2A6A5）→需多字体组合；只是系统字体建议，尚未接入引擎fallback链，许可/实际渲染待验。
- 新增4自测（Emoji/SimSun-ExtB覆盖与无效候选）；Debug selftest **1697/1697**；H release selftest见最终补记。未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 90c8d24e重建publish+setup成功；H安装`1.88.2+90c8d24e863982159412abaf0d7865046cb7fd0b`；H release selftest **1696/1696 PASS**；Debug selftest **1697/1697**；H/镜像dist同步为1.88.2；未push/Release/签名。
