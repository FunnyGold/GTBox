# G7 Bastion 真机验证：TMP 中文 fallback POC2 消除 `[Chelsea SDF]` 中文缺字（2026-12-27）

> **结论：成功（主菜单真实运行帧）。** 在不改产品源码、不等新构建的前提下，把既有实验 DLL `GtboxTmpCjkPoc2.dll`（hardened v0.3.0）与插件旁 `font-path.txt` 部署到既有 `bastion-run` 副本，真实启动 H1.87.94 `xunity-serve` 与 `Bastion.exe`。BepInEx/Player 日志显示字体被接受、Harmony 前缀生效、动态 `GTBoxPoc2CjkFallback` 创建并注册、**`missingChars=0 fallbackCharacters=9`**；同副本前次 G21 运行中的 **9 条 `[Chelsea SDF]` 中文缺字 warning 本次为 0**。主菜单 1920×1080 实帧经 RapidOCR 读到原先缺字的 **`显示模式：`（0.7843）与 `全屏窗口`（0.7849）**，以及 `新游戏/高分榜/画廊/制作人员/退出` 等中文。测试后已停止本次精确 PID、恢复 LocalLow/注册表/INI、删除新增插件与运行时文件，全副本与基线逐文件核对一致。

## 1. 范围、环境与部署

| 项 | 本轮实测 |
|---|---|
| 测试日期/时区 | 2026-12-27，Asia/Shanghai（UTC+08:00）；正式运行约 06:49:24–06:54 收口，报告 07:0x 完成 |
| 实际仓库 | `E:\LinShi\AI\DSH\软件\GTBox`（HEAD `22671024`）；本轮仅新增本报告与 `tools\compat-unity-r127\evidence\tmp-*` 轻证据，未改产品源码、未 commit/push/Release/签名 |
| 唯一测试副本 | `H:\File\DeepSeek\gtbox-audit-20261224\r127-unity\copies\bastion-run`（原有，未新建或复制游戏，未触碰其它代理副本、`kingdom`、`cavesntr`、魔女） |
| 真实原始基线/核对工作目录 | `H:\File\DeepSeek\gtbox-audit-20261224\r127-unity-runtime\g7-tmp-20261227\`（仅审计日志/哈希/脚本，不是游戏副本） |
| H CLI | 安装版 `H:\Game\Other\GTBox\gtbox-cli.exe --version` → `GTBox CLI 1.87.94`；PID **24588**，`--cli xunity-serve --game <上述副本> --port 18791`，`GTBOX_DATA_DIR=<work>\data`；06:49:24 启动，端口 `127.0.0.1:18791` 监听属该 PID，stdout 报 `项目：bastion-run（226 条，可用译文 20 条）`、`XUnity 后端已启动：http://127.0.0.1:18791/`，stderr 0B |
| 游戏进程 | 副本 `Bastion.exe`，PID **29556**，工作目录=副本，06:50:00.93 启动；环境 `GTBOX_TMP_CJK_FONT` **不存在**；`TEMP/TMP` 指向审计工作目录；约 10s 内完成 BepInEx 插件加载，22s 后进程 `Responding=True`、主窗口标题 `Bastion` |
| 引擎/插件 | Unity `2021.3.13f1`；BepInEx `5.4.23.2`；XUnity.AutoTranslator `5.6.1`；XUnity.ResourceRedirector `2.1.0`；TextMesh Pro `1.4.0`；`[Info: GTBox TMP CJK Font POC2 (hardened)]` 加载 |
| 部署的 POC | 仅从仓库既有 POC 目录复制 `GtboxTmpCjkPoc2.dll` → 副本 `BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll`；15,360B，sha256 `9eef8cf876ae6f83b6a8f0997ed2e9fab0d1b8742e28411c3fed048a037fc3d8`，源/目标 hash 一致；部署前该插件目录不存在，`BepInEx\plugins` 原只有 XUnity 两插件、README 及配置 |
| 字体配置 | 插件旁 `font-path.txt`（41B，sha256 `ea30717f16154b7c08698ad9d71ca63d497491f695f7fc30c1024c103e6e0ecf`）仅一行 `C:\Windows\Fonts\NotoSansCJK-Regular.otf`；本机既有 16,558,780B；**未复制字体到仓库或游戏目录，仅绝对路径引用** |
| XUnity 基线配置 | `AutoTranslatorConfig.ini` 315B，sha256 `b4696d8cce63f9f33e8a989698e2696ee43f31425d60c20a3d19ec89b2802395`；`[Service] Endpoint=CustomTranslate`、`[Custom] Url=http://127.0.0.1:18791/`、`Language=zh`、`FromLanguage=en`、`OverrideFont/FallbackFont=Microsoft YaHei`、`OverrideFontTextMeshPro=`/`FallbackFontTextMeshPro=` 为空；未人工改 INI 值。运行期间 XUnity 自动展开为 3,624B（sha256 `44668df0b14f998de691f6624450ebe18a32b0a68bca168a64bc9dcae12f6421`），收口已回写 315B 原文 |

