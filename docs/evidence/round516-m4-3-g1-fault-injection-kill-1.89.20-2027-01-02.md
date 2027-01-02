# Round418 证据：M4-3 G1 灰度收尾（1.89.20）——验收用故障注入开关 + H 真机回退/不回退/强杀/默认 OFF/G1 正常回归（2027-01-02）

- 日期：2027-01-02；轮次：Round418（goal round 417 自动轮）。**本地发布 1.89.20 并安装 H；未 Release/tag/签名**；探针资产未改（239,616B `2caca193…`）；下一推送节点 Round425。
- 结论：新增仅 `GTBOX_RGSS_G1_FAULT` 环境变量触发的宿主侧 G1 故障注入（默认未设置=正常路径；preinit/cfg 允许回退；2110/2111/2112 不回退），并在 H `1.89.20+96a10448…` 真机验证：**preinit → g1_fallback → legacy 8/8（ALL_MATCH True）**、**-2111/-2112 → 不回退、无探针加载/无审计/7 按钮禁用、诚实失败**、**G1 会话中强杀 → 宿主自动关闭 + stop_skip/disable_skip + 4 action 审计完整**、**默认 OFF 8/8 序列=r560**、**正常 G1 8/8 ALL_MATCH True（69 行审计）**。Debug selftest 1920/1920、H selftest 1919/1919。

## 1. 代码与版本（最终构建 `96a10448eca8c1a368b5c2942342b7f0a6aedb06`）
- `src/GTBox.App/RgssG1Client.cs`：新增 `RgssG1Fault`；`TryAttachAsync` 入口处：`if (RgssG1Fault.TryApply(RgssG1Fault.Read(), out var injected)) { Log.Warn("RGSS G1 故障注入生效（GTBOX_RGSS_G1_FAULT）：" + injected.Error + " fallbackAllowed=" + injected.FallbackAllowed); return injected; }`。取值：`preinit`（G1 未建立，FallbackAllowed=true/InitRc=null）、`cfg`（模拟 -2100，FallbackAllowed=true）、`2110`/`2111`/`2112`（模拟探针码，FallbackAllowed=false）；未设置/空/未知值不生效。命中时**不打开进程、不加载/调用探针**（只测 host 决策/审计/UI/回退路径，不增加能力）。
- `SelfTest.RgssG1Product.cs`：新增 1 项 Check（8 用例：preinit/cfg 允许回退；2110/2111/2112 不回退；null/空/未知不生效）。Debug 1919→**1920**、H 1918→**1919**。
- 版本 5 文件升 1.89.20（3 csproj + GTBox.iss + publish.ps1）+ `docs/release-notes-1.89.20.md`。其余 G1 客户端/探针资产/NativeHostWindow/Overlay 与 1.89.19 相同。
- 构建/发布：Debug 构建 exit0（56s；0 错误）；Debug selftest **1920/1920 PASS**（故障注入表 PASS，8 cases）；`publish.ps1` exit0（188,511ms）→ app **74,844,998B**/CLI **76,612,521B** pv `1.89.20+96a10448eca8c1a368b5c2942342b7f0a6aedb06`；`build_setup.ps1` exit0（52,463ms）→ Setup **101,008,930B** sha `e7e4f7eb27321943c014b5650adb5a5c243128c6cd9987ca285a87b8741f0ecf`、zip **112,075,300B** sha `8110783277ef0f87df1d4abe1adfd79920353ff2d4d26a32321c93651ee81664`；install exit0（33,775ms）→ **H `1.89.20+96a10448eca8c1a368b5c2942342b7f0a6aedb06`**；H selftest **1919/1919 PASS**；E dist 保留 **1.89.16–1.89.20**（移除最旧 1.89.15）；`dist/gtbox-update.json` 仍 1.89.14。

