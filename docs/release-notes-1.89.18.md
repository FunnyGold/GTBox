# GTBox 1.89.18 发布说明（2027-01-02，本地发布；未 Release/签名）

性质：**M4-1 产品化第一步——探针资产升级为 9 导出（旧 5 导出 + G1 4 导出）并移除测试钩子、G1InitV2 握手后由探针内部执行固定 GTBoxCheats 初始化；G1 开关/UI 接线仍未启用（默认路径仍 Stage1 远程线程 HMAC，行为不变）**。

## 变更（1.89.18）
- **产品探针资产**：`src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll` 由 40,960B（sha 前缀 `0550fe354f4b`，旧 5 导出）替换为 **239,616B** sha256 `2caca19369a71da035be910dd66aa3a494fef7f4ef149449d78ce339cf1022a8`（FPC 3.2.2 i386 构建，两次构建同哈希 deterministic；PE 导出恰 9 个：旧 5 导出 + `GTBoxRgssG1Init`/`GTBoxRgssG1InitV2`/`GTBoxRgssG1Stop`/`GTBoxRgssG1IsStub`）。
- **去除测试钩子**：DLL/源码无 `GTBOX_G1_TEST_SLOW_TRIGGER`/`GTBOX_G1_TEST_FAST_TOGGLE_GOD_TRIGGER`（`GTBoxRgssG1IsStub`=0）。
- **G1InitV2 自动固定 GTBoxCheats 初始化**：G1InitV2 握手成功后由探针内部执行内嵌固定脚本（源自 `RgssCheats.RubyTemplate` 的 VX Ace `GTBoxCheats` 模块 + `Game_Battler#execute_damage` 无敌 / `Game_Player#passable?` 穿墙 / `Game_Player#update_encounter` 不遇敌 / `Game_CharacterBase#real_move_speed` 移速钩子；默认全关，纯 ASCII、根命名空间 `::`、`defined?(::GTBoxCheats)` 幂等保护；不接受调用方 Ruby、不读外部文件）；错误码 `-2110` 固定脚本确定未执行（可回退）/ `-2111` 超时未知（禁自动回退）/ `-2112` 执行失败/已执行（禁自动回退）；根因修复：G1Init 路径在 Eval 前 `@Fn := GetProcAddress(FindRgssModule,'RGSSEval')`（否则 nil 调用异常 -97）。
- **产品源提升**：`experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr` 更新为 M4 产品源（2,549 行 sha256 `9675caa4239b2005cd7ecbbd166f54540479a584a3782ee846dbbeae4feb4fe0`，与 Round413 实验候选 `GTBoxRgssProbe32M4.lpr` 内容一致）；旧 legacy 源保留于 git 历史。
- **产品 selftest**：`TestRgssProbeBuild` 扩展为 2 条断言，新增 PE32 导出表解析，断言 x86、RGSS300/301/302、9 导出（旧 5 + G1 4）、无硬编码路径、DLL 大小/SHA-256 锁定、无 `GTBOX_G1_TEST`、固定 GTBoxCheats 初始化脚本标记；Debug 隔离 selftest **1913/1913 PASS**（1.89.17 为 1912）。
- **未接线/未启用**：`RgssInjectionClient` 仍 Stage1 远程线程 HMAC（`transport=remote-thread-hmac-sha256`）；`GTBOX_RGSS_G1` 开关、G1 会话/命名管道/8 按钮/state_read/回退状态机、`RgssAudit` transport/g1_fallback 尚未实现（M4-2/M4-3）；G1 导出仅随 DLL 提供，默认路径不调用。
- 版本文件升 **1.89.18**（3 csproj + GTBox.iss + publish.ps1 默认版本）。

## 验证（构建后填写）
- PENDING

## 边界与状态
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍为 1.89.14 官方清单（不指向 1.89.18 资产）。真实 Release 上传需用户明确授权。
- 1.89.15/1.89.16/1.89.17 既有发布说明与产物未变。
- G1 真机冒烟（Round413 r552 run6，32/32）为实验入口，不计入 GTBox UI 作弊验收；G1-ON 产品 UI 验收待 M4-2/M4-3。
