# Round89 H1.87.68 Twine/Ashfall 长等待复核（更正 R88）：运行时注入**实际完成、约15~19s异步生效**，installed=true/翻译=开/DOM文本翻译；已译成人确认按钮OCR中文，项目无译文的warning正文仍英文

## 0. 重要更正（推翻 R88“完全未注入/尚未就绪 bug”的初步结论）

- **R89 两轮长等待实测确认：Ashfall RPG v0.6.4（Twine）H1.87.68 RuntimeHost/WebView2启动后，运行时DOM文本翻译在导航后约15~19s真实完成生效**（不是完全未注入；R88只在约11~20s读页面/日志，属于过早阶段）。
- 真实 overlay 日志tab原文（关键）：
  - `[20:35:10] WebView2 159.0.4402.78`
  - `[20:35:10] 加载 file:///E:/Other/Game/F95Zon/%E6%9C%AA%E7%8E%A9/Ashfall%20RPG%20v0.6.4/Ashfall%20RPG%20v0.6.4.html`
  - `[20:35:11] 导航完成 success=True`
  - **`[20:35:26] 注入完成：回执 installed=true，翻译=开，DOM 文本翻译`**（R89第一轮130s：H PID32304 main0xE0CE2；RuntimeHost首见1065ms、overlay1073ms；导航→注入完成约15s）
  - R89b重复50s轮（H PID?见console；20:39:21 runtimehost首见1019ms；`[20:39:37] 注入完成：回执 installed=true，翻译=开，DOM 文本翻译`，约16s；与第一轮一致）。
- **R89b 注入完成后真实 RuntimeHost 窗口 PrintWindow 截图 `host-final.png`（464,661B，外部audit）OCR**：中文OCR在页面成人确认按钮位置读到 **`我 岁 或 以 上 ， 且 悝 解`**（对应项目译文`我18岁或以上，且理解`；OCR漏掉数字18/理解字误差），证明DOM按钮已被替换为中文；英文OCR对中文按钮不识别，仅读出上方仍英文的warning正文。
- **缺斤少两的真实范围**：warning正文`Ashfall RPG is a survival horror…`等在H真实项目16838条中没有对应译文条目（搜索0命中），故仍英文原文——是**项目译文覆盖缺口/部分未译**，不是运行时注入完全失效；**已译条目（成人确认按钮）确实显示中文，运行时注入有效**。
- 本轮不改产品/未commit/push/Release；只独立audit data克隆与自有H/WebView；当前GTBox=0，自有webview=0；msedgewebview2总数6=启动前基线未动。
- 被测H1.87.68：FileVersion1.87.68.0 / Product `1.87.68+f4283edffd85f42d9a786a9e3a65764bc6bb2af1` / SHA `31298EA85469D2EDA29D676B20CAB97C86A25CEE5A9A81955F221FE5D3420A8E`；audit data克隆自R88（H真实library/project复制；audit library仅Ashfall真实条目；项目16838/16838真实中文译文，SHA2568a584d32…；H真实data未动）。
- **R88报告已追加更正段并同步外部audit**：R88“尚未就绪/未注入、未生效”结论已修订为“异步较慢约15~19s后生效；已译按钮中文、未译正文英文；并非完全未注入bug”。

## 1. R89方法与时间线

