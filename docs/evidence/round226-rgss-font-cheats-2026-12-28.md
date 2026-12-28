# G7/G3 RGSS 作弊脚本内置字体 fallback（2026-12-28，Round85）

- 起点：H 安装 1.88.55+76347cd50b3a898c33ae1af6ce762cde3b0b88c5（commit 76347cd5）；本轮产品推进到 1.88.56（本地，未 push/未 Release/未签名）。
- 目标：解决 RGSS 独立字体修复与 RGSS 作弊脚本互斥导致“装作弊后无字体 fallback”的缺口：新版作弊脚本内置 `Font.default_name` fallback，并让两端互相识别/提示。

## 1. 代码改动
- `src/GTBox.Core/Engines/RgssCheats.cs`
  - `BuildRubyScript`：`built = RgssFontFix.BuildRubyScript() + "\n" + built;`（新版 GTBoxCheats 脚本内置 Font.default_name CJK/Emoji fallback）。
  - `Install` 开头：`if (RgssFontFix.IsInstalled(g)) return (false, "检测到 RGSS 字体修复已安装：请先卸载字体修复再安装 RGSS 作弊脚本（新版作弊脚本已内置 Font.default_name fallback）。");`
- `src/GTBox.Core/Engines/RgssFontFix.cs`
  - 新增 `CheatScriptHasFontFallback(g)`：读当前 Scripts 指向（松散文件或加密包条目），解析 Ruby 段，检测 `Font.default_name` + `_gtbox_fb` + `Microsoft YaHei`。
  - `Install` 遇 `RgssCheats.IsInstalled`：已内置 → `(true, "RGSS 作弊脚本已内置 Font.default_name fallback，无需单独安装字体修复。")`；未内置 → 拒绝并提示先卸载/重装作弊脚本。
  - `Status`：未装独立字体修复但作弊脚本已内置时消息为“当前：RGSS 作弊脚本已内置 Font.default_name fallback（无需单独安装字体修复）”。
- `src/GTBox.App/SelfTest.RgssFontFix.cs`：新增 2 条断言（作弊脚本 built/安装后含 fallback，`RgssFontFix.Install` 返回已内置且 Status 说明，作弊卸载还原；独立字体修复安装后 `RgssCheats.Install` 被拒绝）。

## 2. 验证
- Debug build exit0；Debug selftest **1764/1764 PASS**（`r226-rgss-font-cheats\selftest-debug\logs\selftest-20261228-232045.log`）；8 条 RGSS 字体/作弊协作断言 PASS（原 6 + 新 2）。
- 新断言输出：
  - `G7/G3 RGSS作弊脚本内置Font.default_name fallback；RgssFontFix识别无需单独安装 — 已安装 RGSS 作弊脚本：GTBoxCheats（F8 呼出面板） / RGSS 作弊脚本已内置 Font.default_name fallback，无需单独安装字体修复。`
  - `G7/G3 独立RGSS字体修复已安装时作弊脚本安装被拒绝并提示先卸载 — 检测到 RGSS 字体修复已安装：请先卸载字体修复再安装 RGSS 作弊脚本（新版作弊脚本已内置 Font.default_name fallback）。`
- 从干净 HEAD 07760958 重建 publish+setup 成功；H 安装 `1.88.56+0776095859d80c72e38dc9f6d16f77a718a20dec`（GTBox/CLI 一致）；H release selftest **1763/1763 PASS**（`r226-rgss-font-cheats\h-selftest\logs\selftest-20261228-233129.log`，含 2 条新协作断言）。
- 安装版 H CLI 只读复核 `sayoko`：`Scripts=Data\Scripts.rvdata2；脚本段数=182；加密包=False；当前：未安装 RGSS 字体修复`；`iniSame=True scriptsSame=True files=4086`；exit0；无残留进程。
- 本地镜像/dist 同步 1.88.56；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 3. 最终门禁（待补记）
- H 1.88.56 安装 / release selftest / 安装版 CLI 只读检查 / 镜像同步 待收尾。

## 4. 边界与后续
- 未在真实运行游戏验证作弊脚本+字体 fallback 的运行时/字体像素；旧版已安装 RGSS 作弊脚本不会自动升级获得 fallback（需重装作弊脚本）。
- 独立字体修复与作弊脚本互斥（先卸载字体修复再装作弊，作弊脚本自带 fallback）；加密包仅合成 v3 自测；系统字体依赖；不打包字体；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
