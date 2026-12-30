# Round128 证据（注入主线，T4-A）：Unity Mono 基线复现与审计更新 + 注入策略决定（Bastion 审计副本；1.88.81，无产品改动）

日期：2026-12-30 09:0x–09:2x（Asia/Shanghai）
轮次：Round 128（goal round 131；承接 Round127；非推送节点，下次推送 Round135）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r272-t4a-unity-baseline`
版本：产品保持 **1.88.81**（无代码改动；H 安装 `1.88.81+998f0d01eb9cb06d6be4086044dc53b126f6e929`）
性质：**注入主线（T4-A 起步）**：T4 Unity Mono 一键化——基线复现（只读检查既有 Bastion 审计副本，不写游戏/真实 H）、g21 审计以来代码变化核对、注入策略决定。

## 1. 基线与只读实测（H 1.88.81 CLI；隔离 `GTBOX_DATA_DIR=r272...\data`；仅操作既有审计副本 `r127-unity\copies\bastion-run`，不启动游戏/不改文件）
- 审计副本：`G:\AI\DeepSeek\gtbox-audit-20261224\r127-unity\copies\bastion-run`（315 文件/157,302,130B；已有历史安装 BepInEx/XUnity/doorstop/`_gtbox_runtime_backup`/`bastion-run.zh-CN.gtbproj`）。
- `H:\Game\Other\GTBox\gtbox-cli.exe xunity --check --game <副本>` → **exit 0**（输出 `r272-t4a-unity-baseline\xunity-check.out.txt`）：
  - `Unity 游戏：bastion-run`；引擎：Unity（GTBox 只能提取文本，不能回写；显示中文走 XUnity.AutoTranslator 运行时替换，不改包）；
  - ① **BepInEx 注入框架：已装，Doorstop=winhttp.dll**；
  - ② **XUnity.AutoTranslator：已装 XUnity.AutoTranslator.Plugin.BepInEx.dll**；**TMP 中文字体 fallback：未部署（可用 xunity --install 部署）**；
  - ③ 译文表位置 `<副本>\BepInEx\Translation`；**项目：20/226 条已译**；可导出提示。
- 文件核对（只读）：`doorstop_config.ini`：`enabled = true`、`target_assembly=BepInEx\core\BepInEx.Preloader.dll`；`.doorstop_version`=**4.3.0**；`BepInEx\core\BepInEx.dll` FileVersion=**5.4.23.2**；`BepInEx\plugins\XUnity.AutoTranslator\` 含 `XUnity.AutoTranslator.Plugin.BepInEx.dll`、`Plugin.Core.dll`、`Plugin.ExtProtocol.dll`、`ExIni.dll`、`Translators\`；`BepInEx\config\AutoTranslatorConfig.ini`：`[Service] Endpoint=CustomTranslate`、`[General] Language=zh / FromLanguage=en`、`[Custom] Url=http://127.0.0.1:18791/`、`[Behaviour] OverrideFont=Microsoft YaHei / FallbackFont=Microsoft YaHei`。
- 备注：E 原版 Bastion（`E:\Other\Game\F95Zon\未玩\Bastion v6d - Win`，319 文件/157,225,650B）也含 BepInEx 等历史安装文件；本轮未触碰原版与真实 H；只读 check 的 APPDATA 等环境变量设置行因 `$home` 为只读变量报错但未影响只读检查，`GTBOX_DATA_DIR` 已隔离到 r272 data。

