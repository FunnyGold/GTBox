# GTBox 1.87.44 更新说明（Round 28/80，ponytail；H:\File\DeepSeek；直接真实 E:\Other\Game，无副本/无额外备份）

本版为 **验证/工具/真实样本 triage 批次，产品源码无改动**（仅版本号7文件）：①**实际安装版 H1.87.43 对真实 WOLF RPG Editor 的最终确认+交互健壮性回归**通过——基线真实 H（SHA256 `6BBAAD…9A91`）嵌入 rect480,281,960×540 居中/宿主角色UI OCR/关1030ms回主窗残0；最大/还原、移动/移回、覆盖层真实点击「强制重排」「脱离窗口」「重新嵌入」后均保持固定尺寸居中/可见、OCR角色UI、Responding、无新bug；Detach顶层可见80,80,960×540，重嵌回480,281居中；关闭游戏残0/主窗回前906ms（robust脚本提前把已回主窗的H当残留Stop-Process造成after字段假象，已如实披露，基线runner无提前强杀证明正常）。②真实新样本 **IsekaiNTRInn（PyInstaller/Python+pygame）** 与 **ERAGame era-ntr-master（Emuera.NET WinForms）** 用 H1.87.43实际安装版直接注入实测：均正常嵌入显示/OCR可读/Responding/关闭回主窗残0，无新P0/P1（Isekai加载重、WS峰值5.67GB/私6.69GB P2观察；ERA文本深色屏正常；样本自身写profile）。OkazuMaker/八星帝HSP静态可疑DLL注入/破解说明，安全跳过未运行。未push/Release/签名。

## 1. 实际 H1.87.43 WOLF 最终确认 + 交互健壮性（仅工具/证据/报告；无产品改动）
报告 `docs\evidence\wolf-embed-robust-2026-12-23.md`(15.3KB)；工具 `tools\compat-wolf-embed\run-wolf-robust.ps1`（PS5.1/7解析0错误）+README追加；证据 `tools\compat-wolf-embed\evidence\round28\`（h143-base/robust的result/OCR/截图/几何纯文本+截图，共约6MB）与审计 `H:\File\DeepSeek\gtbox-audit-20261223\evidence\hentaiusagi-h18740-wolf28-h-base\`/`...-wolf28-robust\`；日志 `H:\File\DeepSeek\gtbox-audit-20261223\logs\run-wolf28-H143-base.log`/`run-wolf28-robust.log`。
- **实际H基线确认**：`H:\Game\Other\GTBox\GTBox.exe` FileVersion1.87.43.0/ProductVersion1.87.43+7973c1b3…/SHA256 `6BBAAD139F354D560F67CE9E0870421BACF43704F9FB9199CB5B65017D609A91`；H PID15660/真实WOLF Game PID12196；fallback日志、子窗 **rect480,281,960×540**在Static内、宿主整窗OCR角色UI可读、Host/Game RespondingTrue；关闭 **gameGone=hostGone=mainForeground=1030ms**、`appAlive=True`、`mainAfter.visible=True/mainFg=True`、`residualGamePids=[]`、`oldHostsAlive=[]`；无残留。
- **健壮性实测**（实际H PID28212/真实Game PID24432，子窗0x2A0BEE；独立data/home；全程无debug并发/无复制/无额外备份）：
  - 初始/宿主最大化/还原/宿主移动到420,180再移回/覆盖层真实点击「强制重排」/「脱离窗口」后再「重新嵌入」各阶段：除detached外子窗均 **rect480,281,960×540 client960×540 relStatic152/141/152/141，inside=True/centered=True**；宿主最大化/还原、移动/移回后相对Static仍152,141；Host/Game RespondingTrue；游戏画面像素/相邻OCR读到角色UI（SAWATARI OKINA/136cm/所持金1000等；单次快照OCR偶稀疏，以像素对比+相邻OCR交叉）。
  - 像素对照（游戏960×540截图 RGB平均绝对差）：initial vs restored=0.40/255；maximized vs restored=0.00；moved-back vs restored=0.00；detached vs restored=0.89/255；forced-relayout/reembedded差≈37/255是游戏自身帧变化，OCR仍可读角色UI。
  - 真实鼠标点覆盖层中心(1546,216)→从66×46展开为 `1148,194,430,560`；UIA含`GTBOX·运行覆盖层 | 変態兎頭巾 | 原生嵌入·自定义/未识别引擎（通用文本） | 重新嵌入 | 脱离窗口 | 强制重排 | 截图 | 结束游戏 | 关闭宿主…`。
  - **Detach**：真实点击「脱离窗口」→子窗非嵌入顶层`0x2A0BEE rect80,80,960×540 parent0x0 style0x94CF0000`可见、respond=True、游戏截图与嵌入时画面几乎一致（0.89/255）；Detach外层960×540与裸启976×579差16×39px已如实记录（未做detach后鼠标输入/点击验证）。**Re-embed**：真实点击「重新嵌入」→归位480,281,960×540居中/OCR角色UI。
  - **关闭**：`gameGoneMs=593 / hostGoneMs=892 / mainForegroundMs=906ms`（已回主窗）；**robust脚本收尾瑕疵如实披露**：关闭后500ms脚本仍见`GTBox#28212`（host窗已消失，主窗/进程正在收尾）便把它当残留`Stop-Process`强杀，导致result.json `after.appAlive=False/mainAfter.visible=False/rect=0`为脚本清理假象，非H崩溃/退出；实际无提前强杀的基线runner对照证明正常关闭后appAliveTrue/main visible/fg、残0。最终Get-Process无GTBox/Game。
