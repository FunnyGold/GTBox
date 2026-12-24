# Round91：Twine/WebView 大词典“正在注入…”动作状态 UX 修复

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `897181bf`（H1.87.68，代码 f4283edf）；**产品仅改 2 文件 +35/-2**：`src\GTBox.App\RuntimeHostWindow.xaml.cs`（+18/-2）、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（+19）；未改注入状态机/注入流程/OverlayDetails/Summary/其它引擎/版本、未 commit/push/Release。**产品已冻结供 lead build H1.87.69**。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r91-twine-injecting-status\chona\`（build-debug/runner/日志；repo无build）；轻证据 `tools\compat-other-engine\evidence\chona-r91\`（selftest-r91-debug.log、chona-r91-evidence.json）。

## 1. 问题 & 最小修复
- R89 真实 H1.87.68 Twine Ashfall 16838 条大词典注入约 15–16s；`RuntimeHostWindow.BuildOverlayActions` 旧翻译动作只在 `installed` 时显示开/关，其余所有状态（含注入进行中）都显示 `运行时翻译：尚未就绪` + DisabledReason `尚未成功注入或正在注入：先重新注入/重新加载页面`，用户易误以为翻译缺失。
- 状态确认：`InjectAsync` 入口即 `_injecting=true; _injectState=InjectionState.Injecting; _injected=false; _stats=null`（大词典直接拼/分块/服务 fetch 均在此期间）；只有真实回执 `installed=true` 后才 `Installed`。因此用 `injectInProgress = _injectState == InjectionState.Injecting || _injecting`（二者任一）作为“注入进行中”；`installed = _injectState==Installed && _stats is {Installed:true}` 优先级在注入中文案之前——避免状态刚 Installed 但 `_injecting` 尚未在 finally 清除的瞬间把开/关文案错回成注入中；dict=0 优先无译文。
- 新增纯 helper（RuntimeHostWindow.xaml.cs 末尾，internal static，供 overlay/selftest 共用）：
  `TwineInjectStatusCopy.TranslateAction(bool hasDict, bool installed, bool injecting, bool translateOn)`：
  - `!hasDict` → Label `运行时翻译：无可用译文`；DisabledReason `还没有可用译文：先提取并翻译/导入`（原文）。
  - `installed` → Label `运行时翻译：开（点击关闭）` / `运行时翻译：关（点击开启）`（原文）；DisabledReason 原 `尚未成功注入或正在注入：先重新注入/重新加载页面`（安装后按钮可用，该 Reason 仅兜底不改）。
  - 未安装但 `injecting` → Label **`运行时翻译：正在注入…（大词典可能要十余秒）`**；DisabledReason **`正在下发词典并注入页面，请稍候（大词典可能要十余秒）`**。
  - 其余（Pending/Failed/Skipped无 dict 等）→ Label `运行时翻译：尚未就绪`；DisabledReason 原句逐字。
- `BuildOverlayActions`：计算 `injectInProgress` 与 `translateCopy`，翻译 toggle 动作 `Label=translateCopy.Label`、`DisabledReason=translateCopy.DisabledReason`；`Visual`/`Enabled`/`Execute`/其它动作/`重新注入` 禁用逻辑均未改（注入中仍可点重新加载页面、重新注入禁用原样）。
- `OverlaySummary` 已有 `case InjectionState.Injecting: return "正在注入…";`，本次保持原文（任务可选加长未做，避免文字过宽）；`OverlayDetails` 状态/词典不变。
- 自检：`SelfTest.EmbedDisplay.cs` 在 TestEmbedDisplay 末尾 +1 Check（Debug 1561→**1562**）：dict>0+Injecting(installed=false)→Label 含 `正在注入`/`大词典`/不含 `尚未就绪`，Reason 含 `正在下发词典并注入页面`/`大词典`；Pending→`运行时翻译：尚未就绪`+原 Reason；Installed 开/关（含 installed=true 且 injecting=true 时仍开/关原文）；dict0→无译文原文+原 Reason。

## 2. 编译/自检
- 外部 audit 构建 Debug：**0 错误**；完整隔离 selftest：**1562/1562 PASS**（exit=0；源 `selftest-20261224-205647.log`，20:56:47；日志 `tools\compat-other-engine\evidence\chona-r91\selftest-r91-debug.log`）；新增断言 PASS（实读文案见日志/compact JSON）。
- 临时 `*_wpftmp.csproj` 已清；repo 无 build/work；无本代理残留进程。

## 3. 未验/风险（如实）
1. **真实 H/Ashfall 注入中 overlay UIA 抓取未由本代理跑**（按 lead 安排由 library 在 H1.87.69 用 R89 脚本/audit r89-twine-longwait 真机验证：注入后约3-5s overlay 动作 label 应为“正在注入…（大词典可能要十余秒）”，~25s 后 installed/中文按钮仍正常）；本代理仅静态+纯 helper 断言+完整 selftest，未夸称 H 真机通过。
2. 只改动作 Label/DisabledReason 文案；`OverlaySummary` 仍是 `正在注入…`（未加长）；`重新注入` 动作的 DisabledReason 仍“页面尚未就绪或正在注入”（原样）；`Enabled` 仍 false 注入中（不改变用户不能点击翻译开关的事实，只诚实说明正在注入）；状态判断依赖现有 `_injecting/_injectState`（InjectAsync 入口即置位；若有未来注入路径未置位则不命中，本次未改状态机）；Pending/Failed/Skipped(有 dict 不可能)/无译文分支按原逻辑；未测大词典注入失败/取消时文案（Failed→未 installed且非 injecting→“尚未就绪”原文）。
3. 产品冻结 2 文件 +35/-2；H1.87.69 安装/build/library 真机待做；报告/轻证据已落盘；repo 仅上述产品修改+轻证据目录（未 commit）。
