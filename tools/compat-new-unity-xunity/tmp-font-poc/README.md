# Bastion TMP CJK Font POC2（hardened v0.3.0，experimental only）

> **实验工具，不是产品功能，默认不启用。** 仅在本仓库 `tools\compat-new-unity-xunity\` 与外部隔离副本 `bastion-font-poc` 验证；不改主产品/安装器/游戏原件。已验证环境：BepInEx 5.4.23.2 + XUnity.AutoTranslator 5.6.1 + Unity 2021.3 / TMP 1.4.0（Bastion 隔离副本），Windows x64。其它 Unity/TMP/BepInEx 版本未验证。

## 它做什么

Bastion 的 New Game 剧情由 TMP（TextMeshPro）渲染，但游戏自带 TMP 字体缺中文字形 → XUnity 替换出的 `【GT译】` 文本显示豆腐块。纯 XUnity 配置（`OverrideFontTextMeshPro`/`FallbackFontTextMeshPro`）只接受游戏内 AssetBundle / Resources 资产名，不支持系统字体名。本 POC 插件在运行时：

1. 从 **用户显式配置** 找到用户自备的 Regular 字体文件（`.otf`/`.ttf`，推荐 OFL Noto Sans CJK Regular）；
2. 用 `FontEngine.LoadFontFace(path, 90)` 校验能加载（Success）；
3. 通过 Harmony 前缀**只拦截本插件自己创建的 OS 动态 `Font` 引用**的 `FontEngine.LoadFontFace(Font, int)`，改为加载该字体文件路径；使 TMP 1.4.0 原生 `TMP_FontAsset.CreateFontAsset(osFont)` 能成功创建 dynamic TMP 字体资产；
4. 把该资产注册为 `TMP_Settings.fallbackFontAssets` / 已加载 TMP 字体的 fallback 表，对 `TMP_Text` 调用 `TryAddCharacters` + `ForceMeshUpdate`。

不替换原字体资产、不修改游戏文件、不捆绑/复制/分发任何字体文件；字体由用户自备（Open Font License 等）并通过路径引用。

## 配置字体路径（不硬编码任何字体）

1. **环境变量（优先）**：`GTBOX_TMP_CJK_FONT` = 字体文件绝对路径。例：
   ```powershell
   $env:GTBOX_TMP_CJK_FONT = 'C:\Windows\Fonts\NotoSansCJK-Regular.otf'
   ```
2. **插件旁配置**：在 `GtboxTmpCjkPoc2.dll` 同目录创建 `font-path.txt`（参考 `font-path.example.txt`），第一行非 `#`/`;` 非空内容写绝对路径。环境变量存在时覆盖此文件。**该路径已在隔离 Bastion 真机闭环**（v0.3.0、无 env、Noto OTF 有效路径 → 剧情无 tofu，见 `docs\evidence\bastion-tmp-font-localconfig-2026-12-23.md`）；env 优先级亦快验（env 无效时覆盖有效配置并 fail-open）。
3. 两者都没有 → 插件只输出一条 `Warning`，**不启用**，游戏正常。

字体要求：存在、可读、非符号链接/重解析点的普通文件；扩展名只接受 `.otf`/`.ttf`（**不接受** `.ttc`/`.woff` 等）；大小 16 KiB–64 MiB；文件名不能含 bold/italic/oblique/black/heavy/thin/light/medium/semi/demi/extra 等非 Regular 字样；`FontEngine.LoadFontFace(path,90)` 必须返回 `Success (0)` 且 face style（若有）包含 `Regular`。

## 构建（仅写外部隔离副本，不把 DLL 放仓库）

需要 .NET SDK（netstandard2.1 参考包，本机 SDK 8/10 已带 `NETStandard.Library.Ref 2.1.0`）；无需 NuGet/联网。

```powershell
pwsh -File tools\compat-new-unity-xunity\tmp-font-poc\build.ps1 `
  -BastionDir E:\...\new-unity-xunity\bastion-font-poc `
  -OutDll     E:\...\new-unity-xunity\bastion-font-poc\BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll
```

（`-Project` 可指定 csproj，默认 `GtboxTmpCjkPoc2.csproj`；临时 artifacts 在系统临时目录，输出后复制到 `-OutDll`。）

## 安装/在本机隔离副本运行

