# Round341 T2 Stage2 M3.4：真实 rux 隔离注入联测（实验宿主 + Real 探针，非 GTBox UI 验收）

- 日期：2027-01-01
- 轮次：文档 Round341（对应 goal round 340 自动轮；审计 r446）
- 性质：**T2 Stage2 M3.4 真实游戏隔离验证（注入主线/协议预研）**；使用**独立实验宿主**（`experimental/RgssG1M3/RealGameHarness.cs`）注入实验 Real 探针到隔离 rux 副本，验证真实 RGSS300 的 `RGSSEval`、真实状态文件、命名管道固定命令与干净关闭。
- **操作入口 = 实验宿主 `RealGameHarness`（不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收）**；本轮未改产品代码/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**；未启动「魔女的侵袭」，未写游戏脚本/未改 `Scripts.rvdata2`/`Game.ini`。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r446-t2-stage2-m3-real-game`（manifest **34** 文件，全部校验一致）
- 证据文本：[verification.json](<file:///G:/AI/DeepSeek/gtbox-audit-20261224/r446-t2-stage2-m3-real-game/verification.json>)

## 1. 产物与改动

### 1.1 实验注入宿主（新增，不进入产品）

- 新增 `experimental/RgssG1M3/RealGameHarness.cs`（41,628B SHA-256 `1ffff3658e199b5e90cdf0ec432b3e5b66d11f55fa745e8aec46bf921ce5596e`）；`Program.cs` 新增 `real-game <realDll> <gameRoot> <outDir>` 模式。
- 实现独立 WOW64 远程注入（OpenProcess + SysWOW64 `kernel32.dll!LoadLibraryW` RVA + CreateRemoteThread；不引用/修改产品 `RgssInjectionClient`）、PE 导出 RVA 解析、远程 `G1InitV2`、Host-Outbound `BridgeOutboundPipeServer`/`RgssG1CommandChannel` 复用、`UP+ENTER` 进入新游戏、隔离环境启动、干净关闭。
- 隔离环境：`APPDATA`、`LOCALAPPDATA`、`TEMP`、`TMP`、`USERPROFILE` 全部指向本轮 `runN/isolated-home`；设置 `GTBOX_RGSS_INJECT=0`；工作目录为隔离 rux 副本；只记录/保护真实 `%APPDATA%\Godot`。
- 运行时 `GTBoxCheats` 模块：为验证真实切换/状态读回，宿主把 Real DLL 复制为 `runN/GTBoxRgssProbe32M3RealBootstrap.dll` 作为**第二个实验探针副本**，用旧认证入口 `GTBoxRgssAuthInit` + `GTBoxRgssRunAuth` 注入 `RgssCheats.BuildRubyScript(new CheatOptions(), null)`（`::` 根命名空间变换 + 追加空 `GTBoxCheats::MapProbe.tick`；脚本 **10,291B** SHA-256 `a018fb53750c2ab109a84f2b158c9c644568d7b2b469d0cc1e2c19cf80074043`）。**仅内存注入，不写 `Scripts.gtbox.rvdata2`/`Game.ini`**；该 bootstrap 是实验宿主的准备步骤，不属于 G1 线上协议，也不是 GTBox UI/F8 验收。

### 1.2 Real 探针修复（实验变体）

`experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` → 源码 **65,015B** SHA-256 `bfd72f12a8f66178b4ef6194d26a4f04f6484e0927176ef350d3538b1709dac8`；最终 DLL **238,080B** SHA-256 `eaf74c0e5a807285666ea7fe41e7e718712b2311f0fe469734a21e35a2e37582`；9 导出（旧5 + G1Init/G1Stop/IsStub=0/G1InitV2）不变。主探针/产品资产仍 **40,960B** SHA-256 `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909` 未改。

本轮 Real 变体的三个真实问题修复：

1. **状态 Ruby 引号语法错误**（首轮真实运行 `state_read` 返回 `internal`）：`G1BuildStateRuby` 的 `_json`/`_err` 原先生成未转义双引号的 Ruby 双引号字符串（如 `"{` 提前结束字符串），真实 `RGSSEval` 解析失败；假 RGSS 按文本匹配 `gtbox.rgss.state.v1` 直接写 JSON，**掩盖了该错误**。改为 Ruby `%Q<...>` 字面量（内含 `#{}` 插值，JSON 无 `>` 冲突）后，真实 state_read 正常写入 15 字段 JSON。
2. **G1Stop 跨线程释放全局 AnsiString 导致 `0xC0000005`**：调试 stoplog 显示 G1 线程已正常退出，崩溃落在 `G1ResetState` 的 `G1SidHex` 释放（随后 `Disable` 的 `G1SidHex := ''` 同样崩溃）。最终把 `G1ResetState`/`GTBoxRgssDisable`/`G1InitV2` 失败路径对 `G1SidHex`/`G1StatePath` 的清理改为 `FillChar(S, SizeOf(S), 0)`（放弃指针、不做 `Decr_Ref`），避免跨远程线程释放；实验变体存在**每次成功 init 约几十字节的有界泄漏**，生产化前必须改为固定字符缓冲或由 FPC 线程统一释放。另把 `IsMultiThread := True` 提前到库 `begin`（良好实践，但非该崩溃根因）。
3. **直启 rux 的 `WM_CLOSE` 只销毁窗口、不退出进程**：宿主截图/OCR 确认窗口为正常游戏画面（非错误框），手动 `WM_CLOSE` 后进程仍存活（窗口句柄失效）；随后向进程线程发送 `WM_QUIT`，进程以退出码 **0** 正常退出。宿主关闭顺序固定为 `WM_CLOSE → 若仍存活则 PostThreadMessage(WM_QUIT) → 仅最后才强杀`；不把仅销毁窗口当作干净退出。

