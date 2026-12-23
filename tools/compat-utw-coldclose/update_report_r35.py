# -*- coding: utf-8 -*-
p=r"H:\File\DeepSeek\GTBox\docs\evidence\utw-cold-owned-cleanup-hardening-2026-12-23.md"
s=open(p,"r",encoding="utf-8-sig").read()
def rep(old,new,all=False):
    global s
    n=s.count(old)
    if n==0: raise SystemExit("MISSING: "+old[:80])
    s=s.replace(old,new) if all else s.replace(old,new,1)
    print("ok",n,old[:45].replace("\n"," "))
s=s.replace("+62/-49","+63/-47")
# insert review paragraph before C
rep("### C) `SelfTest.EmbedDisplay.cs`", "**复审后（generic/lead must-fix，最终回退）**：`TryPickNewlyLaunched` 与 `TryOpenVerifiedProcess` 恢复旧安全行为 `if (p.HasExited) { dispose/skip }`（不把 HasExited=True 的对象交给会话 root/WatchGameProcess；幽灵交 Round33 timeout/cancel `KillNewLaunchedProcess` 周期清理）；三处 fallback WARN 条件由 `detail.Contains(\"Win32\")` 收窄为 `detail.Contains(\"Win32 TerminateProcess\")`（避免把 HasActuallyExited 的“Win32核验”成功 detail 误报为 fallback；最终行 ~1306/1598/1684）。\n### C) `SelfTest.EmbedDisplay.cs`")
rep("6. **`TryPickNewlyLaunched`**：`if (p.HasExited && HasActuallyExited(p, out _)) { dispose; continue; }`（假 True 不跳过，仍返回给后续处理）。", "6. **`TryPickNewlyLaunched`（generic/lead must-fix，最终回退）**：恢复旧安全行为 `if (p.HasExited) { try { p.Dispose(); } catch { } continue; }`；不把 HasExited=True 的对象交给会话 root（上层 `NativeHostWindow.WatchGameProcess` 仍直接信任 `proc.HasExited/Exited`，假 True 会立即自动关闭宿主）；幽灵交由 Round33 timeout/cancel 的 `KillNewLaunchedProcess`→`HasActuallyExited` 周期清理。")
rep("；`TryOpenVerifiedProcess` `p.HasExited && HasActuallyExited(p,out _)` 才 dispose/return null。", "；`TryOpenVerifiedProcess` 同样恢复旧安全行为 `if (p.HasExited) { p.Dispose(); return null; }`，不把 fakeHasExited 进程作为接管 root（generic/lead must-fix）。")
rep("仅剩 317(root 主等待)、500/508(init)、602(gate)、892(TryPick)、1544(TryOpen)、1582(CleanupOwnedRemaining) 均带 `HasActuallyExited`；962/999 在 `HasActuallyExited` 内部（未改）；967/990 注释。", "317(root 主等待)、500/508(init)、602(gate)、1585(CleanupOwnedRemaining) 带 `HasActuallyExited`；894(TryPick) 与 1547(TryOpen) 按复审恢复为原始 `if(p.HasExited)` 跳过（不交给会话，交由 timeout/cancel 循环清理）；964/1001 在 `HasActuallyExited` 内部（未改）；其余为注释。")
rep("（16:26:50）。Debug 基线 1516 + 1", "（最终复审回退重建后 16:35:30）。Debug 基线 1516 + 1")
rep("### r35warm（主回归：EndLaunchedProcess 强杀 + CleanupOwnedRemaining；最终 fresh Debug）", "### r35warm（第一轮回归：EndLaunchedProcess 强杀 + CleanupOwnedRemaining；复审回退前构建）")
new_para = """### r35warm2（**最终构建：复审回退后 fresh Debug**；16:36:55 验收，ProductVersion 1.87.50+d10cc1da…，GTBox.Core.dll 为 16:34:12 回退重建版）
- 目标库洛房间真实 exe；`-Key utw_kuro -HostExe build-debug\\GTBox.exe -Tag r35warm2 -CloseAfterEmbedMs 800 -ObserveAfterCloseSec 20 -KeepObserving`；运行前无 GTBox/UTW（prewait=0.1s，GTBox=0 UTW=0）；H PID32596。
- 时序：UTW PID15256（真实路径，PPID=32596）t+0.90s 出现；t+9.71s 检测嵌入（`embedded.atSec=9.71`，UnrealWindow 子窗 1264×686）；实际 UIA 关闭 16:37:22.022；H 日志 `[16:37:24] 会话进程未响应关闭请求，强制结束进程树 PID=15256`（EndLaunchedProcess 强杀成功，无 fallback/迟到行）。
- 关闭指标：**gameGoneMs=3013 / actualGameGoneMs=2991 / hostGoneMs=3013 / mainForegroundMs=3013 / returnedToMain=True / observeMs=21394**；19 样本，UTW-only 670ms（73线程/CPU149.45s/WS1084MB/Responding=True）、1893ms（64线程/150.38s/915.4MB/True），3013ms 起 `[]`；nonMainFgSamples=2（670/1893ms 关闭过渡，主窗 3013ms 起前台并保持），hostDeadSamples=0；after（16:37:45）无 UTW/无 residual；finally `killedGamePids=[]`、`killedAppPid=32596`；目录 44 changed4/removed3（仅 `.sentry-native` 轮换：settings.dat 修改 + `1813d2db-…run` breadcrumb1/2/event 新增、旧 run 移除）；收尾无残留进程。
"""
rep("### r35zein（第二真实样本：warm UTW 泽恩房间早期关闭；最终 fresh Debug）", new_para + "### r35zein（第二真实样本：warm UTW 泽恩房间早期关闭；复审回退前构建）")
rep("6. 其它 `.HasExited` 已核对仅剩 HasActuallyExited 内部与带核验的检测点；`TryPickNewlyLaunched` 假 True 现在不跳过会返回 p 给后续，是否会造成外层异常路径依赖其后续检查（未真机假 True 样本）。未改 HasActuallyExited 内部/ShouldKillPendingLaunch/generation/timeout/cancel/period loop/JobObject shortcut；未做其它引擎/H 安装版回归/Steam；未 commit/push/Release/签名/未联网/未动 H 真实库/原件/游戏 exe；不复制/无额外备份。", "6. **NativeHostWindow 消费者仍信任 HasExited（范围外/后续）**：`TryPickNewlyLaunched`/`TryOpenVerifiedProcess` 已按 generic/lead 复审恢复原始 `if(p.HasExited)` 跳过，不把 HasExited=True 的幽灵交给会话/接管；但原生产消费者 `NativeHostWindow.WatchGameProcess`（及 :149/:151）仍直接信任 `proc.HasExited/Exited` 事件，本轮未改（范围外）；若其它路径把 fakeHasExited Process 交给它，仍可能立即触发 GameExited/自动关宿主。这类幽灵现由 Round33 timeout/cancel 的 KillNewLaunchedProcess 周期清理（HasActuallyExited 核验）并抛超时。未改 HasActuallyExited 内部/ShouldKillPendingLaunch/generation/timeout/cancel/period loop/JobObject shortcut；未做其它引擎/H 安装版回归/Steam；未 commit/push/Release/签名/未联网/未动 H 真实库/原件/游戏 exe；不复制/无额外备份。\n7. generic 其它非阻断未改：KillNewLaunchedProcess 的 `curFt` 仍保留 `p.StartTime` 抛时的 `GetProcessStartFileTime(pid)` 回退（用作实际观察值/后续 expected）；如 p.StartTime 持续失败且极端 PID 复用窗，仍依赖 ForceTerminate 创建时间核对（本轮按 lead 范围未动）。EndLaunchedProcess 对已 Dispose 对象可能因 HasActuallyExited catch=false 走 Stop/Dispose 多日志（低风险未特判）。")
rep("- 修改：`src\\GTBox.Core\\Runtime\\NativeEmbedSession.cs`（+44/-49 左右）、`src\\GTBox.App\\SelfTest.EmbedDisplay.cs`（+18 左右，+1 断言）；最终 `git diff --stat` 2 files +63/-47（以 git 为准）。未改其它产品/版本。", "- 修改：`NativeEmbedSession.cs`（+48/-44）、`SelfTest.EmbedDisplay.cs`（+15/-3，+1 断言）；最终 `git diff --stat` 2 files **+63/-47**。未改其它产品/版本。")
rep("`tools\\compat-utw-coldclose\\evidence\\{out-r35warm.log,gtbox-r35warm-final.log,timeline-r35warm.txt,r35warm-summary.json,out-r35zein.log,gtbox-r35zein-final.log,timeline-r35zein.txt,r35zein-summary.json,selftest-r35-debug.log}`", "`tools\\compat-utw-coldclose\\evidence\\{out-r35warm2.log,gtbox-r35warm2-final.log,timeline-r35warm2.txt,r35warm2-summary.json,out-r35warm.log,gtbox-r35warm-final.log,timeline-r35warm.txt,r35warm-summary.json,out-r35zein.log,gtbox-r35zein-final.log,timeline-r35zein.txt,r35zein-summary.json,selftest-r35-debug.log}`")
open(p,"w",encoding="utf-8",newline="\n").write(s)
print("written", len(s))