1. 复制原版游戏到隔离目录（如 `bastion-font-poc`），按既有 `tools\compat-new-unity-xunity\README.md` 安装离线 BepInEx 5 + XUnity 5.6.1、准备独立 `GTBOX_DATA_DIR` 与旧 r4 测试译文项目；备份 `BepInEx\config\AutoTranslatorConfig.ini`。
2. 把构建的 `GtboxTmpCjkPoc2.dll` 放到 `<隔离游戏>\BepInEx\plugins\GtboxTmpCjkPoc2\`；不要同时放旧 POC1。**无需改 XUnity 的 `OverrideFontTextMeshPro`/`FallbackFontTextMeshPro`（保持空即可）**。
3. 配置字体：设置 env `GTBOX_TMP_CJK_FONT`，或把 `font-path.example.txt` 复制为插件同目录 `font-path.txt` 并填写用户自备 Regular 字体绝对路径。
4. 用 `run_with_fresh_locallow.py` 备份真实 `%USERPROFILE%\AppData\LocalLow\Impy\Bastion` 并 junction 全新目录，确保首次警告页出现；用 `run_e2e.py` 启动（H CLI 后端 + 独立 data + 1920×1080；示例 actions `21:click:1145,792;30:click:205,80;40:click:1125,832`，times `16,21,25,30,35,40,48,56,64`）。运行结束 wrapper 恢复真实 LocalLow。
5. 查看 `<隔离游戏>\BepInEx\LogOutput.log`：成功时应有 `[TmpCjkPoc2] font accepted...`、`Harmony patched ...`、`TMP_FontAsset.CreateFontAsset(osFont)=ok`、`fallback registered...`；失败时只应有一条 `[Warning][TmpCjkPoc2] ... POC disabled (fail-open)`，无 `[Error]`。

## fail-open 行为（硬化点）

- 无配置/文件不存在/扩展名或大小/文件名非 Regular/重解析点/`FontEngine.LoadFontFace` 非 Success/face style 非 Regular/`InitializeFontEngine` 失败：统一 `WarnOnce` 一条 `Warning`，**在创建 Harmony patch 之前返回**——不启用任何 patch，游戏走原逻辑。
- `FontEngine.LoadFontFace(Font,int)` 目标方法找不到（TMP/Unity 版本不匹配）：`WarnOnce` 返回，不 patch。
- Harmony patch 或 `CreateFontAsset` 异常：try/catch，`WarnOnce`，置 `_active=false`，不抛到游戏。
- 前缀内部任何异常：`WarnOnce` 一次，`_active=false`，**返回 true 让 Unity 原生方法执行**；前缀仅处理 `ReferenceEquals(font,_osFont)` 的字体，其它字体调用立即返回 true。
- `Apply`/`TryAddCharacters`/场景事件全部 try/catch；`_initDone` 防重复初始化；禁用后 `Update` 直接返回。
- 游戏侧表现：缺字体/坏字体实测仍能进到 New Game 剧情（tofu 基线）、无异常、正常关闭 `exitCode=0`；BepInEx `0 Error`、恰好 1 条插件 Warning。

## 卸载/回滚（隔离副本）

- 退出游戏/后端；删除或移走 `BepInEx\plugins\GtboxTmpCjkPoc2\`（或整个隔离副本）；恢复 `BepInEx\config\AutoTranslatorConfig.ini` 备份（本 POC 从不修改它）；wrapper 负责恢复真实 LocalLow。插件不写注册表/系统目录，不改游戏 `Managed`/`*_Data`；不修改 XUnity 文件。

## 已知限制 / 风险（未验如实）

- 仅 POC，未进主产品/安装器/版本；依赖 Harmony 前缀对 `FontEngine.LoadFontFace(Font,int)` 内部实现的假设（Unity 2021.3/TMP 1.4.0 实测；其它版本可能无此重载或签名不同 → fail-open，但仍需逐版本验证）。
- 只做了普通路径/缺失/坏字体实测；非 Regular/大小/重解析点拒收与 hook 内部异常回退是代码路径，未逐一在真机诱导（见 `docs\evidence\bastion-tmp-font-hardening-2026-12-22.md`）。
- Windows OCR 对小号中文「译」可能误识为 `ST`/`GT`/`C3T`，但缺字方块消失、标记/对白可读；本模型无图像输入，未人工目检截图。
- 警告页正文仍英文未进入 XUnity 翻译管线（task-110 既有问题）；TMP fallback 只解决字形渲染，不解决翻译覆盖；`TMP_Text_SetCharArray_Hook3` 的既有 HarmonyX/XUnity Warning 不变。
- 字体许可：用户自备；推荐 OFL Noto Sans CJK Regular（系统已装可直接引用），**不要随产品/仓库分发 Microsoft YaHei/SimSun 等商业字体**；不要把大字体文件拷入仓库。
- 产品化评估、测试证据与完整 API/IL 依据见 `docs\evidence\bastion-tmp-font-hardening-2026-12-22.md`、`docs\evidence\bastion-tmp-font-poc2-2026-12-22.md`。
