# G7 H1.87.95 实际安装版 TMP 中文字体fallback 闭环验证（2026-12-27）

- 目标：用 **H1.87.95 实际安装版** `H:\Game\Other\GTBox\gtbox-cli.exe` 走完产品安装器→真实启动→TMP字体加载/日志/OCR，而非仅手工复制POC或Debug CLI。仍用已有审计副本`r127-unity\copies\bastion-run`；未新建/复制游戏；未动原件；不测魔女；未联网安装。
- 过程说明：一个子代理先运行同一验收但在安装命令漏了`--port 18791`（默认写8731而serve起18791，动态后端连接被拒），且在收口前基础设施失败留下进程；Lead按精确PID清理并恢复基线后，**用正确的`--port 18791`重新完整执行**，以下为最终干净结果。两次均恢复LocalLow/注册表/INI/副本基线（见恢复节）。

## 实际命令/结果
1) 安装（H1.87.95安装版CLI，隔离GTBOX_DATA_DIR=`r133-tmp-product-verify\data-lead`）：
   `gtbox-cli.exe --cli xunity --install --game "<bastion-run>" --port 18791 --tmp-cjk-font auto`
   - exit 0；回执 `TMP中文字体fallback：已部署（字体 NotoSansCJK-Regular.otf；仅Unity/TMP兼容版本生效，失败fail-open不崩）`；配置写入端口18791。
   - 部署 `BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll` 15360B SHA `9eef8cf876ae6f83b6a8f0997ed2e9fab0d1b8742e28411c3fed048a037fc3d8`；`font-path.txt` 41B=`C:\Windows\Fonts\NotoSansCJK-Regular.otf\n`无BOM；与工具DLL一致（另见代理保存`deploy-files.json`）。
2) 启动H1.87.95 `gtbox-cli.exe --cli xunity-serve --game <bastion-run> --port 18791` 与副本`Bastion.exe`；2s内找到Bastion窗口1920x1080，等约12s后截图 `h195-main-menu.png`（83KB级 RGB）。
3) **BepInEx LogOutput / Player.log 真实加载证据**：
   - `[TmpCjkPoc2] v0.3.0 font path source=plugin-dir font-path.txt path=C:\Windows\Fonts\NotoSansCJK-Regular.otf`
   - `probe FontEngine.LoadFontFace(path,90)=Success (0) size=16558780`
   - `font accepted: family=Noto Sans CJK style=Regular pointSize=90`
   - `Harmony patched UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace with fail-open prefix`
   - `TMP_FontAsset.CreateFontAsset(osFont)=ok patchCalls=2 patchSuccess=2`
   - `dynamic TMP_FontAsset: GTBoxPoc2CjkFallback face=Noto Sans CJK/Regular pointSize=90 atlas=1024x1024`
   - `fallback registered: globalAdded=1 fontTables=5 textsUpdated=6 why=awake`
   - **`after text update: updated=6 missingChars=0 fallbackCharacters=9 patchCalls=5 patchSuccess=5`**
   - `scene loaded: main menu`
   - LogOutput/Player中`[Chelsea SDF]`/missing glyph/`□`/`[Error`计数均0；`[TmpCjkPoc2]`10行；仅既有2条HarmonyX/XUnity TMP_Text_SetCharArray_Hook3 warning。
4) **主菜单截图 RapidOCR 14行**：`新游戏 / 高分榜 / 画廊 / 制作人员 / v6d / 英文叙述原段 / 显示模式： / 退出 / 全屏窗口`；原先缺字的两项 **`显示模式：`、`全屏窗口`已正确显示为中文**，静态译文（新游戏/制作人员）与后端动态译文（高分榜/画廊/退出）均出现；未命中`v6d`/英文叙述保留原文（不在项目或长旁白）。
5) `xunity-serve` stdout：`命中 High Scores→高分榜 [3/2]`、`Gallery→画廊`、`Quit→退出`；未命中2；加载`bastion-run（226条，可用译文20条）`。
6) 结论：**H1.87.95安装版安装器实际部署→Bastion真实加载→TMP缺字消失→中英文菜单正确** 的闭环已通过（实际主菜单单帧；未进独立设置页/New Game剧情；仅Unity2021.3.13f1/TMP1.4.0/BepInEx5.4.23.2/XUnity5.6.1；其它版本按设计fail-open）。
- 证据：`tools/compat-unity-r127/evidence/tmp-product-install-h195.stdout.log`、`tmp-product-LogOutput-h195.log`、`tmp-product-Player-h195.log`、`tmp-product-xunity-serve-h195.stdout.log`、`tmp-product-main-menu-h195.png`、`tmp-product-main-menu-h195.ocr.json`、`tmp-product-recovery-h195.json`；audit完整 `r127-unity-runtime\r133-tmp-product-verify\lead-h195-run`。
- 恢复（两次运行后均执行并核对）：精确PID停止；真实LocalLow四文件hash/size/mtime与备份一致、无额外文件；`reg export`恢复后与`_gtbox_runtime_backup\registry.reg`逐字节同SHA；副本INI恢复315B原hash/mtime；副本新增11文件+2目录删除，基线309文件全部hash一致、changed/missing=[]。备份只在副本游戏文件夹内`_gtbox_runtime_backup`；未改原件/真实H数据。第一次失败代理留下的LocalLow/注册表已先恢复且验证；第二次Lead运行后再恢复到基线。
