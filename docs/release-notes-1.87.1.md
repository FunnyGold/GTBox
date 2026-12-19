# GTBox 1.87.1 更新说明

本版是 **hidden settings 治理**：把此前只存在于配置、新界面无处可改的生效设置接到 GUI（运行参数 / 设置页 / 术语表页）。

## 运行参数（设置 → 运行参数）
- 新增 **失败重试次数（0-10）**（`RetryCount`，对应 `Settings.RetryCount`，实际用于 TranslationService 批次重试；取消/预算/401 等不可回退错误不重试）。
- 新增 **提取与导出选项**：
  - **提取后自动扫描术语候选**（`AutoScanGlossary`）
  - **仅导出未翻译条目**（`ExportOnlyUntranslated`）
  - **导出时保护控制码**（`ExportProtectControlCodes`，默认值保持原设置）
  - **导出时附带术语表**（`ExportWithGlossary`）
- 新增 **Unity / XUnity 安装选项（CLI xunity 使用）**：
  - **允许自动安装 BepInEx 6（IL2CPP 游戏）**（`AllowIl2CppAutoInstall`）
  - **Unity CJK 字体** 路径 + 选择…/清除（`UnityCjkFontPath`、`PickUnityFontCommand`、`ClearUnityFontCommand`）
  - **Unity TMP 字体** 路径 + 选择…/清除（`UnityTmpFontPath`、`PickUnityTmpFontCommand`、`ClearUnityTmpFontCommand`）
- 内嵌运行窗口行为区新增：
  - **修复旧游戏 DPI 缩放**（`EmbedFixDpiScaling`）
  - **跟随宿主面板大小（取消→固定宽高）**（`EmbedFollowPanel`，控制 `EmbedLaunchMode`）
  - **固定嵌入尺寸** 宽×高像素输入（`EmbedFixedWidth`/`EmbedFixedHeight`，仅固定宽高模式生效）

## 数据与备份（设置 → 数据与备份）
- 原静态文案“回写时自动备份，可撤销本次回写”改为真实复选框 **“回写前自动备份（可撤销本次回写）”**（`AutoBackup` → `Settings.AutoBackupBeforePatch`）；用户现在可在 GUI 关闭/重新开启写回前自动备份（仍建议保持开启）。

## 术语表（导入选项）
- 术语工具行新增 **“导入仅新增”** 复选框（`GlossaryImportAddOnly`）与 **“导入范围”** 下拉（`GlossaryImportScopeOptions` / `GlossaryImportScopeIndex`：全部 / 只全局 / 只本游戏），导入术语时即时生效。

## 验证
- Debug 构建 0 错误；完整 selftest **1399 / 1399 PASS**。
- 真实 Debug UI（隔离数据）：
  - 设置→运行参数：失败重试次数、提取后自动扫描术语候选、仅导出未翻译条目、导出时保护控制码、导出时附带术语表、允许自动安装 BepInEx 6、Unity CJK/TMP 字体、修复旧游戏 DPI 缩放、跟随宿主面板大小、固定嵌入尺寸均在 UIA 树内可见（位于可滚动设置区）。
  - 设置→数据与备份：“回写前自动备份（可撤销本次回写）”复选框可见（rect 750,501）。
  - 术语表页：“导入仅新增”复选框与“导入范围”可见（rect y=434/436）。
- 旧 settings.json 兼容：沿用既有属性，未改字段名/默认值；`AutoApplyAfterQueue`、`GlossaryEnforce`、`GlossaryScanMinCount` 已在 1.85.39/1.85.41 接回。

## 限制 / 尚未覆盖
- 本轮为 UI 接线，设置项的实际消费逻辑为既有实现；未逐项做修改→重启→效果真机 E2E（绑定/属性/消费点经静态核对 + 完整 selftest 通过）。
- 仍未 GUI 化：`EmbedCalibrationOffsetX/Y/ScalePercent`（仅 CLI embedcalib）与 Unity/XUnity 的完整安装/字体应用流程（本轮只暴露已有配置与字体选择命令，CLI xunity 仍为实际安装入口）；`EmbedLaunchMode` 以“跟随宿主面板大小”复选框表达，没有单独的文本枚举控件。
- 未推送 GitHub、未发 Release、未做签名证书。