## 2. g21 审计结论复核（对照 1.87.88/1.87.94 → 现 1.88.81）
- 自 2026-12-27 g21 审计（`docs/evidence/g21-unity-oneclick-audit-2026-12-27.md`）以来与 Unity/XUnity 相关的代码提交：
  - `ec9e6dee`（1.87.89）：CLI 独立命令 `xunity/renpyoverlay/xunity-serve` 共享 `TryBindProject` 新 gbproj 路由（修复 `--check/--export/--import` 看不到游戏根工程）；
  - `d35bac81`（1.87.95）：产品化 Unity **TMP 中文 fallback**——内嵌 POC2 DLL 资源 + XUnity 安装器 auto 部署（BepInEx 插件 + font-path 仅路径不复制字体）/`--tmp-cjk-font auto|none|<path>`/`--check` 状态 + 17 自测；`52c24bc4` 测试修复、`e46f0d34`/`9874bb1b` 归档 H1.87.95 TMP 闭环真机（Chelsea SDF 缺字 9→0、OCR 显示模式/全屏窗口成功、恢复校验）。
- 当前 CLI 仍只有 `xunity --install/--check/--export/--import` 与 `xunity-serve`（`XUnityCommand.cs` 用法）；`XUnityInstallCommand.cs` 未发现 `--rollback/--uninstall/--backup/--verify-hash` 等选项/事务实现 → g21 缺口现状：
  - ❌ 仍非“从 0 到可运行中文”的真正一键：安装后不自动提取/翻译/导出/起后端/启动/回填；
  - ❌ 安装器仍无事务/哈希校验/备份回滚/卸载/安装后健康检查；
  - ⚠️ IL2CPP 仍为拒绝+手动（nightly/Il2CppInterop 闭环未验证）；
  - ✅ TMP CJK fallback 已产品化（1.87.95：POC2 部署 + `--tmp-cjk-font` 选项 + `--check` 状态），但默认“未部署”，需 `xunity --install` 才会部署；字体仍用户自备/不复制字体文件。

## 3. 注入策略决定（T4-A）
- **决定：Unity Mono 现阶段沿用已验证的 BepInEx 5 + Doorstop（`winhttp.dll` preloader → `BepInEx\core\BepInEx.Preloader.dll`）+ XUnity.AutoTranslator 组件加载**，不改为自有注入器加载；自有注入器加载 BepInEx/自研 bootstrap 保留为后续评估项（T4-E/单独 spike）。
- 理由：① 该链路已在 Bastion 真机闭环（g21：BepInEx 5.4.23.2 + XUnity 5.6.1 + xunity-serve CustomTranslate，主菜单 OCR 新目标中文）；② 基线复核确认副本安装状态完整、`xunity --check` 能识别；③ 自有注入器替换需验证 Mono preloader 初始化时机/版本兼容/回滚成本，未有证据前不拿已验证链路冒险；④ 用户要求可回滚/可诊断 → 下一阶段 T4-B 优先做安装事务化（备份/哈希/失败回滚/卸载/健康检查），而不是更换加载器。
- 风险与边界：BepInEx/Doorstop/XUnity 为第三方开源组件（不打包/不复制闭源，使用离线合法来源/用户自备）；安装会向游戏目录写入 BepInEx/配置/译文表 → 必须在备份前提下进行、只放在游戏文件夹内；作弊验收仍按 GTBox UI 口径（BepInEx 安装属脚本/插件分支，不计入注入作弊验收）。

## 4. T4 后续（Round129 起）
- **T4-B（下一轮优先）**：事务化一键安装——安装前备份（游戏文件夹内）、离线源/下载哈希校验、失败回滚、`--uninstall`/恢复、安装后健康检查（DLL 集合/版本/Doorstop 目标/Mono vs IL2CPP 判定）；在隔离副本上用成功/失败/取消用例验证（先不改原版 Bastion）。
- T4-C 端到端一键中文化链路（安装→导出→翻译→起 xunity-serve→启动→体检→主菜单 OCR）；T4-D 运行时补漏闭环；T4-E TMP/UGUI/版本矩阵 + IL2CPP 边界 + 自有注入器评估；T4-F 门禁/文档/推送。
- 状态：产品保持 1.88.81（H `1.88.81+998f0d01…`）；Debug1783/H1782 复用 Round123；E dist 1.88.77–81；G/E 同步 clean；未 push（非节点，下次 **Round135**）；远端 main `bb9d1ff7`；无残留进程；共享任务无 in_progress。
