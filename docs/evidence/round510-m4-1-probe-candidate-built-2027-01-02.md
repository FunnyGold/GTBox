# Round412 证据：M4-1 G1 探针候选（去测试钩子 + 入校固定 GTBoxCheats 初始化）构建与静态校验（2027-01-02）

- 日期：2027-01-02；轮次：Round412（goal round 411 自动轮）；**实验源码/候选 DLL，未替换产品资产、未接线产品、未改 H**（H 仍 `1.89.17+b81abbec…`）；未启动游戏/未注入。
- 结论：新增 `experimental/RgssEvalProbe/GTBoxRgssProbe32M4.lpr`（2,528 行，sha256 `2098e061becca70c33db79ea99edacbec3f773b6ee6a1a79e1ef95c4d8903852`）：从 M3Real 复制，**移除全部 `GTBOX_G1_TEST_SLOW/FAST_TOGGLE_GOD_TRIGGER` 测试钩子**，并改为在 **G1InitV2 握手成功后由探针内部执行内嵌固定 GTBoxCheats 脚本**（默认全关；幂等保护；不接受调用方 Ruby、不新增命令名/白名单）；FPC 3.2.2 i386 构建成功、两次构建哈希一致：DLL **239,616B** sha256 `d058ab52a92c27eeff309cd26bb60ffcad2262c7f127a33af5f6cc46d0cce153`；PE 导出恰 9 个（旧 5 + G1Init/G1Stop/G1IsStub/G1InitV2）；DLL/源码无 `GTBOX_G1_TEST`。

## 1. 源码改动（experimental/RgssEvalProbe/GTBoxRgssProbe32M4.lpr）
- 去钩子：删除常量 `G1_TEST_SLOW_TRIGGER_ENV`/`G1_TEST_FAST_TRIGGER_ENV`、全局 `G1TestSlow/FastTrigger(Len)`、`G1TestSlowTriggerArmed`/`G1TestFastTriggerArmed` 两个函数、`G1ResetState` 中相应清理；`G1BuildFixedRuby` 的 `toggle_god` 中删除 `sleep 6/sleep 3` 触发分支。固定命令仍仅 6 个（gold_add_10000/toggle_god/toggle_wall/toggle_no_encounter/restore_all/speed_set 2|4）+ state_read。
- 固定 GTBoxCheats 初始化：`function G1CheatScript: AnsiString` 内嵌由产品 `RgssCheats.RubyTemplate`（VX Ace）截取的 GTBoxCheats 模块 + god/noclip/no_encounter/speed 钩子（RubyTemplate 中 `__GOD__` 等替换为 false/false/false/1），外加幂等保护：
  `if defined?(GTBoxCheats) && GTBoxCheats.const_defined?(:VERSION) → 只复位 god/noclip/no_encounter/speed=1`；否则执行完整模块定义（共 61 行、1,530 字符）。
- `G1InitImpl`：握手成功（G1HandshakeOk）后、返回 0 前调用 `EvalOnMainThread(PAnsiChar(G1CheatScript))`：
  - RC=0 → Result=0；
  - RC=-1001 等确定未执行 → `G1_ERR_CHEAT=-2110`（允许按 D14 回退 legacy）；
  - RC=-1003（SendMessageTimeout 5s 内未观察到完成；消息可能稍后执行 → 未知）→ `G1_ERR_CHEAT_TIMEOUT=-2111`（禁止自动回退）；
  - 其它非 0（Ruby 执行返回非 0）→ `G1_ERR_CHEAT_RUBY=-2112`（已执行但失败，禁止自动回退）；
  - 停止失败 → `-2106`；失败路径启动 G1StopEvent、有界等待线程、G1JoinAndRelease 清理。
- 未改：旧 5 导出认证/执行/软禁用路径；G1 G1Init/G1Stop/G1IsStub/G1InitV2 导出名；G1 配置 1092B/G1InitV2 校验逻辑；G1 线程/队列/状态读取；产品 Core/App 代码。

