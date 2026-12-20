# GTBox 1.87.13 更新说明

本版新增用户可见功能 **游戏库收藏**（Favorite 持久化、卡片星标收藏按钮、收藏优先排序），并完成 **H2 真实 WebView2/MV 宿主边缘补验**（服务端预算 429、客户端每会话 40 条预算、返回标题/页面 reload 自动释放重装）——未发现新产品缺陷。

## 1. 游戏库收藏功能（新）
子智能体 `lib-favorite-dev`（tokenrouter04，task-62）+ 主代理真实 UI/重启核对；报告 `docs\evidence\library-favorite.md`。
- **后端 VM**（`MainViewModel.cs`）：
  - 新增 `public bool ToggleFavorite(GameEntry?)`：按 Id 定位 `Library.Games` live 对象 → 翻转 `Favorite` → `TrySaveLibrary("保存收藏状态")`；保存失败回滚 Favorite + `Ui.Error`/`Log.Error`/`StatusText` 明确未保存且不重建顺序；成功后 `RebuildFilteredGames()`。
  - 新增 `ToggleFavoriteCommand` 与 `FavoriteCount`。
  - 构造/Refresh/RebuildFilteredGames 统一排序：**Favorite desc → LastLaunchAt desc → Title asc**；搜索结果只决定命中集合，排序应用于命中集内；既有状态/标签筛选语义不变。
- **UI**（`ConstructivistShellWindow.xaml/.cs`）：游戏库卡片右上“更多”下方加同宽竖排收藏按钮（52×32，不破卡片布局）；未收藏纸底黑边 `☆ 收藏`，已收藏红底 `#C8251C` 粗黑边白字 `★ 已收藏`；`AutomationProperties.AutomationId=CardFavoriteButton`，UIA Name 未收藏“收藏”/已收藏“取消收藏”，中文 ToolTip；`OnCardFavoriteClick` 调 VM → `NotifyFavoriteChanged` → `RefreshLibraryCards`，卡片缓存条件含 Favorite；排序说明更新“收藏优先 · 最近启动 ↓”。
- **子智能体 Release harness**：新 `tools\quality-fixes-test\library-favorite` **63/63 PASS**（隔离 GTBOX_DATA_DIR）：旧库无 Favorite 默认 false；收藏/取消持久化+新 Load+重启；收藏优先/未收藏保序/搜索命中内收藏/收藏组内 LastLaunchAt；同 LastLaunchAt 按 Title；独占 library.json 禁写→Toggle false+回滚+Ui.Error+日志+磁盘字节不变；独占 lock→Save 8015ms 超时→回滚+解锁后可收藏；XAML/VM 静态检查；Release selftest 1399/1399。
- **主代理真实 Debug UIA 核对**（隔离 `gtbox-audit-20261218\favorite-uia`，3 个游戏 Alpha/Beta/Gamma，初始最近启动顺序 Alpha>Beta>Gamma）：
  - 游戏库页（`GTBOX_NEWFRONT_PAGE=0`）可见 3 个收藏按钮，Name “收藏”、Aid `CardFavoriteButton`、位置 x=809/1119/1429，排序说明“排序：收藏优先 · 最近启动 ↓”。
  - 真实 `InvokePattern` 点最右 Gamma 收藏按钮 → 2 秒后按钮顺序变为：x809 Name “取消收藏”、x1119/x1429 “收藏”（**Gamma 收藏后卡片置顶**）；`library.json` 中 Gamma `Favorite=true`，Alpha/Beta 仍 false。
  - 正常关闭主窗重启后：x809 按钮仍为“取消收藏”，x1119/x1429 为“收藏”（持久化并保持置顶）。
  - 证据 `docs\evidence\library-favorite-uia.md`。未做截图目视/未逐个点击取消收藏（取消逻辑由 Release harness 63/63 覆盖）。
- **未验证/限制**：真实失败模态弹窗通过 Ui.Error stub 间接验证；无“仅显示收藏”筛选开关/隐藏功能（后续）。

