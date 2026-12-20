# GTBox 1.87.9 更新说明

本版完成 **F-28 可选“补丁仅精确匹配（File+Locator）”开关**，并首次在 **真实 WebView2 运行时宿主 + 隔离真实 MV 1.6.2 样本**上完成 H2 实时补译端到端验证（默认关闭/开启回填/释放轮换/无 token 泄漏）。

## F-28 可选“仅精确匹配（File+Locator）”开关
- Core `GamePatchImportStrategy` 新增 `ExactOnly`（默认 false，旧构造/初始化兼容）；`GamePatchImportResult.ExactOnly` 携带生效模式。
- `BuildPlanFromSnapshot` 在 `ExactOnly=true` 时跳过第二遍按原文回填：仅第一遍 `ExactKey`（File 规范化/忽略大小写、Locator/Original 区分大小写）匹配；无精确命中的行计入 Missing，不写任何段；回填风险字段全 0；控制码跳过、F05 后台快照/索引/并发重试、F27 互斥计数、F28 分项统计均保留。
- `BuildSummary`：ExactOnly=true 时追加“仅精确匹配（File+Locator）模式，未命中行不回退按原文回填；”并保留分项；默认 false 摘要/行为不变。
- VM `GamePatchExactOnly`（默认 false，会话级不写 AppSettings，旧 settings 零迁移）；交互导入起始处捕获并构造同一策略供预检/确认/实际导入使用；确认文案显示“匹配模式：仅精确匹配…不回退按原文回填、不写任何段”。`PreviewGamePatchImport`/`ImportGamePatchAsync` 未显式传策略时沿用该属性，显式策略优先。
- UI：顶部工具栏“导入汉化补丁…”按钮后新增最小 CheckBox **“补丁仅精确匹配”**（`CCheck` 样式、ToolTip/无障碍名）；未改其它布局容器。
- 验证（Release，未污染 Debug）：新 `tools\quality-fixes-test\f28-exact` **41/41 PASS**；旧 `game-patch-test` **130/130**；`misc` **41/41**；F05 等价 harness（含 old large）**20/20**；Release 内置 selftest **1399/1399**；Release App 构建 0 错误。
- 未验证：真实桌面 UI 勾选后走原生文件对话框导入的端到端（由 harness 覆盖交互确认/导入/落盘，UI 仅控件可见/toggle 核对）。

