# GTBox 1.87.8 更新说明

本版为 1.87.7 的 UI 收尾小版本：补齐 F-25 查找替换“整个项目范围”开关界面、F-29 术语导入策略静态说明，并在最终固定构建 `1.87.7+4b63c26` 上重跑真实 UI 生命周期回归 **56/56 PASS**。

## 查找替换范围开关（F-25 收尾）
- 翻译中心“查找替换…”（校对安全网）选项区新增 **“整个项目范围”** 复选框（绑定 `FindReplaceScopeAllProject`，默认勾选）：
  - 勾选：在整个项目所有条目中查找/替换，不受当前翻译列表筛选或 3000 条显示上限影响；
  - 取消：只针对当前翻译列表筛选范围内条目，摘要会提示子集范围。
- 预览按钮 ToolTip 同步说明所选范围；VM 旧无参/显式 scope 接口保持兼容。
- 验证：XAML 编译 0 错误、完整 selftest 1399/1399；本版未单独做该复选框的真实 UIA 点击/预览回归（仅编译+selftest，如实标注）。

## 术语导入策略静态说明（F-29 收尾）
- 术语表导入工具条“仅新增 / 导入范围”旁新增说明：**“以上‘仅新增/范围’同时作用于术语导入与 .gtbpack 资产包导入；资产包确认框会显示实际生效策略。”**
- 实际策略映射/确认预览/导入复用同一策略为 1.87.6 已实现并测试（asset-pack 147/147、misc 41/41）。

## 最终 1.87.7 固定构建真实 UI 生命周期回归（子智能体 ui-lifecycle-final1877，tokenrouter03）
- 被测固定字节：`GTBox.exe` `FileVersion=1.87.7.0`、`ProductVersion=1.87.7+4b63c26a1cf2919f61fbe7eb04dfd76f0cfb163e`，mtime 2026-12-20 10:17:38；exe SHA-256 `898112bcdd1df27a7276a3792714ca78e14834612032775c7f70e3ff7ffc6292`，dll SHA-256 `4a1fe02b1ee437c491ed15183b6cc98d600b496d08decc2e89c1dbafba09762e`。运行前后哈希一致、无残留进程。
- 最终轮 `r13-1877-final`（10:29:45–10:32:29）：**56/56 PASS（0 FAIL）**：ENV 3/3、A 5/5、B 4/4、C 6/6、D 5/5、E 7/7、F 10/10、G 8/8、F22 8/8。
- F22 实际请求证据（假慢 OpenAI 回环 127.0.0.1:59873，3500ms）：OCR(en-US) 后 seq=4 `源语言：英语；目标语言：简体中文`；浮窗内切 ja-JP 重译 seq=5 `源语言：日语；目标语言：简体中文`；切 zh-CN=目标点重译无新增请求（5→5），UI 显示未调用翻译、译文清空；切回 en-US 重译 seq=6 英语→简中；Settings.SourceLang 落盘 ja→en→ja→zh-CN→en，TargetLang 全程 zh-CN。
- 首轮 `r13-1877-run1-f22-ocr-variant` 55/56：仅 F22-03 脚本要求 OCR 状态行含“完成”但本机 OCR 读成“完 ．”；UIA 硬证据（原文 2468 可编辑、译文【译】2468、Retry 可用）与假服务返回（译 3507ms/165 tokens）正常，非产品缺陷；调整断言容错后最终轮 56/56。旧证据保留。
- 报告 `docs/evidence/ui-lifecycle-regression-1.87.7.md`；证据 `tools/ui-lifecycle-regression/runs/r13-1877-final/`；18 张截图 `docs/evidence/ui-lifecycle-1877-*.png`。
- 未验证：F23 真实关窗慢在途取消/有界等待未由本脚本覆盖；H2 宿主真实 WebView2/MV/MZ/Provider 真机未验；F35 脱敏由独立 harness 验证；未调用真实外网；仅 Debug+隔离数据+1920×1080。

## 验证汇总
- Debug 构建 0 错误；完整 selftest **1399/1399 PASS**（round12-selftest.log）；UI 生命周期 56/56（1.87.7 固定字节）。
- 1.87.8 安装版 selftest/安装 H 待复核；**未推送 GitHub、未发 Release**；GitHub 仍为 v1.87.4（含首次 F9/F8 不显示回归，1.87.5–1.87.8 本地修复，需用户明确授权才推送 hotfix）。未签名证书。
- 待办：授权后推送 1.87.8 hotfix；H2 真实 WebView2/MV/MZ/Provider 真机；F23 慢退出实测；F25 复选框真实点击预览回归；F28 仅精确匹配开关（默认策略不变，风险提示已做）。