## 2. H2 真机边缘补验（无产品缺陷）
子智能体 `h2-real-host-e2e`（tokenrouter02，task-61）；报告 `docs\evidence\p0-h2-real-host-edge-1.87.13.md`；证据 `tools\quality-fixes-test\h2-real-host\evidence-edge-nav\`、`evidence-edge-serverbudget\`、`evidence-edge-clientbudget\`；工具 `h2_probe_edge.js(.tpl)`。被测 Debug `1.87.11+3b38724` 未重建（哈希运行前后一致）；隔离环境同前，假 Provider 仅 127.0.0.1:18980。
- **服务端 UsageLedger 预算**（`UsageBudgetTokens=200`，totals 清零；fake 每次 usage=165）：
  - 自然开场请求1→165；burst#1「境界の鐘は静かに鳴っている。」请求2→回填 `【译】…`，累计 330≥200；
  - burst#2「古い門は内側から施錠されている。」→ 客户端 `serverBudgetExhausted=true, lastError="budget_exhausted", blockedBudget=1, responsesOk仍2, applied仍2, providerTokens仍330`，**原文保留、cache=null**（服务端 429 `budget_exhausted` 由客户端精确分支 + fake 无第3次请求证明）；之后新文本 `sent` 仍3、无请求、原文保留；
  - 重发已缓存「境界の鐘…」→ **立即回填**【译】(`applied 2→3, cacheHits 2→3, sent仍3`)；再新文本仍原文无请求。最终 fake request 共2条，usage after=330≥budget200。
- **客户端每会话 40 条预算**（`UsageBudgetTokens=0`；客户端固定 `maxRequestsPerSession=40, maxCharsPerSession=8000, minIntervalMs=250, maxInFlight=1`，不可 settings 改）：
  - 自然开场请求1 + burst 39 条新文本（番号2..40）全部回填，`requestsSent=40`；
  - burst#40 新文本“番号41”→原文保留、`blockedBudget 0→1, clientBudgetExhausted=true, requestsSent仍40, responsesOk仍40, applied仍40, failures0`；
  - burst#41 重发已缓存番号2→**立即**【译】(`applied 40→41, cacheHits 40→41, sent仍40`)；burst#42 新文本→原文保留、`blockedBudget 1→2, sent仍40`。最终 fake 请求恰好40条（seq1..40，无41/42），usage=6600；`charsSent=547<8000` 未触及字符预算；服务端滑动窗口 429 `rate_limited`（80/16000/60s）未触及。
- **返回标题与页面 reload**：
  - 开局 token `3c1c63c8`，自然开场原文→【译】；探针执行 `SceneManager.goto(Scene_Title)`（引擎内场景切换，无页面导航）→ 再 `commandNewGame`：同 nonce、**同 token 3c1c63c8** → Scene_Map 开场同原文缓存命中回填 `applied1→2, cacheHits1→2, requestsSent仍1, responsesOk仍1`，fake 无新请求。
  - 随后 `location.reload()`：新页 nonce，`Scene_Boot ms265 h2=undefined` → `Scene_Title ms1501 h2=object tok=3725dee8 receipt ok/enabled/wrapped=true`——**RuntimeHostWindow 自动释放重装，无需人工重开设置/宿主**；旧 token `3c1c63c8` 新页内复测 **HTTP 401 unauthorized**；新页自动新游戏→Scene_Map→自然开场再次回填 `【译】请输入主角的名字。`(`sent1/ok1/applied1/cacheHits1`)，fake 新增 seq2（21ms）。
- 清理：所有 GTBox/fake/beacon 进程退出、端口 18971/18980/18990/19222 无监听、无残留 WebView2。
- **限制**：CDP 仍不可用（探针回传）；429/200 由 H2 客户端精确统计分支 + fake 请求数反推，无网络抓包；预算轮 burst 用真实引擎自建 `Scene_Map._messageWindow.startMessage()`（仅开场为自然事件）；未测字符预算 8000、`rate_limited` 429、maxQueue/冷却并发/authFailed 自动停发；Round A/B 的 probe.jsonl 因 beacon 并发 append 交错而残缺（测试 harness 伪影，关键 burst-item/end 完整，归档保留原文件）。

## 验证汇总
- Debug 构建 0 错误（`1.87.13+57c04c3…`，含收藏功能 XAML）；Debug selftest **1399/1399 PASS**；Release harness 63/63；Release selftest 1399/1399（子智能体）。
- 主代理真实 Debug UIA 收藏切换/置顶/重启持久化通过。
- 1.87.13 安装版 selftest/安装 H 待复核；**未推送 GitHub、未发 Release**；GitHub 仍 v1.87.4（含首次 F9/F8 不显示回归，1.87.5–1.87.13 本地修复，需用户明确授权才推送 hotfix）。未签名证书。
- 待办：授权后推 1.87.13 hotfix；收藏筛选/隐藏/批量等库增强后续；H2 字符预算/滑动限流/authFailed 停发等边缘；其余残余。
