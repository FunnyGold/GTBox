# GTBox 1.89.20 发布说明（2027-01-02，本地发布；未 Release/签名）

性质：**M4-3 G1 灰度收尾——新增仅验收用的 G1 故障注入开关（`GTBOX_RGSS_G1_FAULT`，默认未设置，不改变正常路径），用于 H 真机验证 g1_fallback（preinit/-2100 → legacy）与不回退分支（-2110/-2111/-2112 → 诚实失败）以及 G1 会话中强杀；其余产品行为与 1.89.19 相同（G1 默认 OFF；探针资产未改 239,616B sha `2caca193…`）。**

## 变更（1.89.20）
- `src/GTBox.App/RgssG1Client.cs`：新增 `RgssG1Fault`（仅 `GTBOX_RGSS_G1_FAULT` 环境变量设置时生效；未知值不生效）：`preinit`（本地预检前失败=G1 未建立，允许回退）、`cfg`（模拟探针 `-2100` 拒绝配置，允许回退）、`2110`/`2111`/`2112`（模拟探针错误码，按 D14 均不回退）。`TryAttachAsync` 入口处读取；命中时记 `WARN RGSS G1 故障注入生效`，不加载/不调用探针，只返回失败/回退策略（不增加任何能力）。
- `SelfTest.RgssG1Product`：新增 1 项（8 个取值用例）：preinit/cfg 允许回退；2110/2111/2112 不回退；null/空/未知值不改变正常路径。Debug 1919→**1920**（H 1918→**1919**）。
- 版本 5 文件升 **1.89.20**（3 csproj + GTBox.iss + publish.ps1）。其余代码/资产（G1 客户端主体、探针 DLL、NativeHostWindow/Overlay）与 1.89.19 相同。
- 默认路径（GTBOX_RGSS_G1 未设置）与 1.89.19 完全一致；G1 ON 正常路径（未设置 GTBOX_RGSS_G1_FAULT）与 1.89.19 一致。

