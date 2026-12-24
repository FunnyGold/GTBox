# Round90 Twine Ashfall 缺斤少两复核：旧项目过旧而非运行时漏注入（无产品改动）

- 背景：R89证明H1.87.68 Twine运行时注入约15–16秒后已 installed=true/翻译开/DOM文本翻译，成人按钮中文已OCR；首屏warning正文仍英文。
- 本轮用H1.87.68 `gtbox-cli --cli extract --game <真实Ashfall HTML>` 在**独立audit data**重新提取（exit0耗时4.1s；H真实data未改）：passages160/脚本43，输出共**16299**条（旧H项目16838条）；新提取中 `survival horror` / `graphic violence` / `Nothing explicit` / `I am 18 or older` 全部命中；warning原文在 `jsf:4580706:1` len320 ExcludedFalse。
- 旧H项目16838条 vs 新提取16299：共同15149；旧独有1689多为SVG/CSS垃圾属性（如`" flood-opacity="`、`<g class="sbreath"`等），新独有1150含warning段落/真实UI文本（Complications…/For sale/empty/Random name/Next: wave 1）。说明旧项目来自更早提取版本，R89英文warning是**旧项目覆盖缺口**，不是当前运行时注入失效；新提取仍Translated=0，需要用户重新提取后翻译/导入才能覆盖。
- 证据：`tools/compat-other-engine/evidence/library-r90/ashfall-coverage-evidence.txt`；外部audit `r90-twine-extract`含新提取项目（未入repo/H真实data）。
- 下一步：可考虑H对旧项目提示/重建提取；产品侧也可改进注入期间“尚未就绪”→“正在注入运行时翻译…”UX；本次无产品代码改动、未改H真实项目、未push/Release。
