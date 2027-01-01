# Round399 证据：看门狗受控黑屏故障注入（H 1.89.15+da224948，r529/r530）+ 最终定稿 notes 的 Release DryRun 演练（r531）

- 日期：2027-01-02；轮次：Round399（goal round 398 自动轮）；产品/探针/H 未改（H 仍 `1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73`；本轮无代码提交）。
- 结论：**用产品既有受控故障开关 `GTBOX_RGSS_WATCHDOG_FORCE_DARK=1` 在 H 真机验证“注入后看门狗”中止→审计 watchdog_abort→软禁用→拒绝后续执行 的完整回滚路径；并演练了按 1.89.14 先例从构建提交 da224948 的 detached worktree 叠加最新定稿 notes 的 Release DryRun（exit0，未读令牌/未联网/未上传）。**

## 1. 被测机制（产品源码，未改）
- `NativeHostWindow.xaml.cs` L350–369：探针附加后 30s 稳定等待，每秒 `TryRgssLumaAsync`；当环境变量 `GTBOX_RGSS_WATCHDOG_FORCE_DARK=1` 时 `lumaWatch` 强制 0.0（仅诊断；默认不设置）；连续 5 次 <15 → WARN“注入桥：注入后画面连续近黑（luma=0.0，streak=5，连续5秒），中止 Ruby 执行并回滚注入客户端（重启游戏可恢复；未写游戏文件）” + `RgssAudit.Write("watchdog_abort", sessionId, "auto:watchdog", result="aborted", probeVersion, pid)` → return → finally `client.Dispose()` → 探针 `GTBoxRgssDisable`（AuthDisabled/密钥清零；DLL 不卸载）并写 `disable` 审计。
- 首帧亮检（L325–340）不受 FORCE_DARK 影响：本轮真实 luma=204.2 / streak=2，证明触发的是“注入后”看门狗分支。探针 `GTBoxRgssDisable` 置 `AuthDisabled=True/AuthReady=False` 并清零 AuthKey/HmacInner/HmacOuter；`RunAuth`/`AuthInit` 在 AuthDisabled 时返回 -2019，旧 `Run` 返回 -2013。

