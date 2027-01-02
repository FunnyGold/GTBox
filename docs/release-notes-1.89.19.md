# GTBox 1.89.19 发布说明（2027-01-02，本地发布；未 Release/签名）

性质：**M4-2 G1 产品接线（默认 OFF；`GTBOX_RGSS_G1=1` + `GTBOX_RGSS_INJECT=1` 才启用 G1 命名管道会话）**。OFF 时完全保持现有 Stage1 远程线程 HMAC 行为；G1 ON 时仅“修改”页按钮（D8：移速 2×/4× + restore_all，不暴露 1×）与状态读回走 G1，实时地图/传送按 D17 禁用并提示。

## 变更（1.89.19）
- **Core 审计扩展（D16）**：`RgssAudit.BuildLine/Write/WriteTo` 增加可选 `transport`（默认仍 `remote-thread-hmac-sha256`）、`seq`、`code`、`ok` 字段（仅 G1 行携带）；新增 `GTBox.Core.Injection.RgssAuditG1Sink : IRgssG1AuditSink`，把 `g1_attach/ping/capabilities/action/state/stop/fail` 映射为 `attach/ping/capabilities/action/state/stop/fail` 写入 `bridge-audit.jsonl`（`transport=g1-named-pipe`；只记 sid/seq/action/code/ok/stateDigest/probeVersion/pid/note；不写 key/HMAC/nonce/payload/状态原文/地图名）。
- **App 新增 `RgssG1Client`（M4-2）**：
  - `RgssG1Mode`：`GTBOX_RGSS_G1` 仅精确 `"1"` 启用（默认 OFF；首次读取后不热切换）。
  - 仅 WOW64 且目标模块含 `RGSS300.dll`/`RGSS301.dll`（D13）时启用；远程 LoadLibraryW 加载产品探针（9 导出，未改资产 239,616B sha `2caca193…`）；调用 `GTBoxRgssG1IsStub` 必须为 0（D12）。
  - 构建 1092B `G1InitV2` 配置（magic `0x31475447`、Version=2、PipeName、Sid16、Key32、StatePath≤255、Flags=0）；远程 `GTBoxRgssG1InitV2` 与宿主 `BridgeOutboundPipeServer` accept 并行 → ping → capabilities → `RgssG1CommandChannel` Ready。
  - 动作映射（D8）：`gold_add_10000`/`toggle_god`/`toggle_wall`/`toggle_no_encounter`/`restore_all`/`speed_set:2|4`；`speed_set:1`、3、未知动作拒绝（G1 模式覆盖层隐藏“移速 1×”按钮，由“全部恢复默认”复位）。
  - **D14 回退策略**（结合探针 `G1ModeUsed` 锁与实验断言“G1 使用后 AuthInit=-2019”）：只有 `G1InitV2` 未被调用（本地预检/注入/管道/IsStub 失败）或探针在写任何 G1 状态前拒绝配置（`-2100`）时才算 G1 未建立 → 允许 legacy 回退（新 AuthInit 会话密钥）并写 `g1_fallback`；其余任何返回码（-2103/-2104/-2105/-2106/-2110/-2111/-2112 等）或已建立后的首 ping/能力失败 → 不自动回退（不双发），诚实失败并提示重启取消 `GTBOX_RGSS_G1`；`unknown` 阻断变更直至 `state_read` 成功；`busy/timeout_not_started` 不置 Unknown、可显式重试、不自动重试。
  - **D15 释放**：`GTBoxRgssG1Stop`（有界 6s，失败记 `g1_stop_fail`）→ `GTBoxRgssDisable`（2s；ok 记 `disable`，失败记 `disable_fail`，transport=g1-named-pipe）→ 清托管 key/句柄/释放通道（`g1_stop` 审计）；不远程 FreeLibrary。
