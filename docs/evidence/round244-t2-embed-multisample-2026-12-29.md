# Round101 证据（注入主线，T2）：嵌入路径多样本/多轮验收 + sayoko 嵌入黑屏对照定位 + fail-closed 跳过探针注入

日期：2026-12-29（Asia/Shanghai）
轮次：Round 101（goal round 102 承接；T2 RGSS 注入稳定化）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r244-t2-embed-multisample`
版本：1.88.68（本地；非推送节点，下次推送 Round105）
本轮性质：**注入主线**（GTBox 嵌入路径 RGSS 注入多轮/多样本验证 + 黑屏对照定位 + fail-closed 保护），非脚本安装/非字体分支。

## 1. 目的

Round100 在 rux 嵌入路径验证了探针 v3 + 稳定等待 + 看门狗 + 落盘日志。Round101 继续：
1. 扩展到 `sayoko`、`HeNTeRia`（RGSS301 加密包）与 rux 多轮嵌入；
2. 定位 `sayoko` 嵌入路径出现子窗全黑的原因（是否由探针注入导致）；
3. 根据结果把“注入前检测到持续近黑”改为 fail-closed（跳过探针注入）。

## 2. 产品改动（1.88.68，提交 `405873e9`）

- `NativeHostWindow.InitRgssInjectionAsync`：注入前 12s 画面稳定等待结束后，若 `brightStreak < 2 && lumaBefore >= 0`（采集到画面且持续近黑，未达连续 2 次 luma≥20），记录 WARN 并**跳过探针注入**（不加载探针/不执行 Ruby/不写文件）；仅当亮度采集不可用（lumaBefore<0，采集连续失败）才带 WARN 继续（后续看门狗仍生效）。用于避免向宿主/游戏自身已黑屏的目标注入探针。
- `tools/compat-new-engines2/run-host-test.ps1`：samples 表加入 `sayoko`（relExe=Game.exe、engine=vxace、title=sayoko）；保留 Round100 的「运行」→`RunModeDialog`→「以所选方式运行」兼容与 UTF-8 BOM。

## 3. 嵌入路径多样本/多轮验收（H 安装版 + `GTBOX_RGSS_INJECT=1`）

均使用 `run-host-test.ps1 -SampleOffsets '10,22,36,52' -WaitSec 60`；H 数据/APPDATA/TEMP 隔离在 `G:\DeepSeek\gtbox-compat-20261221\new-engines2\`；`runnerRoot\games\{rux,sayoko,hent}` 为指向真实游戏目录的 **junction（不复制游戏文件）**。

### 3.1 `rux`（鲁克斯利亚遗迹，RGSS300，x86）——多轮亮屏 + 注入成功
| 轮次（H 版本 / tag） | 游戏 PID | 落盘 RGSS 关键行 | t10/22/36/52 子窗 luma | OCR | 关闭 |
|---|---|---|---|---|---|
| H1.88.66 / r100-inject1c（旧固定 4s） | 26988 | 无 RGSS 落盘行 | 宿主 141.88/141.88/141.77/141.85 | 新的游戏/退出游戏 | 486/487/487ms，无残留 |
| H1.88.67 / r100-inject2 | 46564 | 稳定 luma=126.1 wait598 → 探针附加 → 30s luma=126.2 → 注入桥已加载 | 126.49/126.64/126.60/126.52 | 新的游戏/退出游戏 | 366/368/368ms，无残留 |
| H1.88.67 / r101-rux-a | 12896 | 稳定 luma=126.1 wait599 → 探针附加 → 30s luma=126.2 → 注入桥已加载 | 126.59/126.48/126.49/126.62 | 新的游戏/退出游戏 | 352/353/353ms，无残留 |
| H1.88.68 / r101-rux-b | 30984 | 稳定 luma=126.3 wait615 → 探针附加 → 30s luma=126.2 → 注入桥已加载 | 126.48/126.47/126.59/126.61 | 新的游戏/退出游戏 | 350/352/352ms，无残留 |

→ 嵌入路径 **4 轮通过**（含探针 v3 与 v4 判定逻辑），全程亮屏、OCR 菜单可读、注入桥已加载、无残留；未见历史偶发黑屏（仍需更多轮/后续持续观察）。

### 3.2 `HeNTeRia Chronicles`（RGSS301 加密包，x86）——亮屏 + 注入成功
- tag `r101-hent-a`（H1.88.67）；游戏 PID **30540**；子窗 `HeNTeRia Chronicles (update 6 20$+ ver.)`。
- 落盘日志：`[13:34:56] 画面稳定检测 luma=177.5 streak=2 waitMs=610` → `探针已附加（gameHwnd=0x710B0，RGSS300/301 双库探针）` → `[13:35:27] 30s 稳定等待完成 luma=177.3，开始执行 Ruby` → `注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）`。
- 采样：宿主 luma 183.49/183.35/183.51/183.69；子窗 luma **177.62/177.48/177.48/177.82**；OCR 读到 `HeNTeRia Chronicles`、`Chapter 1`、`Continue` 等标题菜单文本；未黑屏。
- 关闭：gameGone 352 / hostGone 353 / mainFg 353ms；无残留；加密包 `Game.rgss3a` 未改动。

### 3.3 `sayoko`（RGSS301 松散包，x86）——嵌入黑屏，且**与探针注入无关**

| 测试（H / env / tag） | 游戏 PID | 落盘 RGSS 关键行 | t22/36/52 子窗 luma | 宿主 luma |
|---|---|---|---|---|
| H1.88.67 / `GTBOX_RGSS_INJECT=1` / r101-sayoko-a | 25280 | 画面稳定检测 `luma=0.0 streak=0 waitMs=12284` →（旧逻辑）探针已附加 → 看门狗 `注入后画面连续近黑（luma=0.0，streak=3），中止 Ruby 执行并回滚注入客户端` | 0 / 0 / 0（colors=1） | 41.7 / 41.7 / 41.7 |
| H1.88.67 / `GTBOX_RGSS_INJECT=0`（**不注入对照**）/ r101-sayoko-noinject | 6184 | 无 RGSS 行（未启用） | **0 / 0 / 0（colors=1）** | 41.69 / 41.69 / 41.69 |
| H1.88.68 / `GTBOX_RGSS_INJECT=1`（fail-closed）/ r101-sayoko-b | 25720 | 画面稳定检测 `luma=0.0 streak=0 waitMs=12298` → `画面未达到稳定亮帧（luma=0.0，streak=0），跳过探针注入（未加载探针/未执行 Ruby/未写游戏文件）` | 0 / 0 / 0（colors=1） | 41.7 / 41.7 / 41.7 |

- 关键结论：`sayoko` 在 **完全不启用 RGSS 注入**（`GTBOX_RGSS_INJECT=0`）时，GTBox 嵌入路径子窗同样全黑（luma 0、colors 1、子窗 OCR 空），说明该黑屏**不是 RGSS 探针注入造成**，而是宿主嵌入/游戏自身流程问题（`sayoko` 独立直启时 Round99 已证明能亮屏并执行 Ruby）；需要另行查宿主嵌入（窗口尺寸/DPI/启动时机/绘制）问题。
- 看门狗在 1.88.67 已正确识别注入后近黑并中止 Ruby/回滚客户端；1.88.68 fail-closed 在注入前就检测到持续近黑，直接跳过探针注入（更安全，不向黑屏目标加载探针）。
- 三个测试关闭均 360–364ms、无残留 `Game`/`GTBox`。

### 3.4 目录清单与零改动
- `sayoko`：运行前后 **4086 文件 / 450,027,368 字节 same=true**（`sayoko-manifest-compare-after-embed.json`；`Game.ini`/`Scripts.rvdata2`/`Game.exe` 哈希不变）。
- `rux`：**1965 文件 / 518,701,725 字节 same=true**（`rux-manifest-compare-after-embed.json`）。
- `HeNTeRia`：**292 文件 / 274,799,599 字节 same=true**（`hent-manifest-compare-after-embed.json`；`Game.ini` `ab241af5…`、`Game.rgss3a` `000bea0a…`、`Game.exe` `e5435c0e…` 不变）。
- 未安装/修改 Scripts、Game.ini、Game.rgss3a、字体/作弊脚本；未写隔离 APPDATA 之外的数据。

## 4. 踩坑/观察
- sayoko 嵌入黑屏在 `GTBOX_RGSS_INJECT=0` 对照下重现，排除探针注入为根因；同时说明 Round100 旧逻辑“等待 12s 后仍继续附加探针”不理想，1.88.68 改 fail-closed 跳过。
- `run-host-test.ps1` 对 sayoko 需要加入 samples 表；已加并纳入 405873e9。
- 落盘日志 `RGSS:` 行仅在 1.88.67+ 有；H1.88.66 旧轮次只能靠采样/OCR 判断。
- 嵌入子窗亮度采自 `CopyFromScreen`（宿主可见时）；宿主隐藏/加载阶段窗口在 `-32000` 屏外时亮度为占位值（t10 宿主 41.57/41.7 不代表游戏画面）。

## 5. 门禁与状态（待 H 收尾）
- Debug selftest **1777/1777 PASS**（`r244-t2-embed-multisample\selftest-debug\logs\selftest-20261229-134247.log`）。
- 版本 **1.88.68**（六文件 bump）；H 安装/selftest/镜像见 §6。

## 6. 收尾记录（H 门禁 / dist / 镜像）
- 干净 HEAD `405873e9`（1.88.68）重建 publish+setup 成功；H 静默安装 `1.88.68+405873e91fcd0da4e3010af840a844d5c00d504c`（GTBox/CLI 一致）。
- H release selftest **1776/1776 PASS**（`r244-t2-embed-multisample\h-selftest\logs\selftest-20261229-135447.log`）；Debug **1777/1777 PASS**。
- H CLI bridge 烟测（`h-cli-bridge-x64.out.txt`）：PID **33256**，`success=true stage=ok`，`commandPayload=echo:h-r101`，`targetExitCode=0`，`elapsedMs=298`，exit0。
- E 镜像 dist 保留 **1.88.64 / 65 / 66 / 67 / 68 五版**（按最近 5 版策略移除 `1.88.63` 的 Setup/zip/win-x64）；G/E 经 ff 同步；本轮非推送节点，**未 push**（GitHub `main` 仍 `dd6ae963`，下次 Round105）；未 Release/签名；无残留进程。

## 7. 边界与下一步（Round102）
- 嵌入路径已验证：rux（4 轮亮屏+注入成功）、HeNTeRia（1 轮亮屏+注入成功）；sayoko 嵌入黑屏是宿主/游戏自身问题（非注入），待查；`F8` 修改器/实时地图真实交互尚未在嵌入验收中按键验证；历史 rux 偶发黑屏需继续多轮观察。
- 探针仍未接统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 私有远程线程、无卸载；看门狗近黑触发只在 sayoko 黑屏上真实触发过（中止 Ruby/回滚客户端），注入后由探针导致的黑屏未真实触发。
- 下一步 Round102：①定位 sayoko 嵌入黑屏（宿主嵌入时机/窗口/DPI/绘制；对比独立直启正常）；②rux/hent 多轮嵌入 + F8/地图真实交互；③探针接统一 G1 桥/会话 token/HMAC 审计；④Round105 前准备第 3 次 GitHub 推送。

## 8. 证据文件清单
- 宿主证据目录（`G:\DeepSeek\gtbox-compat-20261221\new-engines2\evidence\`）：`rux-h18725-r101-rux-a`、`rux-h18725-r101-rux-b`、`sayoko-h18725-r101-sayoko-a`、`sayoko-h18725-r101-sayoko-b`、`sayoko-h18725-r101-sayoko-noinject`、`hent-h18725-r101-hent-a`（各含 `result.json`、`timeline.txt`、`gtbox-before-close.log`、样例 PNG/OCR/geometry、`03-processes.json`）
- 运行日志：`r244-t2-embed-multisample\r101-*.out.txt`
- 清单对比：`r244-t2-embed-multisample\{sayoko,rux,hent}-manifest-compare-after-embed*.json`
- 自测：`r244-t2-embed-multisample\selftest-debug\logs\selftest-20261229-134247.log`
