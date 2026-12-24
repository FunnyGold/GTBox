# Round92 H1.87.69 真机验证：R90重提取新版项目(16299段)覆盖warning正文/按钮——填合成`【译】`后运行时注入installed开，真实窗口OCR可见warning正文开头/虚构声明/成人按钮均带【译】前缀

## 0. 结论（PASS：新提取项目16299段覆盖警告正文，运行时注入有效；合成`【译】原文`非人类翻译；当前GTBox=0/自有WebView0；msedgewebview2仍6基线）

- **被测H1.87.69**：FileVersion **1.87.69.0**，Product **1.87.69+fb2a9fd1ed81ec4167949f7f3c50b838da24f99a**，SHA `92F0E7E360FEB51D2098C434696AEE405D33EBE93E8EE33D5147D25D6EB0D1B5`；真实安装H+真实Ashfall HTML；不改源码/未commit/push；只audit data/APPDATA；H真实data/project未动。
- **R90新提取项目（真实数据，只读复制）**：`H:\File\DeepSeek\gtbox-audit-20261224\r90-twine-extract\data\projects\6491e4d96d1e22c555b4f48249b057c3.project.json`，5,341,596B，**Segments=16299**，全部Original非空16299、原Translated空0。
  - 审计新data `r92-twine-fresh-project\data`：library仅Ashfall真实条目（复制r91 audit data的library/settings/glossary/tags）+ 该项目；H真实data/project未动。
  - **合成测试译文全填：16299/16299**，`Translated="【译】"+Original`（非人类真实翻译；仅测试覆盖）；输出项目5,956,508B SHA256 `d9d0fc3c9fd7644734686d7d9561eba6f3d7587886568ff4c02f839fc4b22d71`；记录`seed-stats.json`。
  - **warning/button覆盖样本（新版新增，旧16838版没有）**：`tw-frag-4580706-0` `Before you begin.`→`【译】Before you begin.`；**`tw-frag-4580706-1` jsf:4580706:1 `Ashfall RPG is a survival horror game for adults. …`→`【译】Ashfall RPG is a survival horror…`**；`tw-frag-4581099-0` `This is a work of fiction. Nothing here is advice, and nothing here is real.`→`【译】This is a work…`；`tw-js-4581208` `I am 18 or older, and I understand`→`【译】I am 18 or older, and I understand`。
- **H真机运行（21:20:44–21:21:32，H PID31072 main`0x690CC4`）**：
  - 主窗UIA `注入运行` enabled=True rect695,574,80×36→RealClick成功；**RuntimeHost首见932ms** `GTBox · Ashfall RPG v0.6.4` rect320,110,1280×860；overlay首见941ms。
  - **overlay真实UIA三阶段时间线**（350ms轮询，names存`uia-snap-*`/`uia-during-injecting.txt`/`uia-installed.txt`）：
    - **t=2786ms** `运行时翻译：尚未就绪`
    - **t=3827ms** `运行时翻译：正在注入…（大词典可能要十余秒）`（首次；随后t=5332/11738/13238ms也捕获同label；`uia-t4s`/`uia-t8s`保存原文）
    - **t=18858ms** `运行时翻译：开（点击关闭）`（首次installed开；t=20768/22190 raw installed均同，final t=25714ms同）
    - 中间部分采样短暂status元素空（UI刷新间隙，前后同label重现，非失败）。
  - **installed=true确认**：本轮脚本点击日志tab3次均未切到日志（`uia-overlay-log.txt`仅footer；不把脚本logOk=false当产品bug/不冒充读到完成日志）；**真实UIA installed原文`运行时翻译：开（点击关闭）` + host-final OCR前缀+中文状态双证**；注入完成日志原文`注入完成：回执 installed=true，翻译=开，DOM 文本翻译`已由R89同项目/同引擎保留。
