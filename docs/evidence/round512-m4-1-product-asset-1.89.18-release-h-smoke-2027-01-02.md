# Round414 证据：M4-1 产品化——探针资产升级（9 导出/G1 自动初始化）+ 1.89.18 本地发布 + H 默认 OFF 真机回归 8/8（2027-01-02）

- 日期：2027-01-02；轮次：Round414（goal round 413 自动轮）；**本地发布 1.89.18 并安装 H；未 Release/tag/签名**；G1 开关/接线仍未启用（默认路径 Stage1 远程线程 HMAC 不变）。
- 结论：产品探针资产替换为 Round413 最终候选（239,616B sha `2caca193…`，9 导出、无测试钩子、G1InitV2 内部固定 GTBoxCheats 初始化）；selftest 增加真实 PE 导出表/哈希/钩子/固定脚本断言（Debug **1913/1913**、H **1912/1912**）；从 clean HEAD `2f02127a…` 完成 publish/Setup/安装 H；H 默认 OFF 路径 sayoko 覆盖层 8 按钮 **8/8 ok**、digest **ALL_MATCH True**、状态序列与 1.89.17 r550 **完全一致**、审计 `probeVersion=2caca19369a7`、`transport=remote-thread-hmac-sha256`、`legacyRun rc=-2013`、无残留。

## 1. 代码/资产改动（构建提交 `2f02127ac55827eacc3d83a29231d272bea8e161`）
- `src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll`：40,960B sha 前缀 `0550fe354f4b` → **239,616B** sha256 `2caca19369a71da035be910dd66aa3a494fef7f4ef149449d78ce339cf1022a8`（字节等同 r551 candidate6 与 r552 run6 冒烟对象）。
- `experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr`：提升为 M4 产品源（2,549 行 sha256 `9675caa4239b2005cd7ecbbd166f54540479a584a3782ee846dbbeae4feb4fe0`，与 `GTBoxRgssProbe32M4.lpr` 相同）；旧 legacy 5 导出源保留在 git 历史；M4 实验候选文件未动（Round413 证据链保留）。
- `src/GTBox.App/SelfTest.RgssProbe.cs`：`TestRgssProbeBuild` 扩展为 2 条 Check，新增 `ReadRgssProbeExports`（PE32 导出目录 RVA→文件偏移解析）：
  1. `RGSS探针：内嵌32位/双库(RGSS300/301/302)/9导出(旧5+G1四导出)/无硬编码路径` — machine=0x14C、size=239616、exports=9、列表含 GTBoxAgentProcess/GTBoxRgssAuthInit/GTBoxRgssDisable/GTBoxRgssG1Init/GTBoxRgssG1InitV2/GTBoxRgssG1IsStub/GTBoxRgssG1Stop/GTBoxRgssRun/GTBoxRgssRunAuth；无 `_archive-20261229`/`rgss_eval.txt`。
  2. `RGSS探针 M4产品资产：去GTBOX_G1_TEST钩子+内嵌固定GTBoxCheats初始化(ASCII/根命名空间/幂等)+DLL哈希锁定` — size=239616、sha256 锁定、g1Exports=True、无 `GTBOX_G1_TEST`、含 `module ::GTBoxCheats`/`defined?(::GTBoxCheats)`/`alias gtbox_real_move_speed real_move_speed`。
  - 说明：selftest 为 x64 进程，不能加载 x86 DLL 执行导出；`G1IsStub`=0 等运行时语义由实验 FPC 测试/受控冒烟覆盖（Round413 run6 证明 G1InitV2 走真实路径）。
- 版本 5 文件升 1.89.18：3 csproj（Version/FileVersion）、`dist/setup_pkg/GTBox.iss` AppVersion、`publish.ps1` 默认版本；`docs/release-notes-1.89.18.md` 新建。
- 默认路径未改：`RgssInjectionClient` 仍 Stage1 远程线程 HMAC；无 `GTBOX_RGSS_G1` 开关、无 G1 会话/命名管道/8 按钮映射/state_read/回退状态机/`g1-named-pipe` 审计（M4-2/M4-3）。

## 2. 构建与验证（审计 r553）
- 产品 Debug 构建：exit0（55,735ms；0 错误/91 警告）。
- Debug 隔离 selftest（GTBOX_DATA_DIR=r553\selftest-debug-data2）：exit=0 → **1913/1913 PASS**；探针两行如上（r553\selftest-debug.utf8.log）。
- **publish.ps1**（clean HEAD `2f02127a…`，sourceTreeClean=true）：exit0（189,667ms）→ dist\GTBox-1.89.18-win-x64：GTBox.exe **74,827,967B**、gtbox-cli.exe **76,610,985B**，ProductVersion `1.89.18+2f02127ac55827eacc3d83a29231d272bea8e161`。
- **build_setup.ps1**：exit0（57,047ms；核对 clean commit=2f02127a、version=1.89.18）→ Setup **100,968,364B** sha256 `dca1f8257862bd2f946362a1b51ce3b65be03593393492440f9dcffc77e7cacf`；zip **112,026,411B** sha256 `05b98e77037d6cc3ef24fa9ac8602c0dca15f17c7607d01675a071b8b8060fcf`。
- **静默安装到 H**：exit0（34,145ms）→ H app 74,827,967B / CLI 76,610,985B = `1.89.18+2f02127ac55827eacc3d83a29231d272bea8e161`。
- **H 隔离 selftest**（GTBOX_DATA_DIR=r553\h-selftest-data）：exit=0 → **1912/1912 PASS**；两条探针断言同 Debug 输出（r553\h-selftest.utf8.log）。
- E dist 同步后保留 **1.89.14–1.89.18** 五版（移除最旧 1.89.13 Setup/zip）；`dist/gtbox-update.json` 仍 **1.89.14**；1.89.15/16/17 既有说明与产物未变。
- 未跑 `publish_release.ps1 -DryRun`；未读令牌/未联网/未上传。