## 2. 运行时日志证据

### 2.1 插件成功启用并处理字形

`<副本>\BepInEx\LogOutput.log` 运行后最终 2,925B，sha256 `de52afe70c64026ed88b36d1a702d0c1cb523d2d64324b3ed1ecccb6ed213eb9`；34 行，`[Error]` 0 条、POC 插件 `[Warning]` 0 条，仅保留前次也存在的 2 条 HarmonyX/XUnity `TMP_Text_SetCharArray_Hook3` 未挂载 Warning（不阻断）。关键原行：

```text
[Info   :   BepInEx] Loading [GTBox TMP CJK Font POC2 (hardened) 0.3.0]
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] v0.3.0 font path source=plugin-dir font-path.txt path=C:\Windows\Fonts\NotoSansCJK-Regular.otf
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] probe FontEngine.LoadFontFace(path,90)=Success (0) size=16558780
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] font accepted: family=Noto Sans CJK style=Regular pointSize=90
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] OS dynamic Font created: Noto Sans CJK SC
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] Harmony patched UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace with fail-open prefix
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] TMP_FontAsset.CreateFontAsset(osFont)=ok patchCalls=2 patchSuccess=2
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] dynamic TMP_FontAsset: GTBoxPoc2CjkFallback face=Noto Sans CJK/Regular pointSize=90 atlas=1024x1024
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] fallback registered: globalAdded=1 fontTables=5 textsUpdated=6 why=awake
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] after text update: updated=6 missingChars=0 fallbackCharacters=9 patchCalls=5 patchSuccess=5
[Info   :GTBox TMP CJK Font POC2 (hardened)] [TmpCjkPoc2] scene loaded: main menu
```

要点：路径来源为插件旁 `font-path.txt`（无字体环境变量）；`font accepted` → `Harmony patched` → `CreateFontAsset(osFont)=ok` → `fallback registered` 全链路成功；最后统计 `missingChars=0`，而实际由 fallback 补足的字符数 **`fallbackCharacters=9`**，恰好对应原先缺字的 9 个字符（全、屏、窗、口、显、示、模、式、：）。

### 2.2 Player.log：原 `[Chelsea SDF]` 缺字 warning 消失

运行期 `C:\Users\Administrator\AppData\LocalLow\Impy\Bastion\Player.log` 另存审计 `run\Player.runtime.log`（6,352B，sha256 `4ebdc711879157d476911904ff503950c6561f1bc53a7d45f09edf71fbd05ca9`）。其中同样包含上述全部 `[TmpCjkPoc2]` 成功行，`scene loaded: main menu`，日志结束为 XUnity 与后端连接因不活动关闭（正常）。

| 指标 | 前次 G21 无 POC 基线（同副本） | 本次启用 POC2 |
|---|---:|---:|
| Player.log 大小 / sha256 | 6,615B / `daf97e2c…531c2ff` | 6,352B / `4ebdc711…bd05ca9` |
| `The character with Unicode value … was not found in the [Chelsea SDF] font asset or any potential fallbacks` | **9 条** | **0 条** |
| `[Chelsea SDF]` / `Unicode value` / `\u25A1`（□）替换记录 | 9 / 9 / 9 | **0 / 0 / 0** |

前次基线文件为 `H:\File\DeepSeek\gtbox-audit-20261224\r127-unity-runtime\Player.runtime.log`（6,615B，sha256 `daf97e2c3b0c346c7ce2d522c0ea72cc17fc7c4a3d587ae229be22394531c2ff`），9 条分别将 `全屏窗口显示模式：` 的字符替换为 `□`。本次同副本同启动方式（新增 POC 与字体配置）后，Player.log 与原警告全部对应项均归零。结论限于主菜单实帧与本次运行日志；未宣称其它界面已逐页验证。

### 2.3 后端真实命中与自动缓存

`xunity-serve` stdout 追加 `命中 High Scores → 高分榜 [3/2]`、`命中 Gallery → 画廊 [3/2]`、`命中 Quit → 退出 [3/2]`，未命中旁白长句与 `v6d`（共 2，设计内返回原文）。游戏写出 `_AutoGeneratedTranslations.txt` 377B（sha256 `7151e2143b4ba4a4f89850b3661103ae3cef84d0c28f644ad7e4bcdde141cdea`），含 `High Scores=高分榜`、`Gallery=画廊`、`Quit=退出` 等；证明翻译链路仍在工作，非只显示缓存旧画面。

## 3. 主菜单实帧与 RapidOCR

