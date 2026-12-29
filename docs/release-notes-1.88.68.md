# GTBox 1.88.68 发布说明（Round101，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（T2 嵌入路径多样本/多轮验收；sayoko 嵌入黑屏对照定位；注入前 fail-closed 跳过探针）
上次 GitHub 推送：Round95（`dd6ae963`）；下次推送节点：Round105。

## 变更

### 1. RGSS 注入 fail-closed（`NativeHostWindow.InitRgssInjectionAsync`）
- 注入前 12s 画面稳定检测若“采集到画面但持续未达连续 2 次 luma≥20”（`brightStreak<2 && lumaBefore>=0`），记录 WARN 并**跳过探针注入**（不加载探针/不执行 Ruby/不写文件）；仅当亮度采集不可用（lumaBefore<0）才带 WARN 继续（后续看门狗仍生效）。
- 背景：Round101 实测 `sayoko` 在 GTBox 嵌入路径子窗全黑（luma 0/colors 1），且 `GTBOX_RGSS_INJECT=0` 不注入对照同样黑屏 → 黑屏与探针注入无关；1.88.68 不再向已黑屏目标注入探针。

### 2. 测试工具
- `tools/compat-new-engines2/run-host-test.ps1`：samples 表加入 `sayoko`；保留 Round100 的运行方式弹窗兼容与 UTF-8 BOM。

## 真实嵌入验收（H 安装版 + `GTBOX_RGSS_INJECT=1`，隔离 data/APPDATA，junction 指向真实目录不复制）

| 样本 | 轮次 / H 版本 | 游戏 PID | 落盘 RGSS 日志 | t10/22/36/52 子窗 luma | OCR/结果 | 关闭 |
|---|---|---|---|---|---|---|
| rux（RGSS300） | r101-rux-a / 1.88.67 | 12896 | 稳定 126.1 wait599 → 探针附加 → 30s 126.2 → 注入桥已加载 | 126.59/126.48/126.49/126.62 | 新的游戏/退出游戏；亮屏 | 352/353/353ms 无残留 |
| rux（RGSS300） | r101-rux-b / 1.88.68 | 30984 | 稳定 126.3 wait615 → 探针附加 → 30s 126.2 → 注入桥已加载 | 126.48/126.47/126.59/126.61 | 新的游戏/退出游戏；亮屏 | 350/352/352ms 无残留 |
| HeNTeRia（RGSS301 加密包） | r101-hent-a / 1.88.67 | 30540 | 稳定 177.5 wait610 → 探针附加 → 30s 177.3 → 注入桥已加载 | 177.62/177.48/177.48/177.82 | 标题/Continue 可读；亮屏 | 352/353/353ms 无残留 |
| sayoko（RGSS301） | r101-sayoko-a / 1.88.67 | 25280 | 稳定 luma=0 wait12284 → 附加 → 看门狗近黑 streak3，中止 Ruby/回滚 | 0/0/0（colors=1） | 子窗全黑 | 360/362/362ms 无残留 |
| sayoko（不注入对照） | r101-sayoko-noinject / 1.88.67 `GTBOX_RGSS_INJECT=0` | 6184 | 无 RGSS 行 | **0/0/0（colors=1）** | 子窗全黑 | 361/362/362ms 无残留 |
| sayoko（fail-closed） | r101-sayoko-b / 1.88.68 | 25720 | 稳定 luma=0 wait12298 → 跳过探针注入 | 0/0/0（colors=1） | 未加载探针/Ruby | 364/366/366ms 无残留 |

- 结论：rux 嵌入路径累计 **4 轮亮屏通过**（含 H1.88.66 旧固定 4s 轮次）；HeNTeRia（加密包）嵌入亮屏+注入桥已加载；sayoko 嵌入黑屏在**不注入**对照下同样存在，**非探针注入导致**，属于宿主嵌入/游戏自身问题。
- 运行后完整目录清单与基线逐文件一致：sayoko 4086 文件/450,027,368B、rux 1965 文件/518,701,725B、HeNTeRia 292 文件/274,799,599B，均 `same=true`，未写 Scripts/Game.ini/Game.rgss3a。
- Debug selftest **1777/1777**；H release selftest **1776/1776**（`r244-t2-embed-multisample\h-selftest\logs\selftest-20261229-135447.log`）；H 安装 `1.88.68+405873e91fcd0da4e3010af840a844d5c00d504c`（GTBox/CLI 一致）；H CLI bridge 烟测 PID 33256/`echo:h-r101`/exit0/298ms。
- E 镜像 dist 移除 1.88.63、保留 1.88.64–1.88.68 五版；G/E 已同步；未 push（Round101 非节点轮）。

## 边界

- sayoko 嵌入黑屏根因未定位（非 RGSS 注入；待查宿主嵌入/游戏自身）；F8/实时地图真实交互尚未在嵌入验收中按键验证；历史 rux 偶发黑屏需继续多轮观察。
- 探针仍未接统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 私有远程线程、无卸载；无 x64 RGSS。
- 未 Release、未签名、未推送（Round101 非节点轮；main 仍 `dd6ae963`）。