## 2. 构建（审计 r551）
- 环境：FPC 3.2.2 i386；原安装 `E:\LinShi\AI\DSH\软件\CHM页匠\tools\fpc\install` 与其 `ar.exe` 会报 `Can't create archive file` → 按先前做法复制 FPC 到 `r551\fpc`，以 `G:\AI\DeepSeek\locale-own-toolchain\llvm-mingw-20261215-ucrt-x86_64\bin\ar.exe` 覆盖副本 ar；并创建 `-FU r551\units` 目录；命令 `fpc -Mdelphi -Twin32 -O2 -Xs -XX -FU<units> -FE<out> -o<out>\GTBoxRgssProbe32M4-candidate.dll GTBoxRgssProbe32M4.lpr`。
- 基线复现：同环境重建 M3Real → 243,712B sha256 `6ae68158146c62743c87dd441579f91be08138fb4727bd0752816dce34a68ed1`（与 r495 记录一致）。
- 候选：exit0，2,528 行编译（174,752 code / 7,060 data；5 warning/2 note），DLL **239,616B** sha256 `d058ab52a92c27eeff309cd26bb60ffcad2262c7f127a33af5f6cc46d0cce153`；再次构建 `candidate2.dll` 哈希相同（deterministic=True）。

## 3. 静态校验（r551）
- PE 导出 9 个：GTBoxAgentProcess、GTBoxRgssAuthInit、GTBoxRgssDisable、GTBoxRgssG1Init、GTBoxRgssG1InitV2、GTBoxRgssG1IsStub、GTBoxRgssG1Stop、GTBoxRgssRun、GTBoxRgssRunAuth（与 M3Real 相同、旧入口保留）。
- DLL `GTBOX_G1_TEST` 出现 0 次；源码无 `G1_TEST`/`G1Test`（Select-String 仅命中新错误码注释中的 init_cheats 字样与 G1CheatScript/G1_ERR_CHEAT）。
- DLL 含固定脚本标记：`defined?(GTBoxCheats)`×1、`GTBoxCheats`×35、`GTBoxCheats.no_encounter = false`×2、`alias gtbox_real_move_speed real_move_speed`×1；无 `init_cheats` 命令字符串（按内部自动执行实现）。
- 未做：本机无 ruby.exe → 未运行 `ruby -c`（脚本为产品模板片段+幂等保护包装，静态核对；运行时验证待真机/受控 RGSS）。**未把候选 DLL 替换进 `src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll`，未改产品 selftest/版本，未在游戏进程运行候选**。
- 归档：r551 含候选源码副本（`probe-candidate-cheat-script.rb` 提取脚本、`probe-candidate-info.json`、FPC 构建日志、候选 DLL×2、`manifest-sha256.txt` 9 项；FPC 副本/units 不计入 manifest）。

## 4. 边界/下一步
- 候选仅为 M4-1 第一步：下一步（Round413+）：①在隔离 rux（或受控 RGSS）上用实验宿主/受控测试验证候选 G1InitV2 自动 GTBoxCheats 初始化与 6 命令/状态读回（实验入口不计入 GTBox UI 验收）；②嵌入产品资产并更新 `SelfTest.RgssProbeBuild`/导出断言（9 导出、G1IsStub=0、无 GTBOX_G1_TEST）；③M4-2 `RgssInjectionClient`/`NativeHostWindow` 默认 OFF 接线（`GTBOX_RGSS_G1=1`；8 按钮+状态；G1-ON 地图页/传送禁用；D14 细化回退规则：-2110 可回退、-2111/-2112 不可自动回退；D15 Stop→Disable；D16 审计 transport/g1_fallback）；④M4-3 H 灰度矩阵（默认 OFF 回归 + G1 ON rux→sayoko/HeNTeRia）。
- 状态：H `1.89.17+b81abbec0fce10503dbf013f7591ba28d01f5052`；G/E dist 1.89.13–1.89.17；dist 官方清单 1.89.14；未 Release/签名；1.89.15/16/17 既有说明与产物未变；下一推送 Round415。