- 抓帧时间 `2026-12-27T06:51:52+08:00`，进程 PID 29556、hwnd 4458486、标题 `Bastion`、`foreground=true`、rect/DWM bounds `[0,0,1920,1080]`，窗口 1920×1080 RGB；PNG 83,371B，sha256 `4065afb1b1889b5c89ecd7234c8a24fbee00933fc17516cb18fe98d14fff284a`；meanRGB `[37.94,13.16,52.37]`、extrema R `(0,255)` G `(0,204)` B `(0,224)`，非黑屏。抓帧时进程仍存活、窗口前台，截图后再停止。
- 引擎 `rapidocr_onnxruntime` 全帧 14 行；关键结果（坐标为框左上/右下像素）：

| OCR 文本 | score | 框 | 说明 |
|---|---:|---|---|
| **显示模式：** | **0.7843** | (243,960)–(373,990) | 原先 `[Chelsea SDF]` 缺字 5 字符，本次实际读出中文 |
| **全屏窗口** | **0.7849** | (256,1004)–(370,1034) | 原先缺字 4 字符，本次实际读出中文 |
| 新游戏 | 0.6602 | (99,61)–(189,95) | 菜单中文仍在 |
| 高分榜 | 0.7492 | (1532,72)–(1621,107) | 后端命中，中文显示 |
| 画廊 | 0.5725 | (1307,76)–(1367,105) | 后端命中，OCR 中等置信度 |
| 制作人员 | 0.7490 | (1730,70)–(1876,108) | 菜单中文仍在 |
| 退出 | 0.6569 | (63,986)–(126,1017) | 后端命中 |

- 其余 OCR：`v6d`（0.7407）及旁白英文六行（0.7255–0.9303，未命中原文），未读到 `□/囗` 方块。为降低小字误读，另对左下角 `(0,920)-(460,1060)` 放大 3× 复检：`显示模式：` 0.7399、`退出` 0.6602、`全屏窗口` 0.7977，位置与全帧一致。两次 OCR 与插件 `fallbackCharacters=9/missingChars=0`、Player.log 警告归零四方互证。
- **页面范围（如实）**：两项原缺字文字已在本轮**真实主菜单左下角帧**直接可见并由 OCR 读出；本轮没有点击/键盘导航进入独立“设置/显示模式”页面，也没有进入 New Game 剧情。主菜单初始仅生成 `settings.sav` mtime 被 Unity 触碰（已从备份恢复），未创建/覆盖任何存档进度。故结论准确表述为“主菜单可见的 `显示模式：/全屏窗口` 中文渲染已消除缺字”，不外推独立设置页或全文已验。
- 限制：本模型无图像输入，`read_image` 不支持，未人工目视截图；中文显示结论依赖 RapidOCR 双次读取与日志互证，OCR 置信度为中等偏高，不是像素级人工签收。

## 4. 备份、清理与恢复验证

### 4.1 备份（仅游戏文件夹内，复用既有并重建基线）

