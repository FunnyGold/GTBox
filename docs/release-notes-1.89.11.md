# GTBox 1.89.11 发布说明（Round322，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T5-D 2.1 诊断可见性 + CLI 用法提示补齐**——stats 的 `selected` 条目新增 `raw_preserved` 布尔值（区分经 `--preserve-raw-keys` raw 保留入选的条目）；`--run-project` 缺失参数的错误用法提示补上 `[--preserve-raw-keys]`。不改变 map 内容、raw-exact 匹配、线缆限制或默认 OFF 行为。

## 变更（1.89.11）
- `GodotNativeMap`：`stats.selected[]` 每项新增 `"raw_preserved": true|false`（OFF 全 false；ON 标记以 raw original 分组并经线缆/冲突检查入选的条目）；原有 `preserve_raw_keys`、`raw_preserved_eligible_keys`、`raw_preserved_selected_keys`、`skipped_reason_counts`/`skipped_samples` 保留。
- `GodotNativeCommand`：`--run-project` 缺参数时的用法提示第二行补 `[--preserve-raw-keys]`（主 `--help` 已有）；不影响实际参数解析。
- 自测断言：`--preserve-raw-keys` 夹具 ON 的 selected 5 条中恰有 3 条 `raw_preserved=true`（`Skipping…`/`Start `/`FullＡ`），`Start`/`Ok` 为 false；OFF 的 selected 全部 false。
- 版本六文件升 **1.89.11**；README 发布说明链接更新。

## 验证
- Debug 构建 0 错误；Debug 自测 **1807/1807**（`rawSelectedFlags=True`）。
- H 1.89.11 静默安装 exit0；H 自测 **1806/1806**（新断言 PASS）；H `1.89.11+daebe881a6ace203e2ce6f5ce102aac075a2ebdd`。
- 发布物：zip 112,977,759B SHA `D47779D7E922F16B9AAA7A08032DCB039AB65E37DC22EAD4B56BE9BA323F0B0C`；setup 100,654,879B SHA `DDE8D26C7BA6D942A0396B9F407203250C7BC95ED2DC0F25297BFCCC60DC73A8`。
- H CLI 离线验证（r423，不启动游戏）：ON map 25 条、selected `raw_preserved=true` 8 条；OFF map 17 条、selected 全 false；ON/OFF map 与 1.89.10 逐字节一致；`--run-project` 专用错误用法提示已含 `[--preserve-raw-keys]`。
- 边界：未启动游戏/未注入/未做作弊 UI 验收；未推送/未 Release/未签名。

- 已随 Round325 从 E 镜像推送 GitHub main（`7a2e23d0..027a4a2b`，14提交；远端 main `027a4a2b…`）；1.89.11 首次上 GitHub；未 Release/tag/签名。
