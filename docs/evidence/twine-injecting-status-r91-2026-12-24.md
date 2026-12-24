# Round91 H1.87.69 真机验收：Twine/RuntimeHost 大词典注入期间新状态label `运行时翻译：正在注入…（大词典可能要十余秒）` 实抓；Pending尚未就绪/Installed开依次正确；注入完成后OCR中文按钮生效

## 0. 结论（PASS：三阶段状态全部真实UIA原文捕获；无产品bug；当前GTBox=0/自有WebView0；msedgewebview2仍6基线）

- 被测 **H1.87.69**：FileVersion **1.87.69.0**，ProductVersion **1.87.69+fb2a9fd1ed81ec4167949f7f3c50b838da24f99a**，SHA256 `92F0E7E360FEB51D2098C434696AEE405D33EBE93E8EE33D5147D25D6EB0D1B5`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实 Ashfall HTML；不改源码/未commit/push；H真实data未动；audit `r91-twine-inject-status\data`克隆自R89 seeded data（Ashfall真实项目16838/16838真实中文译文；audit library仅Ashfall真实条目；清理overlay tab偏好使其默认运行tab供读状态）；APPDATA/HOME/TEMP隔离。
- **真机运行（21:10:24–21:11:12，H PID32064 main`0x180CC6`）**：
  - UIA主窗`注入运行` enabled=True rect695,574,80×36→RealClick成功；runtimehost首见980ms `GTBox · Ashfall RPG v0.6.4` rect320,110,1280×860；overlay首见989ms。
  - overlay展开后初始原文names（t=2923ms）：`GTBOX · 运行覆盖层 | Ashfall RPG v0.6.4 | 运行时宿主 · Twine / SugarCube（HTML） · 单文件直开 | 关闭 × | 运行 | 状态 | 修改 | 日志 | 运行时翻译：尚未就绪 | 重新加载页面 | 截图 | 运行时统计 | 打开游戏目录 | 关闭宿主 | …`。
  - **真实UIA状态时间线（350ms轮询，按点击后ms；完整names保存在uia-snap-*.txt/uia-during-injecting.txt/uia-installed.txt）**：
    - **t=2935ms `运行时翻译：尚未就绪`**（Pending原文）
    - **t=3581ms `运行时翻译：正在注入…（大词典可能要十余秒）`** ←新label首次真实捕获；对应完整names `uia-during-injecting.txt`/`uia-t4s.txt`含此原文；`重新加载页面`仍可用、`运行时翻译：正在注入…（大词典可能要十余秒）`即工具label。
    - t=4659ms 短暂无status元素（WPF刷新间隙，脚本记录空；非产品未就绪/失败）
    - t=6705ms、t=10396ms 再次捕获同一新label `运行时翻译：正在注入…（大词典可能要十余秒）`（`uia-t8s.txt`/snap-3/snap-5）
    - **t=17461ms `运行时翻译：开（点击关闭）`** ←Installed原文（首次开）；随后t=18882ms短暂空、t=19376ms再次`运行时翻译：开（点击关闭）`。
    - **t=22208ms installed raw snapshot `uia-installed.txt`仍 `运行时翻译：开（点击关闭）`**；observe final t=25711ms finalStatus=`运行时翻译：开（点击关闭）`。
    - 结论：**新label在注入期间约3.6s出现并持续到~10.4s（多次采样），约17.5s后转`开（点击关闭）`；Pending/正在注入/开三阶段真实顺序正确，新文案实机生效。**
- **注入完成后画面OCR证据（外部audit `host-final.png` 466,962B）**：
  - 中文OCR在页面成人确认按钮位置读到 **`我 岁 或 以 上 ， 且 悝 解`**（对应项目真实译文`我18岁或以上，且理解`；OCR漏数字18/个别字误差）；同时右侧overlay状态中文OCR可见`运 行 0 ： 开（点 击 关 干`（对应开（点击关闭））。
  - 英文OCR仅读页面英文warning正文（项目无译条目；R89已确认真实译文覆盖缺口），不识别中文按钮；**中文按钮真实显示 + UIA installed开，证明运行时翻译已生效**。
