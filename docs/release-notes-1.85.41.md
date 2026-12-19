# GTBox 1.85.41 更新说明

本版把“按地图翻译”和“翻译队列”的新主界面入口接回翻译中心（G-03）。

## 地图与队列面板
翻译中心次级操作栏新增 **“地图与队列…”**（`QueueMapToggleButton`）与队列摘要；点击展开/收起 `QueueMapPanel`（Esc 可收起）。

### 地图
- 地图下拉框（绑定 `Maps`/`SelectedMap`，显示 `Display`，每张地图的选择即后续操作范围）
- 连翻张数（`MapBatchOptions`/`MapBatchCountIndex`：2/3/5/10）
- **只翻当前地图** / **连翻后续…** / **翻到地图尾…**（分别绑定 `TranslateMapCommand` / `TranslateMapRangeCommand` / `TranslateToEndCommand`，调用翻译引擎前会按原逻辑确认）

### 队列
- **加入当前地图** / **加入连翻 N 张** / **加入到地图尾** / **全部加入**
- **加入回写（当前）** / **加入回写（全部已翻）**
- **开始队列** / **清空队列**、**队列结束后自动回写**（`AutoApplyAfterQueue`）
- 队列摘要（`QueueSummaryText`）与队列列表（`TranslationQueue`：启用勾选、Display、Status、Done/Total）
- 复用现有 `Maps`、`TranslationQueue`、`QueueStore` 与全部 VM 命令，不改队列/地图后端。

## 验证
- Debug 构建 0 错误；完整 selftest **1371 / 1371 PASS**。
- 隔离 H 数据副本（把含项目的 MV 游戏设为当前）：真实 Debug UI（UIA）选中 Henteria 卡片→翻译中心→展开“地图与队列…”：
  - 地图下拉实际加载 **996 张地图**；只翻当前地图/连翻后续/翻到地图尾全部启用。
  - 实际点击“加入当前地图”：摘要变为“1 项待执行（共 1 项）”，队列列表出现“Henteria Chronicles 3 · 当前地图 · 翻译（1 张）”；**开始队列**由禁用变为启用。
  - 实际点击“清空队列”：摘要恢复“空 · 在下方「翻译队列」里加入地图后再执行”。
- 截图：`docs/evidence/queue-map-panel.png`。

## 未验证 / 说明
- 未实际点击“只翻当前地图/连翻后续/翻到地图尾/开始队列/加入回写/队列结束后自动回写”（会调用翻译引擎或写游戏，需隔离专用实测）。
- 地图下拉在 UIA 中项名显示为类型名（视觉显示由 DataTemplate 的 Display 提供）；未做该面板的完整键盘/可访问性审核。
- 未推送 GitHub、未发 Release、未做签名证书。
