# GTBox 1.87.15 更新说明

本版新增 **游戏库隐藏游戏** 功能（隐藏/取消隐藏、默认排除已隐藏、`显示已隐藏` 筛选、全隐藏空态与持久化），并完成 **H2 接管后旧宿主 authFailed 自动停发** 和 **8000 字符会话预算** 真机边缘验证（`rate_limited` 429 仍未触发、未验证）。

## 1. 游戏库隐藏游戏（新）
子智能体 `lib-favorite-dev`（tokenrouter04，task-64）+ 主代理真实 Debug UIA；报告 `docs\evidence\library-hidden.md`。
- **数据/设置**：`GameEntry` 新增 `Hidden`（bool，默认 false，旧 `library.json` 缺字段默认 false，JSON 持久化）；`AppSettings` 新增 `LibraryShowHidden`（bool，默认 false，旧 settings 兼容）。
- **VM**：
  - `ToggleHidden(GameEntry?)`：按 Id 定位 live `Library.Games` 对象 → 翻转 `Hidden` → `TrySaveLibrary("保存隐藏状态")`；失败回滚 + `Ui.Error`/`Log.Error`/`StatusText`（“隐藏未保存，隐藏状态未改变…”/“取消隐藏未保存，已恢复为已隐藏状态…”）+ 返回 false + 不重建顺序；成功通知 + 状态提示（“已隐藏《…》，可在「显示已隐藏」中查看”/“已取消隐藏《…》”）+ `RebuildFilteredGames()` + 通知 `HiddenCount`，返回 true。隐藏不删 Library/Games 对象/文件/项目。
  - `ToggleHiddenCommand` 注册/公开；`HiddenCount = Games.Count(g => g.Hidden)`（Refresh/Remove/Toggle 通知）。
  - `LibraryShowHidden`：`TrySaveSettings("保存显示已隐藏", showDialog:false)`；失败回滚 + 通知回弹 + StatusText“「显示已隐藏」未保存，已恢复为原来的显示范围（原设置未被覆盖）”+ `Log.Error`（不弹 Ui.Error）。
  - `RebuildFilteredGames`：`!LibraryShowHidden` 先排除 Hidden，再与 `FavoriteOnly`、`SearchText` 取交集，走原排序器（Hidden 不改变排序键；ShowHidden=true 隐藏项保持原位置）。
  - `LibraryEmptyHint` 最高优先：`!LibraryShowHidden && Games.Count>0 && Games.All(Hidden)` → “当前有 N 个已隐藏的游戏，开启「显示已隐藏」可查看。”（即使 FavoriteOnly=true 也优先）；否则沿用收藏/通用句。
- **UI**：
  - 筛选行 `WrapPanel` 新增 CheckBox **“显示已隐藏”**（`CCheck`，Name“显示已隐藏”，`AutomationId=LibraryShowHiddenCheck`，TwoWay 绑定 `LibraryShowHidden`）。
  - 卡片右上竖排第 3 个同宽按钮 52×24 **“隐藏/取消隐藏”**（纸底墨字→已隐藏墨底 `#17140F` 纸白 `#F5EEE0`；`AutomationId=CardHideButton`，UIA Name “隐藏”/“取消隐藏”，中文 ToolTip；三按钮总高 96≤封面 100，不改卡片高度）。
  - 封面底部红色“已隐藏”条（`AutomationId=CardHiddenBadge`）+ 标题灰化 `#8A8170`；LibraryCard 新增 `IsHidden/HideLabel/HideToolTip/HideAutomationName/HiddenBadgeVisibility/NotifyHiddenChanged`；缓存条件含 Hidden；`OnCardHideClick` → `ToggleHidden` → `NotifyHiddenChanged` → `RefreshLibraryCards`。
  - 预期：ShowHidden=false 隐藏后卡片从当前列表消失但库条目保留；ShowHidden=true 保留原位并显示已隐藏视觉，可点“取消隐藏”。
