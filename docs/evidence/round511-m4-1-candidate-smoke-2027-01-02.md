# Round413 证据：M4-1 候选探针受控真机冒烟通过（32/32；隔离 rux、无 legacy bootstrap；实验入口，不计 GTBox UI 验收）（2027-01-02）

- 日期：2027-01-02；轮次：Round413（goal round 412 自动轮）；**实验源码/候选 DLL + 实验冒烟；未替换产品资产、未接线产品、未改 H**（H 仍 `1.89.17+b81abbec…`）；未 Release/签名。
- 结论：候选探针 `GTBoxRgssProbe32M4`（最终：DLL 239,616B sha `2caca193…`；源码 2,549 行 sha `9675caa4…`）在**隔离 rux（新建引擎副本，APPDATA/TEMP/USERPROFILE 重定向，GTBOX_RGSS_INJECT=0）**上通过受控冒烟：仅注入候选探针（**无 legacy bootstrap**）→ G1InitV2 返回 0（内部自动固定 GTBoxCheats 初始化）→ 标题 state_read `cheatModule=true` 默认全关 → 真实按键进图 → 6 固定命令与状态差异（gold 0→10000；god/wall/noenc modified 1/2/3；speed 2/4 modified 4；restore_all 全关 speed1 modified0 gold 保留）→ G1Stop=0（后续 state_read 抛 IOException “Pipe is broken.”）→ Disable=0 → AuthInit/G1InitV2 均 -2019 → WM_CLOSE 退出码 0；**32/32 PASS、elapsed 10.49s、无残留**。

## 1. 实验冒烟（新增 `experimental/RgssG1M3/ProbeCandidateSmoke.cs`；Program.cs `probe-smoke <dll> <gameRoot> <outDir>`）
- 流程：创建 outDir/isolated-home（APPDATA/LOCALAPPDATA/TEMP/USERPROFILE）→ 以隔离环境启动 `new-engines2/games/rux/Game.exe`（GTBOX_RGSS_INJECT=0）→ 等可见窗口（run2+ 等待 7s 让标题稳定）→ 仅 InjectDll 候选 DLL（无第二份探针/bootstrap）→ 建 `BridgeSessionToken`+`BridgeOutboundPipeServer`+`RgssG1CommandChannel` → 远程 G1InitV2（1092B 配置，statePath 在隔离 Temp）→ ping/capabilities → 标题 state_read → UP+ENTER 新游戏（若未进图每轮补 ENTER）→ 6 命令+state_read → G1Stop → state_read 应失败 → Disable → AuthInit/G1InitV2 应 -2019 → WM_CLOSE，失败则 kill；报告写 `probe-candidate-smoke-report.json`。
- 说明：实验入口（`operatorEntry=experimental ProbeCandidateSmoke`），**不计入 GTBox UI 作弊验收**；未写脚本/未改游戏文件；rux 根目录文件最新写入仍 2026-12-21 13:23（Save09 32,003B 未变）。

## 2. 失败诊断链（r552 run1–run5 + diag；保留为证据）
- **run1**：G1InitV2=**-2111**（窗口刚出现即注入，rux 主线程忙；固定脚本 Eval 5s 超时 → 按设计未知/禁回退）。修正冒烟：窗口后等 7s（产品路径本有首帧等待+30s 稳定）。
- **run2**（7s 等待）：**-2112**。怀疑 FPC 源字符串中的中文注释被转码 → 内嵌脚本改纯 ASCII（candidate3，run3 仍 -2112）。
- **run4**（candidate4）：对 class/module 加根命名空间（`module ::GTBoxCheats`、`class ::Game_*`，适配 RGSSEval 当前 Scene 词法作用域）→ 仍 -2112。
- **诊断（SMOKE_DIAG=1）**：用候选探针旧未认证 `GTBoxRgssRun`（AuthInit 前允许）执行 diag Ruby——module ::GTBoxCheats、Game_Battler#execute_damage、Game_Player#passable?/update_encounter、Game_CharacterBase#real_move_speed 的 alias 全部 OK；把候选内嵌脚本原文包 begin/rescue 执行无异常（diagRc=0、err.txt 未生成）；class 定义结尾脚本 diagRc=0 → RGSSEval 成功返回 0。
- **原始 RC 诊断**：用 M4Diag.lpr 把 G1Init 的 RC 直接回传 → **-97**（`SubclassProc` 捕获到原生异常）。根因：**G1Init 路径调用 `EvalOnMainThread` 前未初始化全局 `@Fn`（RGSSEval 函数指针）**；legacy Run 与 G1 state_read 都会先 `@Fn := GetProcAddress(HMod,'RGSSEval')`，而自动初始化是 G1Init 路径的首个调用 → `Fn=nil` 调用触发访问异常 → -97 → 映射为 -2112。（candidate5 的本地 `CheatScript` 变量修正非根因，保留为稳妥写法。）
- **修复（candidate6）**：G1InitImpl 在 Eval 前 `HMod := FindRgssModule; if (HMod=0) or (GetProcAddress(HMod,'RGSSEval')=nil) then` 停止线程并返回 **G1_ERR_CHEAT=-2110**（确定未执行、可回退）；否则 `@Fn := GetProcAddress(HMod,'RGSSEval')` 后执行固定脚本。

