# Round416 证据：M4-2 G1 产品接线（1.89.19 本地发布；默认 OFF；H 默认 OFF 回归 8/8 + H G1 ON sayoko 真机验收 8/8）（2027-01-02）

- 日期：2027-01-02；轮次：Round416（goal round 415 自动轮）；**本地发布 1.89.19 并安装 H；未 Release/tag/签名**；下一推送节点 Round425。
- 结论：完成 M4-2：`GTBOX_RGSS_G1=1`（默认 OFF）产品 G1 客户端/审计/UI 接线；D8 动作映射；D14 回退口径按探针 `G1ModeUsed` 锁修正并落地；D15 Stop→Disable；D16 `RgssAuditG1Sink`；D17 地图页/传送禁用提示。最终构建 `5fee703321d225921da36b6f3103e420215892e1`：Debug selftest **1919/1919**、H selftest **1918/1918**；H 默认 OFF 回归 8/8（序列=r554）；**H G1 ON sayoko 真机（r559）：覆盖层“修改”页 7 按钮（隐藏 1×）8 步真实点击 → G1 命名管道 → 探针固定命令/state_read → 8/8 ok、digest ALL_MATCH True、审计 69 行全 g1-named-pipe、地图页 D17 禁用提示、干净关闭**；无残留。

## 1. 代码改动（构建提交 `5fee7033`；前一提交 `79a477a0` 为 M4-2 主体，`5fee7033` 为 G1 Dispose 目标退出修复）
- `src/GTBox.Core/Injection/RgssAudit.cs`：新增 `G1Transport="g1-named-pipe"`；`BuildLine/Write/WriteTo` 末尾可选 `transport/seq/code/ok`（省略时 legacy 行完全不变）。
- `src/GTBox.Core/Injection/RgssAuditG1Sink.cs`（新）：`IRgssG1AuditSink` 适配器；`g1_attach/ping/capabilities/action/state/stop/fail` → `attach/ping/capabilities/action/state/stop/fail`；写入 `bridge-audit.jsonl`（transport=g1-named-pipe；只记 sid/seq/action/code/ok/stateDigest/probeVersion/pid/note）。
- `src/GTBox.App/RgssG1Client.cs`（新）：
  - `RgssG1Mode`：`GTBOX_RGSS_G1` 仅精确 `"1"` 启用（Lazy 读一次）。
  - `RgssG1ActionMap`：8 按钮动作 → 固定命令（gold_add_10000/toggle_god/toggle_wall/toggle_no_encounter/restore_all/speed_set:2|4）；speed_set:1/3、任意 Ruby 拒绝。
  - `RgssG1FallbackPolicy`：仅 `initRc is null or -2100` 允许 legacy 回退（见 §3 D14 口径）。
  - `RgssG1Client.TryAttachAsync`：OpenProcess → WOW64 检查 → 模块含 RGSS300/301（D13）→ 提取探针（产品 DLL 239,616B `2caca193…` 未改）→ 远程 LoadLibraryW → 导出解析（G1InitV2/G1Stop/Disable/IsStub）→ **G1IsStub 必须为 0**（D12）→ token/outbound pipe server/channel + G1 sink → 构建 1092B G1InitV2 配置 → 远程 G1InitV2 与 accept 并行 → ping → capabilities → Ready。
  - 失败清理：init 失败按策略返回 fallback；G1InitV2=0 后 ping/caps 失败 → Stop→Disable 清理后诚实失败（不回退）；finally 释放远程缓冲/通道/句柄。
  - `ExecuteCommandAsync`（Unknown 时返回 state_unknown，由通道强制先 state_read）、`StateReadAsync`。
  - `Dispose`（D15）：`G1Stop`（6s）→ `GTBoxRgssDisable`（2s）→ 通道/服务端释放 → 关句柄；不远程 FreeLibrary；目标已退出时写 `stop_skip`/`disable_skip(target_exited)` 而非 WARN（`5fee7033` 修复）。
