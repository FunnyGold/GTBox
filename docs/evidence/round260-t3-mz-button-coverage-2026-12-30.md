# Round116 证据（注入主线，T3-A 补漏）：Kingdom of Collars 悬浮层“修改”页其余按钮全量覆盖（1.88.78，无产品改动）

日期：2026-12-30 05:4x–05:5x（Asia/Shanghai）
轮次：Round 116（goal round 119；承接 Round115 推送节点；非推送节点，下次推送 Round125）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r260-t3-mz-button-coverage`
版本：产品保持 **1.88.78**（无代码改动；H 安装 `1.88.78+c973c0fe675effb8990721171f297c3399150c15`）
性质：**注入主线（T3-A 补漏）**：补测 Round114 未覆盖的 8 个 MZ“修改”页按钮，并在完整 13 步长序列中再次验证 CDP 断线自动重连；口径不变：悬浮层按钮真实点击 → 宿主注入桥 → 真实状态回读/落盘日志。

## 1. 目标
Round114 已在 Kingdom/Caves 验证 `2×/1×/经验+1000/金币+满血/全部恢复默认/一键满级`；本轮覆盖其余按钮：`全开`、`+ 新建`、`全部关闭`、`我的日常★`、`战斗失败`、`切换全部独立开关`、`游戏变速 0.5×`、`4×`（以及 `1×` 复位），并验证长序列跨两次 CDP 远端断开仍全部成功。

## 2. 方法
- 新审计脚本 `r260-t3-mz-button-coverage\mz_button_coverage_audit.py`（基于 Round114 脚本，动作段改为 13 步按钮覆盖；断言 = 状态回读 + 落盘日志子串；`战斗失败`/`切换全部独立开关` 以非战斗/无独立开关数据的明确失败日志为预期）。
- 环境：H 1.88.78，`--cdphosttest=6a38d4746262b5f7548dc70a771fae14`（产品 `ElectronHostController` 路径），隔离 data/APPDATA/TEMP/USERPROFILE，`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`，不写 plugins.js；`E:\Other\Game\F95Zon\RPG\[RPG] Kingdom of Collars`。
- 运行：`run1`（首次，把“全开”预期写成 4 个开关→仅 3 项断言不符，实际日志为 `已开启 2 个作弊开关（全开）`、状态 `已修改 2 项`；其余 13 步通过）；`run2`（把预期改为实际的 2 个可用开关后重跑）→ **13/13 步 ok=True**。证据：`run2\mz-button-coverage-result.json`、`run2\ov-*-uia.json`、`work\data\logs\gtbox-20261230.log`、`mz-button-coverage2.out.txt`。

## 3. run2 结果（H `1.88.78+c973c0fe…`，`05:46:04` 作弊面板已注入 17168 字符；初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`）

| # | 悬浮层按钮（操作入口，真实鼠标点击） | 状态回读（UIA，宿主经 CDP 读回） | 落盘日志（节选） | ok |
|---|---|---|---|---|
| 1 | `全开` | `已修改 2 项` | `05:46:13 … preset_all_on → 已执行（已开启 2 个作弊开关（全开）…）` | ✔ |
| 2 | `+ 新建` | `已修改 2 项` | `05:46:18 … preset_save_daily → 已执行（已保存「我的日常★」预设…）` | ✔ |
| 3 | `全部关闭` | `已修改 0 项` | `05:46:23 … all_off → 已执行（已全部关闭（速度×1、作弊开关关闭；等级经验保留）…）` | ✔ |
| 4 | `我的日常★` | `已修改 2 项` | `05:46:28 … preset_daily → 已执行（已套用「我的日常★」预设…）` | ✔ |
| 5 | `全部关闭` | `已修改 0 项` | `05:46:33 … all_off → 已执行（已全部关闭…）` | ✔ |
| 6 | `战斗失败` | `已修改 0 项`（不变） | `05:46:38 … battle_defeat → 失败（当前不在战斗中…）` | ✔（预期失败提示） |
| 7 | `切换全部独立开关` | `已修改 0 项`（不变） | `05:46:43 … toggle_self_switches → 失败（当前地图没有独立开关数据…）` | ✔（预期失败提示） |
| 8 | `游戏变速 0.5×` | `游戏变速 ×0.5 · 已修改 1 项` | `05:46:48 … speed:0.5 → 已执行（游戏变速 ×0.5…）` | ✔ |
| 9 | `4×` | `游戏变速 ×4 · 已修改 1 项` | `05:46:53 … speed:4 → 已执行（游戏变速 ×4…）` | ✔ |
| 10 | `1×` | `游戏变速 ×1 · 已修改 0 项` | `05:46:58 … speed:1 → 已执行（游戏变速 ×1…）` | ✔ |
| 11 | `经验 +1000` | `Yuuki Lv.5 · EXP 1,000 / MAX 99 · 已修改 1 项` | `05:47:03 … exp_1000 → 已执行（经验 +1000：Yuuki Lv.5…）` | ✔ |
| 12 | `一键满级` | `Yuuki Lv.99 · EXP 2,547,133 / MAX 99 · 已修改 1 项` | `05:47:08 … max_level → 已执行（已一键满级：Lv.99…）` | ✔ |
| 13 | `全部恢复默认` | `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项` | `05:47:13 … restore_default → 已执行（已恢复默认（速度×1、作弊开关关闭、原始等级/经验）…）` | ✔ |

- 重连记录（run2 数据日志）：`05:46:32 WARN CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.` → `WARN CDP 连接已断开…尝试重连本机调试端口 52683…` → `INFO CDP 已自动重连（第 1 次）：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 52683）`；`05:47:02` 再次断开→`CDP 已自动重连（第 2 次）`（同端口）。两次重连后后续按钮（含 `全部恢复默认`）均成功执行并回读。
- 最终状态 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；`hostExit=0`、无残留进程；Kingdom 清单 **1753 文件 / 1,144,631,692B same=true**（`run2\manifest-compare-after-round113.json`）。
- 说明：“全开”在 Kingdom of Collars 的作弊面板中只有 2 个可用开关（另外 2 个禁用/不存在，注入脚本按可用项点击），因此状态计数为 2；`+ 新建` 保存预设写入隔离 NW 用户数据目录的 localStorage（`work\data\nw-cdp\<gameId>`），不写游戏目录；`战斗失败` 仅在战斗中可用、`切换全部独立开关` 需当前地图有独立开关数据——本轮在标题画面分别得到明确失败提示（不伪造成功），留待进入战斗/地图后另测。

## 4. 状态与下一步
- 产品保持 1.88.78（H `1.88.78+c973c0fe…`）；Debug 1783 / H 1782 复用 Round114 门禁（本轮无代码改动）；E dist 1.88.74–78；远端 main `0375ae3f…`（Round115 推送；Round115 记录文档 2 个提交留在本地/E）。
- 本轮文档提交后同步 E；G/E clean；未 push（非节点，下次 Round125）；共享任务无 in_progress。
- 下一步 Round117：①T3-B MZ CDP 翻译全链路（带译文项目注入→切换→统计/回退，仍不写游戏文件）；或 ②T3-C G4.1 注入+嵌入一体化只读审计（`NativeEmbedSession` 对 NW.js/MZ 多窗口、句柄归属、权限/失败回退）起步；③条件允许时补测进入战斗/地图后的 `战斗失败`/`切换全部独立开关`/独立开关数据；④T4+ 规划。
