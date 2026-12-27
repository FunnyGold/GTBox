# GTBox 1.88.13 更新说明（Round176；本地构建，未 push/未 Release）

## G7/G2.3：`fontprobe` 直读 Godot `.fontdata`
- `fontprobe --font <字体.fontdata>`：自动只读解包 Godot 导出字体的 RSCC（v2 分块 zstd）或 RSRC 资源，提取内嵌 sfnt 后按原 cmap 逻辑报告覆盖/缺失；`--text/--text-file/--sample/--json/--find-fallbacks` 全部可用，JSON 字段不变。
- 损坏/截断/不支持的 `.fontdata` 返回无法读取（exit1）；不写回 PCK/字体。
- 新增 1 断言（最小 sfnt + 3 块 RSCC 合成），Debug selftest 1711/1711。
- 实测 GoingFlat NotoSansSC.fontdata：`渲染𠮷𠀀𪚥龘靐😀🎮✔` 有4缺6（ExtB3/😀🎮/✔），默认样本缺7，fallback候选 Segoe UI Emoji 4/7、SimSun-ExtB 3/7；负向损坏 exit1。
- 证据：docs/evidence/round176-fontprobe-godot-fontdata-2026-12-27.md。H门禁/安装见补记；未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 81eb7591重建publish+setup成功；H安装`1.88.13+81eb75911160060cdc107b8c0c5c3b85173fc441`；H release selftest **1710/1710 PASS**（含新增.fontdata断言；日志r176-fontdata-probe\h-selftest\logs\selftest-20261227-234933.log）；Debug selftest **1711/1711**；安装版`gtbox-cli fontprobe --font NotoSansSC.fontdata`实测present4/missing6/exit2（familyHint Noto Sans SC Thin）；H/镜像dist同步为1.88.13；未push/Release/签名。