- **验证**：
  - Release harness **176/176 PASS**（`tools\quality-fixes-test\library-favorite\results.txt`，隔离 GTBOX_DATA_DIR）：原 110 项保留通过（旧库 JSON 同时无 Favorite/Hidden 默认 false；旧 settings 无 LibraryShowHidden 默认 false）+ 新增 56 项动态（隐藏/取消持久化+新 Load+重启默认排除；HiddenCount；Games/Library 同引用；ShowHidden 恢复原位；隐藏+仅收藏+搜索；四档排序含隐藏项；全隐藏 5 个→空列表+精确全隐藏文案含 FavoriteOnly=true 优先级+开启显示全部重现；重启恢复 true/false；独占 library.json 禁写→ToggleHidden false+三处回滚+HiddenCount 0+Ui.Error+日志+磁盘字节不变+释放恢复；坏 settings→ShowHidden 回滚+通知回弹+状态+日志+Ui.Error 增量 0+坏文件未覆盖+恢复成功；ToggleHiddenCommand/null/不存在 Id 安全）+ 10 项静态检查；Release selftest **1399/1399**。
  - 主代理真实 Debug `1.87.15+6363bb8…` UIA（隔离 `hidden-uia`，Page0，Alpha/Beta/Gamma，Gamma 已收藏；旧 settings 无新字段）：
    - 初始：3 个 `CardHideButton` Name“隐藏” x=809/1119/1429；3 个收藏按钮；CheckBox Name“显示已隐藏”。
    - 真实 `InvokePattern` 点 x=1119（Alpha）隐藏 → 1.5s 后 hide/fav 按钮均 3→**2**（该卡片从默认列表消失）。
    - 真实 `TogglePattern.Toggle()` “显示已隐藏”→ 1.5s 后 hide 按钮 3 个：x809“隐藏”、x1119 **“取消隐藏”**、x1429“隐藏”（隐藏项回到原排序位置）；收藏按钮 3 个。
    - 真实点 x=1119“取消隐藏”→ 1.5s 后 3 个按钮全部“隐藏”；`library.json` Alpha/Beta/Gamma `Hidden=false`（Gamma Favorite 仍 true）；`settings.json` `LibraryShowHidden=true` 落盘。
    - 注：`CardHiddenBadge` 为 Border，不在 UIA 控件树暴露（脚本按 Aid 查询为 0）；红条/灰标题视觉由 XAML 静态检查与 DataTrigger 覆盖，未像素验收。
- **限制/未验证**：隐藏失败的真实模态弹窗仅 VM stub 验证；`.lock` 8 秒超时路径在旧收藏 ToggleFavorite 已实测；视觉版式（52px 内“取消隐藏”、红条/灰标题、1280 一行/1100 WrapPanel 换行）未像素验收；真实 `CardHiddenBadge` 未目视/OCR；无多选批量隐藏。

