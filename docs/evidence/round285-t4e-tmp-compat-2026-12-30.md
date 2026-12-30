# Round141 证据（注入主线，T4-E）：TMP fallback 旧 Unity 不兼容根因 + 兼容性诚实跳过（1.88.92）

日期：2026-12-30 14:4x–15:0x（Asia/Shanghai）
轮次：Round 141（goal round 144；承接 Round140；非推送节点，下一节点 **Round145**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r285-t4e-tmp-compat`
产品：**1.88.92**（`e532c7bf05916510c1233499331c8dd2523b24f5`）；H 安装 `1.88.92+e532c7bf05916510c1233499331c8dd2523b24f5`
性质：**注入主线（T4-E 修正）**：查清 Round138 在 A Small Village（Unity 2019.1.0f2）上“插件被列出加载但无 `[TmpCjkPoc2]` 运行日志”的原因——程序集依赖的新 `UnityEngine.TextCoreFontEngineModule` 在旧 Unity 不存在；部署器/状态检查改为只读判定兼容性，不兼容时诚实跳过不写插件。

## 1. 根因（只读对比）
| 程序集（`*_Data\Managed`） | A Small Village（Unity 2019.1.0f2） | Bastion（Unity 2021.3.13f1） |
|---|---|---|
| `Unity.TextMeshPro.dll` | 331,264B（有） | 370,688B（有） |
| `UnityEngine.TextCoreModule.dll`（旧合并模块） | 32,256B（有） | 无 |
| `UnityEngine.TextCoreFontEngineModule.dll`（新字体引擎模块） | **无** | 51,224B（有） |
| `UnityEngine.TextCoreTextEngineModule.dll` | 无 | 194,072B（有） |
- 内嵌插件 `GtboxTmpCjkPoc2.dll` 的元数据字符串含 `UnityEngine.TextCoreFontEngineModule`、`UnityEngine.TextCore.LowLevel`、`InitializeFontEngine`：插件按 Unity 2020+/2021 的拆分模块编译。
- 2019.1 样本没有 `UnityEngine.TextCoreFontEngineModule.dll`，BepInEx 虽打印 `Loading [GTBox TMP CJK Font POC2 (hardened) 0.3.0]`，但类型/依赖无法实例化，`Awake` 不执行 → 无 `[TmpCjkPoc2]` 日志、无 fallback 注册（fail-open 未崩溃）。Bastion 两侧模块齐全，Round134 日志 10 行正常。

## 2. 实现（`e532c7bf`，1.88.92）
- `XUnityTmpCjkFont.cs`：
  - 新增 `XUnityTmpRuntimeCompat { Compatible, Incompatible, Unknown }`；`XUnityTmpCjkFontState.UnsupportedRuntime`。
  - `CheckTmpRuntime(gameRoot, out reason)`：枚举 `<root>\*_Data\Managed`；含 `UnityEngine.TextCoreFontEngineModule.dll` + `Unity.TextMeshPro.dll` → Compatible；有 Managed 但缺新模块 → Incompatible（原因“未找到 UnityEngine.TextCoreFontEngineModule.dll（旧版 Unity 只有 UnityEngine.TextCoreModule.dll 等旧 TextCore 模块，与本插件依赖的新字体引擎模块不兼容）”）；缺 TMP → Incompatible；无 Managed → Unknown（测试夹具/未知结构沿用旧行为）。
  - `Deploy`：在 IL2CPP 判断后、`ResolveFont` 前检查；Incompatible → State=`UnsupportedRuntime`、Message=`TMP中文字体fallback：不适用（<原因>；已跳过部署，不写插件）`，不创建插件目录/不写文件；不计入安装失败（`XUnityInstallCommand` 仅把 Invalid/Failed 视为失败）。
  - `DescribeStatus`（`--check`）：Incompatible → `TMP中文字体fallback：不适用（<原因>；不部署）`；`--health` 复用。
- `SelfTest.XUnityTmpCjkFont.cs` 新断言：`[PASS] TMP fallback 运行库兼容性：旧版仅 TextCoreModule → Incompatible/不部署不写插件；含 TextCoreFontEngineModule → Compatible；无 Managed → Unknown — old=Incompatible/UnsupportedRuntime new=Compatible unknown=Unknown`（Debug **1790/1790**、H **1789/1789**）。
- 版本六文件 1.88.92；未改 POC 插件 DLL 本体（仍 9eef8cf8…）。

## 3. 真机验证（`r285-t4e-tmp-compat`；H 1.88.92 CLI；隔离 GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE；离线源 `xunity-bepinex5`；Noto Regular；30s 级）
- **旧 Unity 样本 A Small Village v0.7（2019.1.0f2）副本**：
  - `xunity --prepare --game work\old --force --from <离线源> --port 18791 --tmp-cjk-font "C:\Windows\Fonts\NotoSansCJK-Regular.otf"` → **exit 0**；输出含 `TMP中文字体fallback：不适用（未找到 UnityEngine.TextCoreFontEngineModule.dll（旧版 Unity 只有 UnityEngine.TextCoreModule.dll 等旧 TextCore 模块，与本插件依赖的新字体引擎模块不兼容）；已跳过部署，不写插件）`；`BepInEx\plugins\GtboxTmpCjkPoc2` **不存在**（`oldPluginDirExists=false`）。
  - 独立 `xunity --health --game work\old` → **exit 0**：`TMP中文字体fallback：不适用（…；不部署）`。
  - `xunity --check --game work\old` → **exit 0**：`TMP中文字体fallback：不适用（…；不部署）`。
  - 原样本未动：186 文件/267,839,444B、无 BepInEx、无 backup。
- **新 Unity 样本 Bastion 工作副本（2021.3.13f1）**：
  - 同命令 `xunity --prepare --game work\new --force --from <离线源> --port 18791 --tmp-cjk-font Noto` → **exit 0**：`TMP中文字体fallback：已部署（字体 NotoSansCJK-Regular.otf；仅Unity/TMP兼容版本生效，失败fail-open不崩）`；插件目录存在；`GtboxTmpCjkPoc2.dll` SHA-256 `9eef8cf876ae6f83b6a8f0997ed2e9fab0d1b8742e28411c3fed048a037fc3d8`；`font-path.txt`=`C:\Windows\Fonts\NotoSansCJK-Regular.otf`；health/check 均 `已部署`。
  - 原 `r127-unity\copies\bastion-run` 未动：315 文件/157,302,130B、无 backup。
- 工作副本（old/new）与隔离 data 已删除；`GTBox.exe`/`gtbox-cli.exe`/`Bastion.exe` 残留 0。

## 4. 边界
- 本轮未重新启动游戏：Bastion 的 TMP 实际字形恢复（missingChars=0/fallbackCharacters=9/OCR 显示模式+全屏窗口）已在 Round134 证据；A Small Village 现在不再部署插件（之前部署的 DLL 本就不生效，新版安装/准备不再写）。旧 TextCoreModule 游戏若能运行 TMP fallback 需另行适配旧模块/重建插件，本轮不宣称。
- 检测仅基于 `*_Data\Managed` 的标准 Mono 布局；无 Managed 目录（未知结构/selftest 夹具）→ Unknown，保持旧行为（仍部署并仅提示兼容版本生效）。
- 未改 POC 插件 DLL（仍要求 Unity 含 TextCoreFontEngineModule）；`--tmp-cjk-font none` 仍可移除已部署文件（Disable 路径不变）。
- 无代码改动以外的 GUI/CLI 行为变化；`--prepare` 对不适用仍 exit0（不是失败）。

## 5. 门禁与状态
- Debug **1790/1790**（`selftest-debug\logs\selftest-20261230-145349.log`，含运行库兼容性断言）；H **1789/1789**（`verify\h-selftest\logs\selftest-20261230-150335.log`）。
- H CLI bridge：PID 47256、`echo:h-r141`、exit 0、316ms（`verify\cli-bridge.out.txt`）。
- 三游戏清单一致（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- H 安装 `1.88.92+e532c7bf…`；E dist **1.88.88–1.88.92**（保留最近 5 版，移除 1.88.87）；G/E 提交同步后 clean；**未 push**（远端 main `57380a426a4e01a2e712f47a166017292abf0fc7`；提交后领先 **14** 提交；下一节点 **Round145**）；无残留/无 in_progress。
- 文档：本证据、`release-notes-1.88.92.md`、`计划-T4-UnityMono-2026-12-30.md` §18；README/交接/目标 §5.62/路线图/P0/主计划 §56。

## 6. 下一步（Round142）
- 旧 Unity TMP fallback 若需支持：评估重建 POC 针对旧 `UnityEngine.TextCoreModule.dll` 的兼容版本（或明确不支持）；继续 GUI 余项（`--play` 入口、取消/失败/未装全流程）；T5 Godot 原生桥/字体规划起步；TT 推送节点 Round145（剩余 3 轮：142/143/144）。