## 3. H 1.89.18 默认 OFF 路径真机 UI 回归（r554，sayoko，操作入口=GTBox 覆盖层“修改”页 8 按钮）
- 脚本：复制 r550 的 `run-host-test.ps1`/`sayoko_embed_overlay_hmac_audit.py`/`uia-dump.ps1`/`verify_digests.py` 到 r554；新 tag `r415-sayoko-18918-btns`（隔离 data/evidence 在 new-engines2 下，结束后已清；夹具 games\sayoko 未改）。
- 流程：runner 指 H 安装版 → GTBox 附加隔离 sayoko → 覆盖层“修改”页 → 8 按钮真实点击 → 每次 UIA 状态读回 → 宿主日志 `悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0`。
- 结果：
  - **8/8 按钮 ok**：03-gold→gold 0→10000（modified0）；04-god→god true/mod1；05-wall→wall true/mod2；06-restore→全关/mod0/gold 保留；07-noenc→noenc true/mod1；08-speed2→speed2/mod2；09-speed4→speed4/mod2；10-restore→全关/speed1/mod0/gold 10000。
  - 状态文本：初始“金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项”；终态“金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项”。
  - `verify_digests.py`：8 action/8 done、digest_match 8/8 → **ALL_MATCH True**；`sequence_equal_to_r550=True`、`actions_equal=True`。
  - 审计 10 行：attach + 8 action 全 ok/evalRc=0 + disable_skip；`transport=remote-thread-hmac-sha256`；`probeVersion=2caca19369a7`（新资产 sha 前 12 位）；探针模块 `GTBoxRgssProbe32-2CACA19369A7.dll`（base 256573440）；`legacyRun={wait:0, rc:-2013}`。
  - 宿主日志：嵌入首帧等待 15,071ms；探针已附加（HMAC-SHA256 会话 972b32dc2fa10d9e）；注入桥已加载（F8 修改器+实时地图）；8 条“悬浮层修改器：…已执行（…RGSSEval=0；未写脚本）”。
  - 进程：game PID **73996**（hostHwnd 0x40123e / gameHwnd 0x8a1120）；`injectionLoaded=true`（loadedAtSec 89.6）、`mapReady=true`、`wmClose=true`、`hostTestExit=0`、elapsed 171.4s、error=null；无残留进程；真实 `%APPDATA%\Godot` 未写。
- 边界：本次为**默认 OFF（Stage1 legacy）回归**，证明新探针资产在 legacy 5 导出路径上行为与 r550/1.89.17 一致；**不是 G1 UI 验收**（G1 尚未接线；G1 实验冒烟 r552 32/32 不计 UI 验收）。

## 4. 未完成/下一步
- M4-2：`RgssInjectionClient`/`NativeHostWindow` 默认 OFF 接线（`GTBOX_RGSS_G1=1` 仅 vxace/WOW64；token/outbound server/channel、G1InitV2 远程配置、8 按钮映射+state_read、D14 回退（仅 -2110/未建立可回退；-2111/-2112/Faulted/Unknown 禁自动回退/不双发）、D15 Stop→Disable、D16 审计 transport/g1_fallback、D17 G1-ON 地图页/传送禁用提示、看门狗/Dispose）。
- M4-3：H G1 ON/OFF 灰度矩阵（默认 OFF 基线：r554/r550/r545/r538；G1 ON：rux→sayoko/HeNTeRia，覆盖层 8 按钮→G1 命名管道→探针主线程 RGSSEval→状态读回+digest+独立审计；故障/超时/unknown/看门狗/强杀/冷热；G1-ON 地图页禁用提示）。
- Round415 为推送节点：推送前核对 G/E clean、ff 同步、远端 main、H 1.89.18、E dist 五版，从 E 推送；不 Release/签名。
- 归档：r553（debug-build.txt、publish.out.txt、build_setup.out.txt、selftest-debug.utf8.log、h-selftest.utf8.log、m4-1-product-asset-info.json；manifest 6）；r554（8 按钮 png/uia、result JSON、bridge-audit、host logs、live-map、脚本、runner-evidence、digest-verification.txt；manifest 63）。
