# GTBox 1.87.12 更新说明

本版为验证/证据版（产品逻辑与 1.87.11 相同，含前序全部修复）：完成 **H2 在真实 WebView2 + 真实 MV 1.6.2 样本上由真实开场事件自然驱动的端到端验证**，并补齐 F-25 3000 条截断、F-07 回退 tokens UI 格式化、F-23 强制超时 detach 的补测。

## 1. H2 自然游玩真机验证（真实开场事件，非手动 new Window_Message）
子智能体 `h2-real-host-e2e`（tokenrouter02，task-59）；报告 `docs\evidence\p0-h2-real-host-e2e-1.87.12.md`；证据 `tools\quality-fixes-test\h2-real-host\evidence-run2-natural\`、`evidence-run2-multi\`；截图 `docs\evidence\h2-real-host-e2e-natural-message.png`（未目视核读）。
- 被测重建 Debug `1.87.11+3b38724`：exe SHA-256 `9884CFAC…BBD42`（详见报告完整哈希）、GTBox.dll `FB3C2231…3CD6`、Core `F2069A42…A89D`，运行前后一致；隔离数据/假 Provider 127.0.0.1:18980（150ms）/beacon 18990，未碰真实数据/外网/真实 Key。
- 流程：真实 WebView2 RuntimeHostWindow（探针只调用 `SceneManager._scene.commandNewGame()`，非键鼠点击）→ 真实 `Scene_Title` → 真实 `Scene_Map`（mapId=4，玩家(1,1)，interpreterRunning=true）；样本**自带**开场自动事件 Map004 EV001（trigger=3，101/401 消息指令）由真实事件解释器自然执行；真实引擎自建 `Scene_Map._messageWindow` 自然显示 `请输入主角的名字。` → H2 回填 `【译】请输入主角的名字。`。
- 本轮未改 Map004、未加事件、未手动 `new Window_Message`/未直接调 `startMessage()`；`rpg_windows.js` SHA-256 `B13AF49D…D264` 未变，样本 MPP_MessageEX 等插件启用。
- 时序证据（14:54 轮）：newgame-call ms2251 → scene-changed ms3251 mapId4 → msgwin-text ms5251 原文（msgAll 同原文，interpreterRunning=true，`looked1/queued1/sent1/ok0/requestsInFlight1`）→ 假 Provider seq1 14:54:18.791 收 `["请输入主角的名字。"]`（ja→zh-CN），193ms 响应 totalTokens165 → ms5751 msgWinText `【译】请输入主角的名字。`，msgAll 仍原文；stats `sent1/ok1/restarts1/applied1/cacheHits1/providerTokens165/failures0`；稳态 `msgWinOpen255 visible true`、msgAll 原文不变、无页面 error。14:59 轮 A 再次采到原文→【译】 (ms5001→5251)，fake seq1 198ms。
- 限定：样本是汉化中文版，原文为中文；假 Provider 仅 `【译】` 回显；探针触发的 commandNewGame 不是真实鼠标键盘；未做姓名输入/后续剧情后续对话。

## 2. H2 多宿主部分验证（真实 UI 两宿主）
- 隔离 library 增加第二条目（同一隔离副本）；UIA 点两卡片“注入运行”打开 A、B 两宿主窗口：
  - A tokHash `92bb318b`；B 打开后 tokHash `ab8a5e04`（不同），B 自然新游戏→Scene_Map→原文 msgwin-text ms5001 sent1 ok0；fake seq2 15:23:50.181 收同原文、151ms 响应；B natural-end `sent1/ok1/applied1/restarts1/cacheHits1`（B 中间译文文本未单独采到，applied1+fake seq2 为证）。
  - A 旧 token 页面内复测 HTTP 401 `{"ok":false,"error":"unauthorized"}`（探针直发，非 A 客户端自身再发；A 的 `stats.authFailed` 仍 False，未测其自身再发消息后的停发/UI 状态）。
  - 正常关 B 后外部 POST `/h2/translate`→404（主窗口与 A 仍开）；A 旧页仍保留旧 `__gtboxH2` object enabled true wrapped true tokHash `92bb318b`（未自动拆/恢复），旧 token 复测 `Failed to fetch`（服务端外部 HTTP 为 404）；A 经设置重装恢复成功。**导航/返回标题/reload 接管与自动前端释放未测**。
- 预算/限流（每会话 40 条/8000 字符、429 `budget_exhausted`、客户端 blockedBudget）**未验证**。

## 3. F-25 3000 条截断警告 VM harness：18/18 PASS
子智能体 `verify-extras-b`（tokenrouter05，task-60）；报告 `docs\evidence\f25-large-truncation.md`；原始输出 `tools\quality-fixes-test\f25-large\f25-results.txt`。
- Release 进程内 STA/隔离临时数据，3005 条已译项目（Translated=苹果_0..3004），无 GUI/无外网/产品源码未改。
- `FindReplaceScopeAllProject=false` + `SetFindReplaceCurrentFilteredCount(3000)` + 预览传入前 3000 条：`ScannedSegments=3000`、`AffectedSegments=3000`、`TotalMatches=3000`、`HasError=False`、`Warnings.Count=1`，精确文案“当前范围是界面筛选后的前 3,000 条（项目共 3,005 条，列表已截断）；如需处理全部条目请先清除筛选，或恢复默认的整个项目范围。”；VM `FindReplaceScopeWarning` 与摘要同步展示。
- 切回 `FindReplaceScopeAllProject=true` 无参预览：`ScannedSegments=3005`、`AffectedSegments=3005`、`TotalMatches=3005`、`Warnings.Count=0`、`FindReplaceScopeWarning=''`；再切回筛选警告重新出现。
- 预览未改内存/磁盘（SHA-256/大小/mtime 不变，重读仍原译文）；仅预览未 Apply。

## 4. F-07 回退 tokens UI 格式化反射验证：13/13 PASS
- 报告 `docs\evidence\f07-fallback-ui-check.md`；原始输出 `tools\quality-fixes-test\f25-large\f07-output.txt`。
- 反射真实私有 `ConstructivistShellWindow.FormatTokenPart(long totalTokens,long billedTotal,int billedRequests,int attempts,bool fallbackUsed,bool cacheHit)` 及 `FormatOcrTranslationInfo(OcrTranslateResult,string)`。
- 普通单引擎 60/60/1/1/false/false → `60 tokens`；回退 total=60/billed=60/req=2/attempts=2/true → `共 60 tokens（含回退尝试）`；旧 TotalTokens=0 但 billed=60/attempts=2/fallback=true → `共 60 tokens（含回退尝试）`（不是 0）；单独 req=2 或 attempts=2 也含回退标注；缓存命中（即使有残留计数）→ `缓存命中（0 token）`；旧结果 billed=0 有回退时用 TotalTokens=60 → `60 tokens`。
- OCR 状态行普通/回退/缓存末尾分别 `· 60 tokens`、`· 共 60 tokens（含回退尝试）`、`· 缓存命中（0 token）`；回退成功使用备用引擎名。
- 限制：直接反射格式化方法，未真实抓 WPF 控件文本、未发真实回退网络请求（后端回退/计费已由 f06-f07 harness 15/15 覆盖）。

## 5. F-23 强制 2000ms 超时 detach 分支 harness：12/12 PASS
- 报告 `docs\evidence\f23-forced-detach-check.md`；原始输出 `tools\quality-fixes-test\f25-large\f23-output.txt`。
- 反射占用 `MainViewModel._clipboardTranslateGate`（Wait(0)=true，CurrentCount=0）模拟在途请求不释放，同 STA 线程调用 `OnClosing()`：返回耗时 **2052ms**（容差 1500..2500ms；多次 2052/2053/2055ms），不抛异常；`ClipboardOperationShutdownRequested` 在 atMs=0 触发 1 次；隔离日志新增 73 字符 WARN：“关闭前等待剪贴板/OCR 翻译结束超时（2000ms），已安全 detach：后续结果不再写入窗口或 UI。”；返回时 gate 仍 CurrentCount=0（未强杀/未提前释放），之后 Release 可复用（CurrentCount=1）。
- 对照：在途任务 300ms 自行释放 → OnClosing 340ms 返回且无超时日志；空载 24ms 返回。
- 限制：未实例化真实 WPF Shell 窗口；UI 续体抑制未端到端实测（标 UNVERIFIED，非失败）。

## 验证汇总
- 产品源码与 1.87.11 相同（无新逻辑修复）；补测 Release harness **43/43 PASS**（F25 18 + F07 13 + F23 12，exit0）。
- 1.87.12 本地构建/安装 H/安装版 selftest 待复核；**未推送 GitHub、未发 Release**；GitHub 仍 v1.87.4（含首次 F9/F8 不显示回归，1.87.5–1.87.12 本地修复，需用户明确授权才推送 hotfix）。未签名证书。
- 待办：授权后推 1.87.12 hotfix；H2 预算/限流、导航/重载/返回标题自动接管释放、姓名输入/后续剧情、真实 Provider/真实中文；其余残余。