## H2 真实 WebView2 运行时宿主端到端验证（首次真机）
- 子智能体 `h2-real-host-e2e`（tokenrouter02，task-53）；报告 `docs\evidence\p0-h2-real-host-1.87.9.md`；可复现脚本/脱敏证据 `tools\quality-fixes-test\h2-real-host\`；截图 `docs\evidence\h2-real-host-mv-realtime-top.png`。
- 被测 Debug `GTBox.exe` `1.87.7+4b63c26`（源码同 1.87.8 逻辑，不含并行 F28 改动）：exe SHA-256 `898112BC…C6292`、dll `1DECEB6C…BDF0`、Core `2628066A…F3A1`，执行前后一致。真实 `RuntimeHostWindow` 子进程 WebView2 Runtime **159.0.4402.72**；隔离数据 `gtbox-audit-20261220\h2-real-host\data`；隔离真实 MV 1.6.2 样本（`rpg_windows.js` 182,643B SHA-256 `B13AF49D…D264` 未改，只在副本 index.html 追加一行探针脚本）；假 OpenAI 仅回环 127.0.0.1:18980 返回 `【译】原文`。
- **默认关闭**：真实页面运行到 `Scene_Title`，既有 `__gtbox` 已安装，`__gtboxH2` undefined、wrapped=false 持续 47s；假 Provider 零请求；外部 POST `/h2/translate` → 404；UIA 状态“实时补译：关（默认…）”。
- **真实 UI 勾选开启（实时生效，未重启宿主）**：11:42:39 回执 `{ok:true,enabled:true,wrapped:true}`；探针在真实 `Scene_Title` 中创建真实 MV `Window_Message` 并调用真实 `startMessage()` 显示未命中原文 `古い門は内側から施錠されている。`：
  - dt=151ms：`_textState.text` 仍为原文，`requestsSent=1,responsesOk=0`；
  - 假 Provider 收到 `POST /v1/chat/completions texts=[原文]`，`langLine=源语言：日语；目标语言：简体中文`，响应 elapsed 202ms / totalTokens=165；
  - dt=301ms：`_textState.text` 与 `__gtboxH2.cached(原文)` 均变为 `【译】古い門は内側から施錠されている。`；`responsesOk=1,restarts=1,applied=1,providerTokens=165,failures=0`；无页面 error。首次开启（seq1）同样成功（242ms）。
  - UIA 状态：“实时补译：已接入当前 MV/MZ 宿主（http://127.0.0.1:18971/h2/translate）”。
- **释放/轮换**：关开关→页面 `__gtboxH2` 删除/wrapped=false、外部 POST 404、settings false、无新 Provider 请求；停服→页面删除、旧 token 网络失败、UIA 提示服务未运行；重启服务→新 tokHash `916c6cf2`≠旧 `e140dafd`，旧 token→401 unauthorized；再关再开→第三个 tokHash `8b14e22b`，旧 `916c6cf2`→401；关宿主→外部 POST 404，/health 仍 200。
- **无泄漏**：settings/gtbox 日志/stdout/UIA/probe/fake 日志扫描 32+ hex token 全 0 命中；settings 仅布尔 `RealtimeFallbackEnabled`，无 token/endpoint/script；probe 只记 8 位 FNV 指纹；全程仅 127.0.0.1 + 占位假 Key，仅两次测试句请求。
- **限定（未验证）**：CDP remote debugging 未打通（`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS` 未生效），观测通过隔离 fixture 追加的只读探针（不记 token 原文）；HTTP 200 由 H2 客户端仅在 `status===200 && ok===true` 才计入 responsesOk 并 applied 反推，无 DevTools 网络抓包；非自然游玩到对话（在真实 Scene_Title 创建真实 Window_Message 调真实 startMessage）；译文是假 Provider `【译】`+原文回显非真实中文；未测多宿主接管/导航重注入/预算限流/真实外网/真实 Key/插件组合；被测非 1.87.8 安装版二进制；截图未目视/OCR 核读。停服日志“本机翻译服务已停止”重复打印两行（无功能影响，未深入）。

## 验证汇总
- Debug 构建 0 错误（1.87.9+ad4f035…含 F28 改动）；F28 全部回归见上；完整 selftest Debug/Release **1399/1399**。
- **1.87.9 最终固定构建真实 UI 生命周期 56/56 PASS + F28 CheckBox UIA 10/10 PASS**（ui-lifecycle-final1879，tokenrouter03）：固定 Debug `1.87.9+ad4f035`（exe SHA-256 `dc1c0d26…f6570`、dll `43bf8415…d880`，运行前后一致）；r14-1879-final 一轮 56/56（A–G 48 + F22 8）；F28 `GamePatchExactOnlyCheckBox` 可见/默认 Off/真实 Toggle 后立即与+450ms稳定读回 On→再次 Off，期间进程存活无文件对话框；38 Button+2 CheckBox 全在窗内且新增 CheckBox 与其它控件矩形交叠数0、勾选无控件位移；截图差分仅勾号区42像素变化、取消后整窗0差异。报告 `docs\evidence\ui-lifecycle-regression-1.87.9.md`、`docs\evidence\f28-uia.txt`、23张 `ui-lifecycle-1879-*.png`。UIA Name 为完整的“汉化补丁导入仅精确匹配”，可见文本为“补丁仅精确匹配”（按稳定 AutomationId 定位；非功能差异）。
- 1.87.9 安装版 selftest/安装 H 待复核；**未推送 GitHub、未发 Release**；GitHub 仍 v1.87.4（含首次 F9/F8 不显示回归，1.87.5–1.87.9 本地修复，需用户明确授权才 push hotfix）。未签名证书。
- 待办：授权后推 1.87.9 hotfix；H2 自然游玩/多宿主/插件/真实 Provider/真实中文译文；F23 真实慢退出；F25 复选框真实 UIA 点击/预览（1.87.9 UI 回归若覆盖则更新）；其余残余。