复用 `bastion-run\_gtbox_runtime_backup\`（位于副本游戏文件夹内，未复制到 H 盘根/audit 外层）：`LocalLow_Bastion\` 四文件、`registry.reg`、`AutoTranslatorConfig.ini.orig`。部署前只读导出当前注册表并逐文件核对：当前 LocalLow 四文件、注册表导出、INI 的 sha256/大小/mtime 与既有备份一致；当时无 Bastion/gtbox-cli/UnityCrashHandler 进程，18791 无监听，插件目录不存在。基线共 309 个副本文件（排除有意保留的备份目录）记录 size/sha256/mtime 至审计 `run\baseline-hashes.json`。

### 4.2 停止与清理

- 按**精确 PID + 可执行路径**核对后 `Stop-Process`：Bastion PID **29556**（`<副本>\Bastion.exe`）；xunity-serve PID **24588**（`H:\Game\Other\GTBox\gtbox-cli.exe`）。等待后 `Bastion` / `gtbox-cli` / `UnityCrashHandler64`（其子进程随父退出）均不存在，端口 18791 无监听；未按名杀其他进程。
- 先另存运行日志/改写 INI/自动译文到审计 `run\`，再按基线删除运行生成的 **11 个新文件 + 2 个新目录**：`LogOutput.log`、`cache\chainloader_typeloader.dat`、`cache\harmony_interop_cache.dat`、`config\BepInEx.cfg`、`config\gravydevsupreme.xunity.resourceredirector.cfg`、`plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll`、同目录 `font-path.txt`、`Translation\zh\Text\_AutoGeneratedTranslations.txt`/`_Postprocessors.txt`/`_Preprocessors.txt`/`_Substitutions.txt`，并删除空 `BepInEx\cache` 与 `plugins\GtboxTmpCjkPoc2` 目录。**证据已保存，副本内POC插件已移除，非留期待验。**

### 4.3 恢复结果（审计 `run\restore-verification.json`）

| 对象 | 恢复动作 | 最终复核 |
|---|---|---|
| LocalLow 四文件 | 从 `_gtbox_runtime_backup\LocalLow_Bastion` 逐文件回写并还原原 mtime；无额外文件 | `awards.sav` 49B `b5e3c878…`；`Player-prev.log` 15,757B `7c4dc91c…`；`Player.log` 16,392B `b43781cf…`；`settings.sav` 50B `9416f77c…`（均与备份及基线完整 sha256/size/mtime 三项相等）；目录内仅这 4 文件 |
| 注册表 `HKCU\Software\Impy\Bastion` | `reg import _gtbox_runtime_backup\registry.reg` 后重新 `reg export` | 恢复导出 sha256 `e2b1ba6f…44b86be` 与备份逐字节相同（与部署前导出也相同） |
| 副本 `BepInEx\config\AutoTranslatorConfig.ini` | 回写备份原文 315B 并还原原 mtime | sha256 `b4696d8c…b2802395`、size 315、mtime 与备份完全一致；运行时展开 3,624B 已清除 |
| 全副本 | 删除运行新增文件/目录；保留副本内 `_gtbox_runtime_backup` | 恢复后文件数 **309 = 基线 309**；`remainingNew=[]`、`remainingChanged=[]`（sha256/size/mtime 逐文件核对）；`plugins` 仅原 XUnity 两目录与 README，`cache` 不存在 |
| 备份/分区 | 备份始终只在游戏文件夹内这一份（10 个文件）；未复制游戏或备份到 H/audit 外层 | `backupPreserved=true`；审计工作目录仅有日志/hash/报告证据及 `GTBOX_DATA_DIR` 服务数据，不是游戏副本 |

## 5. 轻证据索引（仓库新增，未 commit/push）

仓库 `E:\LinShi\AI\DSH\软件\GTBox\tools\compat-unity-r127\evidence\`：

| 文件 | 大小 / sha256 | 内容 |
|---|---|---|
| `tmp-main-menu.png` | 83,371B / `4065afb1…fff284a` | 真实主菜单 1920×1080 帧 |
| `tmp-main-menu.ocr.json` | 5,044B / `77b3e3cb…1bf748` | RapidOCR 全量 14 行/框/分数 |
| `tmp-LogOutput.log` | 2,925B / `de52afe7…d213eb9` | 运行期 BepInEx 完整日志（10 条 `[TmpCjkPoc2]`） |
| `tmp-Player.runtime.log` | 6,352B / `4ebdc711…bd05ca9` | 运行期 Unity Player.log 完整副本（缺字警告 0） |
| `tmp-runtime-summary.json` | 20,263B / `a046750c…6aeb65c7` | 结构化摘要：版本、部署、OCR、日志、恢复哈希/边界 |

原始审计目录 `H:\File\DeepSeek\gtbox-audit-20261224\r127-unity-runtime\g7-tmp-20261227\` 另有：`run\baseline-hashes.json`、`pre-restore.json`、`restore-verification.json`、`cleanup-files.json`、`processes-before-stop.json`、`LogOutput.runtime.log`、`Player.runtime.log`、`AutoTranslatorConfig.runtime-rewritten.ini`、`_AutoGeneratedTranslations.runtime.txt`、`bastion.stdout/stderr.log`、`xunity-serve.stdout/stderr.log`、`registry-before/restored-verify.reg`、截图 `.meta.json`/`.ocr.json`/`.txt`、放大区域 OCR JSON 及脚本。

## 6. 边界与后续

- **POC 仅实验性 opt-in**：本轮实测环境为 Bastion 既有副本的 Unity 2021.3.13f1 / TMP 1.4.0 / BepInEx 5.4.23.2 / XUnity 5.6.1 / Windows x64；其它 Unity/TMP/BepInEx 版本未验证，按 POC 设计 fail-open（缺/坏字体或 hook 失败不启用 patch，不阻断原游戏；不逐一宣称其它版本已验）。未修改产品源码、安装器、版本或默认行为，未打包/分发字体，未 commit/push/Release/签名，未测魔女。
- 已验证的是“真实启动到主菜单的该两项缺字由 POC 运行时 fallback 补足并显示为中文”，且同一运行日志原先 9 条 TMP 缺字警告完全消失；未验证独立设置页、全屏/窗口切换行为、剧情对白、新游戏/Continue 或整游戏全界面。两项文字原本就显示在主菜单左下角，所以未冒进点击以免写存档。
- 与翻译覆盖无关的既有问题仍在：旁白长句及 `v6d` 返回英文、`TMP_Text_SetCharArray_Hook3` 两条 Harmony/XUnity Warning 未变化；本轮不扩展修它们。