- **`NativeHostWindow` 接线**：G1 分支在原有首帧 15s 等待/亮度稳定检查之后、legacy 注入之前；自带 30s 注入后稳定性看门狗（连续 5 次近黑→`watchdog_abort`+Stop→Disable 回滚）；修改器按钮/状态回读走 G1 固定命令与 `state_read`；`PollRgssMap`/传送在 G1 下返回“G1 灰度模式暂不支持实时地图/传送（需切回默认 Stage1 并重启游戏）”（D17），不偷偷调用 legacy Eval；`OverlayDetails`/`OverlayCheatText` 显示 G1 transport 与 D17 边界；G1 会话失败后不自动回退，错误信息诚实提示。
- **`ConstructivistHostOverlayWindow`**：新增 `rgssG1` 参数（G1 模式隐藏“移速 1×”按钮、初始/等待文案标注 G1 灰度与 D17）。
- **`SelfTest.RgssG1Product`（新增 6 项）**：开关解析、G1InitV2 1092B 配置布局与 6 类越界拒绝、动作→固定命令映射（7 valid+5 rejected）、D14 回退策略表、G1 审计 sink 7 种 kind/transport/seq/code/ok/无敏感字段 + legacy 行不变、G1 状态→RuntimeModifierState/StateDigest 同口径。Debug 隔离 selftest **1919/1919 PASS**（1.89.18 的 1913 + 6）。
- 版本 5 文件升 **1.89.19**（3 csproj + GTBox.iss + publish.ps1 默认版本）；探针资产未变（239,616B sha `2caca193…`）。

