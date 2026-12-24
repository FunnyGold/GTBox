# GTBox 1.87.68 更新说明（Round86/87；ponytail；Godot 覆盖包英文内置需手动切语言的可见提示）

本版修复 Godot 覆盖包在“英文为内置文案、不读 i18n/en.json”的游戏（真实样本 Going Flat，Godot 4.4.1）上构建成功但用户看不到译文的认知缺口：此前 `GodotOverlay.Build` 成功消息丢弃 `patch.Warnings`，`RuntimeTranslationPrep` 只返回泛“已生成覆盖包（原文件不动），启动时带 --main-pack”，宿主用户不知道必须进入游戏 Settings → Language 切换简体中文，误以为注入翻译缺失。本版只增加诚实可操作提示，**不改游戏选择/不自动改 APPDATA 设置/不改 4.5+ 安全 gate/不改启动、取消、对齐、保活、run-copy 流程**。

## 1. 实现（4 文件 +87/-3 + 版本号7文件）
- `GodotOverlay.cs` +48：`Build` 成功消息保留原前缀，并把非空 `patch.Warnings` 以“警告：…”附加（CLI --build 直接可见）；新增纯 `GodotLanguageAdvisory`：`HasManualLanguageSwitchWarning` 识别英文内置/需游戏内 Settings→Language 切换 warning；`SummaryFor`/`HintFor` 生成明确提示；**`ShouldShowHostAdvisory` 仅 `Failure==None && RunCopyGame==null && ExtraArgs`含 `--main-pack` && warning 时 true**（修复 must-fix：GodotRunCopy 安全运行副本成功 Summary 含相同英文内置 warning 不再误触发宿主“覆盖包已生成”提示）。
- `RuntimeTranslationPrep.cs` +6/-1：覆盖包成功命中 warning 时 Summary/Hint 明确“英文为内置，默认英文界面仍显示原文；请进入游戏 Settings → Language 选择简体中文后再显示译文；启动参数 --language 不会自动切换此游戏”；未命中原文案逐字不变；run-copy/失败文案不改。
- `NativeHostWindow.xaml.cs` +13：开始游戏时若 `_prep` 为覆盖包成功且 `ShouldShowHostAdvisory` true，追加 `_boundaryHints`（overlay 状态/详情边界提示可见）并将同一提示追加到 `InfoText`（去重+Log）；`Failure` 仍 None、游戏照常启动；失败/取消/对齐/不杀流程不变。
- `SelfTest.GodotOverlay.cs` +23：+2 断言（warning 识别/Summary/Hint；overlay true 与 run-copy/无warning/无--main-pack/失败 false）→ Debug **1561/1561 PASS**；H **1564/1564 PASS**。
- generic 只读复核最终 Ship 无剩余 must-fix（曾发现 run-copy 路径误触发 must-fix 已修并复核；非阻断：warning 识别略宽、文案假设TargetLang简体中文）。

## 2. 真实证据与验收（无产品P0/P1）
- **Godot 4.5.1 Project Hadal（真实缺口，本版不改）**：436段合成译→overlay gate 阻止（`.gdc/.scn/.res` 格式与4.4不同，rc1未生成pck原exe未改）；4.5+二进制文本注入需直接补丁/原生桥，后续评估。
- **Godot 4.4.1 Going Flat（R84/R85/R87）**：合成译文22204/22204→overlay成功生成 584,895,520B SHA256 `6366457447448E3EBA2F8853C076CE443E23214B330A943DB7B0A52A5E813C47`（i18n/zh_CN 21357条+tracks25+captions538，共改21920处；保留真实游戏目录，原exe未改）。
  - R85独立audit APPDATA窗口捕获OCR：默认启动年龄门英文原文；`--language zh_CN`仍英文（该游戏忽略CLI语言参数）；隔离settings.json `lang=zh_CN`+同overlay重启→主菜单OCR实显 `【译】New game / 【译】Saves / 【译】Load a save or replay any day / 【译】Settings / 【译】Desk mode / 【译】Language / 【译】Quit / 【译】Support on Patreon / 【译】Patreon`，大标题GOING FLAT仍英文（logo不声称已译）。→注入本体有效、默认英文不自动切换为根因；合成测试译文非人类翻译质量。
  - R87 H1.87.68真机：H PID22252真实点注入运行→loading首见937ms→GoingFlat进程首见22234ms PID34252→host上屏37950ms `GTBox · Going Flat` rect320,110,1280×860、overlay native `原生嵌入 · Godot`；overlay日志tab真实读出新警告原文（翻译准备/→Hint/语言提示，含Settings→Language选简体中文、默认英文仍原文、--language不会自动切换）；桌面截图OCR默认年龄门仍英文原文、无【译】，未冒充默认中文。H退出清理当前0。InfoText/边界提示单独读取本轮未做（仅日志tab），不冒充。
- **H1.87.68门禁**：prod `1.87.68+f4283edffd85f42d9a786a9e3a65764bc6bb2af1`；首次 selftest **1564/1564 PASS**（`h18768-selftest\logs\selftest-20261224-195544.log`）；库80/0；全页UIA **97/97 6/6 PASS**（`r87-uia-smoke-H18768`）；聚焦UIA **46/46 PASS**（`r87-focused-H18768`）；Setup **96,076,761B** / zip **105,481,326B**；H dist仅1.87.68；镜像删63保留 **64–68五版**。
- 报告：`docs\evidence\godot-overlay-language-advisory-2026-12-24.md`8,000B + `godot-overlay-language-advisory-h18768-2026-12-24.md`8,679B；轻证据 `tools\compat-godot-translation\evidence\chona-r86\` 5文件205,132B、`library-r84/`12文件16,618B、`library-r85/`7文件、`library-r87/`10文件37,073B；脚本r84/r87 runner；PNG/work在外部audit。
- 文档发布口径：代码commit f4283edf；本地docs收尾另commit并ff-only同步镜像；**未push GitHub/Release/签名**（上次授权已用）；任务板in_progress空；旧pending task-174；整体Objective未完成（4.5+二进制注入、附加翻译缺失等仍待）。