- `src/GTBox.App/NativeHostWindow.xaml.cs`：`_rgssG1` 字段与 Closed Dispose；`InitRgssInjectionAsync` 在亮度稳定检查后、legacy TryAttach 前按 `RgssG1Mode.Enabled` 走 G1 分支（含 30s 注入后稳定性看门狗：连续 5 次近黑 → watchdog_abort（g1-named-pipe）+ Stop→Disable 回滚）；G1 未建立且允许回退时写 `g1_fallback` 并走 legacy（新会话密钥）；否则诚实失败并 return。`ExecuteRgssModifierAsync`/`ReadRgssModifierStateAsync` G1 分支（固定命令 + state_read → `RgssG1StateDigest.ToRuntimeModifierState`）；`PollRgssMap` 在 G1 下返回 D17 错误快照（不跑 legacy hook/Eval）；`TeleportRgssMapAsync` G1 下直接拒绝并提示 D17；`OverlayDetails`/`OverlayCheatText` G1 transport/D17 文案；`RgssAdoptHonesty.OverlayCapabilities/OverlayCheatTextVxAce` 新增 `g1` 可选参数。
- `src/GTBox.App/Views/ConstructivistHostOverlayWindow.cs`：新增构造参数 `bool rgssG1=false`；G1 模式不添加“移速 1×”按钮（7 按钮）；初始/等待状态文案标注 G1 灰度与 D17。
- `src/GTBox.App/SelfTest.RgssG1Product.cs`（新）+ `SelfTest.cs` 调用：6 项 Check（见 §2）。
- 版本 5 文件升 1.89.19（3 csproj+GTBox.iss+publish.ps1）；`docs/release-notes-1.89.19.md`（定稿“本地发布”）；探针资产/SelfTest.RgssProbe 未改（仍 239,616B `2caca193…`）。

## 2. 编译/自测/发布
- Debug 构建 exit0；Debug 隔离 selftest **1919/1919 PASS**（1913 + 6 项：开关解析；G1InitV2 1092B 布局（magic/Version/PipeName/Sid16/Key32/StatePath/Flags）+ 6 类越界拒绝；动作映射 7 valid+5 rejected；D14 回退策略表；审计 sink 7 kind/transport/seq/code/ok/无敏感字段+legacy 行不变；状态→RuntimeModifierState/StateDigest 同口径）。
- 首次 1.89.19 构建（`79a477a0`）：publish exit0 198,584ms、Setup 100,990,661B `d2d2dbaf…`、zip 112,055,375B `8ff8ef7e…`；H selftest 1918/1918；r557 默认 OFF 8/8（`ALL_MATCH True`、序列=r554）；r558 G1 ON 8/8（`ALL_MATCH True`、69 行全 g1-named-pipe）。**发现**：H 关闭日志出现 `WARN RGSS G1 停止/软禁用异常：CreateRemoteThread failed err=5`（正常关闭时序目标进程已先退出；legacy 同场景写 `disable_skip target_exited`）。
- 修复提交 `5fee703321d225921da36b6f3103e420215892e1`（G1 Dispose 目标退出判定：`stop_skip`/`disable_skip target_exited` INFO，transport=g1-named-pipe；不算 Release，版本仍 1.89.19）；Debug selftest 重跑 **1919/1919**。
- **最终发布构建**（clean `5fee7033`）：`publish.ps1` exit0（202,239ms）→ app **74,844,312B** / CLI **76,612,521B**，ProductVersion `1.89.19+5fee703321d225921da36b6f3103e420215892e1`；`build_setup.ps1` exit0（52,160ms）→ Setup **100,997,669B** sha256 `b56fb0b3750bcde7f505c14799107591c2fb0663a67df6875cb6ee54339e118a`、zip **112,055,581B** sha256 `15e19db2f26ced82de0611ca9cf691428e44a0fce3ba967f8815f857b61c538c`；静默安装 H exit0（29,765ms）→ **H `1.89.19+5fee703321d225921da36b6f3103e420215892e1`**（app 74,844,312B / CLI 76,612,521B）。
- **H 隔离 selftest 1918/1918 PASS**（6 项 M4-2 校验 PASS）。
- E dist 同步：复制 1.89.19 Setup/zip，移除最旧 1.89.14 → **1.89.15–1.89.19** 五版；`dist/gtbox-update.json` 仍 **1.89.14**；1.89.15–1.89.18 既有说明与产物未变（1.89.18 notes/产物未改）。