- **未验/风险**：高DPI>100%/多显示器、收起侧栏/校准宽度变化未测；Detach后鼠标/键盘输入未验；Kirikiri真机/其它WOLF版本/其它固定尺寸未知引擎未验；OCR偶单次漏识（以像素对照）；robust脚本收尾after字段不能作为关闭判据；WOLF真实目录仍仅WOLF自身写Game.ini（Round26记156B）。**未发现产品新bug，本轮不改产品。**

## 2. 真实 E:\Other\Game 未覆盖新样本 Round19（H1.87.43实际安装版直接注入；无副本/无额外备份/无debug/foreign污染）
报告 `docs\evidence\library-actual-triage19-2026-12-23.md`(20.2KB)；轻量证据 `tools\compat-library-triage5\evidence\round19\`（80,745B纯文本/28文件：summary-round19.json、isekai/eraemu关键日志与安全OCR，初始越界桌面混入OCR已剔除/脱敏，无PNG/缓存/副本）；新工具 `run-actual-generic18.ps1`（未改run-actual-host*）；外部`H:\File\DeepSeek\gtbox-audit-20261223\logs\r19-host-isekai.log`/`r19-host-eraemu.log`。H实际安装版SHA256 `6BBAAD13…9A91`；两H轮preexisting=[]/waited0、全时点foreignGtbox=[]。
- **① IsekaiNTRInn（PyInstaller/Python3.11 pygame；真实`E:\Other\Game\SLG\[SLG.官中] 異世界NTR旅館 ～恋人と妹が知らない間に奪われていく～\IsekaiNTRInn.exe` 13.8MB，目录3.788GB；H库未覆盖）——通过到标题/开始屏，无新P0/P1**：
  - H PID21332，t+3.05s游戏PID23232出现，t+8.04s嵌入`pygame` title`IsekaiNTRInn`；**初始t8检出rect320,109,1936×1119短暂超出宿主（子窗crop混桌面文本已作废）**；t16/t24/t32已归一 **rect328,195,1264×711 client1264×711 winAspect1.7778 rel8/85/8/64**；H日志客户区1.778/窗口1.730/启动1.778→按设计比例等比。
  - 归一后子窗 **luma145.72/147.04/145.82、std72.09/70.37/71.75、dark0.0179/0.0039/0.013、colors1476/1472/1496**；host整窗luma≈159.4–159.9/colors1381–1392；OCR读到标题`[SLG.官中] 異世界NTR旅館 ～恋人と妹が知らない間に奪われていく～`、`按任意键继续`、版本`v1.1.14`（中文OCR噪声有；t8 host为NOW Loading）；t24 own H完整干净帧、t16/t32 foreign0但采样瞬间前台为PowerToys/DSH桌面应用（注记）；游戏RespondingTrue CPU2.38→54.17→85.39→89.42s、**WS206.7→3128→5672→5670MB / 私有峰值6686MB**（加载重但回应正常，P2内存观察）；H RespondingTrue WS≈252MB。
  - 关闭 **gameGone=hostGone=mainForeground=1502ms**、回原ownPidTrue、残留0；真实游戏目录新改文件 **0**；仅到首屏，未按键/未运行Patcher/未验正文翻译；无P0/P1。
- **② ERAGame era-ntr-master（Emuera.NET 1.824 WinForms；真实`E:\Other\Game\合集\ERAGame\Other\era-ntr-master\Emuera.NET 1824+v22+EMv18+EEv53.exe` 3.01MB，目录0.066GB；H库未覆盖）——通过到Emuera文本开始屏，无新P0/P1**：
  - H PID21860，t+2.90s游戏PID14440出现，t+15.57s嵌入`WindowsForms10.Window.8.app.0.39490e2_r3_ad1` title`Emuera` **rect328,246,1264×610 client1264×610 winAspect2.0721 rel8/136/8/114**；H日志客户区2.074/窗口2.006/启动1.778→等比居中未拉伸；t8 H占位，t16/24/32/42全foreign0、own fg（t16游戏#14440/t24–42本H#21860）。
  - t16加载/警告屏 **luma26.81/std69.60/dark0.8435/colors65**，OCR显示Emuera警告`外衣1.webp/Replace.csv`等游戏资源缺失（样本自身警告，不阻止进入）；**t24/32/42稳定文本屏 luma17.9/std60.38/dark0.8995/colors87–88**（深色主题非黑屏，OCR可读约484–558字繁体中文），标题变`era淫妖蟲NTR (開發中)`，可读`淫妖蟲 / 本作品尚無遊戲性…`、`劇情開始、載入遊戲`等及Telegram/Discord链接文字（仅显示，未点未联网）；游戏RespondingTrue CPU56.77→60.92s、WS1100.5→240MB回落；H RespondingTrue。
  - 关闭 **gameGone=322 / hostGone=324 / mainForeground=324ms**、回原ownPidTrue、残留0；真实游戏目录新改文件 **1：`profile` 51,532B mtime11:20:58**（Emuera自身写；按规则未备份/未回滚/未编辑）；仅到欢迎/开始屏，未点进正文/翻译/存档；无P0/P1。
- **静态安全跳过（未运行）**：**OkazuMaker**——`玩前先看.txt`明确“游戏采用DLL注入模式，可能被杀软误杀”，GameCore含隐藏`version.dll`10.8MB+MelonLoader+`Mods/SuciTrans_MonoPlugin.dll`/缓存/字体，按未知DLL注入/可疑repack跳过；**八星帝HSP**——`游玩前说明.txt`自述系统被破解修改且`winmm.dll`易被杀软报毒、不保证二次传播，安全跳过。未选SiNiSistar2等，未测WOLF。两真实样本未进正文/翻译/存档/缩放；无人工目视。


## 3. 最终交付记录（2026-12-23 12:20）
- 提交 `347137e83b1d72aee07f5d9621f0b2479dccc8a6`（1.87.44；docs收尾提交后续补记）。**产品源码无改动**（仅7个版本号文件 + tools/报告/证据：`run-wolf-robust.ps1`/README、`run-actual-generic18.ps1`、round19纯文本证据、round28 WOLF健壮性证据、三份报告与发布说明）。
- H安装版（Setup来自干净347137e8）：GUI/CLI **1.87.44+347137e83b1d72aee07f5d9621f0b2479dccc8a6**；**H selftest 首次1514/1514 PASS exit0**（`h18744-selftest\logs\selftest-20261223-121609.log`，与1.87.43同产品源码）；H库**80条/失效0**；H发布UIA **95/95 PASS、6/6页、exit0**（`round48-uia-smoke-H18744`一次通过）。
- 产物：GTBox-1.87.44-Setup.exe **95,830,996B（91.4MB）**；zip **105,079,694B（100MB）**；瘦身排除docs/evidence。**H工作根dist已清旧1.87.43部件，只留1.87.44（1版）**；**镜像 `E:\LinShi\AI\DSH\软件\GTBox\dist` 已删最旧1.87.39，保留 1.87.40 / 1.87.41 / 1.87.42 / 1.87.43 / 1.87.44 共5版（前5版上限）**，最新1.87.44包已复制；镜像git随后ff-only到docs收尾；未push GitHub/未Release/未签名（公开最新仍v1.87.18）。
- 本轮真实验证：实际H1.87.43安装版真实WOLF基线+交互健壮性（最大化/还原/移动/移回/强制重排/脱离/重嵌）通过；真实新样本IsekaiNTRInn/ERAGame era-ntr-master直接注入通过；真实WOLF仅WOLF自写Game.ini、ERA自写profile；无副本/无额外备份/未改H真实库。H1.87.44最终仅H selftest首次/UIA/版本确认，未用最终H重跑游戏（产品源码与已实际H验证的1.87.43相同）。


## 4. GitHub 推送与 Release 更新记录（2026-12-23 12:42，用户明确授权）

- **GitHub Release 已公开**：`https://github.com/FunnyGold/GTBox/releases/tag/v1.87.44`（Release id `494017999`，`draft=false`，`prerelease=false`，`target_commitish=347137e83b1d72aee07f5d9621f0b2479dccc8a6`；tag `v1.87.44` 指向同一构建提交）。
- **上传资产（3/3，远端回查 size + SHA-256 digest 一致）**：
  - `GTBox-1.87.44-Setup.exe`：**95,830,996 字节**，SHA-256 `39473d88d7b973e2e0789e089199fef15ae2bde8ff52c94340c8740c16d1fda7`；
  - `GTBox-1.87.44-win-x64.zip`：**105,079,694 字节**，SHA-256 `2c661eb753916b9fc64450dd4d45a682e21f31bdbc1cde238ad2e5b304515c48`；
  - `gtbox-update.json`：**10,457 字节**，SHA-256 `27e14bbcf651aa1c172a35f7d9492a98e717a091ad57aeb0583cedcf7f6b938b`。
- **推送**：镜像 `origin https://github.com/FunnyGold/GTBox.git` `main` 由远端旧 `d277c747…`（v1.87.18）经 `git push --force-with-lease` 更新到已验证构建提交 `347137e8…`（旧 main 仍由 tag `v1.87.18` 保留）；随后本次发布记录文档提交快速前进推送到 `main` 最新。释放前 `release_github.py 1.87.44 docs/release-notes-1.87.44.md` exit0，创建 draft→上传→回查→公开；未执行签名/证书。公开最新版本更新为 **v1.87.44**。
