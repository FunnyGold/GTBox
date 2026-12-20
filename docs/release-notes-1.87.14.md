# GTBox 1.87.14 更新说明

本版在 1.87.13 游戏库收藏基础上新增 **“仅显示收藏”筛选** 与 **排序方式选择**（收藏优先/最近启动/名称 A→Z/名称 Z→A），并持久化到设置；主代理在真实 Debug 窗口完成 UIA 核对。

## 游戏库收藏增强（新）
子智能体 `lib-favorite-dev`（tokenrouter04，task-63）+ 主代理真实 UIA；报告 `docs\evidence\library-favorite-filter-sort.md`。

### 后端 VM / 设置
- `AppSettings` 新增 `LibraryFavoriteOnly`（bool，默认 false）、`LibrarySortMode`（int，默认 0）；旧 settings 缺字段默认 false/0 兼容。`LibrarySortMode` 非法值归一化为 0。
- `LibraryFavoriteOnly` setter：先写 Settings → `TrySaveSettings("保存收藏筛选", showDialog:false)`；成功通知并 `RebuildFilteredGames()`；失败回滚旧值 + 通知回弹 + `StatusText` 明确“「仅显示收藏」未保存，已恢复为原来的显示范围（原设置未被覆盖）”+ 日志，不重建列表、不弹模态。过滤顺序：先按 `g.Favorite` 过滤，再走既有 SearchText 匹配，再按排序。
- `LibrarySortMode`：0 收藏优先（Favorite↓→LastLaunchAt↓→Title↑）；1 最近启动（LastLaunchAt↓→Title↑，不看收藏）；2 名称 A→Z（Title↑，同标题按 LastLaunchAt↓）；3 名称 Z→A（Title↓，同标题按 LastLaunchAt↓）。
- 新增 `LibrarySortOptions`：「收藏优先 / 最近启动 / 名称 A→Z / 名称 Z→A」；`LibrarySortDescription`：「排序：收藏优先 · 最近启动 ↓ / 排序：最近启动 ↓ / 排序：名称 A→Z / 排序：名称 Z→A」；构造/Refresh/Rebuild 统一使用排序器；切换排序保存失败同样回滚+状态提示“排序方式未保存，已恢复为原来的排序（原设置未被覆盖）”。
- `LibraryEmptyHint`：仅收藏且全库无收藏→“还没有收藏的游戏：点击卡片上的「☆ 收藏」加入收藏，之后可在这里只看收藏。”；仅收藏有收藏但搜索/筛选无命中→“当前搜索或筛选条件下没有收藏的游戏，可清除条件后查看全部。”；否则原通用提示。
- Shell `OnClearLibraryFiltersClick` 一并复位 `LibraryFavoriteOnly`（排序方式不重置）；状态/标签筛选仍基于 `FilteredGames` 交集顺序，不变；RemoveGameAsync 补发 FavoriteCount 通知。

### UI
- 游戏库筛选行改为 `WrapPanel`（5 个状态 chips 原样保留），新增：
  - CheckBox **“仅显示收藏”**（`CCheck` 样式，AutomationId `LibraryFavoriteOnlyCheck`，Name “仅显示收藏”，TwoWay 绑定 `LibraryFavoriteOnly`）；
  - ComboBox **“排序方式”**（`CCombo`，Width 170，ItemsSource `LibrarySortOptions`，SelectedIndex 绑定 `LibrarySortMode`，AutomationId `LibrarySortCombo`，Name “排序方式”）；
  - 原静态排序文案改为绑定 `LibrarySortDescription`（AutomationId `LibrarySortDescription`）；
  - 空态说明 TextBlock 绑定 `LibraryEmptyHint`。
- 预期行为：仅收藏开启时取消某卡片收藏，该卡片立即从当前列表消失（只是筛选重建，不会丢数据）。

### 验证
- 子智能体 Release harness **110/110 PASS**（`tools\quality-fixes-test\library-favorite\results.txt`，隔离 GTBOX_DATA_DIR）：
  - 旧 63 项（更新 2 条静态断言）+ 新增 37 项动态：旧 settings 缺字段默认 false/0/4 选项；FavoriteOnly 开→仅收藏/通知/settings 落盘 true、仅收藏+搜索 l/o、关恢复全量与 false；mode 1/2/3/0 排序与落盘、通知；仅收藏+排序组合；写坏 settings.json 使 `SettingsStore.Save` 抛 StorageWriteException → 两设置各自回滚、通知回弹、状态文案、日志、Ui.Error 增量 0、坏文件不被覆盖，恢复后保存成功；非法 99→0；mode=2+FavoriteOnly=true 新建 VM 重启恢复并得 Delta,Kilo，再关仅收藏/切回 mode0 顺序正确；+10 项静态检查（AppSettings 字段、XAML 绑定/Aid/样式、空态提示、清除筛选复位、VM 排序与保存回滚文案）。
  - Release GTBox.exe selftest **1399/1399 PASS**（子智能体）。
- 主代理真实 Debug `1.87.14+1cdb5b5…` UIA（隔离 `favorite-uia2`，Page0，3 游戏 Gamma 已收藏 Alpha/Beta 未收藏）：
  - 初始控件可见：CheckBox Name“仅显示收藏” Aid `LibraryFavoriteOnlyCheck` rect=(999,363,81,16)；ComboBox Name“排序方式” Aid `LibrarySortCombo` rect=(1094,356,170,30)；文本“排序：收藏优先 · 最近启动 ↓” Aid `LibrarySortDescription`；3 个收藏按钮（首个“取消收藏”，后两“收藏”）。
  - 真实 `TogglePattern.Toggle()` CheckBox：1.2 秒后仅 1 个收藏按钮（Name“取消收藏”）→ 仅显示收藏生效；再 Toggle 后恢复 3 个按钮；关闭后 settings `LibraryFavoriteOnly=True` 曾落盘（随后再次打开为 false，符合最后切换状态）。
  - 真实聚焦 ComboBox 并用键盘 `{DOWN}` 两次：排序说明变为 **“排序：名称 A→Z”**，2.5 秒后关闭，settings `LibrarySortMode=2` 落盘。排序后卡片标题 UIA 未逐项采到，具体顺序由 Release harness 110/110 的 mode 2 顺序断言覆盖。
- **未验证/限制**：1280 一行/1100 最小窗宽下 WrapPanel 换行、ComboBox 下拉弹层/高度、CCheck 视觉为尺寸推算+UIA 矩形核对，未逐像素验收；保存失败路径真实 UI 回弹仅 VM/harness 验证（未真实写坏 settings 后点击）；未真实 UIA 逐项读排序后卡片标题；无隐藏/多选批量功能（后续）。

## 验证汇总
- Debug 构建 0 错误（`1.87.14+1cdb5b5…`）；完整 selftest **1399/1399 PASS**（round18-selftest.log）；Release harness 110/110。
- 1.87.14 安装版 selftest/安装 H 待复核；**未推送 GitHub、未发 Release**；GitHub 仍 v1.87.4（含首次 F9/F8 不显示回归，1.87.5–1.87.14 本地修复，需用户明确授权才推送 hotfix）。未签名证书。
- 待办：授权后推 1.87.14 hotfix；游戏库隐藏/多选批量/最近启动筛选等后续；H2 剩余边缘；其余残余。