- **host-final.png（502,401B，外部audit保留）OCR客观结果（关键覆盖证据）**：
  - **中文OCR原句（zh-Hans-CN，`ocr-host-final-zh-Hans-CN.txt`）**：
    - 警告正文起始区：**`[ 译 〗 e - 》 ． （ 译 〗 AshfallRPGisasurvivalhorrorgamefor …`**（顶部`[译〗`是`【译】Before you begin.`的OCR近似；正文开头`（译〗AshfallRPG…`对应`【译】Ashfall RPG is…`，**warning正文不再从纯英文开头，已带【译】前缀**；后缀仍英文Original，因为是合成`【译】原文`非中文翻译）
    - 虚构声明：**`[ 讠 畢 〕 Th a work Of fiction- Nothing here is advice, and nothing here is real.`**（`【译】This is a work…`OCR近似，带前缀）
    - **成人确认按钮：`（ 译 ] IAM 0 R OLOER, 員 0 | UNOERSTANO`**（`【译】I AM 18 OR OLDER, AND I UNDERSTAND`OCR近似，带【译】前缀；不再是纯英文开头）
    - overlay状态中文OCR可见`运 行 0 ： 开 （点 击 关…`（对应`运行时翻译：开（点击关闭）`）。
  - 英文OCR（en-US）读出`Ashfall RPG is a survival horror…`全文及`I AM 18 OR OLDER…`，但不识别中文方括号前缀`【译】`（英文OCR天然忽略/无法读中文前缀）；**中文OCR明确读出了三处前缀近似形式**；原截图PNG保留可客观复查。
  - OCR误差如实：中文OCR把`【译】`读成`[译〗]`/`[讠畢]`/`（译]`、个别英文词误识别；但三处前缀位置与新版项目四段`【译】原文`一致，正文开头不再纯英文，满足合成前缀覆盖验证。
- **判读**：R90重提取新版项目16299段含warning正文`jsf:4580706:1`/`Before you begin.`/fiction/button；填`【译】原文`后H1.87.69运行时注入完成（UIA开），真实窗口载体OCR出现warning正文开头/虚构声明/成人按钮的【译】前缀——**新版项目能覆盖旧版未覆盖的warning正文；运行时翻译机制有效**。后缀仍是英文原文是合成译文仅前缀的预期，并非缺译；真实中文翻译需后续提供人类译文。
- **清理**：真实WM_CLOSE关闭runtimehost与H main；自有WebView随H退出（ownWebview=0）；msedgewebview2总数启动前后均6（其它原有未动）；当前GTBox=0；未改产品/未改H真实data/project/原HTML；未commit/push/Release。

## 1. 证据/脚本

| 项 | 实际值 |
|---|---|
| H | 1.87.69.0 / prod1.87.69+fb2a9fd1ed81ec4167949f7f3c50b838da24f99a / SHA92F0E7E360FEB51D2098C434696AEE405D33EBE93E8EE33D5147D25D6EB0D1B5 |
| 样本/隔离 | R90新提取project复制到r92 audit data；全16299填合成译；library仅Ashfall真实条目；APPDATA/HOME/TEMP隔离；H真实data/project未动 |
| 脚本 | 外部`r92-twine-fresh-project\run-r92-fresh.ps1`（R91 status driver改OutRoot/evidence名+e日志tab读取3次重试；真实RealClick注入运行；350ms轮询overlay UIA；PrintWindow host-final+桌面截图+Windows OCR；WM_CLOSE清理）；repo副本`tools\compat-other-engine\r92-run-twine-fresh.ps1` |
| 轻证据（repo，28文件/52,235B，无PNG/work） | `tools\compat-other-engine\evidence\library-r92\`：`H18769-Twine-FreshProject\`（events.log、summary.json、hostlog.txt、uia-during-injecting.txt、uia-installed.txt、uia-t4s/uia-t8s、uia-snap-0..11、uia-after-observe、uia-overlay-log.txt、ocr-host-final-en/zh、ocr-desktop-after-en/zh共25）+ 根`seed-stats.json`、`run-r92-console.txt`、`run-r92-fresh.ps1` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r92-twine-fresh-project\`（含host-final.png 502,401B、desktop-after.png、console/work隔离home） |

## 2. 未验/限制（如实）

- 本轮日志tab3次点击读取仍未切到日志（脚本读取问题；只footer），不冒充本轮读到`注入完成…`日志；以真实overlay UIA installed开+host OCR前缀为证；同机制日志完成原文见R89已保留。
- 合成译仅是`【译】原文`，不是中文翻译；OCR无法完美读出`【译】`方括号（近似`[译〗]`/`[讠畢]`/`（译]`），后缀英文原文属预期；未点击成人确认按钮进入后续页；未逐页/全16299条目视；未CDP DOM；未修改产品/未改H真实data；当前自有残留0。
