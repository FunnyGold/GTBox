# Round309 证据：H 1.89.7 rux 悬浮层 8 按钮第二轮独立真机——stateDigest 稳定性/可重复性

日期：2026-12-31；轮次：Round309；产品/H **1.89.7**（源码 `88773870628b49ce55500ba49a763a15c01b86ba`，本轮无代码/版本改动）；注入主线 T2 审计多轮稳定性；**含真实 UI 作弊验收**（操作入口=GTBox 悬浮层“修改”页按钮 → 宿主 RgssInjectionClient.Eval → RGSS 真实状态读回）；审计 `r408-t2-rgss-statedigest-rux-1897-run2`，对照 `r407`。

## 1. 条件
- H 1.89.7（`88773870…`）同版本；rux 隔离副本（runner 隔离 data/home），`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`，WaitSec220，tag `r408h1897b`；真实 APPDATA 未触碰。
- 与 Round308 `r407`（tag `r407h1897`）相同脚本/流程，独立第二次进程启动（game PID **27380**，run1 PID25336）；只按本次进程清理。

## 2. 结果（全部按钮真实点击、状态读回 ok=true）
- py_exit0、hostTestExit0、elapsed **242.4s**；injectionLoaded=true（78.35s）；legacyRun 负例 -2013；RGSS300 HMAC 会话 **`bd039653516af846`**（run1 `d5b676278d2a8276`，会话随机不同符合预期）；map3 `冒険者ギルド (20,9)`。
- 8 按钮状态读回与 run1 一致：gold 0→10000；god false→true；wall false→true；restore（gold 保留、modified 0）；noenc false→true；speed1→2；speed2→4；restore（speed1、gold 保留、modified 0）。
- 宿主日志 8 条 `悬浮层修改器：…已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`；关闭 INFO `RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）`、无 WARN；无残留。
- `bridge-audit.jsonl` 同 run1 结构：`attach`(pid27380)→8×`action`(overlay:modifier:button, evalRc=0, ok, 每条含64hex stateDigest)→`disable_skip`(target_exited)，共10行。
- 独立重算（`verify_digests.py` 从 result JSON 的 parsed 状态按同一规范化串算 SHA-256）**8/8 ALL_MATCH=True**。
- 与 run1 摘要序列比较（`run1-vs-run2.txt`）：**digest_seq_equal=True**，两轮 8 个 stateDigest 完全一致（含同状态重复：gold/restore `c5050201…6b1ed3`）。

## 3. 数据保护/清理/边界
- r408 runner tag `rux-h18725-r408h1897b` 的 data/home/evidence 已清理；保留 bridge-audit.jsonl、host-data-log.txt、host-run.out.txt、rux-hmac-overlay-result.json、run.out.txt、verify_digests.py、digest-verification.txt、run1-vs-run2.txt、runner-evidence、manifest（62 文件）。
- 无残留进程；真实 `%APPDATA%\Godot` 最新写入仍 2026-12-30 17:55；原样本未改。
- **边界**：同版本同 rux 样本连续两次独立进程启动（两轮均从新进程开始，非 OS 冷重启/非跨游戏/非跨架构）；未做 sayoko/其他游戏第二轮；未覆盖状态读回失败/摘要为空真机；`stateDigest` 仍非 HMAC/签名；未接 G1 管道。本轮无代码/发布/安装改动；未push（领先7，下一节点Round315）。
