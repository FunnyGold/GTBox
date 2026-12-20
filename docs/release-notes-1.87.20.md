# GTBox 1.87.20 更新说明

本版新增用户请求的 **翻译中心“重新翻译”** 功能（可勾选多条或按当前搜索/筛选整批重译已有译文），并保证 **旧译文不被旧机翻缓存/人工 TM 返回、失败/停止时保留旧译文**。当前为本地版本（H 已安装），尚未推送 GitHub/Release。

## 1. 新增：翻译中心“重新翻译…”

### 入口与交互（主代理 Shell UI）
- 翻译中心主操作栏在“暂停 / 继续”后新增红色文字按钮 **“重新翻译…”**（`AutomationProperties.AutomationId="RetranslateButton"`，Name“重新翻译”，高36）。
- 翻译列表每行第一列新增 **“选择此条”复选框**（真实 UIA Name“选择此条”）；支持勾选多条（也可在行上 Ctrl/Shift 多选）。选中行有纸底高亮+右侧红边；未勾选任何行时按当前搜索/筛选范围处理。
- 按钮文字随选择动态变化：未选“重新翻译…”，选中 N 条显示“重新翻译所选（N）”（AutomationProperties.Name 同步）。
- 点击后按范围：
  - 有勾选/选择：只处理选中的已有译文条目（未译/已排除/不属于当前项目/重复项跳过）；
  - 无选择：按当前搜索词与“全部/待翻译/已翻译/失败”筛选条件在 **完整项目** 上匹配（不是仅列表前3000条显示上限），确认框明确显示范围名、将重译条数/原文约字符数、跳过条数。
- 确认框（单次 `Ui.Confirm`）说明：先备份项目 `.bak-retranslate-yyyyMMdd-HHmmss` 并保存旧译文/失败状态快照；只改这批其他条目不动；强制走当前 Provider，跳过旧翻译记忆（TM）与旧机翻缓存（不修改人工 TM）；翻译失败或被停止时已完成的新译保留、未完成的恢复旧译文并保留本次失败原因；会消耗翻译额度。取消不改任何数据、不发请求、不生成备份，并保留原选择。
- 重译期间沿用现有进度/停止/预算/usage 记账；完成后列表自动刷新并清空选择，返回未选态。

### 安全重译语义（后端 `MainViewModel.Retranslate.cs` + `TranslationService`）
- 公开方法：`public async Task RetranslateSegmentsAsync(IReadOnlyCollection<Segment> requested, string scopeLabel = "当前筛选范围")`。
- 只处理当前项目内、`!Excluded && HasTranslation` 的去重条目；记录 eligible/skipped；`PrepareTranslation()` 检查引擎/Key/预算。
- 项目文件备份 `.bak-retranslate-yyyyMMdd-HHmmss`；内存快照旧 `Translated/Failed/Error`；清空目标后用 `ProjectSaveQueue.Enqueue(projectAtStart,"retranslate-clear")` 保存；若保存失败立即恢复内存旧值、不调用 Provider 并如实报错。
- **强制跳过旧 TM 与旧机翻缓存**：`TranslationService.ForceProviderSegmentIds`（`HashSet<string>?`），仅在 TM `TryLookup` 与 cache `TryGet` 读之前跳过；成功后照常写新机翻缓存覆盖旧键、不修改人工 TM；其他调用默认 `null` 行为完全不变。
- `RunTranslationAsync` 新增可选 `skipConfirm=false / forceProviderSegmentIds=null / report=null`，旧调用兼容；重译不弹第二次确认，使用扩展的运行报告区分完成/取消/预算/保存失败/异常。
- 返回后逐条核对：拿到新译文→保留新译；未拿到→恢复旧译文，并保留本次真实 `Failed/Error` 信息（若本次未尝试/用户取消则恢复旧失败状态，不误标失败）；有恢复则再次 `ProjectSaveQueue.Enqueue(projectAtStart,"retranslate-restore")` 落盘；记录备份文件名、完成/保留/失败/取消/保存失败汇总，刷新 `ApplyFilter/RefreshStats/RefreshProjectProgress/RefreshLanguageHistogram` 与 StatusText+Ui.Info。
- 范围外条目逐字段不变；旧译文备份与项目文件一致。

## 2. 验证

### 后端 Release harness：39/39 PASS（`tools\quality-fixes-test\retranslate\`，`round24-retranslate.log`）
- 成功重译替换；范围过滤与计数；其他条目逐字段不变；旧机翻缓存被绕过（调 Provider 得新译，新译覆盖旧缓存键）；旧人工 TM 被绕过且人工 TM 不被改写；默认 `ForceProviderSegmentIds=null` 仍命中 TM/cache 回归通过；
- Provider 失败恢复旧译并保留 Failed/Error；Stop 取消部分完成（已完成留新译、未完成恢复旧译且不误标失败）；预算停止；清空保存失败（外部冲突）不调 Provider+恢复内存+如实报保存失败；usage 记账；备份与磁盘逐字段一致。
- Release selftest **1399/1399**（后端 agent，另 `selftest-utf8.log`）。

