# Round415 T2 推送节点记录（2027-01-02）：从 E 镜像推送 GitHub main（11 个提交：1.89.16/1.89.17/1.89.18、M4 Core 1/2、M4-1 探针候选/产品化/发布/真机回归）

- 日期：2027-01-02；轮次：文档 Round415（goal round 414 自动轮；推送节点，Round405 后第 10 轮）。
- 范围：仅本地 Git 推送；**未创建 Release/tag、未签名、未上传资产**。`dist/gtbox-update.json` 官方清单仍 **1.89.14**（不指向 1.89.16–1.89.18 本地发布资产；Release 上传需用户明确授权）。

## 1. 推送核对与结果
- 推送前：G/E HEAD `673696f61017c9dd0b613433dd7a2e8e1f3c36b2` clean；E `origin/main..main`=**11**；远端 main `041beabfb710d0fd906236dd9b3f3f57b97a6367`（Round405 推送）；无分叉。
- 从 E 镜像执行 `git push origin main`：**成功 `041beabf..673696f6  main -> main`**（`push_exit=0`，9,280ms；日志 r555\push.out.txt）。
- 推送后远端 main：**`673696f61017c9dd0b613433dd7a2e8e1f3c36b2`**；E `origin/main`=E HEAD；`ahead_after=0`；E/G clean。
- 本推送记录提交在推送后创建：本地再领先 1 个提交，按节奏留待下一节点 **Round425**。

## 2. 推送的 11 个提交（041beabf..673696f6）
| 提交 | 摘要 |
|---|---|
| `d09cbe26` | Round405 推送节点记录（上一节点） |
| `f117c139` | T2 HeNTeRia 夹具读档真机传送（r540/r541，map221→map59 Casio's Room，r541 传送成功 (12,7)→(10,5)、审计 digest 9a3f1705…、exit0）；1.89.15 notes 边界更新 + r542 DryRun |
| `8af41ef6` | M4/Core Phase 1：G1 宿主组件迁入 `GTBox.Core.Injection`（`BridgeOutboundPipeServer`/`RgssG1CommandChannel`/`RgssG1Models`/`RgssG1Audit`）；产品 selftest 27 项 G1 Core 模型校验；Debug 1841/1841；版本 1.89.16 |
| `5baf0341` | 1.89.16 本地发布（构建提交 8af41ef6）：Setup 100,849,708B `2f589ff6…`、zip 111,883,030B `60f6d1c1…`；H 1.89.16 安装 + H selftest 1840/1840；r545 sayoko 8 按钮 8/8 ALL_MATCH True |
| `b81abbec` | M4/Core Phase 2：G1 真实命名管道/Fake 探针/状态机测试移植进产品 selftest（71 项运行时校验；Debug 1912/1912）；版本 1.89.17；默认路径不变 |
| `61e4b787` | 1.89.17 本地发布（构建提交 b81abbec）：Setup 100,872,368B `6da6c0de…`、zip 111,905,378B `16bdb84f…`；H 1.89.17 安装 + H selftest 1911/1911；r550 sayoko 8 按钮 8/8 序列=r545/r538 |
| `f76e5fa4` | Round411：M4 产品灰度实施设计（只读）——探针评估/关键缺口/D8、D12–D17 决策/M4-1..3 步骤 |
| `bb105497` | Round412：M4-1 G1 探针候选（M4 源 2528 行、去 `GTBOX_G1_TEST` 钩子 + G1InitV2 后自动固定 GTBoxCheats 初始化；错误码 -2110/-2111/-2112；实验；未嵌入） |
| `6bedc585` | Round413：M4-1 候选探针受控真机冒烟 run6 32/32（隔离 rux、无 legacy bootstrap；G1InitV2=0、标题 cheatModule=true、进图 map21、6 命令/状态差异、G1Stop/Disable=-2019、exit0；修复 @Fn 初始化(-97→-2112)、ASCII 脚本、根命名空间 `::`）；最终候选源码 2,549 行 `9675caa4…`、DLL 239,616B `2caca193…` deterministic/9 导出 |
| `2f02127a` | Round414（构建提交）：M4-1 产品化——探针资产 40,960B→**239,616B** `2caca193…`（9 导出=旧 5+G1 4；无 GTBOX_G1_TEST）；产品源 `GTBoxRgssProbe32.lpr` 提升；`SelfTest.RgssProbe` 真实 PE32 导出表/哈希/钩子/固定脚本断言（Debug 1913/1913）；版本 1.89.18 |
| `673696f6` | Round414：1.89.18 本地发布（Setup **100,968,364B** `dca1f825…`、zip **112,026,411B** `05b98e77…`；H `1.89.18+2f02127a…` + H selftest 1912/1912）+ H 默认 OFF 真机回归 r554 sayoko 8/8 ALL_MATCH True 序列=r550 probeVersion `2caca19369a7` legacyRun -2013；E dist 1.89.14–1.89.18；证据/文档 |

