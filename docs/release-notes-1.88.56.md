# GTBox 1.88.56 更新说明（Round85；本地构建，未 push/未 Release）

## G7/G3：RGSS 作弊脚本内置字体 fallback + 协作保护
- `RgssCheats.BuildRubyScript`：在作弊 Ruby 模板前前置 `RgssFontFix.BuildRubyScript()`，新版作弊脚本自带 `Font.default_name` CJK/Emoji fallback（无需再装独立字体修复）。
- `RgssFontFix`：
  - 新增 `CheatScriptHasFontFallback`：读取当前 `Game.ini` 指向的松散/加密包脚本，检测是否含 `Font.default_name` + `_gtbox_fb` + `Microsoft YaHei`。
  - `Install` 遇到已安装 `RgssCheats`：已内置 fallback → 返回 true “作弊脚本已内置 Font.default_name fallback，无需单独安装字体修复”；旧版未内置 → 提示先卸载/重装作弊脚本（或卸载后安装独立字体修复）。
  - `Status` 在“未安装独立字体修复但作弊脚本已内置 fallback”时明确提示“已内置（无需单独安装）”。
- `RgssCheats.Install`：检测到独立 `RgssFontFix` 已安装时拒绝，提示先卸载字体修复再装作弊脚本（新版作弊脚本已内置 fallback）。
- `SelfTest.RgssFontFix` 新增 2 条断言（作弊脚本含 fallback + `rgssfont --install` 识别无需安装 + 状态说明；独立字体修复安装时作弊脚本安装被拒绝）。

## 实测
- Debug selftest **1764/1764 PASS**（`r226-rgss-font-cheats\selftest-debug\logs\selftest-20261228-232045.log`）：
  - `G7/G3 RGSS作弊脚本内置Font.default_name fallback；RgssFontFix识别无需单独安装 — 已安装 RGSS 作弊脚本：GTBoxCheats… / RGSS 作弊脚本已内置 Font.default_name fallback，无需单独安装字体修复。`
  - `G7/G3 独立RGSS字体修复已安装时作弊脚本安装被拒绝并提示先卸载 — 检测到 RGSS 字体修复已安装：请先卸载字体修复再安装 RGSS 作弊脚本（新版作弊脚本已内置 Font.default_name fallback）。`
  - 其余 6 条字体修复断言（Ruby/松散安装/状态/卸载/加密包安装/卸载）仍 PASS。
- 从干净 HEAD 07760958 重建 publish+setup 成功；H 安装 `1.88.56+0776095859d80c72e38dc9f6d16f77a718a20dec`；H release selftest **1763/1763 PASS**（`r226-rgss-font-cheats\h-selftest\logs\selftest-20261228-233129.log`）。
- 安装版 H CLI 只读复核 sayoko：未安装/182 段/散装；`iniSame=True scriptsSame=True files=4086`；exit0。
- 本地镜像/dist 同步 1.88.56；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。
- 边界：未在真实运行游戏验证 `RgssCheats`+字体 fallback 的字体像素/运行行为；旧版已安装的 RGSS 作弊脚本不会自动获得 fallback（需重装）；与独立字体修复互为保护（先卸载再装作弊）；加密包仅合成 v3 自测；系统字体依赖；不打包字体；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。证据：`docs/evidence/round226-rgss-font-cheats-2026-12-28.md`。