## 2. H2 真机边缘二（接管后 authFailed 停发、8000 字符预算）
子智能体 `h2-real-host-e2e`（tokenrouter02，task-65）；报告 `docs\evidence\p0-h2-real-host-edge2-1.87.15.md`；证据 `tools\quality-fixes-test\h2-real-host\evidence-edge2-takeover\`、`evidence-edge2-charbudget\`、`evidence-edge2-ratelimit-attempt\`；`uia-handle-dump.ps1`。被测重建 Debug 16:49 `1.87.14+1cdb5b5`（exe SHA `0BF2BC7F…15A8`/dll `0C30FABB…D69E`/Core `F255622E…AF2E`，运行前后一致）；假 Provider/beacon 仅回环；清理全进程/端口/无 WebView2 残留。
- **接管后旧宿主 authFailed 自动停发（PASS）**：
  - A nonce `om3mki-p1h2` tok `ca4e8e2b`（自然开场回填 sent1/ok1/applied1）；B 打开 nonce 不同 tok `83ede6ea`（自然开场 fake seq2）。
  - 对 A **真实引擎自建 `Scene_Map._messageWindow.startMessage()`** 发第一条新原文「古い門は内側から施錠されている。」：`sent 1→2, ok1, applied1, failures 0→1, authFailed false→true, lastError="unauthorized", blockedBudget0`；**原文保留、cache=null**，假 Provider 未收到此条（旧 token 401 不走 provider）。
  - 再发第二条新原文「遠い港の灯台が光っている。」：`sent仍2, failures仍1, authFailed=true, blockedBudget0`；原文保留/cache=null（等待 5040ms 是探针超时非重试）；fake 总请求仍 **2**（仅 A/B 开场）。
  - A 最后一拍 `__gtboxH2` object enabled true wrapped true tok `ca4e8e2b`；B 仍 enabled/wrapped true tok `83ede6ea` failures0。
  - **UI 观察（非功能 bug）**：A 窗口 UIA 子树无任何 H2 状态文本；`RuntimeHostWindow.RealtimeFallbackHostState` 属性仅声明、XAML 无绑定；主窗口设置页共享状态文本反映 VM 当前会话 B，非逐宿主；B 接管时 VM 只 Dispose 旧 session，不通知 A，A `_h2State` 仍为 active、页面 `__gtboxH2.enabled` 仍 true。当前无可见误显示，但若以后绑定该属性会显示陈旧 active，且 A 的 authFailed 无界面提示。未修改产品，列为后续 UI 改进。
- **8000 字符客户端预算（PASS）**：token `2dc386e3`；自然开场回填后 sent1/charsSent9；每条恰好 300 UTF-16 字符（≤maxSourceChars 300），26 条新文本全部回填：`sent27/ok27/applied27/cache27/charsSent7809`（仍<40条）；第 27 条新 300 字（番号027）→ `sent仍27/ok27/applied27/cache27/blockedBudget 0→1/clientBudgetExhausted=true/charsSent仍7809/failures0/lastError=""`，**原文保留、cache=null**，等 60ms 未发请求；重发已缓存番号001（300字）→ immediateText 即【译】，`applied27→28/cacheHits27→28`，sent/blocked 不变（cached 仍可用）；再发新 300 字番号028→ blockedBudget 1→2，原文保留；第 30 条 301 字符→ `blockedLength 1`、原文保留、不发不计预算。最终 `looked30/queued27/restarts27/sent27/ok27/applied28/cacheHits28/failures0/blockedBudget2/blockedLength1/charsSent7809/providerTokens4455/clientBudgetExhausted=true/serverBudgetExhausted=false`；fake 恰好 27 条请求、原文合计 7809 字符；settings usage 4455/requests27。
- **rate_limited 429（未验证）**：尝试 3 会话两次 reload（tokens `97e8210e→255e8721→6b537b4f`，旧 token 均 401；每会话自然开场+39 短日文=40 请求，fake 累计 81 次），但串行 250ms 间隔+reload+工具轮询跨过 60s 窗口，80 请求/16000 字符滑动窗口未满，未收到 429 `rate_limited`；maxQueue/并发 503/冷却也未测。尝试日志 `evidence-edge2-ratelimit-attempt` 保留，不计通过。
- **限制**：CDP/抓包仍不可用；burst 各条由探针调用真实引擎自建 `Scene_Map._messageWindow.startMessage()`（非自然事件，开场仍自然）；char 预算轮 probe.jsonl 有 2 行因 beacon 多线程 append 交错残缺（harness 伪影，关键 30 条 burst-item+snap 有效；burst-end 未记录，推测长结果 URL 超限）；未改产品/版本。

## 验证汇总
- Debug 构建 0 错误（`1.87.15+6363bb8…`）；完整 selftest **1399/1399 PASS**（round19-selftest.log）；Release harness 176/176。
- 主代理真实 Debug UIA 隐藏/显示已隐藏/取消隐藏与设置落盘通过；CardHiddenBadge 未由 UIA 直接观测。
- 1.87.15 安装版 selftest/安装 H 待复核；**未推送 GitHub、未发 Release**；GitHub 仍 v1.87.4（含首次 F9/F8 不显示回归，1.87.5–1.87.15 本地修复，需用户明确授权才推送 hotfix）。未签名证书。
- 待办：授权后推 1.87.15 hotfix；旧宿主 stale `_h2State`/authFailed UI 提示（后续 UI 改进）；rate_limited 429/并发/冷却；库多选批量/路径重定位；其余残余。
