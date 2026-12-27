# G7 fontprobe 结构化 JSON 输出（2026-12-27，Round150）

- 起点H1.88.4/commit11d6a5a8；本地版本1.88.5（未push/Release/签名；未测魔女；未改原件/真实H数据；无新游戏副本）。给fontprobe增加`--json`，便于脚本/引擎/后续报告自动消费缺字结果。
- `FontProbeJson.Serialize(report, fallbacks?)`（FontCoverageProbe.cs）：字段fontPath/familyHint/totalCodepoints/presentCount/missingCount/unknownCount/missingCodepoints[]/unknownCodepoints[]；`--find-fallbacks`且有缺失时附`fallbackCandidates[]`（fontPath/familyHint/coveredCount/missingCount/missingCodepoints[]）；码点格式`U+XXXX`；使用UnsafeRelaxedJsonEscaping保持中文/加号可读；未知候选/无fallback时不虚报。
- FontProbeCommand：`--json`时只输出一行JSON（无普通文本说明），退出码保持0全有/2有缺失或unknown/1参数或字体读取失败；`--json`可与`--find-fallbacks`、`--sample/--text/--text-file`组合。
- 新增`SelfTest.FontProbeJson.cs`2断言：Noto "A"+U+10FFFF报告JSON的family/total2/present1/missing ["U+10FFFF"]；😀🎮报告fallbackCandidates解析出Segoe UI Emoji coveredCount2。Leade修复测试第二断言使用emoji报告后Debug selftest **1702/1702 PASS**（1700+2）；H release/构建见release notes。
- 实测Debug CLI `fontprobe --font Noto... --sample --find-fallbacks --json`输出单行JSON：Noto 60/54/6/0，missing U+20000/U+2A6A5/U+2714/U+1F600/U+1F3AE/U+25AF；fallbackCandidates 12项Segoe UI Emoji/Symbol covered4等；退出2；随后切换UnsafeRelaxedJsonEscaping使U+和中文不转义（最终构建验证）。仅只读诊断；未接入引擎回退。
