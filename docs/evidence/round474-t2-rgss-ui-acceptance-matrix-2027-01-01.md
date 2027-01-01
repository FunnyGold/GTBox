# Round374 证据：H1.89.14 RGSS 三样本 × 两轮真实 GTBox UI 作弊验收矩阵与总核验（r504）

- 日期：2027-01-01
- 轮次：Round374（goal round 373 自动轮；总核验产物 **r504**；各轮原始审计 r498/r499/r500/r502/r501/r503）
- 性质：**T2 真实 GTBox UI 作弊验收矩阵汇总与审计完整性复核**（操作入口=GTBox 覆盖层“修改”页 8 按钮真实点击；注入桥=RGSS 探针远程线程 HMAC-SHA256；真实状态读回+stateDigest 独立重算）；非实验宿主/非 F8/非脚本安装。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（本轮未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0faac39920b68000b02eb753473c37d56df0826c9c46a82c203f7fa7f8b`，CLI 76,562,345B；产品探针 40,960B SHA `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909`，六轮相同）。
- 总核验文件：`G:\AI\DeepSeek\gtbox-audit-20261224\r504-t2-rgss-ui-acceptance-matrix-2027-01-01\verification.json`（**ALL_RUNS_OK True**）。

## 1. 矩阵总核验结果

| 样本 | 轮次 | 审计目录 | host PID | game PID（创建时间） | HMAC 会话 | probe base | 8 按钮 | 重算 | hostTestExit / elapsed | manifest |
|---|---|---|---|---|---|---|---|---|---|---|
| rux | run1 | r498-t2-rgss-statedigest-rux-18914 | 61664 | 59984（19:09:07） | `c7d91153cb5695ee` | 0x0E540000 | 8/8 | ALL_MATCH | 0 / 235.5s | 131 |
| rux | run2 | r499-t2-rgss-statedigest-rux-18914-run2 | 59528 | 65240（19:28:27） | `a005745d740d78eb` | 0x0E530000 | 8/8 | ALL_MATCH | 0 / 234.3s | 63 |
| sayoko | run1 | r500-t2-rgss-sayoko-overlay-cheat-18914 | 51992 | 69180（19:45:59） | `ea335ccee69fb3a0` | 0x0EB90000 | 8/8 | ALL_MATCH | 0 / 174.2s | 64 |
| sayoko | run2 | r502-t2-rgss-sayoko-overlay-cheat-18914-run2 | 66604 | 63376（20:14:50） | `0433fe0494ea46df` | 0x0EB90000 | 8/8 | ALL_MATCH | 0 / 174.7s | 64 |
| hent | run1 | r501-t2-rgss-hent-overlay-cheat-18914 | 67396 | 55128（20:03:40） | `7d2f0438440ab7f0` | 0x0EA40000 | 8/8 | ALL_MATCH | 0 / 175.1s | 105 |
| hent | run2 | r503-t2-rgss-hent-overlay-cheat-18914-run2 | 68992 | 59796（20:24:39） | `cb6a0c1d7f4a7226` | 0x0EA40000 | 8/8 | ALL_MATCH | 0 / 175.1s | 64 |

- r504 逐轮复核：manifest 全部一致（六轮共 **491** 个文件条目）；每轮 `bridge-audit.jsonl` 10 行（attach + 8 action + disable_skip），8 条 action 全部 `initiator=overlay:modifier:button`、`result=ok`、`evalRc=0`、带 stateDigest；8 按钮在结果 JSON 中全部 `ok=true`；`digest-verification.txt` 均含 `ALL_MATCH True`；summary 均 `hostTestExit=0`、`wmClose=true`、无 error；H 版本/哈希与预期一致。
- 同样本两轮 action+stateDigest 序列：**rux run1==run2 True、sayoko run1==run2 True、hent run1==run2 True**。
- 当前 H 复核：app 74,707,298B / CLI 76,562,345B，均 `1.89.14+ff210578…`；产品探针 40,960B SHA `0550fe35…0909` 与六轮一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。

## 2. 样本差异（同一 8 按钮序列，不同状态摘要）

- 8 条 action 名称序列三样本完全相同：`gold_add_10000 → toggle_god → toggle_wall → restore_all → toggle_no_encounter → speed_set:2 → speed_set:4 → restore_all`。
- 状态摘要按真实地图身份重算（独立 `verify_digests.py`，SHA-256 交叉校验）：
  - **rux**（mapId 3「冒険者ギルド」，玩家 (20,9)）：`c5050201…e456b1ed3`（gold/restore）、`81d43493…c7664539`（god）、`7f9f9f12…f9d2fe0`（wall）、`8463f8ea…f4c35dd`（noenc）、`7f5d0607…16479d8`（speed2）、`20a86b07…8255dd9`（speed4）。
  - **sayoko**（mapId 96「D 标题」，玩家 (1,0)）：`db66713f…6873278`（gold/restore）、`27b8665b…44ca010`（god）、`320a0e2e…bf69a03`（wall）、`e22cf670…b0052d88`（noenc）、`082a0abf…a5e9e55`（speed2）、`012c2ece…7ad46c`（speed4）。
  - **HeNTeRia**（mapId 221「Skip Intro」，玩家 (10,13)）：`053dc017…b847d2b08`（gold/restore）、`9c62c17d…7375dfc5`（god）、`50115aca…373cd1cf6`（wall）、`3ddbc974…9dc23b02`（noenc）、`aebdc935…b6da49f`（speed2）、`a54efb47…61fd00d6`（speed4）。
- 三样本均用真实按键/控件进入可操作地图：rux 经新游戏与开场流程；sayoko 启动即 map96；HeNTeRia 无存档 New Game 仅 ENTER 并推进开场对话到 map221。未安装脚本、未用 F8 作为操作入口。

## 3. 各轮证据文档

- rux：`docs/evidence/round468-t2-rux-overlay-cheat-18914-2027-01-01.md`（r498）、`round469-t2-rux-overlay-cheat-18914-run2-2027-01-01.md`（r499）。
- sayoko：`docs/evidence/round470-t2-sayoko-overlay-cheat-18914-2027-01-01.md`（r500）、`round472-t2-sayoko-overlay-cheat-18914-run2-2027-01-01.md`（r502）。
- HeNTeRia：`docs/evidence/round471-t2-hent-overlay-cheat-18914-2027-01-01.md`（r501）、`round473-t2-hent-overlay-cheat-18914-run2-2027-01-01.md`（r503）。
- 每轮审计目录含 `summary.json`、`*-hmac-overlay-result.json`、`bridge-audit.jsonl`、`digest-verification.txt`、`ov-01..10` PNG/UIA、`live-map/`、`runner-evidence/`、审计脚本与 `manifest-sha256.txt`；失败/调试现场 `fail1/`（r498 另有 `fail2/`，r501 有 `fail1/`）均保留。

## 4. 边界

- 六轮均在同一 H1.89.14、同一三样本隔离副本上完成；**未做跨版本/OS 重启、强杀/超时矩阵、HeNTeRia map84 战斗/事件推进、字体/缺字验收**；本轮只做总核验，未新增运行。
- `stateDigest` 是状态字段拼接后的 SHA-256 交叉校验，**不是 HMAC/签名**；RGSS 数据面仍为远程线程 HMAC-SHA256，**未接 G1 命名管道**（Stage2 仍为实验预研）；未写游戏脚本。
- 本轮未改产品代码/资产/探针（实验 G1 宿主也未改）；未 Release/未签名；**非推送节点，下一轮 Round375 为推送节点**。