## 3. 设计口径更新：D14 回退范围（结合探针 G1ModeUsed 锁）
- 探针 `G1InitImpl` 在配置校验通过后置 `G1ModeUsed=True`，而 `AuthInit` 在 `G1ModeUsed` 时返回 **-2019**、`Run`/`RunAuth` 返回 **-2013**（且 `G1ModeUsed` 不在 G1Stop/Disable 复位）；实验断言 `RealGameHarness.cs:480` 明确“G1 使用后 AuthInit=-2019”。因此**一旦探针接受 G1InitV2 配置，同进程 legacy AuthInit 永久被拒**（不双发保证）。
- 故产品回退策略修正为：**仅当 G1InitV2 未被调用（本地预检/注入/管道/IsStub 失败）或探针在任何 G1 状态写入前拒绝配置（-2100）** 才允许 legacy 回退（新 32B AuthInit 会话密钥）并写 `g1_fallback`；其余一切返回码（-2103/-2104/-2105/-2106/-2110/-2111/-2112 等）或已建立后的首 ping/能力失败均**不自动回退**，诚实失败并提示重启取消 `GTBOX_RGSS_G1`；`unknown` 阻断变更直至 `state_read` 成功；`busy/timeout_not_started` 不置 Unknown、可显式重试。
- 该口径不修改探针语义/资产（保持 239,616B `2caca193…`，RealGameHarness/FPC 套件预期不变）；已写入设计 §10 与探针/测试注释。