## 2. 真实 rux 隔离验证（3 轮独立进程/会话）

- 游戏：`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\games\rux\Game.exe`（隔离副本，Game.ini 指向 `System\RGSS300.dll`，`Data\Scripts.rvdata2` 未改；Game.exe SHA 见 verification.json；副本最新文件写入仍 **2026-12-21 13:23:47**，无 `Scripts.gtbox.rvdata2`）。
- 每轮独立新 PID、新 token/管道、新隔离 home；注入后真实 `G1InitV2=0`、ping/caps 通过；`UP+ENTER` 从标题进入新游戏地图 **21「開始用真っ暗」**（player 0,7）。
- 3 轮关键读回完全一致：

| 阶段 | inGame/mapId | gold | god/wall/noEnc | speed | modified | cheatModule |
|---|---|---|---|---|---|---|
| 标题（启动前） | false / 0 | 0 | false/false/false | 1 | 0 | false |
| 地图初始 | true / 21 `開始用真っ暗` | 0 | false/false/false | 1 | 0 | false |
| 运行时 `GTBoxCheats` 注入后 | true / 21 | 0 | false/false/false | 1 | 0 | **true** |
| gold_add_10000 | true / 21 | **10000** | false/false/false | 1 | 0 | true |
| toggle_god | true / 21 | 10000 | **true**/false/false | 1 | 1 | true |
| toggle_wall | true / 21 | 10000 | true/**true**/false | 1 | 2 | true |
| speed_set 2 | true / 21 | 10000 | true/true/false | **2** | 3 | true |
| toggle_no_encounter | true / 21 | 10000 | true/true/**true** | 2 | 4 | true |
| speed_set 4 | true / 21 | 10000 | true/true/true | **4** | 4 | true |
| restore_all | true / 21 | **10000（保留）** | false/false/false | 1 | **0** | true |

- 每轮命令与状态位于 `runN/real-run-report.json`；`g1_sequence` 终值 **20**（ping/caps + 7×command + 8×state_read 等，全部请求/响应用 `TryVerifyForRequest` 绑定校验通过）；标题状态摘要 `859e4a20837d…`、地图初始/恢复后摘要 `899c8f27c448…`。
- 运行时模块注入后 `stateDigest` 仍为 `899c8f27c448…`（gold/flags/speed/map 均未变，仅 `cheatModule` 从 false→true），证明切换读回来自真实状态文件且 `GTBoxCheats` 注入本身未改变数值。
- 停止/清理：G1Stop rc **0**、主探针 Disable rc **0**、bootstrap Disable rc **0**；3 轮关闭方式均为 `wm_close+wm_quit(4)`，进程退出码 **0**、无强杀、无残留进程。
- 进程/会话：run1 PID 53116 / session `42aa3005ec5beb399da2090a6af59fcd`；run2 PID 49624 / `2040debac3a76ec263d518f23b167ab0`；run3 PID 50728 / `5a2e035d93e7879592d43ba45d1dce2f`（创建时间见 verification.json）。

## 3. 验证结果

- 真实 rux `real-game`：**3 轮均 27 PASS / 0 FAIL**、exit 0（外部耗时 12,525 / 12,144 / 12,082 ms）。
- 假 RGSS 路径回归（r444 `RGSS301.dll` + `g1_m3_real_host.exe` + 最终 Real DLL）：**3 轮均 9 PASS / 0 FAIL**、exit 0（2,216 / 2,191 / 2,224 ms）。
- C# 实验项目默认回归：**3 轮均 77 PASS / 0 FAIL**、exit 0（2,850 / 2,953 / 2,844 ms）。
- r443 stub 回归：**1 轮 23 PASS / 0 FAIL**、exit 0（2,088 ms）。
- 审计 `r446`：`src/`（Real 探针、C# 实验项目源码、假 RGSS/宿主夹具源码共 13 文件）、Real DLL、3 轮 run 目录（报告、隔离 home、状态文件、bootstrap 副本）、回归输出、`verification.json`、`manifest-sha256.txt`（34 文件）。`verification.json` 记录 `all_run_sets_ok=true`。

## 4. 边界/未完成

- **不是 GTBox UI 作弊验收**：本轮操作入口是实验宿主，未点击 GTBox 悬浮层按钮/UIA；不计入 T2 作弊 UI 验收，也不替代 Round329 的 GTBox UI 证据。
- bootstrap `GTBoxCheats` 使用第二个实验 Real 副本的旧认证入口（不经过 G1 线协议），`BuildRubyScript(g=null)` 不装 `RgssFontFix`/真实 `MapProbe`（只补空 `MapProbe.tick`）；未验证 F8 面板、实时地图、字体 fallback。
- 只读回 `GTBoxCheats` 标志/speed 状态，未独立验证无敌/穿墙/不遇敌/移速的游戏效果（本轮是 M3.4 协议/真实路径验证，效果由既有 T2 GTBox UI 证据承担）。
- 真实路径未实现/未验证：`WM_APP+78` 单槽队列、`PostMessage` 取消、等待 UI 1000ms/执行 5000ms、`busy|unknown` 长 Eval 语义、Unicode/UTF-16 状态路径、G1 停止失败 `-2106` 注入、并发/重入/同进程重连、1024 nonce 满额/TTL 边界压力、看门狗/强杀/冷热多轮；G1 单会话结束即关闭进程。
- 真实 rux 测试中 `WM_CLOSE` 自身不结束进程，`WM_QUIT` 由宿主补发；该行为已记录，产品化前需决定由宿主还是探针发起正常退出。
- G1Stop 字符串清理改为“放弃指针”属于实验让步，**生产化前必须替换为固定字符缓冲/线程安全释放**；当前每次成功 G1 init 约泄漏几十字节。
- 产品 `RgssInjectionClient`/`RgssAudit`/`GTBox.Core` 未改；`TryVerifyForRequest`/审计/密钥副本清零提升到 Core、M4 默认 OFF 灰度均未做；未推送/未 Release/未签名（非每 10 轮节点，下一节点 Round345）。

## 5. 下一步

1. 把 Real 探针的 `G1SidHex`/`G1StatePath` 改为固定字符缓冲（或完整线程安全生命周期），消除实验泄漏；补同进程 G1Stop→重新 G1InitV2 会话验证。
2. 实现 `WM_APP+78` 单槽队列/等待 UI 1000ms/执行 5000ms/`PostMessage` 取消/busy|unknown，并把 G1Stop 失败 `-2106` 注入、并发、坏帧/EOF/第二连接纳入联测。
3. 状态路径支持 Unicode/UTF-16；检查真实游戏注入、切图/看门狗/强杀/冷热；把实验宿主记录纳入 M4 前的真实路径证据（仍与 GTBox UI 验收分开）。
4. 再评估把 `TryVerifyForRequest`/审计/密钥副本清零提升到 `GTBox.Core`，以及 M4 产品开关默认 OFF 灰度；在产品化前保持探针/实模式与 stub 标识、禁止 stub 冒充真实按钮结果。
5. 每 10 轮推送节奏不变：本轮非推送节点（下一 Round345）；保持 G/E clean、ff 同步、H 1.89.14、E dist 1.89.10–1.89.14、真实 APPDATA 未写。