## 验证
- Debug 构建 exit0；Debug 隔离 selftest **1920/1920 PASS**（1.89.19 的 1919 + 1 项故障注入表断言，8 用例）；H 隔离 selftest **1919/1919 PASS**（含该断言）。
- 发布构建：clean `96a10448eca8c1a368b5c2942342b7f0a6aedb06`；`publish.ps1` exit0（188,511ms）→ app **74,844,998B** / CLI **76,612,521B**，ProductVersion `1.89.20+96a10448eca8c1a368b5c2942342b7f0a6aedb06`；`build_setup.ps1` exit0（52,463ms）→ Setup **101,008,930B** sha256 `e7e4f7eb27321943c014b5650adb5a5c243128c6cd9987ca285a87b8741f0ecf`、zip **112,075,300B** sha256 `8110783277ef0f87df1d4abe1adfd79920353ff2d4d26a32321c93651ee81664`；静默安装 H exit0（33,775ms）→ **H `1.89.20+96a10448eca8c1a368b5c2942342b7f0a6aedb06`**；E dist 保留 **1.89.16–1.89.20**（移除最旧 1.89.15）；`dist/gtbox-update.json` 仍 **1.89.14**。
- **默认 OFF 回归（r571，sayoko）**：`GTBOX_RGSS_G1` 未设置；覆盖层“修改”页 8 按钮真实点击 → Stage1 远程线程 HMAC；8/8 ok、`verify_digests.py` **ALL_MATCH True**、状态序列与 r560 **完全一致**、审计 10 行（`remote-thread-hmac-sha256`/probe `2caca19369a7`）、`legacyRun=-2013`、game PID 34356、elapsed 171.1s、exit0、无残留。
- **正常 G1 ON 回归（r572，sayoko）**：`GTBOX_RGSS_G1=1`+`GTBOX_RGSS_INJECT=1`（未设置故障）；7 按钮 8 步 → **8/8 ok**、`verify_digests_g1.py` **ALL_MATCH True**（69 行审计全部 `transport=g1-named-pipe`/probe `2caca19369a7`/pid 28028；8 action seq 10/16/23/30/36/43/50/56；55 state；stop_skip/disable_skip target_exited + stop；D17 地图页提示）；game PID 28028、加载 88.7s、elapsed 201.7s、exit0、无残留。证明新增故障 hook 未改变正常 G1 路径。
- **故障回退（r567，sayoko，`GTBOX_RGSS_G1_FAULT=preinit`）**：宿主日志“G1 故障注入生效（…）：injected_fault=preinit fallbackAllowed=True”“G1 未建立（injected_fault=preinit）→ 按 D14 回退 legacy（新会话密钥）”；随后 legacy 注入加载（89.9s，`注入桥已加载（F8 修改器 + 实时地图…）`）；覆盖层 7 按钮 8 步 **8/8 ok**（金币 0→10,000；状态文本与 legacy 一致）、`legacyRun=-2013`；审计 **11 行**：`g1_fallback`（result=`fallback_legacy`、note=`injected_fault=preinit`、transport=`remote-thread-hmac-sha256`、probeVersion `2caca19369a7`、pid 52260、sessionId `-`）+ attach + 8 action `evalRc=0`（digest 与独立重算 **ALL_MATCH True**）+ disable_skip；地图页显示真实地图 D 标题 #96 17×13（证明走 legacy MapProbe）而非 D17 提示；game PID 52260、elapsed 202.4s、exit0、无残留。
- **不回退诚实失败（r568：-2111；r569：-2112；sayoko）**：`GTBOX_RGSS_G1_FAULT=2111/2112`；日志“G1 故障注入生效…fallbackAllowed=False”“G1 未建立（injected_fault=-2111/-2112）→ 按 D14 不自动回退 legacy（探针 G1 模式已锁定/结果未知）；请重启游戏并取消 GTBOX_RGSS_G1 使用默认 Stage1”；`loadedSeen=false`、探针未加载（`probeModule=null`，故障在加载探针前注入）、`bridge-audit.jsonl` 无行（0 行，无 g1_fallback/无 g1-named-pipe）、覆盖层“修改”页状态“修改器状态不可用：等待 RGSS G1 注入桥就绪（…G1 失败时请重启并取消 G1 使用默认 Stage1）”、7 按钮全部 disabled、无 live-map；r568 game PID 16656、elapsed 171.58s、exit0；r569 game PID 55596、elapsed 171.51s、**ok=true**、exit0。
- **G1 会话中强杀（r570，sayoko，`taskkill /F /PID`）**：G1 ON 正常路径；4 步 ok（gold 0→10,000、god、wall、restore）后于 118.72s 强杀 game PID 28492；宿主日志“宿主自动关闭：游戏进程已退出（exit=1），自动关闭宿主并返回 GTBox 主界面”+“G1 停止跳过/软禁用跳过：目标进程已退出”；审计 **39 行**全 `g1-named-pipe`/probe `2caca19369a7`/pid 28492（attach/ping/capabilities + 4 action seq 11/17/24/30 + state 行 + stop_skip/disable_skip target_exited + stop）；hostTestExit=0、elapsed 191.1s、无残留。
- 未做：`GTBOX_RGSS_G1_FAULT` 注入的是**宿主侧**失败（在加载/调用探针前返回；用于验证 host 决策/审计/UI 与回退/不回退行为），不验证探针真实生成 -2110/-2111/-2112 或 `G1ModeUsed` 锁（由实验 RealGameHarness/FPC 断言与 Round413 r552 观察覆盖）；`unknown/busy/timeout` 真实探针注入仍由 selftest `TestRgssG1OutboundPipe`（71 项 Fake 管道）覆盖；本轮未跑 `publish_release.ps1 -DryRun`、未读令牌/未联网/未上传。

## 边界与状态
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍 1.89.14。真实 Release 上传需用户明确授权并重跑 DryRun。
- 故障注入只覆盖宿主机 G1 客户端决策/UI/审计路径（preinit/cfg 回退 legacy；2110/2111/2112 不回退）；探针端 `G1ModeUsed` 锁由实验 `RealGameHarness` 断言与 Round413 r552 观察覆盖；`unknown/busy/timeout` 真实探针注入仍由产品 selftest `TestRgssG1OutboundPipe`（71 项 Fake 管道）覆盖。
