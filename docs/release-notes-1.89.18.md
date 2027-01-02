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

## 验证
- 产品 Debug 构建 exit0（0 错误）；Debug 隔离 selftest **1913/1913 PASS**（新增 2 条探针断言：真实 PE32 导出表解析 `exports=9 [GTBoxAgentProcess,GTBoxRgssAuthInit,GTBoxRgssDisable,GTBoxRgssG1Init,GTBoxRgssG1InitV2,GTBoxRgssG1IsStub,GTBoxRgssG1Stop,GTBoxRgssRun,GTBoxRgssRunAuth]`、`size=239616 sha256=2caca19369a71da0… hooksRemoved=True fixedScript=True`；Debug 基线 1912 + 1=1913？——实为 1912 基线含 1 条旧探针断言，现拆为 2 条，故 1913）。
- 发布构建/安装：从 clean HEAD `2f02127ac55827eacc3d83a29231d272bea8e161` 运行 `publish.ps1` **exit0**（189,667ms；sourceTreeClean=true）、`build_setup.ps1` **exit0**（57,047ms）；静默安装到 H **exit0**（34,145ms）→ H app **74,827,967B** / CLI **76,610,985B** = `1.89.18+2f02127ac55827eacc3d83a29231d272bea8e161`。
- **产物**：Setup **100,968,364B** sha256 `dca1f8257862bd2f946362a1b51ce3b65be03593393492440f9dcffc77e7cacf`；zip **112,026,411B** sha256 `05b98e77037d6cc3ef24fa9ac8602c0dca15f17c7607d01675a071b8b8060fcf`；G app **74,827,967B** / CLI **76,610,985B**。E dist 同步后保留 **1.89.14–1.89.18** 五版（移除最旧 1.89.13）。
- **H 隔离 selftest 1912/1912 PASS**（两条探针断言同上；H 1.89.17 基线 1911 + 1）。
- **H 1.89.18 真机默认 OFF 路径 UI 冒烟（r554，sayoko）**：操作入口=GTBox 覆盖层“修改”页 8 按钮（真实点击）→ 宿主 `RgssInjectionClient.Eval`（Stage1 远程线程 HMAC，`transport=remote-thread-hmac-sha256`）→ 真实状态读回；**8/8 按钮 ok**、8 条 action 全 `ok`/`evalRc=0`、`verify_digests.py` **ALL_MATCH True**、8 步状态序列与 r550（1.89.17）**完全一致**（`sequence_equal_to_r550=True`、`actions_equal=True`）；`legacyRun rc=-2013`（HMAC 会话生效后旧入口禁用）；探针模块 `GTBoxRgssProbe32-2CACA19369A7.dll`、审计 `probeVersion=2caca19369a7`（证明新资产已加载）；game PID 73996、注入桥加载 89.6s、elapsed 171.4s、`hostTestExit=0`、`wmClose=true`、无残留；隔离数据/证据已清（sayoko 夹具未改）。
- 未做：本轮未跑 `publish_release.ps1 -DryRun`、未读令牌/未联网/未上传；将来授权正式 Release 时须从最终 HEAD 重建或 worktree 叠加最新说明并重跑 DryRun。
- 边界：本次 sayoko 8 按钮是**默认 OFF（Stage1 legacy）回归**，不是 G1 UI 验收；G1 32/32 为实验入口（Round413 r552 run6，不计入 UI 验收）；G1 开关/接线仍待 M4-2/M4-3。

## 边界与状态
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍为 1.89.14 官方清单（不指向 1.89.18 资产）。真实 Release 上传需用户明确授权。
- 1.89.15/1.89.16/1.89.17 既有发布说明与产物未变。
- G1 真机冒烟（Round413 r552 run6，32/32）为实验入口，不计入 GTBox UI 作弊验收；G1-ON 产品 UI 验收待 M4-2/M4-3。