## 3. 已推送版本与验证口径（截至 Round415）
- **H 当前 `1.89.18+2f02127ac55827eacc3d83a29231d272bea8e161`**（app 74,827,967B / CLI 76,610,985B）；E dist 保留 **1.89.14–1.89.18**；G/E `dist/gtbox-update.json` 仍 1.89.14；1.89.15/16/17 既有发布说明与产物未变；真实 `%APPDATA%\Godot` 未写；无残留进程。
- 1.89.18 产品探针资产 239,616B `2caca193…`（9 导出、无测试钩子、G1InitV2 内部固定 GTBoxCheats 初始化）；Debug selftest 1913/1913、H selftest 1912/1912。
- 默认 OFF（Stage1 远程线程 HMAC）真机回归：r554 sayoko 8 按钮 8/8、`verify_digests.py` ALL_MATCH True、8 步状态序列与 r550 完全一致、审计 10 行（attach+8 action ok/evalRc=0+disable_skip，`transport=remote-thread-hmac-sha256`、`probeVersion=2caca19369a7`）、`legacyRun=-2013`、game PID 73996、elapsed 171.4s、hostTestExit=0、wmClose、无残留；隔离数据/证据已清。
- G1 真机冒烟 r552 run6 32/32（隔离 rux、无 bootstrap、G1InitV2 自动固定初始化→map21→6 命令/状态差异→G1Stop/Disable -2019→exit0）为**实验入口**，不计入 GTBox UI 作弊验收。
- 作弊 UI 验收（用户重定口径）最新仍为 1.88.73–1.88.74 sayoko 覆盖层 8 按钮；本次 r554 是同一 UI 入口/桥路径在 1.89.18 新探针资产上的**默认 OFF 回归**（layout/状态序列一致）。

## 4. 未完成/边界
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍 1.89.14（不指向 1.89.16–1.89.18 资产）。真实 Release 上传需用户明确授权；授权轮须从最终 HEAD 重建或 worktree 叠加定稿 notes 并重跑 `publish_release.ps1 -DryRun`（本轮未跑 DryRun、未读令牌/未联网/未上传）。
- **M4-2 未做**：`GTBOX_RGSS_G1=1` 默认 OFF 开关、`RgssInjectionClient`/`NativeHostWindow` G1 接线（token/outbound pipe/channel、G1InitV2 远程配置、8 按钮映射+state_read、D14 回退（仅 -2110/未建立可回退；-2111/-2112/Faulted/Unknown 禁自动回退/不双发）、D15 Stop→Disable、D16 审计 transport/g1_fallback、D17 G1-ON 地图页/传送禁用、看门狗/Dispose）。**M4-3 未做**：H G1 ON/OFF 灰度矩阵（G1 ON rux→sayoko/HeNTeRia；故障/超时/unknown/看门狗/强杀/冷热）。
- 下一节点 **Round425**（再推 10 轮）；当前记录提交后 `origin/main..HEAD`=1。