## 4. H 真机验收（操作入口=GTBox 覆盖层“修改”页按钮；注入桥调用证据；真实状态读回）
### 4.1 最终构建默认 OFF 回归（r560，sayoko；`GTBOX_RGSS_G1` 未设置）
- 脚本同 r550（`run-host-test.ps1 -Key sayoko -SampleOffsets 999 -WaitSec 150 -Tag r416-sayoko-off-final-18919-btns`）；覆盖层“修改”页 8 按钮真实点击 → Stage1 远程线程 HMAC。
- 结果：**8/8 ok**；`verify_digests.py` **ALL_MATCH True**；8 步状态序列与 r554 **完全一致**（`sequence_equal_to_r554=True`、`actions_equal=True`）；审计 10 行（attach+8 action ok/evalRc=0+disable_skip），全部 `transport=remote-thread-hmac-sha256`、`probeVersion=2caca19369a7`；`legacyRun={wait:0,rc:-2013}`；game PID **76032**、injectionLoaded 88.4s、elapsed **171.2s**、hostTestExit=0、wmClose、error=null、无残留；隔离数据/证据已清。
### 4.2 最终构建 G1 ON 真机验收（r559，sayoko；`GTBOX_RGSS_G1=1` + `GTBOX_RGSS_INJECT=1`）
- 专用脚本 `sayoko_g1_overlay_audit.py`（r558 基础版跳过 legacy live-map 等待；r559 增按钮清单与地图页采集）；runner 指向 H 安装版（`ProductVersion=1.89.19+5fee7033…`，host-run 头记录）。
- **操作入口**：GTBox 覆盖层“修改”页 7 个按钮（UIA 实测清单：金钱 +10000、无敌、穿墙、不遇敌、移速 2×、移速 4×、全部恢复默认；**无“移速 1×”按钮**，D8）。
- **注入桥调用证据**：宿主日志“注入桥：G1 会话已建立（session 1f52316e38c01d360030d99850fa8680，命名管道 g1-named-pipe，G1InitV2=0）”“注入桥已加载（G1 命名管道：悬浮层“修改”页按钮 + 状态读回；实时地图/传送在 G1 灰度下暂不支持；未写脚本）”；8 条“悬浮层修改器：…已执行（悬浮层按钮→G1 命名管道→<cmd[:arg]>；未写脚本）”；`legacyRun={wait:0,rc:-2013}`（G1 使用后旧无认证入口禁用）；`probeVersion=2caca19369a7`。
- **真实状态读回（8/8 ok，文本与 r550/r554 完全一致）**：初始“金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项”；03-gold→10,000（mod0）；04-god→true/mod1；05-wall→true/mod2；06-restore→全关/mod0/gold 保留；07-noenc→true/mod1；08-speed2→speed2/mod2；09-speed4→speed4/mod2；10-restore→全关/speed1/mod0/gold 10000。
- **G1 审计（bridge-audit.jsonl，69 行）**：全部 `transport=g1-named-pipe`、`probeVersion=2caca19369a7`、`pid=14872`；kind 集 {attach, ping, capabilities, action×8, state×55, stop_skip, disable_skip, stop}；seq 严格递增（action seq 11/17/24/30/37/43/50/57；state seq 3..65）；每行 ok/code 齐全；**raw 不含 mapName/状态原文/nonce/mac/payload**；`verify_digests_g1.py` **ALL_MATCH True**（8 条 action 的后续 state 行摘要 8/8 匹配，摘要与 legacy r550/r554 对应步骤相同）；关闭行 `stop_skip`/`disable_skip` result=target_exited、`stop` result=disposed；宿主日志关闭为 `INFO RGSS G1 停止跳过/软禁用跳过：目标进程已退出`（无 WARN）。
- **D17**：地图页 UIA 文本“地图不可用：G1 灰度模式暂不支持实时地图/传送（需切回默认 Stage1 并重启游戏）”；隔离 data 下无 live-map 目录；`PollRgssMap`/`TeleportRgssMapAsync` 在 G1 下直接返回禁用（不调用 legacy Eval/MapProbe/脚本）。
- 进程与收尾：game PID **14872**、injectionLoaded 89.3s、elapsed **201.0s**、hostTestExit=0、wmClose=true、error=null、无残留；隔离 data/evidence 已清；games\sayoko 夹具未改；真实 `%APPDATA%\Godot` 未写。

## 5. 边界/未完成
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍 1.89.14（不指向 1.89.19）；本轮未跑 DryRun、未读令牌/未联网/未上传。1.89.19 两个构建提交（`79a477a0` 主体、`5fee7033` 修复）均已本地提交；公开说明以最终构建 `5fee7033` 为准。
- G1 ON 仅 sayoko 一个样本（D13 的 RGSS300 rux、HeNTeRia 未测）；失败/回退（-2110/-2100/预检失败）、unknown/busy/timeout、看门狗 FORCE_DARK、强杀、冷热多轮矩阵未做（M4-3）；G1 下 F8/地图/传送仍未提供（D17）；`G1-ON` 仅“修改”页固定命令与状态读回。
- 未做：1.89.19 已更新但未推送（下一推送节点 Round425）；Round416 无 E dist 之外其他变更。
- 归档：r556（构建/自测/发布日志与 h-selftest）；r557（1.89.19 初版默认 OFF，r416-sayoko-off-18919-btns）；r558（1.89.19 初版 G1 ON，r416-sayoko-g1-18919-btns；关闭 WARN 发现）；r559（**最终构建 G1 ON** r416-sayoko-g1-final-18919-btns）；r560（**最终构建默认 OFF** r416-sayoko-off-final-18919-btns）。
