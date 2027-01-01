# Round403 证据：1.89.15 最终构建验证矩阵只读复核（r539，55/55 PASS）+ 最新定稿 notes Release DryRun 刷新

- 日期：2027-01-02；轮次：Round403（goal round 402 自动轮）；产品/探针/H 未改（H 仍 `1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73`；本轮无代码提交）。
- 结论：**只读复核器对 1.89.15 最终构建 `da224948` 的全部关键运行做交叉校验：manifest 哈希、结果 JSON、审计 action/stateDigest 独立重算、三样本 8 按钮 `verify_digests.py` 重跑、看门狗回滚与拒绝码、G dist 产物哈希、H 安装版本、r539 候选清单——55/55 PASS、`ALL_OK True`**。同时用当前最新定稿 `release-notes-1.89.15.md` 在 `da224948` detached worktree 刷新 Release DryRun：exit0、候选清单 **8819B** sha256 `870fdec6c7d24de950d4b09100dfda397a65b7e2bbb2c0fde75a26145b5be239`，未读令牌/未联网/未上传；worktree 已移除。

## 1. Release DryRun 刷新（r539，当前定稿 notes 对应）
- 做法：`git worktree add --detach <审计 r539>/wt-da224948 da224948…`；复制 G dist `GTBox-1.89.15-Setup.exe`（100,803,977B）/`GTBox-1.89.15-win-x64.zip`（111,802,039B）；用**当前** `docs/release-notes-1.89.15.md` 覆盖 worktree 内说明（仅此文件 dirty，`M docs/release-notes-1.89.15.md`）；运行 `publish_release.ps1 -Version 1.89.15 -CommitSha da224948… -AllowDirty -DryRun -ManifestOut r539/gtbox-update.candidate-1.89.15.json`。
- 结果：**exit0（8,983ms）**；内嵌版本/来源可追溯性校验通过（均指向 da224948…）；Setup sha `ef2726cf…9e8d3c`、zip sha `d243dba8…d905ac`；候选清单 8819B、sha256 `870fdec6c7d24de950d4b09100dfda397a65b7e2bbb2c0fde75a26145b5be239`；sourceCommit `da224948…`；notes 长度 5152 字符、规范化文本 sha256 `fd083990a77a355da97066cc5352397ec3113c029ac165266a3015de510af72f`，含 r527/r533/r534/r536/r537/r538 等最终矩阵内容（候选内 notes 文本与当前 release-notes-1.89.15.md 规范化后逐字符一致；文件原始字节 sha256 为 `e4887dcc…`，差异仅来自换行/BOM 规范化）。
- 未读取 GitHub 令牌、未访问网络、未上传或公开 Release；dist/gtbox-update.json 仍为 1.89.14 官方清单；worktree 已 `git worktree remove --force` + prune（列表仅主仓与历史 gtbox-ntragent-wt）；G clean。
- 旧候选：r524（bb8daab5，1999B）、r525（2bca0c8c…）、r531（6608B a6b56fe0…）均已被取代；若后续再修改 release-notes，需再刷新 DryRun。

## 2. 最终矩阵只读复核器（r539/verify_final_matrix.py，55/55 PASS）
- 脚本只读：不启动游戏/不注入/不改任何运行目录；逐项校验并写 `final-matrix-verification.json`（checksTotal 55、checksPassed 55、ALL_OK True）。输出 `verify.out.txt`。
- **传送成功 3 样本**（r527 sayoko / r533 rux / r534 HeNTeRia）：
  - manifest-sha256 全部条目与文件哈希一致；
  - `hostTestExit=0`、`wmClose=true`；玩家移动 (1,0)→(8,7) / (12,23)→(10,5) / (11,7)→(10,5)，game PID 43208 / 62888 / 24724；
  - 1.5s 捕获原成功 Toast“已通过 RGSS 注入传送”；live-map 地图 id 96 / 97 / 59 且玩家坐标一致；
  - bridge-audit 恰 1 条 `action`（`overlay:map:teleport`/`map_teleport`/`result=ok`/`evalRc=0`），sessionId 与 attach 一致；
  - 用 `data-tmp/rgss-modifier-*.json`（探针真实状态文件）独立重算 stateDigest = 审计值：`84e31747…bec813` / `bb4328e9…eb44` / `d57d4d37…82a3f`，且 mapId / player 坐标与预期一致。
- **传送失败 1 样本**（r528 rux）：manifest 一致；`hostTestExit=0`、`wmClose=true`；玩家仍 (20,9)、旧成功 Toast 未出现；3.0s 捕获失败提示“未观察到玩家到达 (10,5)（当前 X 20, Y 9…）”；审计 `result=failed`/`evalRc=0`/`note=target=(10,5); observed=(20,9)`；状态摘要独立重算一致（`f62e2510…ae27`）。
- **8 按钮 3 样本**（r536 rux / r537 HeNTeRia / r538 sayoko）：manifest 一致；8/8 按钮 ok；`hostTestExit=0`、`wmClose=true`；8 条 action 审计均 `ok/evalRc=0`；在 r539 中重新运行各目录 `verify_digests.py`，全部输出 **ALL_MATCH True**（rux map97 金币 99,648,835→99,658,835；HeNTeRia map59 金币 42→10,042；sayoko map96 金币 0→10,000）。
- **看门狗 2 轮**（r529/r530）：manifest 一致；ok=True、`hostTestExit=0`、game PID 25040/40944；审计 kinds 恰为 `attach/watchdog_abort/disable` 且会话一致；无 live-map；覆盖层修改页状态“等待 RGSS 注入桥就绪…”且按钮 enabled=False；r530 回滚后 `GTBoxRgssRunAuth=-2019`、`GTBoxRgssAuthInit=-2019`、旧 `GTBoxRgssRun=-2013`。
- **构建/安装/候选**：G dist Setup 100,803,977B sha `ef2726cf…`、zip 111,802,039B sha `d243dba8…`；H 安装版本 `1.89.15+da224948…`；r539 候选 8819B / `870fdec6…` / sourceCommit da224948… / notes sha `fd083990…` 且含 r527/r533/r534/r536/r537/r538。

## 3. 边界/未完成
- 复核器是**只读汇总校验**：没有新增游戏运行；它验证的是既有 r527/r528/r529/r530/r533/r534/r536/r537/r538 运行目录及其证据链自洽（manifest、结果、审计摘要重算、digest 脚本、产物哈希）。
- 未 Release/tag/签名：需要用户明确授权；`dist/gtbox-update.json` 仍 1.89.14。授权发布轮：最好在 notes 不再变化的前提下，按 r539 相同步骤在 `da224948` worktree 用当前定稿 notes 执行（或直接使用 r539 候选所列参数）；若 notes 又变更须重跑 DryRun；上传后回查三资产 digest 并同步 G/E dist 官方清单。
- 已有验证边界不变：三样本成功各 1 个最终构建干净 run（sayoko 另有 r522 跨构建序列一致）；HeNTeRia 成功路径用隔离副本夹具读档；stateDigest 为 SHA-256 非 HMAC；审计仍 Stage1 `transport=remote-thread-hmac-sha256`，未接 G1 命名管道；Stage2/M4、`RgssInjectionClient` 卸载边界未做。
- 审计目录 r539：`verify_final_matrix.py`、`verify.out.txt`、`final-matrix-verification.json`、`dryrun-final-notes.out.txt`、`gtbox-update.candidate-1.89.15.json`、`release-notes-1.89.15.final.md`。下一轮 Round404 推送前最终核对；Round405 推送节点。