## 验证
- Debug 构建 exit0；Debug 隔离 selftest **1919/1919 PASS**（1.89.18 的 1913 + 6 项 M4-2 G1 校验：开关/配置/映射/回退/审计/状态映射；`selftest-debug.utf8.log`）。
- 发布构建（最终构建提交 `5fee703321d225921da36b6f3103e420215892e1`）：首次 1.89.19 构建（`79a477a0`）G1 ON 真机通过后检查关闭日志发现：正常关闭时序中游戏进程已先退出，G1 Dispose 的远程 `G1Stop/Disable` 报 `CreateRemoteThread err=5` 并误记 WARN；修复为与 legacy 一致的目标退出判定（`stop_skip`/`disable_skip` result=target_exited；transport=g1-named-pipe；INFO），重建并重跑 H 验证。`publish.ps1` exit0（202,239ms）→ app **74,844,312B** / CLI **76,612,521B**，ProductVersion `1.89.19+5fee703321d225921da36b6f3103e420215892e1`；`build_setup.ps1` exit0（52,160ms）→ Setup **100,997,669B** sha256 `b56fb0b3750bcde7f505c14799107591c2fb0663a67df6875cb6ee54339e118a`、zip **112,055,581B** sha256 `15e19db2f26ced82de0611ca9cf691428e44a0fce3ba967f8815f857b61c538c`；静默安装 H exit0（29,765ms）→ **H `1.89.19+5fee703321d225921da36b6f3103e420215892e1`**（app 74,844,312B / CLI 76,612,521B）；E dist 保留 **1.89.15–1.89.19**（移除最旧 1.89.14）；`dist/gtbox-update.json` 仍 **1.89.14**。
- **H 隔离 selftest 1918/1918 PASS**（1.89.18 的 1912 + 6 项 M4-2 校验；`h-selftest.utf8.log`）。
- **H 1.89.19 默认 OFF 真机回归（r560，sayoko）**：`GTBOX_RGSS_G1` 未设置；操作入口=GTBox 覆盖层“修改”页 8 按钮（真实点击）→ Stage1 远程线程 HMAC → 状态读回；**8/8 ok**、`verify_digests.py` **ALL_MATCH True**、8 步状态序列与 1.89.18 r554 **完全一致**、审计 10 行（`transport=remote-thread-hmac-sha256`、`probeVersion=2caca19369a7`）、`legacyRun=-2013`；game PID 76032、elapsed 171.2s、hostTestExit=0、wmClose、无残留；隔离数据已清。
- **H 1.89.19 G1 ON 真机验收（r559，sayoko）**：操作入口=GTBox 覆盖层“修改”页按钮（7 个：G1 隐藏“移速 1×”）真实点击 → 宿主 `RgssG1Client`（G1 命名管道 `transport=g1-named-pipe`）→ 探针固定命令 → `state_read` 真实状态读回；`GTBOX_RGSS_G1=1` + `GTBOX_RGSS_INJECT=1`；**8/8 ok**（gold 0→10000；god true/mod1；wall true/mod2；restore 全关/mod0/gold 保留；noenc true/mod1；移速 2× speed2/mod2；移速 4× speed4/mod2；restore 全关/speed1/mod0/gold 保留）；`verify_digests_g1.py` **ALL_MATCH True**（8 条 action seq 11/17/24/30/37/43/50/57 → 后续 state 行摘要 8/8 匹配）；审计 69 行全部 `transport=g1-named-pipe`、`probeVersion=2caca19369a7`、pid 14872（attach/ping/capabilities + 8 action + 55 state + stop_skip/disable_skip `target_exited` + stop；无 key/nonce/mac/payload/状态原文/地图名）；宿主日志 G1 会话 `session 1f52316e38c01d360030d99850fa8680`、`G1InitV2=0`、注入桥加载 89.3s、8 条“悬浮层按钮→G1 命名管道→…；未写脚本”；game PID 14872、elapsed 201.0s、hostTestExit=0、wmClose=true、legacyRun=-2013、无残留；**地图页显示“地图不可用：G1 灰度模式暂不支持实时地图/传送（需切回默认 Stage1 并重启游戏）”（D17）**、无 live-map 生成；关闭时 `INFO RGSS G1 停止跳过/软禁用跳过：目标进程已退出`（不再 WARN）。隔离数据已清。
- **M4-3 G1 灰度矩阵首轮（Round417，最终构建 1.89.19，无产品改动）**：
  - **rux（RGSS300，r563）**：`GTBOX_RGSS_G1=1`+`GTBOX_RGSS_INJECT=1`；标题 ENTER 读取副本自带 Save09 → map97「ラスボス部屋」(12,23)；覆盖层“修改”页 7 按钮（隐藏 1×）真实点击；**8/8 ok**（金币 99,648,835→99,658,835；god/wall/restore/noenc/speed2/4/restore 状态一致）；`verify_digests_g1.py` **ALL_MATCH True**；审计 74 行全 `transport=g1-named-pipe`/`probeVersion=2caca19369a7`/pid 26516（attach/ping/capabilities + 8 action seq 15..62 + 60 state + stop_skip/disable_skip target_exited + stop）；地图页 D17 提示、无 live-map；game PID 26516、加载 78.0s、elapsed 191.2s、hostTestExit=0、无残留。
  - **HeNTeRia（RGSS301，r562）**：按 r537 做法在隔离副本临时放夹具 `Save01.rvdata2`（=随附 Save65，sha `5bd0a5f6…`；测后移除、根恢复 0 存档、原件 sha 未变）；载入后初始金币 42、map59 Casio's Room (11,7)；覆盖层 7 按钮 8 步 → **8/8 ok**（金币 42→10,042；其余同上）；**ALL_MATCH True**；审计 75 行全 `g1-named-pipe`/probe 2caca19369a7/pid 49708（8 action seq 16..62 + 61 state + skip + stop）；D17 提示、无 live-map；PID 49708、加载 78.6s、elapsed 191.4s、hostTestExit=0、无残留。
  - **G1 ON 看门狗 FORCE_DARK（r565，sayoko）**：attach → 连续 5 次近黑 → `watchdog_abort`（transport=g1-named-pipe、session 匹配 attach、result aborted）→ `disable` → `stop`；7 个按钮全部禁用、状态文本“等待 RGSS G1 注入桥就绪（…G1 失败时请重启并取消 G1 使用默认 Stage1）”；`legacyAfterAbort=-2013`；无 live-map；hostTestExit=0、elapsed 189.7s、无残留、ok=true。
  - 首跑 r561（rux）与 r564（watchdog）的失败均为测试脚本问题（r561：面板未开→G1 state 轮询未启动→导航检测不到 inGame；r564：关宿主后等待 90s 不足 runner 计划），已在 r563/r565 修正并通过，现场保留。
- 未做：产品级 -2110/-2111/-2112 真机分支、`unknown`/`busy`/`timeout` 的真实探针注入（由 selftest 71 项 Fake 管道与回退策略表覆盖）、强杀、冷热多轮矩阵；本轮未跑 `publish_release.ps1 -DryRun`、未读令牌/未联网/未上传。

## 边界与状态
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍 1.89.14（不指向本地发布资产）。真实 Release 上传需用户明确授权并重跑 DryRun。
- 1.89.18 及更早已发布/安装记录中除 H 外不变；1.89.15/16/17/18 发布说明与产物未变。
- G1 为首版灰度：仅“修改”页固定命令 + 状态读回；地图页/传送禁用（D17）；不支持任意 Ruby/teleport/MapProbe；G1 失败后的进程内 legacy 回退受探针 `G1ModeUsed` 限制（见 D14 口径），请重启并取消 `GTBOX_RGSS_G1` 使用默认 Stage1。
- 默认 OFF 路径应保持与 1.89.18 一致（H 默认 OFF 回归见验证）。
