# Bastion TMP POC2 配置闭环补验：插件旁 `font-path.txt` 有效 Noto OTF（无 env）成功到 New Game 剧情（2026-12-23）

> task-172；已加载并遵循 skill `ponytail`：本轮**无代码改动**，仅补齐 task-168 留下的“插件旁配置指向有效字体”的成功全流程验证，并更新 tools README/本报告；未改产品/版本、未 commit/push/Release/签名、未联网、未碰原件/H 数据、未复制大字体进仓库。全程隔离副本 `bastion-font-poc`（硬化的 v0.3.0 DLL `GtboxTmpCjkPoc2.dll` 15360B，H1.87.38 阶段）。

## 0. 结论摘要

| 项 | 本轮实测 |
|---|---|
| 配置方式 | **未设置 env `GTBOX_TMP_CJK_FONT`**（执行前 `Remove-Item Env:GTBOX_TMP_CJK_FONT`，进程无该变量）；在隔离副本插件 DLL 同目录写 `BepInEx\plugins\GtboxTmpCjkPoc2\font-path.txt`，内容仅一行 `C:\Windows\Fonts\NotoSansCJK-Regular.otf`；XUnity 配置 `OverrideFontTextMeshPro=`/`FallbackFontTextMeshPro=` 仍为空未改。 |
| 启动/校验日志 | `source=plugin-dir font-path.txt path=C:\Windows\Fonts\NotoSansCJK-Regular.otf` → `probe FontEngine.LoadFontFace(path,90)=Success (0) size=16558780` → `font accepted: family=Noto Sans CJK style=Regular pointSize=90` → `Harmony patched UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace with fail-open prefix` → `TMP_FontAsset.CreateFontAsset(osFont)=ok patchCalls=2 patchSuccess=2` → `dynamic TMP_FontAsset: GTBoxPoc2CjkFallback face=Noto Sans CJK/Regular pointSize=90 atlas=1024x1024` → `fallback registered: globalAdded=1 fontTables=5 textsUpdated=6 why=awake` → `after text update: updated=6 missingChars=0 fallbackCharacters=23 patchCalls=5 patchSuccess=5`；场景 `main menu` → `intro`。**闭环确认：插件旁配置有效路径成功启用，不再只是 env 正路径。** |
| New Game 剧情 OCR（t=40.6/48/56/64 四帧） | 四帧一致：`〔 C3T 译 〕 Ben: Oh. Well, there it Skip`。对比旧 tofu 基线 `囗 囗 DBen: 囗 gT 囗 囗 O Well, there it is. GTc 工 ]S ki`：**缺字方块 `囗`/`Ü` 全部消失**，`Ben:`、`Oh. Well, there it is.`、`Skip` 英文可读，`【GT译】` 标记已渲染（Windows OCR 将小号中文/GT 误识为 `C3T 译`/变体，属 OCR 小字误差，不是缺字；本模型无图像输入，未人工目检）；四张 `shot-t40/48/56/64.png` 79,774B 保留。 |
| 关闭/异常/隔离 | `afterClose {"alive":false,"exitCode":0,"waitedSeconds":0.4}`；`final {"gameAlive":false,"gameExitCode":0,"backendAlive":false}`；BepInEx **0 Error、0 条插件 Warning**（仅 2 条既有 HarmonyX/XUnity `TMP_Text_SetCharArray_Hook3` Warning）；无残留 Bastion/后端进程；wrapper `RESTORE real_exists=True orig_left=False`，真实 LocalLow 原文件时间/大小未变（`awards.sav` 49B 00:14:57、`Player.log` 15580B 00:49:19、`settings.sav` 50B 00:49:09）；`Impy` 下仅 `Bastion`，无 `orig` 残留。 |
| 可选 env 优先级快验 | 保留有效 `font-path.txt`，另设 env `GTBOX_TMP_CJK_FONT=C:\Windows\Fonts\GTBoxNoSuchEnvRegular.otf`（不存在）：日志 `source=env GTBOX_TMP_CJK_FONT path=...GTBoxNoSuchEnvRegular.otf`（**没有**用 config 的 Noto）→ 唯一 `Warning font rejected: file not found ...; POC disabled (fail-open)`，无 Harmony/CreateFontAsset 行；游戏正常到主菜单（OCR `〖 GT 译 〗 N ew …`），`afterClose exit=0/0.4s`，0 Error、1 条插件 Warning。证明 **env 优先于 font-path.txt**（随后已清除该 env，插件旁有效配置保持不变）。 |

