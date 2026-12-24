# Round92 H1.87.69 Twine Ashfall：重新提取的新版16299条项目（合成译文）真实运行验证

- 目的：验证R90发现“旧项目缺warning正文”的修复路径——用H1.87.69重新extract的真实Aшfall项目（audit `r90-twine-extract`，16299段）在独立audit data中填合成测试译文`【译】原文`（16299/16299，非人类翻译；H真实data/项目未动），启动H1.87.69真机点击注入运行，检查新版覆盖是否包含warning正文与成人按钮。
- 结果（library R92；H `1.87.69+fb2a9fd1…` SHA92F0E7E…；audit `r92-twine-fresh-project`；H PID31072）：overlay UIA状态 `t2786ms尚未就绪 → t3827ms运行时翻译：正在注入…（大词典可能要十余秒）（多次重现）→ t18858ms运行时翻译：开（点击关闭）`，installedSeenAt22190ms；`ocr-host-final-zh` 真实画面读到合成前缀 `【译】`出现在 **Ashfall RPG is a survival horror… warning 正文** 开头及后续行、以及 **I AM 18 OR OLDER, I UNDERSTAND** 成人按钮（OCR原文如 `[译] AshfallRPGisasurvivalhorrorgamefor…`、`[译] IAM18OROLDER…`；OCR对中括号/英文有粘连但前缀明确可见）；英文OCR只读英文原句（合成译文保留原文+前缀）。
- 结论：**H1.87.69重新extract的新项目覆盖 warning 段落/按钮；H Twine运行时DOM翻译对warning正文+按钮均生效（合成测试验证）**。R89旧项目只对已有译文的按钮显示中文，warning正文因旧项目无译文仍英文；R90/R92证明重新提取+翻译/导入即可补齐。旧H项目仍未被本测试修改。
- 证据：`tools/compat-other-engine/evidence/library-r92/`（28文件52,235B，无PNG/work）；外部audit `r92-twine-fresh-project`含host-final.png/OCR/summary；脚本`r92-run-twine-fresh.ps1`。报告/日期2026-12-24。