## 2. H 真机结果（操作入口=GTBox 覆盖层“修改”页按钮；注入桥证据/真实状态读回）
### 2.1 preinit 故障回退（r567；`GTBOX_RGSS_G1=1`+`GTBOX_RGSS_INJECT=1`+`GTBOX_RGSS_G1_FAULT=preinit`；sayoko）
- 日志：[注入桥开始/画面稳定检测] → `WARN RGSS G1 故障注入生效（GTBOX_RGSS_G1_FAULT）：injected_fault=preinit fallbackAllowed=True` → `WARN RGSS: 注入桥：G1 未建立（injected_fault=preinit）→ 按 D14 回退 legacy（新会话密钥）` → 随后 legacy 路径：`注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）`（loadedAtSec 89.9）、8 条“悬浮层修改器：…（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”。
- UI：7 按钮（G1 环境隐藏 1×）真实点击 8 步 **8/8 ok**（金币 0→10,000；god/wall/restore/noenc/speed2/4/restore 与 legacy 一致）；`legacyRun={wait:0,rc:-2013}`；地图页显示真实地图“D 标题（#96）17×13 可通行 136/221 玩家 X1,Y0”（legacy MapProbe，证明回退后 legacy 完整可用，而非 D17 提示）。
- 审计（11 行）：`g1_fallback`（result=fallback_legacy、note=injected_fault=preinit、transport=remote-thread-hmac-sha256、probeVersion=2caca19369a7、pid=52260、sessionId=`-`）+ attach + 8 action `evalRc=0`/result=ok（digest 8/8 匹配，`verify_fallback.py` **ALL_MATCH True**，修正校验器 `result=ok` 而非 legacy 行无 `ok` 字段后）+ disable_skip；全 transport=remote-thread-hmac-sha256、probe 2caca19369a7；无 g1-named-pipe 行。
- 进程：game PID 52260、elapsed 202.4s、hostTestExit=0、wmClose、error=null、无残留；隔离 data/evidence 已清。
### 2.2 不回退诚实失败（r568 -2111；r569 -2112；sayoko；`GTBOX_RGSS_G1_FAULT=2111/2112`）
- 日志：`WARN RGSS G1 故障注入生效（GTBOX_RGSS_G1_FAULT）：injected_fault=-2111/-2112 fallbackAllowed=False` → `WARN RGSS: 注入桥：G1 未建立（injected_fault=-2111/-2112）→ 按 D14 不自动回退 legacy（探针 G1 模式已锁定/结果未知）；请重启游戏并取消 GTBOX_RGSS_G1 使用默认 Stage1`；`loadedSeen=false`；无 legacy 注入/无 `注入桥已加载`。
- 探针/审计：故障在进程/探针加载前注入 → `probeModule=null`；`bridge-audit.jsonl` 不存在/0 行（无 g1_fallback、无 g1-named-pipe）；`liveMapFilesAfter=[]`。
- UI：覆盖层“修改”页状态“修改器状态不可用：等待 RGSS G1 注入桥就绪（GTBOX_RGSS_G1=1 且 GTBOX_RGSS_INJECT=1；G1 失败时请重启并取消 G1 使用默认 Stage1）”；7 按钮全部 enabled=false。
- 进程：r568 game PID 16656、elapsed 171.58s、hostTestExit=0、`NO_FALLBACK_OK True`（脚本 `回退 legacy` 子串误判“不自动回退 legacy”已修正为“按 D14 回退 legacy（新会话密钥）”，并用日志事后校验）；r569 game PID 55596、elapsed 171.51s、**ok=true**、hostTestExit=0、无残留。
### 2.3 G1 会话中强杀（r570；sayoko；G1 ON 正常路径）
- G1 加载 88.1s；4 步 ok（gold 0→10,000 mod0；god true mod1；wall true mod2；restore 全关 mod0 gold 保留）；118.72s `taskkill /F /PID 28492`。
- 宿主日志：`宿主自动关闭：游戏进程已退出（exit=1），自动关闭宿主并返回 GTBox 主界面` + `RGSS G1 停止跳过/软禁用跳过：目标进程已退出（探针随进程消失）`（INFO）；hostTestExit=0、elapsed 191.1s、无残留。
- 审计（39 行）：全 `g1-named-pipe`/probe `2caca19369a7`/pid 28492（attach/ping/capabilities + 4 action seq 11/17/24/30 + state 行 + stop_skip/disable_skip target_exited + stop）。
### 2.4 回归（1.89.20）
- **默认 OFF（r571，sayoko）**：8/8 ok、ALL_MATCH True、10 行 legacy 审计（transport=remote-thread-hmac-sha256/probe 2caca19369a7）、序列与 r560 完全一致、legacyRun -2013、PID 34356、171.1s、exit0、无残留。
- **正常 G1 ON（r572，sayoko，未设置故障）**：8/8 ok、ALL_MATCH True；**69 行审计**全部 `g1-named-pipe`/probe 2caca19369a7/pid 28028（attach/ping/capabilities + 8 action seq 10/16/23/30/36/43/50/56 + 55 state + stop_skip/disable_skip target_exited + stop）；7 按钮、D17 地图页提示；session `20ae6209319095beeb14dc2689b0d2d4`；加载 88.7s、201.7s、exit0、无残留。

## 3. 边界与未完成
- **故障注入为宿主侧注入**（在打开/加载探针前返回失败码/回退策略）：验证 host 决策、`g1_fallback` 审计、UI 禁用/提示、legacy 回退可用性与 no-fallback fail-closed；不验证探针真实生成 -2110/-2111/-2112 或 `G1ModeUsed` 锁（由实验 RealGameHarness/FPC 断言与 Round413 r552 观察覆盖）。`unknown/busy/timeout` 真实探针注入仍未做（产品 selftest `TestRgssG1OutboundPipe` 71 项 Fake 管道覆盖）。
- 未做：冷热多轮重复矩阵（本轮每项各 1 个干净 run，加上 r559/r562/r563 三样本 = G1 ON 四样本证据）；G1 ON 返回标题/读档切换边界；`GTBOX_RGSS_G1_FAULT=cfg` 真机（策略/selftest 覆盖，preinit 已真机验证回退全链路）；`GTBOX_RGSS_G1_FAULT=2110` 真机（与 2111/2112 同分支，selftest 覆盖）。
- 未 Release/tag/签名；未跑 DryRun、未读令牌/未联网/未上传；dist 更新清单仍 1.89.14。
- 归档：r566（构建/自测/发布日志）；r567（preinit 回退 8/8 + verify_fallback）；r568（-2111 无回退 + 校验）；r569（-2112 无回退 ok=true）；r570（强杀审计 39 行 + 自动关闭）；r571（默认 OFF 8/8 序列=r560）；r572（正常 G1 8/8 ALL_MATCH True）。清单各 `manifest-sha256.txt`。