- **脚本**：`r89-twine-longwait\run-r89-twine-long.ps1`（同R88驱动，seeded clone data，隔离APPDATA/HOME/TEMP；真实RealClick主窗`注入运行` enabled=True；每~1s轮询overlay/日志tab，记录时间线；MaxWaitSec130；第二轮R89b MaxWaitSec50并在结束后激活RuntimeHost用WinProbe.Capture抓窗口PNG+OCR）。repo副本`tools\compat-other-engine\r89-run-twine-long.ps1`。
- **第一轮（MaxWaitSec=130，20:34:59–20:37:30）**：H PID32304 main0xE0CE2；注入运行enabledTrue rect695,574,80×36→RealClick；runtimehost1065ms `GTBox · Ashfall RPG v0.6.4`；overlay1073ms；初始expand names; 20:35:26日志出现注入完成installed=true翻译开DOM文本翻译；之后直到20:37:20结束日志未再变化（无失败/回滚）；第一轮截图desktop-final被前景DSH遮挡不作游戏画面证据。
- **第二轮（R89b MaxWaitSec=50，20:39:21–20:40:24）**：H1.87.68同一data；runtimehost首见1019ms；`[20:39:37] 注入完成：回执 installed=true，翻译=开，DOM 文本翻译`；**激活RuntimeHost并PrintWindow抓host-final.png**（464,661B）+OCR en/zh，中文OCR读出按钮`我 岁 或 以 上 ， 且 悝 解`。
- **脚本状态检测限制（如实，不当作产品失败）**：R89的summary字段`ready=false/finalStatus=(missing)/initialStatus=status label not found`是因为overlay在之前R88持久化的日志tab/紧凑状态，脚本展开后实际停在日志tab（最终overlay names含日志全文+运行/状态/修改/日志 tab，但状态文案未在UIA names出现）；日志和host截图OCR客观证明注入完成；不采信script ready=false为“未就绪”。未需要点击重新注入/重新加载；脚本未点它们（日志已自动完成）。

## 2. 证据/限制

| 项 | 实际值 |
|---|---|
| H版本 | 1.87.68.0 / prod1.87.68+f4283edffd85f42d9a786a9e3a65764bc6bb2af1 / SHA31298EA85469D2EDA29D676B20CAB97C86A25CEE5A9A81955F221FE5D3420A8E |
| 样本/隔离 | R88同audit seeded data克隆到r89 data（H真实data未动）；项目16838真实译文；APPDATA/HOME/TEMP隔离；原HTML未改 |
| 轻证据（repo，12文件/50,333B，无PNG/work） | `tools\compat-other-engine\evidence\library-r89\H18768-Twine-LongWait\`：events.log、summary.json、hostlog.txt、uia-final-overlay.txt、uia-final-overlay-log.txt、ocr-desktop-final-notready-en/zh、ocr-host-final-en-US.txt、ocr-host-final-zh-Hans-CN.txt；根`run-r89-console.txt`（130s轮）、`run-r89b-console.txt`（50s+host截图轮）、`run-r89-twine-long.ps1` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r89-twine-longwait\`（evidence含host-final.png、desktop-final-notready.png；work隔离home） |
| 报告 | `H:\File\DeepSeek\GTBox\docs\evidence\twine-translation-r89-longwait-2026-12-24.md`；外部audit同副本；R88报告头部已加更正并同步r88 audit |
| 限制 | 未逐页后续导航/多次长等待；R89第一次desktop截图被前景DSH遮挡；R89b host-final.png OCR中文字有识别错/漏（“我岁或以上，且悝解”对应按钮译文，数字18漏识别）；未做CDP DOM独立读取；overlay运行tab状态文案本轮未被脚本UI读回（脚本tab状态问题），但日志“installed=true翻译=开DOM文本翻译”+OCR中文按钮双证；未验证所有16838条显示；未改产品/未commit/push/Release |

## 3. 结论摘要

- **更正**：Twine运行时翻译**不是完全未注入**；H1.87.68启动Ashfall后约15~19s异步完成，overlay日志明确`注入完成：回执 installed=true，翻译=开，DOM 文本翻译`，已译成人确认按钮在真实WebView2窗口截图OCR中显示中文；R88过早结论作废。
- **缺斤少两**：项目无译文的英文warning正文仍英文；项目有译文的按钮已中文；属于项目翻译条目的覆盖缺口，不是注入机制完全失效。默认/未译页面仍可读到英文原文（如warning正文）；建议后续核对项目全部可见文本覆盖/补译warning条目。当前自有残留0，msedgewebview2基线6未动。