## 3. 最终候选与 run6 结果
- 源码：`experimental/RgssEvalProbe/GTBoxRgssProbe32M4.lpr` **2,549 行** sha256 `9675caa4239b2005cd7ecbbd166f54540479a584a3782ee846dbbeae4feb4fe0`；改动：去 `GTBOX_G1_TEST_*` 钩子/函数/env/sleep 分支；内嵌固定 GTBoxCheats 脚本（VX Ace 模块+god/noclip/no_encounter/speed 钩子，默认全关，纯 ASCII、根命名空间 `::`、`defined?(::GTBoxCheats)` 幂等保护）；G1InitV2 握手成功后设置 `@Fn` 并执行固定脚本；错误码 -2110（确定未执行）/ -2111（超时未知）/ -2112（执行失败/已执行；禁自动回退）。
- DLL：**239,616B** sha256 `2caca19369a71da035be910dd66aa3a494fef7f4ef149449d78ce339cf1022a8`；再次构建 `candidate6b.dll` 哈希相同（**deterministic=True**）；PE 导出 **9** 个（GTBoxAgentProcess/GTBoxRgssAuthInit/GTBoxRgssDisable/GTBoxRgssG1Init/GTBoxRgssG1InitV2/GTBoxRgssG1IsStub/GTBoxRgssG1Stop/GTBoxRgssRun/GTBoxRgssRunAuth）；DLL 无 `GTBOX_G1_TEST`；含 `defined?(::GTBoxCheats)`(5)、`module ::GTBoxCheats`(1)、`class ::Game_Battler`(1)。
- **run6（ALL_SMOKE_PASSED 32/32，pid 68028，elapsed 10.49s）**：`g1InitRc=0`、`g1StopRc=0`、`disableRc=0`、`authAfterDisableRc=-2019`、`g1InitAfterDisableRc=-2019`、`gameExitCode=0`、`gameExited=true`、`bootstrapUsed=false`、`sequence=18`、`afterStopError="IOException: Pipe is broken."`。
  - 标题 state：inGame=false、**cheatModule=true**、gold 0、god/wall/noenc=false、speed1、modified0（证明自动固定 GTBoxCheats 初始化在无 bootstrap 下生效）。
  - 进图 state（mapId **21**「開始用真っ暗」，player (0,7)，inGame=true，cheatModule=true，默认全关/modified0）。
  - 命令与状态：gold_add_10000 → gold 10000（modified 0）；toggle_god → god=true modified1；toggle_wall → modified2；toggle_no_encounter → modified3；speed_set 2 → speed=2 modified4；speed_set 4 → speed=4 modified4；restore_all → 全关 speed1 modified0 gold 保持 10000。每步响应 ok/code=ok，state_read 与预期一致。
  - G1Stop 后 state_read 抛 IOException（管道断开、channel 不可用）；随后 Disable=0；AuthInit 与 G1InitV2 均 -2019。
- 环境：无残留进程；真实 `%APPDATA%\Godot` 未写；隔离 home 在 `r552/run6/isolated-home`；rux 根文件未变。

## 4. 边界/下一步
- 实验入口/夹具冒烟（非 GTBox UI），**不计入 T2 作弊 UI 验收**；仅验证到“新游戏起始地图”的 6 命令与状态差异（未验证 god/noclip/noenc/speed 的实际玩法效果，只验证钩子定义与标志/状态；未做战斗/事件/多地图/并发/超时/unknown/看门狗/G1-ON 地图页提示）。
- 候选仍未替换产品资产（`src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll` 仍 40,960B `0550fe354f4b`）、未改产品代码/selftest/版本、未改 H（`1.89.17+b81abbec…`）；未 Release/签名。
- 下一步（Round414+）：嵌入产品资产（9 导出、G1IsStub=0、无 GTBOX_G1_TEST）+ 更新 `SelfTest.RgssProbeBuild`/新增导出断言 → M4-2 `RgssInjectionClient`/`NativeHostWindow` 默认 OFF 接线（D13 `GTBOX_RGSS_G1=1`；8 按钮+state_read；G1-ON 地图页/传送禁用 D17；D14：仅 -2110/未建立可回退，-2111/-2112 禁自动回退；D15 Stop→Disable；D16 审计 transport/g1_fallback）→ M4-3 H 灰度（默认 OFF 回归 + G1 ON rux→sayoko/HeNTeRia）。
- 归档：r551（候选源码副本/各候选 DLL/构建日志/probe-candidate-info.json/manifest 19）；r552（smoke 脚本副本/run1–run6 输出与报告/diag/M4Diag.lpr/manifest 29；isolated-home/out 不计入 manifest）。
