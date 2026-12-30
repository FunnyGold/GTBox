# Round138 证据（注入主线，T4-E）：Unity Mono 第二样本矩阵——A Small Village v0.7（Unity 2019.1.0f2）`--check → extract → --prepare → --play → --sync → 补译 → --play` OCR 闭环（1.88.87，无产品改动）

日期：2026-12-30 13:1x–13:2x（Asia/Shanghai）
轮次：Round 138（goal round 141；承接 Round137；非推送节点，下一节点 **Round145**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r282-t4e-mono-matrix`
产品：保持 **1.88.87**（`37afd7826b24dbb8f0b8606c4d54b2ad7f98b0b3`，无代码改动）；H 安装 `1.88.87+37afd7826b24dbb8f0b8606c4d54b2ad7f98b0b3`
性质：**注入主线（T4-E 版本矩阵）**：把 Bastion（Unity 2021.3.13f1）上验证的 `--prepare`/`--play`/`--sync`/TMP 部署链路扩到第二个 Unity Mono 样本——`A Small Village v0.7`（Unity **2019.1.0f2**，TMP 1.4.0）；验证安装、XUnity 加载、运行时未命中回填、补译导出、重启 OCR 中文的完整闭环，并如实记录旧 Unity 样本上 TMP fallback 插件的日志差异。

## 1. 样本与审计设置
- 样本：`E:\Other\Game\合集\NTRMAN合集\A Small Village_v0.7`（186 文件 / **267,839,444B**；无 BepInEx、无 `_gtbox_backup`）；复制到 `r282-t4e-mono-matrix\work\game`（原件不动，结束核对仍 186/267,839,444B、hasBackup=false）。
- 审计脚本 `r282-t4e-mono-matrix\run-matrix.py`（绝对路径；隔离 `GTBOX_DATA_DIR`/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE；离线源 `gtbox-compat-20261221\other\offline\xunity-bepinex5`；TMP 字体 `C:\Windows\Fonts\NotoSansCJK-Regular.otf`）。
- 真实 LocalLow 保护：运行前快照 `C:\Users\Administrator\AppData\LocalLow\NTRMAN\A Small Village`（4 文件：Player.log/Player-prev.log/Unity/...），结束后恢复并哈希比对 **`localLowRestoredSame=True`**（同时不影响 NTRMAN 下其它游戏目录）。

## 2. 流程与结果（总耗时 64.5s）
1. `xunity --check --game work\game`（安装前）→ **exit 3**：①BepInEx 没装 ②XUnity 没装 ③译文表不存在；`TMP中文字体fallback：未部署（尚未安装 BepInEx）`（`check-before.out.txt`）。
2. `extract --game work\game` → **exit 0**：项目 `work\game\game.zh-CN.gtbproj`，**100 段**、已译 0（`extract.out.txt`）。
3. `xunity --prepare --game work\game --force --from <离线源> --port 18791 --tmp-cjk-font "C:\Windows\Fonts\NotoSansCJK-Regular.otf"` → **exit 0**（0.74s）：备份在游戏内 `_gtbox_backup\xunity-20261230-131822-749`；BepInEx 从本地复制 4 项；XUnity 重装；`TMP中文字体fallback：已部署（字体 NotoSansCJK-Regular.otf…）`；导出 0 条（提示 `一键准备完成：组件齐全、暂无译文（请先翻译后重跑）…`）；独立 `xunity --health` → **exit 0** `体检结果：基础组件齐全`（Mono；winhttp.dll；doorstop target 存在；BepInEx 5.4.23.2；XUnity 3 插件；TMP已部署）。
4. **`--play` run1**（`gtbox-cli.exe xunity --play --game work\game`，自动读配置端口 18791）：play pid **16800**；输出 `项目：game（100 条，可用译文 0 条）`、`XUnity 后端已启动：http://127.0.0.1:18791/`、`游戏 PID=27540`；主窗口 `hwnd=2234106 / title=A Small Village / cls=UnityWndClass / rect=[320,165,1600,915]`（1280×750，非全屏）。
   - BepInEx 日志（`bepinex-run1.log`）：`Running under Unity v2019.1.0.2698131`；`Version of TextMesh Pro: 1.4.0.`；`Loaded XUnity.AutoTranslator into Unity [2019.1.0f2] game.`；3 plugins to load 含 `[GTBox TMP CJK Font POC2 (hardened) 0.3.0]`；`Chainloader startup complete`；无 `[Error`。
   - **TMP 插件日志边界**：此 2019.1 样本只出现 `Loading [GTBox TMP CJK Font POC2 (hardened) 0.3.0]`，**没有** Bastion 上的 `[TmpCjkPoc2]` 运行日志（0 行，无 `fallback registered`/`after text update`）；游戏正常启动且无报错。结论：TMP fallback 的“实际字形恢复”目前只在 Bastion（Unity 2021.3.13f1/TMP 1.4.0）验证；2019.1 样本上部署成功但插件未输出运行日志，不宣称生效（旧 Unity 兼容性待查）。
   - 截图为窗口矩形裁剪 OCR（`smallvillage-run1-win.png` 1280×750；mean 93.3/std 53.9）：`Small Village … NEW GAME CONTINUE SETTINGS SCENE GALLERY … CREDITS EXIT Copyright 2019 NTRMAN, All Rights Reserved`（英文，未译）。
   - 自动缓存：`autogen-run1.txt` 43 条键（`SCRIPT NAVIGATOR`、`Select a script to play`、`CG GALLERY`、`CLOSE`、`RETURN`、`Confirmation message.`、`YES`、`NO`、`EXTERNAL SCRIPTS`、`Q.LOAD`、`LOAD`、`SAVE`、`QUICK LOAD`、`BASIC`、`TEXT`、`SOUND`、`BASIC SETTINGS`、`Language`、`English`、`Screen mode`、… 以及菜单 `NEW GAME/CONTINUE/SETTINGS/EXIT/CREDITS` 等）；play 收尾 `游戏已退出（exit 0）；后端已停止。命中 0 次，未命中 43 次。`
