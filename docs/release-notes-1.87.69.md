# GTBox 1.87.69 更新说明（Round91；ponytail；运行时宿主大词典注入期间“正在注入…”可见状态）

真实 Twine Ashfall 项目16838条/6.2MB词典：H1.87.68 注入约15–16秒后才 installed=true/DOM文本翻译（R89日志+OCR中文按钮已验证），期间overlay翻译动作仍显示“运行时翻译：尚未就绪”，用户易误认为翻译缺失。本版只把该期间的状态文案改清楚，不改注入状态机/流程/其它引擎/启动/取消/对齐/保活/run-copy。

## 1. 实现（2文件 +35/-2 +版本号7文件）
- `RuntimeHostWindow.xaml.cs` +18/-2：新增纯 `TwineInjectStatusCopy.TranslateAction(hasDict, installed, injecting, translateOn)`；`BuildOverlayActions` 的翻译动作 Label/DisabledReason 改用它：
  - `dict>0` 且注入中（`_injectState==Injecting || _injecting`，未installed）→ Label **`运行时翻译：正在注入…（大词典可能要十余秒）`**；DisabledReason **`正在下发词典并注入页面，请稍候（大词典可能要十余秒）`**。
  - `Pending`/未注入且非注入中、Failed → 原 `运行时翻译：尚未就绪` + 原 DisabledReason 逐字。
  - `Installed` → `运行时翻译：开（点击关闭）` / `运行时翻译：关（点击开启）` 原文（installed优先）。
  - `dict==0` → `运行时翻译：无可用译文` + 原 Reason。
- `SelfTest.EmbedDisplay.cs` +19：新增1断言 → Debug **1562/1562 PASS**；H **1565/1565 PASS**。
- generic只读复核 **Ship 无 must-fix**（校验helper分支/installed优先/Pending原文/dict0/未改状态机流程；非阻断建议OR简化留后续）。

## 2. 真实H1.87.69验收（PASS）
- 产物：`1.87.69+fb2a9fd1ed81ec4167949f7f3c50b838da24f99a`，代码commit `fb2a9fd1`；H SHA256 `92F0E7E360FEB51D2098C434696AEE405D33EBE93E8EE33D5147D25D6EB0D1B5`；独立audit克隆R89 seeded Ashfall数据（H真实data未动）启动H PID32064，真实UIA点`注入运行` enabledTrue→RealClick；RuntimeHost首见980ms `GTBox · Ashfall RPG v0.6.4` 1280×860，overlay989ms。
- **真实overlay UIA三阶段原文时间线**（350ms轮询）：
  - t=2935ms `运行时翻译：尚未就绪`
  - **t=3581ms 首次捕获 `运行时翻译：正在注入…（大词典可能要十余秒）`**（t=6705/10396亦见；中间短暂空元素为WPF刷新空档，前后同label重现，非失败）
  - **t=17461ms `运行时翻译：开（点击关闭）`**（t=19376/22208/25711 final同）
- `host-final.png` OCR zh 成人按钮 `我 岁 或 以 上 ， 且 悝 解`（对应真实译文`我18岁或以上，且理解`，OCR漏18/个别字）；右侧OCR可见开状态；英文OCR只读未译warning正文（项目无译条目，R89已证为旧项目覆盖缺口；R90新extract含warning）。
- 诚实限制：本轮脚本未切日志tab（uia-overlay-log仅footer，summary.logComplete=false，不当bug）；注入完成日志原文见R89 `注入完成：回执 installed=true，翻译=开，DOM 文本翻译`；R91主证=实时UIA三阶段+host OCR中文按钮。未逐页/全16838项；未改产品外文件；当前0残留，原WebView2基线未动。
- 报告：`docs/evidence/twine-injecting-status-r91-2026-12-24.md`（7,081B，chona+library+R91）；轻证据 `tools/compat-other-engine/evidence/chona-r91/`（2文件194,290B）与`library-r91/`（24文件48,970B）；脚本 `r91-run-twine-status.ps1`；外部audit `r91-twine-inject-status`、`r91-twine-injecting-status`。

## 3. 门禁/交付/状态
- H1.87.69 首次 selftest **1565/1565 PASS**（`h18769-selftest\logs\selftest-20261224-210631.log`）；库80/0；全页UIA **97/97 6/6 PASS**（`r91-uia-smoke-H18769`）；聚焦UIA **46/46 PASS**（`r91-focused-H18769`）。
- 产物：Setup **96,083,369B** / zip **105,491,540B**；H dist仅1.87.69；镜像删64保留 **65–69五版**；build-info version1.87.69 commitfb2a9fd1 clean=True。
- **未push GitHub/Release/签名**（上次授权已用）；本地docs收尾另commit同步镜像；整体Objective未完成：Godot4.5.1 Hadal二进制文本注入缺口、默认真实中文需切zh_CN、旧项目覆盖提示、附加运行时翻译等仍待。
