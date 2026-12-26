# Round132（目标第10轮）：G7 Unity TMP 中文字体 fallback 产品化 + Bastion 真机消除 Chelsea SDF 缺字

- 起点H1.87.94（3355a0c7）；本地版本1.87.95（未push/Release/签名）；不测魔女；未改原件/真实H数据；不打包字体。

## A. 产品化：XUnity安装器自动部署TMP CJK fallback
- 新增 `src/GTBox.Core/Engines/XUnityTmpCjkFont.cs`：内嵌POC2 DLL资源提取+字体校验+部署+状态；`--tmp-cjk-font <path|auto|none>`，默认/auto优先有效`GTBOX_TMP_CJK_FONT`，否则Windows Fonts按序找`NotoSansCJK-Regular.otf`、`SourceHanSansCN-Regular.otf`、`NotoSansSC-Regular.otf`；显式绝对路径.ttf/.otf 16KiB–64MiB，并拒绝重解析点及含bold/italic/…/medium等非Regular名；只写字体绝对路径，不复制字体进repo/游戏。
- `src/GTBox.Core/Resources/GtboxTmpCjkPoc2.dll`：从已验证工具POC2原样复制，15,360B，SHA256 `9EEF8CF876AE6F83B6A8F0997ED2E9FAB0D1B8742E28411C3FED048A037FC3D8`；`GTBox.Core.csproj`内嵌逻辑名`GTBox.TmpCjkFont.GtboxTmpCjkPoc2.dll`。
- `XUnityInstallCommand`：BepInEx+XUnity就绪后调用`Deploy`：在`<game>\BepInEx\plugins\GtboxTmpCjkPoc2\`写DLL+`font-path.txt`（UTF-8无BOM），原子替换/幂等；auto未找到字体/none/有效部署返回0；显式字体非法/部署失败返回2并说明；IL2CPP不部署；none会移除安装器受管DLL+font-path；不动POC核心逻辑、不修改字体文件。
- `XUnityCommand --check`新增只读`TMP中文字体fallback`状态；`SelfTest.XUnityTmpCjkFont.cs`新增17条纯文件/资源断言（资源SHA、auto选Noto临时假字体、env优先/无效回退、显式/相对/.ttc/小字体拒绝、缺Noto回退SourceHan、幂等、覆盖、none移除、IL2CPP不部署、缺BepInEx失败、auto无字体仅提示等）；`SelfTest.cs`注册。Debug selftest **1641/1641**（原1624+17）。
- 真实安装器验收（Debug CLI，在已恢复的Bastion审计副本；隔离GTBOX_DATA_DIR；之后已恢复副本INI/删除测试部署插件目录）：`xunity --install --game <bastion-run> --tmp-cjk-font auto` exit0；输出`TMP中文字体fallback：已部署（字体 NotoSansCJK-Regular.otf；仅Unity/TMP兼容版本生效，失败fail-open不崩）`；副本插件DLL15360B SHA与工具DLL一致；font-path.txt= `C:\Windows\Fonts\NotoSansCJK-Regular.otf`（41B，无BOM）。安装器只补充插件/配置，不动游戏原件/LocalLow/注册表。
- 已知风险：POC核心仅Unity2021.3/TMP1.4.0等本机实测，其它版本按设计fail-open（可能仅Warning无效果）；无效`GTBOX_TMP_CJK_FONT`时安装器回退候选而POC运行时仍优先该无效env并fail-open禁用（报告warning提醒修复/移除env）；none删除受管文件若被占用则返回2；不打包/分发字体；不宣称TMP解决所有UI或翻译覆盖。

## B. 真机验证：既有POC2+Bastion消除`[Chelsea SDF]`缺字（实际H1.87.94）
报告 `docs/evidence/g7-tmp-fallback-runtime-2026-12-27.md`（原代理写到镜像，已复制回H并同步）；audit `r127-unity-runtime\g7-tmp-20261227`；轻证据`tools/compat-unity-r127/evidence/tmp-*`（主菜单截图/OCR/LogOutput/Player.runtime.log/summary）。
- 部署：既有GtboxTmpCjkPoc2.dll(15360B SHA9eef8cf8…)到已有`bastion-run`副本+BepInEx插件目录；插件旁font-path.txt=`C:\Windows\Fonts\NotoSansCJK-Regular.otf`（无env）；未复制字体到repo/游戏。H1.87.94 `xunity-serve` PID24588监听127.0.0.1:18791仍命中High Scores/Gallery/Quit；Bastion.exe PID29556 Unity2021.3.13f1/TMP1.4.0/BepInEx5.4.23.2/XUnity5.6.1；1920x1080主菜单实帧。
- POC日志：[TmpCjkPoc2] font path plugin-dir font-path.txt=Noto...；probe FontEngine.LoadFontFace(path,90)=Success size16558780；font accepted Noto Sans CJK Regular；Harmony patched FontEngine.LoadFontFace fail-open prefix；TMP_FontAsset.CreateFontAsset(osFont)=ok patchCalls=2 patchSuccess=2；dynamic TMP_FontAsset GTBoxPoc2CjkFallback face=Noto Sans CJK/Regular atlas1024x1024；fallback registered globalAdded=1 fontTables=5 textsUpdated=6；**after text update: updated=6 missingChars=0 fallbackCharacters=9 patchCalls=5 patchSuccess=5**；scene loaded main menu。
- Player.runtime.log：**`[Chelsea SDF]`/missing glyph/`□`/`[Error` 计数均0**（同副本前次G21基线9条缺字warning）；fallbackCharacters=9与缺字9字符吻合；BepInEx 0 Error、0 POC Warning（仅既有2条HarmonyX/XUnity TMP_Text_SetCharArray_Hook3 warning）。
- RapidOCR main menu截图（1920x1080 RGB 83,371B，sha4065afb1…）：14行，新增原缺的中文 **`显示模式：`**（0.7843，框243,960–373,990）与 **`全屏窗口`**（0.7849，框256,1004–370,1034）；还读到新游戏/高分榜/画廊/制作人员/退出；左下角放大3×复核显示模式0.7399/全屏窗口0.7977/退出0.6602。→TMP缺字修复真机有效（主菜单可见帧；未进独立设置页/New Game/剧情）。
- 恢复：精确PID29556/24588停止、UnityCrashHandler退出、18791无监听；LocalLow四文件hash/size/mtime全匹配；注册表导出sha e2b1ba6f…逐字节相同；INI恢复315B sha b4696d8c…；全副本恢复309文件=基线309，remainingNew=[]/remainingChanged=[]；新增11文件+2目录删除；备份仅保留在副本游戏文件夹内`_gtbox_runtime_backup`。未改原件/真实H数据/无新游戏副本。
- 注意：Lead随后用产品安装器在副本做过部署smoke（exit0、文件核对）并已恢复INI/删除部署插件目录；副本基线保持。产品安装器端到端加载由既有POC同DLL同font-path日志+安装文件一致互证；1.87.95安装版 H selftest见release notes。

## 最终门禁补记
- 最终HEAD `52c24bc4`（d35bac81为初版产品化；修复TMP自测在安装版无tools/POC DLL时改用内嵌固定长度/SHA期望，解决Release 5条误报）；Debug selftest **1641/1641**；H安装`1.87.95+52c24bc4…`；H release selftest **1640/1640 PASS**；H/镜像dist仅1.87.95；未push。