5. `xunity --sync --game work\game` #1 → **exit 2**：`读入 5 个文件、43 条缓存条目，匹配 0 条，回填新增 18 条（项目共 118 条）。已导出 0 条译文 → …\GTBox.txt；还有 118 条待译…`——import/保存成功（100→**118** 段，auto 18），exit 2 仅因当前已译 0 条导致导出 0；自缓存占位已清理。**语义记录**：`--sync` 在“导入成功但导出 0 条”时返回 2（与 `--export` 的 count>0?0:2 一致），调用方需按“已保存项目”而非只看退出码。
6. **审计测试补译（隔离工作副本 `.gtbproj`，非翻译服务/UI 产物）**：按首启 autoGen 键匹配项目片段，写入 9 个唯一菜单键（共命中 **12 段**，因 SETTINGS/EXIT 等原文重复）：`NEW GAME→新游戏`、`CONTINUE→继续`、`SETTINGS→设置`、`CREDITS→制作人员`、`EXIT→退出`、`LOAD→读取`、`YES→是`、`NO→否`、`CLOSE→关闭`。
7. `xunity --sync` #2 → **exit 0**：`读入 5 个文件、0 条缓存条目，匹配 0 条，回填新增 0 条（项目共 118 条）。已导出 9 条译文 → …\GTBox.txt；还有 106 条待译…`；项目已译 12 段（9 行导出，`GTBox-after-sync2.txt` 9 条）。
8. **`--play` run2**：play pid **28868**；`游戏 PID=27600`；窗口 `hwnd=1054498 / A Small Village / UnityWndClass / [320,165,1600,915]`；XUnity 加载同上；窗口裁剪 OCR（`smallvillage-run2-win.png`，mean 77.4/std 45.9）：
   `Small Village … 新 游 戏 继 续 设 置 SCENE GALLERY … 制 作 人 员 退 出 Copyright 2019 NTRMAN, All Rights Reserved`
   - OCR 命中补译：`新游戏 / 继续 / 设置 / 制作人员 / 退出`（5/9 出现在主菜单；LOAD/YES/NO/CLOSE 是对话框/其它界面文本，未出现在主菜单单帧）；`SCENE GALLERY`（未在补译映射内，保持英文）。
   - 后端 run2 输出：`命中 0 次，未命中 34 次`（主菜单这些中文由导出文件 `GTBox.txt` 直接提供，XUnity 未再请求后端；其余 34 个未译键仍请求后端并 miss）。收尾 `游戏已退出（exit 0）；后端已停止。命中 0 次，未命中 34 次。`