### 真实 UI/UIA 验收：35/35 PASS（`tools\quality-fixes-test\retranslate-ui\`，run `run-20261221-043804`，`round24-retranslate-ui.log`）
- 真实 Debug 1.87.20 + 隔离 GTBOX_DATA_DIR + 自包含 127.0.0.1 假 Provider（假 Key、返回`【新译#N】`+原文；不访问外网/真实数据）。
- 主夹具 5 条（3 已译 +1 未译 +1 排除已译）：
  - RetranslateButton 可见/enabled/高36；5 行均有 CheckBox“选择此条”；真实 Toggle 勾选 s1→按钮 Name/Label“重新翻译所选（1）”；再勾 s2→“（2）”；取消 s2→回“（1）”。
  - 真实鼠标点按钮→确认框正文包含范围/条数/备份/仅改这1条/绕过 TM 与缓存/失败恢复/额度；点取消→项目 SHA/整份 JSON/Revision 不变、Provider 0 新请求、无备份、选择保留。
  - 再确认→仅 s1 变 `【新译#1】…`，s2/s3/s4/s5 逐字段不变（s4仍空、s5排除旧译保留），根仅 Revision/UpdatedAt 变化；新增备份 SHA=改前项目 SHA；Provider 仅1请求=s1原文；完成摘要“新译1条，保留旧译文0条；新译已保存；备份：…”。
  - 清空选择并搜索 `RT-BETA-02`（列表仅1行）→确认范围“当前搜索“RT-BETA-02”范围”1条→仅 s2 重译，其他不变，Provider仅请求s2。
  - 点“已翻译”筛选（4行，s4不在）→确认范围“当前“已翻译”筛选范围”3条（另有1排除跳过）→s1/s2/s3 新译，s4仍空、s5旧译保留，Provider新增且仅3请求。
- 大夹具 3005 条（前3000未译占满列表上限，尾部5条已译共用搜索词 RT3000COMMON）：搜索后提示“当前匹配 3,005 条，列表仅显示前 3,000 条…”；无勾选点重译→确认“当前搜索…范围”中5条已译（另3000跳过）→实际新译5条；前3000条逐字段差异0，尾部5条变新译，Provider仅5请求；证明按当前搜索/筛选在完整项目上匹配，不受3000显示上限影响。
- 全程按钮36px/可见/enabled；主夹具可见按钮38个越界0、大夹具越界0；应用日志 `[ERR]/[ERROR]/[FATAL]` 命中0；进程正常退出，无残留。
- 证据：`docs\evidence\retranslate-ui.md`、`docs\evidence\retranslate-backend.md`、`docs\evidence\retranslate-ui-*.png`（13张，纯文本模型未目视，仅供人工复核）、`tools\quality-fixes-test\retranslate-ui\runs\run-20261221-043804\`（raw.log/checks.json/fake-provider.log/snapshots/data-main/data-big）。

### 发布级 UIA 冒烟门禁回归
- `tools\release-ui-smoke\run-release-ui-smoke.ps1` 对集成 Debug 1.87.20：**95/95 PASS、6/6页、5/5设置节、exit0**（`round24-uia-smoke-debug`），新增按钮/勾选后页面无回归。
- Debug 1.87.20 构建 0 错误；Debug selftest **1399/1399 PASS**（`round24-selftest-iso`）。

## 3. 限制/未验证
- 真实付费 Provider/外网/真实用户项目未验证（本轮用本地假 Provider）；失败/停止/预算/保存失败/外部冲突的恢复由后端 Release harness 覆盖，真实UI路径仅假 Provider 始终200。
- Ctrl/Shift 行点选未单独实测（复选框真实 Toggle 已测、IsSelected 已核对）；重译期间连点/并发/中途关闭未测；大夹具只测搜索范围，未测该规模下“已翻译”筛选或带勾选项。
- 旧 TM/机翻缓存绕过在 UI 夹具设置了 CacheEnabled=false/UseGlossary=false 未预置旧条目，但后端 harness 已真实预置旧 cache/TM 验证；UI 仅核对确认文案与代码路径。
- 截图未目视/OCR（纯文本模型），以 UIA+磁盘 JSON+Provider 日志为准。

## 4. 交付状态
- 本地版本 **1.87.20**；Release/Setup/H 重装见后续记录；**尚未 push GitHub / 未发 Release**（GitHub 最新公开仍 v1.87.18；1.87.19 也为本地未发）；未签名。
