# Round134 证据（注入主线，T4-E）：TMP CJK fallback 真机 A/B 验证——部署后缺失中文字形恢复（1.88.85，无产品改动）

日期：2026-12-30 11:5x–12:0x（Asia/Shanghai）
轮次：Round 134（goal round 137；承接 Round133；非推送节点，**下一轮 Round135 推送节点**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r278-t4e-tmp-runtime`
版本：产品保持 **1.88.85**（`da59ab17dbe4d520a6e2595b85df473e2385888a`，无代码改动；H 安装 `1.88.85+da59ab17dbe4d520a6e2595b85df473e2385888a`）
性质：**注入主线（T4-E 边界）**：补齐 Round132 只做部署+health 的缺口——在 Bastion 工作副本上做 **A/B 真机对照**：A 部署 `GtboxTmpCjkPoc2.dll` + `--tmp-cjk-font C:\Windows\Fonts\NotoSansCJK-Regular.otf`，B 以 `--tmp-cjk-font none` 关闭并移除插件后重跑；核对 BepInEx 日志、OCR 与真实 LocalLow 快照还原。

## 1. 准备与插件部署（A）
- 审计脚本 `r278-t4e-tmp-runtime\run-tmp.py`（绝对路径；工作副本=复制 `r127-unity\copies\bastion-run` → `work\game`；隔离 GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE；离线源 `gtbox-compat-20261221\other\offline\xunity-bepinex5`）。
- `gtbox-cli.exe xunity --prepare --game work\game --force --from <离线源> --port 18791 --tmp-cjk-font "C:\Windows\Fonts\NotoSansCJK-Regular.otf"` → **exit 0**（`evidence\prepare-tmp.out.txt`）：
  - 备份（游戏文件夹内）：`work\game\_gtbox_backup\xunity-20261230-120406-131`；BepInEx 从本地复制 4 项；XUnity `--force` 重装；字体 Microsoft YaHei；`TMP中文字体fallback：已部署（字体 NotoSansCJK-Regular.otf；仅Unity/TMP兼容版本生效，失败fail-open不崩）`；导出 16 条译文；健康检查 `体检结果：基础组件齐全`。
  - 插件 DLL `BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll` SHA-256 `9eef8cf876ae6f83b6a8f0997ed2e9fab0d1b8742e28411c3fed048a037fc3d8`，与仓库内嵌资源 `src\GTBox.Core\Resources\GtboxTmpCjkPoc2.dll` 一致；`font-path.txt` = `C:\Windows\Fonts\NotoSansCJK-Regular.otf`（含换行）；插件目录存在。
- 独立 `xunity --health --game work\game` → **exit 0**，显示 `TMP中文字体fallback：已部署（字体 NotoSansCJK-Regular.otf…）`。

## 2. A：部署 TMP fallback，启动 Bastion（`runA`）
- 启动 `xunity-serve --game work\game --port 18791`（pid 45352）与 `work\game\Bastion.exe`（pid 44568）。主窗口 `hwnd=9638732 / title=Bastion / cls=UnityWndClass / rect=[0,0,1920,1080]`；`Chainloader startup complete`、`Loaded XUnity.AutoTranslator` 与 `[TmpCjkPoc2] after text update` 均出现；游戏 WM_CLOSE **exit 0**。
- `evidence\bepinex-runA.log`（2892B）含 **10 行** `[TmpCjkPoc2]`：
  - `v0.3.0 font path source=plugin-dir font-path.txt path=C:\Windows\Fonts\NotoSansCJK-Regular.otf`
  - `probe FontEngine.LoadFontFace(path,90)=Success (0) size=16558780`
  - `font accepted: family=Noto Sans CJK style=Regular pointSize=90`
  - `OS dynamic Font created: Noto Sans CJK SC`
  - `Harmony patched UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace with fail-open prefix`
  - `TMP_FontAsset.CreateFontAsset(osFont)=ok patchCalls=2 patchSuccess=2`
  - `dynamic TMP_FontAsset: GTBoxPoc2CjkFallback face=Noto Sans CJK/Regular pointSize=90 atlas=1024x1024`
  - `fallback registered: globalAdded=1 fontTables=5 textsUpdated=6 why=awake`
  - **`after text update: updated=6 missingChars=0 fallbackCharacters=9 patchCalls=5 patchSuccess=5`**
  - `scene loaded: main menu`
  - 统计：`[Error` 0、`[Warning` 2（均为既有 HarmonyX/XUnity `TMP_Text_SetCharArray_Hook` 警告）、`missing glyph` 0、`[Chelsea SDF]` 0。
- 截图 `evidence\bastion-tmpA.png`（1920×1080，mean 24.1 / std 37.8；已用 HWND_TOPMOST 确保前台不被遮挡）与 `bastion-tmpA-bottomleft-crop3x.png`。
- Windows OCR（zh-Hans-CN，`bastion-tmpA.ocr-zh-Hans-CN.txt`）全文：
  `新 游 戏 The looming shape Of the Bastion is finally in sight. TWO brothers sta n d ready tO unlock its many doors and unseal the mysteries Of this fO rg Otte n place... 显 示 模 式 ： 退 出 全 屏 窗 口 画 廊 高 分 榜 制 作 人 员 v6d`
  - 低位 box：`243,961 显 示 模 式 ：`、`256,1004` 附近的 `全 屏 窗 口`（与历史 g7 验收的缺字两项一致）；菜单 `新 游 戏 / 退 出 / 画 廊 / 高 分 榜 / 制 作 人 员` 亦为中文。
  - 说明：本轮对左下角裁剪图单独跑 Windows OCR 得到 `0`（未识别出字），但全屏 OCR 已清晰读出 `显示模式：`/`全屏窗口` 与坐标；证据以全屏 OCR 及截图为依据。
- 后端 runA（`xunity-serve-runA.out.txt`）：`命中 High Scores → 高分榜 [3/3]`、`命中 Gallery → 画廊 [3/3]`、`命中 Quit → 退出 [3/3]`、`未命中 The looming shape …`、`未命中 v6d`、`未命中累计 3`。

## 3. B：`--tmp-cjk-font none` 关闭并移除插件后的对照（`runB`）
- `gtbox-cli.exe xunity --install --game work\game --force --from <离线源> --port 18791 --tmp-cjk-font none --no-backup` → **exit 0**：`TMP中文字体fallback：已关闭（--tmp-cjk-font none，不部署；已移除先前部署的 GtboxTmpCjkPoc2.dll、font-path.txt）`；插件目录不存在；独立 `--health` → **exit 0**，显示 `TMP中文字体fallback：未部署（可用 xunity --install 部署）`。
- 启动相同的 `xunity-serve`（pid 13168）与 `Bastion.exe`（pid 46356）：主窗口 `hwnd=9704268 / Bastion / UnityWndClass / 1920×1080`；`Chainloader startup complete`、`Loaded XUnity.AutoTranslator` 出现；WM_CLOSE **exit 0**。
- `evidence\bepinex-runB.log`（1524B）：`[TmpCjkPoc2]` **0 行**；`[Error` 0、`[Warning` 2（既有 XUnity/TMP Hook 警告）、`missing glyph` 0、`[Chelsea SDF]` 0。
- 截图 `evidence\bastion-tmpB.png`（mean 24.0 / std 37.6，同一分辨率/同一前台方法）。
- OCR 全文（`bastion-tmpB.ocr-zh-Hans-CN.txt`）：
  `新 游 戏 The looming shape Of the Bastion is finally in sight. TWO brothers sta n d ready tO unlock its many doors and unseal the mysteries Of this fO rg Otte n place... 退 出 画 廊 高 分 榜 制 作 人 员 v6d`
  - **缺少 `显示模式：` 与 `全屏窗口`**；左下角裁剪 3× 的 OCR（`bastion-tmpB-bottomleft-crop3x.ocr-zh.txt`）为 `000 口 0 退 出 @000`（该区域在无 fallback 时呈缺字/方框形状，仅 `退 出` 可辨）。
- 后端 runB：`未命中累计 1`（High Scores/Gallery/Quit 等已在上轮/文件缓存中，无新增请求；不影响字形对照）。

## 4. 防护、清理与状态
- **真实 LocalLow 保护**：运行前对 `C:\Users\Administrator\AppData\LocalLow\Impy\Bastion` 做文件快照（4 文件：awards.sav 49B `B5E3C878…`、Player.log 16093B `23C5DE6A…`、Player-prev.log 16101B `0015FA3A…`、settings.sav 50B `9416F77C…`）；A+B 两次运行后恢复快照并哈希比对 **`localLowRestoredSame=True`**（4/4 同 sha256/size），工作副本与快照目录随后删除。说明：前几轮（Round130/133 等）直接启动了同一游戏，真实 LocalLow 的 settings.sav/Player.log 已被这些轮次更新过（时间戳 11:34–11:35）；本轮未回退历史状态，但从此轮起改为“运行前快照→运行后还原”。注册表无 Bastion/Impy 相关键（`HKCU\Software` 未检出）。
- 两轮游戏均 WM_CLOSE exit 0；`Bastion.exe`/`gtbox-cli.exe`/`UnityCrashHandler64.exe` 残留 0；工作副本已删除；原 `r127-unity\copies\bastion-run` 未动（315 文件/157,302,130B、无 `_gtbox_backup`）；总耗时 52.2s（不含构建）。
- 首次截图因其他前台窗口遮挡，OCR 抓到的是桌面内容；已留档到 `r278-t4e-tmp-runtime\evidence-badcapture-run1`（不用于结论），随后在截图前加 `SetWindowPos(HWND_TOPMOST)` 后重跑，以上 A/B 为最终干净结果。

## 5. 门禁与状态
- 产品保持 **1.88.85**（`da59ab17…`）；H `1.88.85+da59ab17dbe4d520a6e2595b85df473e2385888a`；Debug **1786/1786**、H **1785/1785** 复用 Round133 门禁（本轮无代码改动）。
- 三游戏清单一致（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- E dist 1.88.81–1.88.85；G/E 着手同步（Round134 docs 提交后 G/E clean）；**未 push**；远端 main 仍 `bb9d1ff78b4cbd5fc79c3412659dc4bfa699c2cf`；提交后本地/E 领先 **15** 提交；无残留进程；共享任务无 in_progress。

## 6. 结论与下一步
- 结论：**1.88.85 安装版 `--prepare --tmp-cjk-font <Noto Regular>` 实际部署 → Bastion 真实启动 → 插件加载/字体探测/Harmony patch/TMP fallback 注册 → `missingChars=0 fallbackCharacters=9 patchCalls=5 patchSuccess=5` → 原先缺字的 `显示模式：`/`全屏窗口` 在 OCR 中正确显示；以 `--tmp-cjk-font none` 关闭后这两项重新缺失（裁剪 OCR 为 `口/000`）**——TMP CJK fallback 的部署+实际字形恢复闭环本轮补测通过（仅 Unity 2021.3.13f1/TMP 1.4.0/BepInEx 5.4.23.2/XUnity 5.6.1/Bastion 单样本、主菜单单帧；未进设置页/剧情；其它版本仍按 fail-open，未验证）。
- 下一步 **Round135（工作轮；goal round 约 138）推送节点**：核对 G/E clean、ff 同步、`git ls-remote` 远端 main；从 E `git -C E push origin main`（将含 Round125 之后全部文档提交与 1.88.82–1.88.85 等产品提交）；不创建 Release/不打 tag/不签名；推送后记录远端新 SHA 与范围到新证据文档，更新 README/交接/目标/路线图/P0/计划并 commit 同步 E（该记录提交留待 Round145 再推）。证据：本文件。