9. 两轮游戏均 WM_CLOSE → `--play` **exit 0**；`A Small Village.exe`/`gtbox-cli.exe`/`UnityCrashHandler64.exe`/`UnityCrashHandler32.exe` 残留均 **0**；工作副本与 LocalLow 快照删除；原样本未动（186/267,839,444B、无 `_gtbox_backup`）。

## 3. 边界 / 踩坑
- **Unity 版本矩阵**：Bastion=2021.3.13f1（TMP fallback 运行日志 10 行、missingChars=0）；本样本=**2019.1.0f2**（BepInEx 5.4.23.2 + XUnity 5.6.1 加载/菜单翻译/OCR 通过；TMP 插件被 BepInEx 列为加载但无 `[TmpCjkPoc2]` 运行日志，不宣称 TMP 修复在 2019.1 生效）。
- 窗口非全屏 1280×750（rect 320,165–1600,915）：首次全屏 OCR 混入桌面文字（`evidence-uncropped-run1` 留档，不用于结论）；改为按窗口矩形裁剪后 OCR 得到最终干净结果。
- `--sync` 在导入成功但导出 0 条时 exit 2；`--prepare` 无译文时提示“暂无译文（请先翻译后重跑）”；`extract` 只得到 100 段（项目无预翻译，全部运行时补漏）。
- 主菜单单帧、仅 9 个键测试译文（审计数据注入，未接真实翻译服务）；未进设置/对话页；`--play` 的 Ctrl+C/端口冲突未在本样本复测；Bastion 已覆盖。
- 补译是审计脚本直接写工作副本 `.gtbproj`（模拟用户在 GTBox 中补译），不是 GTBox UI 操作。

## 4. 门禁与状态
- 产品保持 **1.88.87**（`37afd782…`，无代码改动）；H `1.88.87+37afd7826b24dbb8f0b8606c4d54b2ad7f98b0b3`；Debug **1788/1788**、H **1787/1787** 复用 Round137 门禁。
- 三游戏清单一致（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- E dist **1.88.83–1.88.87**；G/E 提交同步后 clean；**未 push**（远端 main `57380a426a4e01a2e712f47a166017292abf0fc7`；提交后本地/E 领先 **6** 提交；下一节点 **Round145**）；无残留进程；共享任务无 in_progress。

## 5. 结论与下一步
- 结论：**第二个 Unity Mono 样本（Unity 2019.1.0f2）上 `--check → extract → --prepare → --play → --sync → 补译 → --sync → --play` 闭环通过**：BepInEx 5.4.23.2 + XUnity 5.6.1 真实加载、43 条运行时未命中回填 18 条、补译 9 键/12 段导出 9 条、重启主菜单 OCR 出现 `新游戏/继续/设置/制作人员/退出`；两轮 exit0、无残留、LocalLow 还原、原件未动。TMP fallback 在旧 Unity 样本上仅“已加载插件无运行日志”，不宣称生效。
- 下一步 Round139：GUI 一键准备/一键启动入口（当前 `--prepare`/`--play` 为 CLI）、`--play` 的 Ctrl+C/端口冲突/未安装真机、TMP 在旧 Unity（2019.1）上的兼容性调查（插件为何无运行日志）、或 T5 Godot 原生桥/字体规划起步；下一推送节点 Round145。
