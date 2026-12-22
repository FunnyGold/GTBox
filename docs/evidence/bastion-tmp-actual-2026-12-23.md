# 真实 Bastion 直接部署盘点（task-176）：基础 BepInEx/XUnity 缺失 → 未改动真实游戏，仅报告缺口（2026-12-23）

> task-176；已加载并遵循 skill `ponytail`：最小/显式 opt-in/安全。**新工作根 `H:\File\DeepSeek\GTBox`**（旧 `E:\Downloads\DeepSeek` 已不存在；旧隔离工作根已随清理迁至 `H:\File\DeepSeek\gtbox-compat-20261221\new-unity-xunity`，其中 `bastion-font-poc` 已不存在）；目标真实游戏 `E:\Other\Game\F95Zon\未玩\Bastion v6d - Win`。**结论：真实 Bastion 是原版目录，没有 BepInEx/XUnity/Doorstop 任何基础；按任务约定不擅自安装大套依赖、不改真实游戏、未启动真实游戏；因此本轮没有真实部署/OCR 验证，只报告缺口与未来部署/回滚清单。** 未改主产品/版本、未 commit/push/Release/签名、未联网、未复制大字体进仓库、未碰 H 真实库数据。

## 0. 结论摘要

| 项 | 实际结果 |
|---|---|
| 真实目标目录（只读） | `E:\Other\Game\F95Zon\未玩\Bastion v6d - Win`：顶层仅 `Bastion_Data`、`MonoBleedingEdge`、`Bastion.exe`、`UnityCrashHandler64.exe`、`UnityPlayer.dll`；递归 **254 个文件 / 153,423,679 字节**；目录 `LastWriteTime 2026/12/21 12:38:37`、`CreationTime 2026/12/21 12:38:30`。 |
| BepInEx 5.4.23.2 基础 | ❌ **不存在**：无 `BepInEx\` 目录、无 `BepInEx\core\BepInEx.dll`、无 `doorstop_config.ini`、无 `winhttp.dll`/`version.dll` 注入器；递归搜索 BepInEx/doorstop/winhttp 无命中（仅 `MonoBleedingEdge\etc\mono\browscap.ini` 因 `.ini` 通配被列出，是 Mono 自带文件，非 BepInEx 配置）。 |
| XUnity.AutoTranslator 5.6.1 基础 | ❌ **不存在**：无 `BepInEx\plugins\XUnity.AutoTranslator`、无 `XUnity.AutoTranslator.Plugin.Core.dll`、`Bastion_Data\Managed`（125 个文件）无 XUnity/BepInEx/Harmony/AutoTrans 依赖；`Bastion_Data\Plugins` 仅 `x86_64` 子目录。 |
| config/字体/译文/旧 POC | ❌ 无 `BepInEx\config\AutoTranslatorConfig.ini`（因此无 `OverrideFont`/`OverrideFontTextMeshPro`/`FallbackFontTextMeshPro` 可盘点，均“文件不存在”）；无 `BepInEx\Translation`/GTBox 测试译文/后端配置；无 `GtboxTmpCjkPoc2` DLL、无 `font-path.txt`、无旧 POC。 |
| 真实游戏是否被改动 | **0 文件改动/新增/删除**。未创建 `BepInEx` 目录，未部署 `GtboxTmpCjkPoc2.dll`，未创建 `font-path.txt`，未改任何 config，未启动真实 `Bastion.exe`（避免在无 XUnity 基础/无译文时改动真实用户 LocalLow/存档/注册表，也避免无效启动）。 |
| 真实运行/OCR | ❌ **未进行（无法按预期验证）**：无 BepInEx/XUnity 基础 → 硬化插件不会被加载；无翻译表/后端 → 即使运行也是原版英文游戏，无法验证 tofu→中文标记。**不声称任何真实部署/OCR 成功。** |
| 工具侧补齐 | 硬化 v0.3.0 `GtboxTmpCjkPoc2.dll`（**15360 字节，SHA256 `9EEF8CF876AE6F83B6A8F0997ED2E9FAB0D1B8742E28411C3FED048A037FC3D8`**）从旧隔离证据复制到仓库 `tools\compat-new-unity-xunity\tmp-font-poc\GtboxTmpCjkPoc2.dll`（旧 tools 目录原本只有源码/csproj/build.ps1，无预编译 DLL；旧隔离副本 `bastion-font-poc` 已删除但 `evidence\tmp-font-hardening\GtboxTmpCjkPoc2.hardened.dll` 仍在）。仅工具文件，未进产品/未自动启用。 |
| 报告/README | 本报告；`tools\compat-new-unity-xunity\README.md` 追加 task-176 缺口记录。 |

## 1. 只读盘点证据（未运行、未写入真实游戏）

- 目标根目录列表（`Get-ChildItem -Force`）：5 项，无隐藏的 `BepInEx`/`doorstop_config.ini`/`winhttp.dll`/`version.dll`/`changelog.txt`。
- 递归搜索目标内名称匹配 `BepInEx|XUnity|doorstop|winhttp|version.dll|AutoTranslator|font-path|GtboxTmpCjk|*.cfg|*.ini|*.log`：仅命中 `MonoBleedingEdge\etc\mono\browscap.ini`（Mono 内置，非 BepInEx 配置）；无其它命中。
- `Bastion_Data`：`Managed`（125 文件，筛 XUnity/BepInEx/Harmony/doorstop/AutoTrans 无命中）、`Plugins`（仅 `x86_64` 目录）、`Resources`、`StreamingAssets` 及原版资源文件；无 `BepInEx` 配置/插件。
- 真实游戏主要文件 SHA-256（只读计算，作为未改动的对照）：
  - `Bastion.exe`：`88A0D22CF6CE31CEDD03A118755B615D38A46E66681AFDD2849717A7609DC6AB`
  - `UnityPlayer.dll`：`077B1B0ED898349EB60671BAE25C63A1199A9EF22278B3373B291901E621E624`
  - `UnityCrashHandler64.exe`：`AAEFE6491F1A74F582FD7A32E83A62428D59144CB0FC0675A39F20DD885A7032`
- 目标目录在盘点前后文件数/总字节一致（254 / 153,423,679），顶层仍仅 5 项，`BepInEx`/`winhttp.dll`/`doorstop_config.ini` 均 `False`；未启动任何游戏/后端/包装器。
- 工具盘点：`H:\File\DeepSeek\GTBox\tools\compat-new-unity-xunity\tmp-font-poc\` 本轮前仅 `TmpCjkFontPoc.cs`/`TmpCjkFontPoc2.cs`/`GtboxTmpCjkPoc*.csproj`/`build.ps1`/`README.md`/`font-path.example.txt`，无预编译 DLL（旧 E:\Downloads\DeepSeek 隔离根已删）。旧兼容根 `H:\File\DeepSeek\gtbox-compat-20261221\new-unity-xunity\bastion-font-poc` **不存在**（已被清理）；但其 `evidence\tmp-font-hardening\GtboxTmpCjkPoc2.hardened.dll` 仍在（15360B，hash 见上），本轮只读复制到 tools（小文件，非字体）。

## 2. 为何未部署/未运行（按任务约定）

任务①：“若缺 BepInEx/XUnity 基础依赖，先不擅自装大套依赖，报告缺口（或仅在已存在基础时继续）；若已有基础，只新增/更新最小 GtboxTmpCjkPoc2 硬化插件 DLL + 插件旁 font-path.txt……”。真实目录没有任何 BepInEx/Doorstop/XUnity 基础：
- 仅复制 `GtboxTmpCjkPoc2.dll` 到 `BepInEx\plugins\...` 不会被加载（没有 BepInEx 预加载器/注入器）；自行创建 BepInEx 目录或安装 Doorstop/BepInEx 5.4.23.2 + XUnity 5.6.1 属于任务明确不做的大套依赖安装；
- 即使装上 POC，原版真实游戏也没有翻译表（GTBox 的 31 条测试译文只存在于旧隔离副本/项目，不在真实游戏内），无法产生 `【GT译】` 文本可验证；
- 因此本轮**没有对 `E:\Other\Game\F95Zon\未玩\Bastion v6d - Win` 做任何写入**，没有“实际改动文件列表”可列（仅 0 改动）；也没有真实的 BepInEx 日志/OCR，不能声称豆腐块消失或 fallback 注册成功。

## 3. 若未来获授权在真实 Bastion 部署（尚未执行；仅清单）

**前置条件（缺一不可；需用户明确授权安装或已有基础）**：
1. 在真实游戏安装 BepInEx 5.4.23.2（含 Doorstop 注入器 `winhttp.dll`/`doorstop_config.ini`/`BepInEx\core` 等）；最好使用用户已有/认可的离线包，不联网下载未知二进制。
2. 安装 XUnity.AutoTranslator 5.6.1 到 `BepInEx\plugins\XUnity.AutoTranslator\`，并按现有配置要求建立 `BepInEx\config\AutoTranslatorConfig.ini`（`Endpoint`/`Url`/`Language=zh`/`FromLanguage=en`/`OverrideFont=Microsoft YaHei` 等）与翻译表（GTBox 导出的 `GTBox.txt` 或真实运行所需文件；真实游戏当前无这些）。
3. 确认 Bastion 版本与之前验证的 Unity 2021.3 / TMP 1.4.0 相同（真实 exe 名 `Bastion v6d - Win`；`Unity.TextMeshPro.dll` 等需核对），确认无其它 mod 冲突；真实用户 LocalLow/存档先按用户意愿处理（本轮用户规则：不复制副本/不额外备份，因此若执行需记录并谨慎）。

**届时最小新增文件（仅此两个；不改 XUnity 配置/其它 mod）**：
- `E:\Other\Game\F95Zon\未玩\Bastion v6d - Win\BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll` —— 硬化 v0.3.0，**15360 字节，SHA256 `9EEF8CF876AE6F83B6A8F0997ED2E9FAB0D1B8742E28411C3FED048A037FC3D8`**（本轮已补齐到 `H:\File\DeepSeek\GTBox\tools\compat-new-unity-xunity\tmp-font-poc\GtboxTmpCjkPoc2.dll` 供部署）。
- 同目录 `font-path.txt` —— 单行 `C:\Windows\Fonts\NotoSansCJK-Regular.otf`（只引用系统已装 OFL 字体路径；不复制字体文件）；不要另设 env `GTBOX_TMP_CJK_FONT`。
- 运行时：直接启动真实 `Bastion.exe`（或经既有启动工具）；验证 `LogOutput.log` 有 `source=plugin-dir font-path.txt`、`font accepted: family=Noto Sans CJK style=Regular`、`CreateFontAsset(osFont)=ok`、`fallback registered...`、`missingChars=0 fallbackCharacters=...`；OCR New Game 剧情 t≈40.6/48/56/64；自然退出 `exitCode=0`、无残留进程；真实 LocalLow 仅按用户要求/实际运行写入（不再用隔离副本模拟）。
- **回滚方式（未来部署时）**：退出游戏后仅删除上述新增的 `BepInEx\plugins\GtboxTmpCjkPoc2\` 整个插件目录（含 `GtboxTmpCjkPoc2.dll` 与 `font-path.txt`）；若创建过 BepInEx 基础/翻译配置，则属于前置依赖安装，需按对应安装记录单独卸载/恢复（本轮未创建，无现存回滚对象）。POC 不写注册表/系统目录/游戏 Managed，不改 XUnity config；删除插件目录即可停用 TMP fallback。
- 风险提醒（沿用 hardening 报告）：Harmony 前缀依赖 TMP1.4.0 内部签名；只接受 Regular `.otf`/`.ttf`（16KiB–64MiB，非重解析点）；缺/坏字体 fail-open 只 Warn 一次不启用；不捆绑/复制微软字体，Noto 仅运行时引用系统 OFL 路径；警告正文仍英文（XUnity 管线问题，字体不解决）；POC 仍 experimental opt-in，不接主产品默认。

## 4. 本轮仓库改动/证据

- **真实 Bastion 目标目录：0 改动**（无文件新增/修改/删除；未启动；详见 §1 哈希/计数）。
- **GTBox 工具/报告**：
  - 新增 `H:\File\DeepSeek\GTBox\tools\compat-new-unity-xunity\tmp-font-poc\GtboxTmpCjkPoc2.dll`（15360B，SHA256 `9EEF8CF876AE6F83B6A8F0997ED2E9FAB0D1B8742E28411C3FED048A037FC3D8`，从旧隔离证据 `H:\File\DeepSeek\gtbox-compat-20261221\new-unity-xunity\evidence\tmp-font-hardening\GtboxTmpCjkPoc2.hardened.dll` 复制；仅工具文件，不自动捆绑/不默认启用 POC）。
  - `H:\File\DeepSeek\GTBox\tools\compat-new-unity-xunity\README.md` 追加 task-176 缺口记录。
  - 本报告 `H:\File\DeepSeek\GTBox\docs\evidence\bastion-tmp-actual-2026-12-23.md`。
- 未改：主产品/版本/安装器/其它游戏/原件/H 真实库数据；未 commit/push/Release/签名；未联网；未复制大字体进仓库（`font-path.txt` 未创建于真实游戏，仅未来清单；示例已在 tools）。
- 前序 TMP 证据报告仍在 `H:\File\DeepSeek\GTBox\docs\evidence\`：`bastion-tmp-font-2026-12-22.md`、`bastion-tmp-font-poc2-2026-12-22.md`、`bastion-tmp-font-hardening-2026-12-22.md`、`bastion-tmp-font-localconfig-2026-12-23.md`（说明隔离副本已验证，但真实游戏本轮因基础缺失不能套用）。
