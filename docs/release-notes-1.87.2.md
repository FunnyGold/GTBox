# GTBox 1.87.2 更新说明

本版补齐 hidden settings 中剩余的 **Embed 人工校准 GUI**，并开展已接入口的真实点击回归。

## 内嵌运行 → 人工校准（设置 → 运行参数）
- 内嵌运行窗口行为区新增 **人工校准** 行：
  - **X 偏移**（`EmbedCalibrationOffsetX`，-400..400 像素）
  - **Y 偏移**（`EmbedCalibrationOffsetY`，-400..400 像素）
  - **缩放 %**（`EmbedCalibrationScalePercent`，50..200，100=不缩放）
  - **存为当前游戏校准**（`SaveCalibrationToGameCommand`）：把当前值存为当前选中游戏的专用校准（只影响该游戏）
  - **清除当前游戏校准**（`ClearCalibrationForGameCommand`）：清除当前游戏的专用校准，回落全局默认
- 对应既有 CLI `embedcalib` 的能力，现在无需命令行即可在 GUI 调整/保存/清除（用于修正嵌入画面偏移、黑边/拉伸）。
- 真实 Debug UI（隔离数据）UIA 核对：X/Y 偏移、缩放 % 标签与输入框、两个按钮均可见且启用（位于可滚动设置区，rect y≈1048-1063）。

## 真实 UI 点击回归（子智能体 ui-realclick-regression，tokenrouter04）
- 隔离 DemoMv 副本 + 独立 GTBOX_DATA_DIR，真实 UIA 点击 / 原生 `#32770` 文件对话框 / 真实键盘编辑。**最终 18 PASS / 14 FAIL；未确认真实产品缺陷**（FAIL 归因为测试自动化限制与测试前置值写错）。
- **真实导出成功**：点击“导出资产包…”→ SaveFileDialog → Info 框；实际导出 **术语 3 条、人工 TM 4 条、1,210 字节**的 `.gtbpack`。点击“导出汉化补丁…”→ **3 条已译文本、821 字节**的 `.gtboxpatch`。独立校验：zip 白名单/manifest 计数/逐文件 SHA-256/译文内容全部通过；不含绝对路径、API Key、游戏资源或存档。附带发现自动化 `WM_SETTEXT` 未更新 Shell 对话框内部状态，文件按默认名落到默认目录（非产品问题；产物已移审计目录，仓库无残留）。
- **单条编辑撤销真实点击通过**：真实焦点 + Ctrl+A/Ctrl+V 将第一行译文改为 `UI-EDIT-REPLACED-20261220` → 失焦后隔离项目文件 `ur-1.Translated` 落盘新值 → UI 显示新值、撤销按钮可用与提示出现 → 点击“撤销上条编辑” → 磁盘与 UI 均恢复编辑前的空串、按钮回到禁用。测试脚本误把旧值预期写成已译文本导致 3 条断言记 FAIL，行为本身正确。
- **未验证（自动化阻塞/时间不足）**：两个包的**导入**（OpenFileDialog 正常弹出，但脚本 `WM_SETTEXT`/BM_CLICK 未能让“打开”生效）→ 预检确认、合并、`glossary.json`/`translation-memory.json` 落盘与重启持久化未获真实 UI 验证；**暂停/继续真实 UI** 未执行；损坏包 UI 报错未执行。后端 harness（资产包 147/147、补丁包 130/130、暂停 53/53）仍作为这些路径的回归依据。详见 `docs/evidence/ui-realclick-regression-2026-12-20.md`。

## 验证
- Debug 构建 0 错误；完整 selftest **1399 / 1399 PASS**（`hidden2-selftest.log`）。
- 1.87.2 安装后待复核；未 push GitHub、未发 Release、未做签名证书。

## 限制 / 未验证
- `EmbedCalibration*` 的修改→重启→实际嵌入画面偏移/缩放效果未做真实嵌入 E2E（沿用既有 NativeHostWindow 消费逻辑，仅验证 GUI 可见/启用与 selftest）。
- 真实文件对话框自动化、单条编辑撤销/暂停继续的真实点击结果以回归报告为准；本轮未改这些后端逻辑（除非报告发现需修复项）。