- **日志/限制如实**：本轮脚本点击日志tab后读取的`uia-overlay-log.txt`只有footer（点击时序未切到日志；summary.logComplete=false），**R91主证=真实overlay UIA三阶段原文截图/文本 + host-final.png中文OCR**；注入完成日志原文（`注入完成：回执 installed=true，翻译=开，DOM 文本翻译`）已由R89同项目/H1.87.68长等待保留，本轮未重新取到不冒充。R91的status短暂空（t=4659/8067/18882）为UIA刷新空档，前后同一status重复出现，非失败；未把脚本logComplete=false当产品bug。
- **清理/残留**：真实WM_CLOSE关闭runtimehost与H main；自有webview随H退出（ownWebview=0）；msedgewebview2总数启动前后均6（其它原有未动）；当前GTBox=0；未改产品/未改真实H data/原HTML未改/未commit/push/Release。

## 1. 环境/证据/脚本

| 项 | 实际值 |
|---|---|
| H | 1.87.69.0 / prod1.87.69+fb2a9fd1ed81ec4167949f7f3c50b838da24f99a / SHA92F0E7E360FEB51D2098C434696AEE405D33EBE93E8EE33D5147D25D6EB0D1B5 |
| 样本/隔离 | R89同audit seeded data克隆r91 data（Ashfall真实项目16838真实译文；library仅Ashfall真实条目）；APPDATA/HOME/TEMP隔离；H真实data未动 |
| 脚本 | 外部`r91-twine-inject-status\run-r91-status.ps1`（Start-H isolated→RealClick注入运行→找runtimehost/overlay展开→350ms轮询运行tab状态原文并按变化存names→host PrintWindow截图+Windows OCR→WM_CLOSE清理）；repo副本`tools\compat-other-engine\r91-run-twine-status.ps1` |
| 轻证据（repo，24文件/48,970B，无PNG/work） | `tools\compat-other-engine\evidence\library-r91\`：`H18769-Twine-InjectingStatus\`（events.log、summary.json、hostlog.txt、uia-after-observe.txt、uia-during-injecting.txt、uia-installed.txt、uia-overlay-log.txt、uia-t4s.txt、uia-t8s.txt、uia-snap-0…8共9、ocr-desktop-after-en/zh、ocr-host-final-en/zh共22）；根`run-r91-console.txt`、`run-r91-status.ps1` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r91-twine-inject-status\`（含host-final.png 466,962B、desktop-after.png、console/work隔离home） |

## 2. 关键UIA原文摘录

- Pending（t=2935ms）：`运行时翻译：尚未就绪`
- **Injected/注ing（t=3581ms、6705ms、10396ms）**：**`运行时翻译：正在注入…（大词典可能要十余秒）`**
- Installed（t=17461ms、19376ms、22208ms、25711ms）：**`运行时翻译：开（点击关闭）`**
- overlay 工具/动作（运行tab）：`运行时翻译：正在注入…（大词典可能要十余秒） | 重新加载页面 | 截图 | 运行时统计 | 打开游戏目录 | 关闭宿主`；完成后首项变为`运行时翻译：开（点击关闭）`。
- OCR（host-final.png，zh-Hans-CN）：按钮区域 **`我 岁 或 以 上 ， 且 悝 解`**；右侧状态区域可见`运 行 0 ： 开（点 击 关 干`（OCR误差，UIA原文为准）。

## 3. 结论/未验

- **PASS**：H1.87.69新文案`运行时翻译：正在注入…（大词典可能要十余秒）`在真实注入期间约3.6s~10.4s可见；Pending仍`尚未就绪`；完成后约17.5s转`运行时翻译：开（点击关闭）`；host截图OCR中文按钮已显示；新动作label/DisabledReason改动正常，无回归/bug。
- 未验/限制：R91日志tab读取未成功（点击时序，仅footer；不把logComplete=false当bug），注入完成日志原文由R89保留；R91仅1轮；未逐页/全16838条目；OCR中文有漏字；未改产品/未commit/push/Release；当前自有残留0。
