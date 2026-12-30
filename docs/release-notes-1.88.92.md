# GTBox 1.88.92 发布说明（Round141，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**T4-E 修正**：TMP fallback 插件对旧版 Unity 的兼容性诚实跳过——插件引用 `UnityEngine.TextCoreFontEngineModule`（Unity 2020+/2021.3 才从旧 `UnityEngine.TextCoreModule` 拆分出的新字体引擎模块）。Round138 的 A Small Village（Unity **2019.1.0f2**）`Managed` 只有旧 `UnityEngine.TextCoreModule.dll`，BepInEx 虽列出 `Loading [GTBox TMP CJK Font POC2 …]` 但插件程序集无法加载（无任何 `[TmpCjkPoc2]` 运行日志）。现部署器/状态检查先只读判定运行库：缺 `UnityEngine.TextCoreFontEngineModule.dll` 或 `Unity.TextMeshPro.dll` → **不适用，跳过部署不写插件**（`XUnityTmpCjkFontState.UnsupportedRuntime`）；无 `*_Data\Managed`（未知结构/测试夹具）仍按 Unknown 沿用旧行为。
产品提交：`e532c7bf05916510c1233499331c8dd2523b24f5`（1.88.92）；H 安装 `1.88.92+e532c7bf05916510c1233499331c8dd2523b24f5`。

## 变更（1.88.92）
- `src/GTBox.Core/Engines/XUnityTmpCjkFont.cs`：
  - 新增 `XUnityTmpRuntimeCompat { Compatible, Incompatible, Unknown }` 与 `XUnityTmpCjkFontState.UnsupportedRuntime`。
  - 新增 `CheckTmpRuntime(gameRoot, out reason)`：扫描 `<gameRoot>\*_Data\Managed`；有 `UnityEngine.TextCoreFontEngineModule.dll` 且有 `Unity.TextMeshPro.dll` → Compatible；有 Managed 但缺新 TextCore 模块（或 TMP）→ Incompatible（原因含缺失文件名）；无 Managed → Unknown。
  - `Deploy`：在 IL2CPP 判断后、字体解析前调用 CheckTmpRuntime；Incompatible → State=`UnsupportedRuntime`，Message=`TMP中文字体fallback：不适用（<原因>；已跳过部署，不写插件）`，不写任何文件（不视为失败，不影响 BepInEx/XUnity 安装）。
  - `DescribeStatus`（`xunity --check`）：Incompatible → `TMP中文字体fallback：不适用（<原因>；不部署）`；`--health` 复用该状态。
- `src/GTBox.App/SelfTest.XUnityTmpCjkFont.cs` 新断言：`[PASS] TMP fallback 运行库兼容性：旧版仅 TextCoreModule → Incompatible/不部署不写插件；含 TextCoreFontEngineModule → Compatible；无 Managed → Unknown`（Debug **1790/1790**、H **1789/1789**）。
- 版本六文件 1.88.92。

## 验证（`r285-t4e-tmp-compat`；H 1.88.92 CLI；隔离 data；离线源；Noto Regular）
- **A Small Village v0.7（Unity 2019.1.0f2）副本**：`xunity --prepare --force --from 离线源 --port 18791 --tmp-cjk-font "C:\Windows\Fonts\NotoSansCJK-Regular.otf"` → **exit 0**：`TMP中文字体fallback：不适用（未找到 UnityEngine.TextCoreFontEngineModule.dll（旧版 Unity 只有 UnityEngine.TextCoreModule.dll 等旧 TextCore 模块，与本插件依赖的新字体引擎模块不兼容）；已跳过部署，不写插件）`；插件目录 `BepInEx\plugins\GtboxTmpCjkPoc2` **不存在**；独立 `--health` exit0 与 `--check` exit0 均显示 `不适用（…；不部署）`。原样本未动（186 文件/267,839,444B、无 BepInEx/无 backup）。
- **Bastion 工作副本（Unity 2021.3.13f1）**：同命令 → exit0：`TMP中文字体fallback：已部署（字体 NotoSansCJK-Regular.otf；…）`；插件目录存在，`GtboxTmpCjkPoc2.dll` SHA-256 `9eef8cf876ae6f83b6a8f0997ed2e9fab0d1b8742e28411c3fed048a037fc3d8`，`font-path.txt`=`C:\Windows\Fonts\NotoSansCJK-Regular.otf`；health/check 均 `已部署`。原 bastion-run 未动（315/157,302,130B、无 backup）。两副本已删；无残留进程。
- 边界：本轮未重新启动游戏（Bastion TMP 实际字形恢复已在 Round134 验证；A Small Village 现在跳过插件，不再写无效 DLL；旧 TextCoreModule 游戏若要 TMP fallback 需另行适配旧模块/重建插件，本轮不宣称）；检测仅覆盖 `*_Data\Managed` 的标准 Mono 布局，无 Managed 时 Unknown 沿用旧行为；未改 POC 插件 DLL 本体。
- 证据：`docs/evidence/round285-t4e-tmp-compat-2026-12-30.md`。
