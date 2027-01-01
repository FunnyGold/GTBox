# Round411 证据：M4 产品灰度实施设计（只读）——探针候选评估、init_cheats/地图缺口与 D8/D12–D17 决策（2027-01-02）

- 日期：2027-01-02；轮次：Round411（goal round 410 自动轮）；**只读设计轮**：未改产品代码/探针资产/H（H 仍 `1.89.17+b81abbec…`），未启动游戏、未注入。
- 产出：`docs/计划-T2-Stage2-M4-产品灰度实施设计-2027-01-02.md`（M4-1/M4-2/M4-3 步骤、D8/D12–D17 决策、风险/回退/测试矩阵）。
- 关键核查：
  - `GTBoxRgssProbe32M3Real.lpr` 2,495 行、9 导出（旧 5 + G1Init/G1Stop/G1IsStub/G1InitV2）；FPC 3.2.2 i386 `-Mdelphi -Twin32 -O2 -Xs -XX`；r441 实验 DLL 238,080B sha eaf74c0e…e37582（非本轮重建）。
  - G1InitV2 配置 1092B（magic 0x31475447/Version=2/Flags=0；PipeName UTF-16@8 len@520；Sid@524；Key@540；StatePath UTF-16@572 len@1084）；错误码 -2100..-2107/-2019/-2020。
  - 固定命令仅 6 个（gold_add_10000/toggle_god/toggle_wall/toggle_no_encounter/restore_all/speed_set 2|4）+ state_read；**无任意 Ruby/teleport/地图网格/定义 GTBoxCheats 的命令**。
  - **M4 前置缺口**：8 按钮固定脚本依赖 `::GTBoxCheats`，而该模块当前由旧 Eval 注入的 `RgssCheats.BuildRubyScript` 定义；G1Active 与旧 Auth 互斥（G1Init 在 AuthReady 时 -2102；Disable 后 AuthDisabled 再 G1Init -2019）→ 需探针新增固定 `init_cheats`（或 G1Init 内建固定脚本），不接受调用方 Ruby。
  - **地图页缺口**：live-map/MapProbe/传送依赖宿主 Eval 脚本；G1 首版无固定命令 → G1 ON 时地图页/传送/实时网格不可用（D17 诚实禁用，不偷偷 Eval/不脚本回退）；M4-1 灰度范围=修改页 8 按钮 + 状态读回。
  - **探针测试钩子**：M3Real `G1BuildFixedRuby` 在 toggle_god 中读取 `GTBOX_G1_TEST_SLOW/FAST_TOGGLE_GOD_TRIGGER` 并插入 sleep 6/sleep 3；产品资产必须移除。
  - 决策：D8 不扩白名单（UI 只发 2|4；restore_all→1；1×/3× 不在 G1 灰度）；D12 保留 9 导出/G1InitV2/G1IsStub=0/去钩子重建；D13 `GTBOX_RGSS_G1=1` 默认 OFF；D14 仅未建立或清理成功后新 key 回退、unknown/Faulted 不双发；D15 Stop→Disable→清 key 软禁用不 FreeLibrary；D16 RgssAudit transport/IRgssG1AuditSink（g1-named-pipe，审计不含 key/nonce/mac/payload/状态原文/地图名）；D17 G1-ON UI 范围。
  - 下一步最小切片：M4-1 探针候选（去钩子 + init_cheats）构建与 selftest；随后 M4-2 `RgssInjectionClient`/`NativeHostWindow` 默认 OFF 接线；M4-3 H G1 ON/OFF 灰度矩阵。
- 状态：H `1.89.17+b81abbec…`；G/E dist 1.89.13–1.89.17；dist 官方清单 1.89.14；未 Release/签名；1.89.15（r542 候选）/1.89.16/1.89.17 既有发布说明与产物未变；下一推送节点 Round415。
