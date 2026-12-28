# Round91 证据：真实 HeNTeRia 加密包（RGSSAD v3）进入新游戏并打开 F8 作弊面板（1.88.60，无代码变更）

日期：2026-12-29（Asia/Shanghai）
版本：1.88.60（无 bump；本地构建，未 push/未 Release/未签名）
审计根：`H:\File\DeepSeek\gtbox-audit-20261224\r234-rgss-archive-panel`

## 1. 目的与规则
- 上一轮（Round90）已在真实 `HeNTeRia Chronicles` 的 `Game.rgss3a`（RGSSAD v3）上验证 `RgssCheats`/`RgssFontFix` 安装、启动到标题与卸载还原；本轮补 **进入新游戏→打开 F8 面板→交互** 的真实加密包运行时验证。
- 样本：`E:\Other\Game\F95Zon\RPG\[RPG] HeNTeRia Chronicles Chap.1`（非「魔女」）。
- 规则：仅在游戏文件夹内建 `_gtbox_verify_r234` 临时副本/隔离数据（`GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA` 均在其内；备份也在该文件夹内）；结束删除副本；原目录不改。
- 原目录：`Game.ini` SHA-256 `AB241AF5…`、`Game.rgss3a` `000BEA0A…`、292 文件。

## 2. 场景静态分析（只读解包原包到审计目录）
- `gtbox-cli archive --file <原Game.rgss3a> --unpack r234-rgss-archive-panel\unpack-orig` 成功：1250 文件、`Data\Scripts.rvdata2` 156,582B、132 段脚本（导出到 `r234-rgss-archive-panel\scripts`）。
- 标题为 `Scene_Title` + 自定义 `V's Animated Title Screen`（`Command_Window_Activate_Time = 50` 帧；`Play_Splash_Movie=false`、`Play_On_New_Game=false`）。
- `Window_TitleCommand`：命令顺序 New Game / Continue / Shutdown；仅当 `Dir.glob('Save*.rvdata2')` 存在时默认选 Continue。副本根目录无 `Save*.rvdata2`，因此默认选中 New Game；`Enter` 即进入新游戏。
- 新游戏后是 `Shady Duck` 开场对话（多页消息）；`Scene_Map#update` 中 F8 需要 `!$game_message.busy?`，对话未结束时 F8 被忽略。

## 3. 真实加密包 F8 面板实测（`r234_panel_test.py`）
- 安装 H CLI 1.88.60：`cheat --apply --god` exit0，`已安装 RGSS 作弊脚本（加密包 v3）：Data\Scripts.gtbox.rvdata2（F8 呼出面板）`。
- 启动副本：PID 48912，窗口 `HeNTeRia Chronicles (update 6 20$+ ver.)`，客户区 **544×416**。
- `00-title`：OCR 读到 HeNTeRia 标题画面（含 `Continue` 等）；`01-after-enter` 空白（转场）；随后批次 0–3 OCR 读到 Shady Duck 对话：`Hello!`、`Today, we're running a special offer...`、`an experimental lollipop...`、`We'll talk about the possible side effects later.`；这 4 批后按 F8 均未打开面板（消息 busy）。
- 批次 4（再推进 4 次 Enter，对话结束）后按 F8：`PANEL_OPENED at batch 4`。
  - 面板 OCR（2x/4x）读到全部 12 项：`金钱 +10000`、`全员恢复`、`无敌：开`、`穿墙：关`、`不遇敌：关`、`移速：1x`、`物品 / 武器 / 防具`、`技能`、`开关`、`变量`、`传送（地图）`、`关闭`；状态窗读到 `金钱：…`、`地图：…`、`GTBox 1.3.0`（OCR 近似 1.3.9；地图/坐标数字不稳定，不据此断言精确坐标）。
- `04-gold`（Enter）：状态栏 4x `en-US` OCR 读到 **`: 10000`**（加金钱前 `02-batch-04-f8` 状态栏无 10000），面板主项仍 `无敌：开/穿墙：关`。
- `05-god-off`（Down×2 → 无敌，Enter）：OCR 读到 `敌：关`/（光标高亮遮挡“无敌”二字全形）；`06-noclip-on`（Down → 穿墙，Enter）：OCR 读到 `无敌：关`、`墙：开`（“穿”被光标高亮遮挡）；结合后续无遮挡帧可确认 `无敌：开→关`、`穿墙：关→开`。
- Esc 关闭（`07-back-main`、`08-closed` OCR 为空/转场）；再按 F8 的 `09-reopen` OCR 为地图场景文字，**未确认第二次面板重开**（不宣称）。
- `PostMessageW WM_CLOSE` → 游戏 exit 0。
- `cheat --remove` → `加密包已从备份还原；Game.ini 已从备份还原`。
- `CLEANUP verifyExists False origIniSame True origArcSame True origFilesSame True origFiles 292`：临时副本/数据/备份已删除，原 `HeNTeRia` 目录 292 文件与哈希未变；无残留进程。
- 证据文件：`r234-rgss-archive-panel\panel-summary.txt`；截图/OCR 在 `r234-rgss-archive-panel\panel\`（`00-title.png`、`02-batch-04-f8.png`、`04-gold.png`、`05-god-off.png`、`06-noclip-on.png` 及 2x/4x 裁剪/OCR）。

## 4. 结论与边界
- 真实 `RGSSAD v3` 加密包上，`RgssCheats` 的 ruby 注入脚本经加密包新增 `Data\Scripts.gtbox.rvdata2` 后，在真实 RGSS 运行时进入新游戏并打开 F8 面板；面板中文项、状态条、加金钱、无敌/穿墙切换均由 OCR 确认真实生效。
- 未验证第二次 F8 重开、开关/变量/传送列表的真实交互（上一轮 sayoko 松散包已验证）；F8 在消息忙碌时被忽略符合设计；未做字体像素/OCR 缺字 A/B；未翻译/未改原游戏内容。
- 本轮无产品代码变更/版本 bump；H/镜像文档提交后同步。
