# 最终 H1.87.33 ntragent 收窄shim真机复核（2026-12-22 16:25，主代理）

## 结论
- H 安装版：`H:\Game\Other\GTBox\GTBox.exe`，ProductVersion **1.87.33+123a1a9be38a8931cd92780c0ad416984fb6f5fa**（干净构建来源；H selftest复跑1475/1475、H UIA冒烟95/95）。
- 在 **H1.87.33 实际安装版**上注入隔离副本 ntragent（走 `tools\compat-library-triage5\run-host-test.ps1 -Key ntragent -WaitSec 45 -SampleOffsets '8,16,24,32,40' -Tag release18733 -WaitFreeSec 20`）→ **收窄后的 WebViewMvBootSyncShim 仍修复竞态**：5时点全部到官方中文主菜单，无`gameTitle/Hakabox/Uncaught/TypeError/Error`，关闭回主窗/无游戏残留。验证/通过（仅到主菜单，未点开始/正文/翻译命中）。

## 证据（完整外部 `gtbox-compat-20261221\library5\evidence\ntragent-h18733-release18733`/`logs\release18733-host-ntragent.log`；仓库轻量归档`tools\compat-library-triage5\evidence\release-1.87.33\`=17文件214,633B纯文本/JSON，无截图/data/home/缓存）
- 隔离：H PID12324，H真实exe路径；无并发，全程 `foreignGtbox=0`、`fgStage=GTBox#12324`（5/5自身）、H `responding=True`，CPU7.25s、WS279.1→275.3MB；内置WebView2子窗`Intermediate D3D Window`1264×822（不启Game.exe）。
- 像素/OCR（子窗）：
  | 时点 | meanLuma | std | colors | OCR关键内容 |
  |---|---:|---:|---:|---|
  | t8 | 59.83 | 81.84 | 1105 | 全员寝取2…Ver26.08.21 / 开始游戏 / 继续游戏 / 设置 |
  | t16 | 60.07 | 81.93 | 1107 | 同主菜单 |
  | t24 | 59.72 | 81.83 | 1098 | 同主菜单 |
  | t32 | 59.86 | 81.85 | 1104 | 同主菜单 |
  | t40 | 60.04 | 81.92 | 1111 | 同主菜单 |
- 对仓库归档的全部 zh/en OCR 文本正则查 `gameTitle|Hakabox|Uncaught|TypeError|Error` = **0命中**（对照H1.87.32旧宽shim为Error/luma1.07/20色；1.87.33收窄后仍luma≈60/≈1100色中文菜单）。
- 关闭：`gameGoneMs=379`、`hostGoneMs=381`、`mainForegroundMs=381`；close后`mainIsForeground=True/mainVisible=True`、oldHostWindowsAlive=[]、residualGameProcesses=[]；验收用GTBox PID12324由脚本finally清理（killedAppPid=12324），无活动窗口残留。
- 未跑：MZ unholy本轮最终H1.87.33未重复；MZ Mogitate/NTR Hunter与MV nursery回归见`ntragent-shim-narrow-2026-12-22.md`隔离Debug证据；未点开始/设置/正文/存档/H翻译（菜单为游戏官方中文）。

## 限制
- WebViewMvBootSyncShim 仍依赖V8 `Error.stack` 中`DataManager.loadDataFile`帧名；覆盖栈/栈上限的游戏会安全退回异步（ntragent类竞态可能复现）；真实带插件后续两参GET+responseType/timeout的行为已由真实Edge headless 16/16覆盖，未在真实带此类插件的完整MV游戏流程实跑。三参`undefined`原生Edge也当同步并抛`InvalidAccessError`，非本shim回归。