## 1. 本轮运行

- 隔离副本：`E:\Downloads\DeepSeek\gtbox-compat-20261221\new-unity-xunity\bastion-font-poc`，硬化的 `GtboxTmpCjkPoc2.dll`（v0.3.0，15360B）；独立后端数据 `data-tmp-font`（重建路径 ID 后注入 r4 项目 234 条/31 译）；H1.87.38 阶段 CLI 副本 `bin\gtbox-r20.exe` 后端 18821；全新隔离 LocalLow（`run_with_fresh_locallow.py --backup evidence\tmp-font-localconfig\locallow-localcfg-b --fresh ...\locallow-localcfg-f`）。
- 主验证命令（tools 目录，env 已清）：
  `python run_with_fresh_locallow.py --backup ...\locallow-localcfg-b --fresh ...\locallow-localcfg-f -- python run_e2e.py --cli ...\bin\gtbox-r20.exe --game ...\bastion-font-poc --data ...\data-tmp-font --out ...\evidence\tmp-font-localconfig\run-localconfig --port 18821 --times 16,21,25,30,35,40,48,56,64 --actions "21:click:1145,792;30:click:205,80;40:click:1125,832" --close-at-end --wait-after-close 6`
- 时间线 OCR：t16 警告页（`〖 GT 译 〗 Attention! …` 标题带标记、正文仍英文，与之前一致）；t21/25 主菜单；t30/35 New Game 面板；**t40.6/48/56/64 剧情**（4 帧相同）；`afterClose`/`final` 正常；无主菜单/UGUI 回归。
- 可选 env 优先级快验命令（env 指向无效路径，config 仍有效）：同样 wrapper + run_e2e，times `16,21,25`、actions `21:click:1145,792`，out `run-env-priority`；日志 `source=env ...` → 文件不存在 fail-open、1 插件 Warning、游戏到主菜单正常退出（`0 Error`）。

## 2. 证据索引（`new-unity-xunity\evidence\tmp-font-localconfig\`）

- `logs\LogOutput.run-localconfig.log`（主验证完整 BepInEx 日志；0 Error、0 插件 Warning、2 既有 Warning）、`logs\run-localconfig.out`；
- `run-localconfig\summary.json`、`shot-t16/21/25/30/35/40/48/56/64.png`、`shot-t*.ocr-zh-Hans-CN.txt` / `shot-t*.ocr-en-US.txt`；
- `logs\LogOutput.run-env-priority.log`、`logs\run-env-priority.out`、`run-env-priority\summary.json`（env 优先级快验）；
- `locallow-localcfg-b/f`、`locallow-envprio-b/f`（隔离备份/fresh LocalLow；真实 LocalLow 未写）；
- 插件旁 `bastion-font-poc\BepInEx\plugins\GtboxTmpCjkPoc2\font-path.txt` 现为有效 Noto 路径（隔离副本内；未复制到仓库，不含字体文件）。

## 3. 更新/未验

- **更新**：`tools\compat-new-unity-xunity\README.md` 追加 task-172 小节（本轮唯一仓库改动）；`tools\compat-new-unity-xunity\tmp-font-poc\README.md` 注明插件旁 `font-path.txt` 有效路径已真机闭环；本报告。**无源码/DLL 改动**（v0.3.0 15360B 为 task-168 已验证产物）。
- task-168 未验项仍保留：hook 内部异常回退/Harmony 目标缺失/非 Regular/大小/重解析点拒收未逐一真机诱导（代码已 try/catch/fail-open）；仅 Bastion 隔离副本 Unity 2021.3/TMP 1.4.0/BepInEx 5.4.23.2/XUnity 5.6.1 实测，其它版本/平台未验；警告正文仍英文（XUnity 翻译管线问题，字体不解决）；OCR 中文小字不完美、未人工目检截图；POC 仍 experimental opt-in，不接主产品默认，不捆绑/分发任何字体（Noto 为系统 OFL 字体，仅路径引用）。
- 产品化评估见 `docs\evidence\bastion-tmp-font-hardening-2026-12-22.md` §4（保持 opt-in 实验工具、用户自备 OFL Regular 字体、不捆绑微软商业字体、集成/卸载/版本检测/风险与支持矩阵）。