## 2. 测试方法（真实宿主/探针链路，非游戏内 F8/脚本）
- 操作入口=GTBox 宿主以 `GTBOX_RGSS_INJECT=1` 启动 sayoko（H 安装版），runner `run-host-test.ps1 -Key sayoko -SampleOffsets 999 -WaitSec 140 -Tag ...`，环境加 `GTBOX_RGSS_WATCHDOG_FORCE_DARK=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；数据/home/游戏副本隔离在 new-engines2；真实 Game.exe 子窗 + 真实探针远程线程 HMAC 会话。
- harness：r529/r530 `sayoko_watchdog_audit.py`（复用 r527 runner/UIA 辅助）。等待“中止 Ruby 执行并回滚注入客户端”日志；随后读探针模块、调用拒绝检查（r530 增加 `GTBoxRgssRunAuth`→应 -2019、`GTBoxRgssAuthInit`→应 -2019、旧 `GTBoxRgssRun`→-2013）、读 live-map、打开覆盖层“修改”页读 UIA 按钮启用状态、WM_CLOSE 关闭宿主并读 `bridge-audit.jsonl`。

## 3. r529 结果（首轮，ok=True，manifest 25）
- game PID **25040**、HMAC 会话 **33f70f0d81c36022**；host 日志：04:08:34 画面稳定检测 luma=204.2 streak=2 waitMs=576；04:08:34 探针已附加（gameHwnd=0x1B11D0）；**04:08:39 WARN 连续近黑 luma=0.0 streak=5 → 中止 Ruby 执行并回滚注入客户端**；04:08:39 探针已软禁用（AuthDisabled/密钥清零；DLL 驻留至游戏退出）。
- `bridge-audit.jsonl` 3 行：attach(ok, pid 25040) → **watchdog_abort(initiator auto:watchdog, result aborted, pid 25040, sessionId 33f70f0d81c36022)** → **disable(initiator auto:dispose, result ok)**；attach 与 watchdog_abort 会话一致。
- 注入结果：**无“注入桥已加载”日志**；`live-map` 目录不存在（无 *.json）；探针模块仍在（GTBoxRgssProbe32-0550FE354F4B.dll base 246,939,648）；旧入口 GTBoxRgssRun rc=-2013。
- 覆盖层 UIA（修改页）：状态文本“修改器状态不可用：等待 RGSS 注入桥就绪（GTBOX_RGSS_INJECT=1）”；金钱+10000/无敌/穿墙/不遇敌/移速2×/移速4×/全部恢复默认 均 enabled=False（UIA 树中 7 个元素；8 按钮矩阵中“全部恢复默认”有 2 个同名按钮，UIA 聚合显示 1 个）。
- 关闭：`wmClose=true`、`hostTestExit=0`、elapsed **160.51s**、无残留；ok=True。

## 4. r530 结果（加强拒绝检查，ok=True，manifest 25）
- game PID **40944**、HMAC 会话 **cd9f4f6c9d469acc**；host 日志：04:12:54 探针已附加；**04:13:00 WARN 连续近黑 luma=0.0 streak=5 → 中止 Ruby 执行并回滚**；04:13:00 探针已软禁用。
- 审计 3 行：attach → **watchdog_abort(result aborted, pid 40944, session cd9f4f6c9d469acc)** → **disable(result ok)**；会话一致。
- 回滚后拒绝（真实远程线程调用导出）：`GTBoxRgssRunAuth` → **-2019**（AuthDisabled）；`GTBoxRgssAuthInit` → **-2019**（拒绝重新建立认证会话）；旧 `GTBoxRgssRun` → -2013；探针模块 GTBoxRgssProbe32-0550FE354F4B.dll base 257,228,800 仍驻留（软禁用边界：不远程 FreeLibrary）。
- live-map 无输出；覆盖层修改页状态文本同 r529，7 个按钮元素全部 enabled=False；`wmClose=true`、`hostTestExit=0`、elapsed **160.09s**、无残留。

## 5. r531 Release DryRun 演练（未读令牌/未联网/未上传）
- 目的：授权后按 1.89.14 先例从**构建提交** `da224948…` 发布（当前 HEAD 已因 Round398 定稿说明提交前移到 `187e8c1e`）。
- 做法：`git worktree add --detach <审计 r531>/wt-da224948 da224948…`；从 G dist 复制 `GTBox-1.89.15-Setup.exe`（100,803,977B）/`GTBox-1.89.15-win-x64.zip`（111,802,039B）到 worktree dist；用当前最终定稿 `docs/release-notes-1.89.15.md` 覆盖 worktree 内说明（仅此文件 dirty）；运行 `publish_release.ps1 -Version 1.89.15 -CommitSha da224948… -AllowDirty -DryRun -ManifestOut r531/gtbox-update.final-candidate-1.89.15.json`。
- 结果：**exit0（8,532ms）**；内嵌版本与来源可追溯性校验通过（均指向 da224948…）；候选清单 **6608B** sha256 `a6b56fe0471769725b1cfc60cbe663f699239129a69c887cf4ed6fa10b663146`，sourceCommit `da224948…`，Setup sha `ef2726cf…`、zip sha `d243dba8…`；notes 含定稿内容（首行“GTBox 1.89.15 发布说明”、含 da224948/r527/r528，3841 字符；仍含“尚未执行”未发布状态句）。输出 `dryrun-final-notes.out.txt`。
- 清理：worktree 已 `git worktree remove --force` + prune（列表仅主仓与历史 gtbox-ntragent-wt）；G 仍 clean。
- 正式授权轮注意事项：上传前把 notes 中“尚未执行/未创建 Release…”一句改为发布状态（会改变清单哈希，需重新 DryRun）；随后运行同一脚本去掉 `-DryRun`（或按 1.89.14 先例用 `tools/release_github.py --allow-dirty`），回查三资产 digest，复制官方 `dist/gtbox-update.json` 到 G/E dist（E dist 保留 5 版），再记录发布完成。

## 6. 边界/未完成
- 本测试为**受控故障注入**（宿主强制 luma=0，触发既有看门狗分支），不是探针真实导致的黑屏；证明中止/审计/软禁用/拒绝后续执行/不执行 Ruby/不写 live-map/按钮禁用/干净退出，不证明探针导致黑屏的根因或真实玩家黑屏复现。
- 回滚后 RunAuth/AuthInit 返回 -2019 由探针 AuthDisabled 拒绝（无需/无法用已清零密钥重签 HMAC）；未执行“Disable 后正确 HMAC 的 RunAuth”实机（AuthDisabled 先于 HMAC 校验，密钥已清零）。
- 本轮未改产品/探针；H 仍 1.89.15+da224948；未 Release/tag/签名；dist 官方清单仍 1.89.14；下一推送节点 Round405。
- 审计目录：r529（manifest 25）、r530（manifest 25）、r531（DryRun 输出与候选清单；worktree 已移除；manifest 见目录）。隔离目录 sayoko-h18725-r434-sayoko-watchdog|watchdog2 的 data/home/evidence 与 sayoko translation-cache 已清理；真实 `%APPDATA%\Godot` 未写（最新 2026-12-30 17:55）；无残留进程。
