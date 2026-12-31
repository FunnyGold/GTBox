# GTBox 1.89.11 发布说明（Round322，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T5-D 2.1 诊断可见性 + CLI 用法提示补齐**——stats 的 `selected` 条目新增 `raw_preserved` 布尔值（区分经 `--preserve-raw-keys` raw 保留入选的条目）；`--run-project` 缺失参数的错误用法提示补上 `[--preserve-raw-keys]`。不改变 map 内容、raw-exact 匹配、线缆限制或默认 OFF 行为。

## 变更（1.89.11）
- `GodotNativeMap`：`stats.selected[]` 每项新增 `"raw_preserved": true|false`（OFF 全 false；ON 标记以 raw original 分组并经线缆/冲突检查入选的条目）；原有 `preserve_raw_keys`、`raw_preserved_eligible_keys`、`raw_preserved_selected_keys`、`skipped_reason_counts`/`skipped_samples` 保留。
- `GodotNativeCommand`：`--run-project` 缺参数时的用法提示第二行补 `[--preserve-raw-keys]`（主 `--help` 已有）；不影响实际参数解析。
- 自测断言：`--preserve-raw-keys` 夹具 ON 的 selected 5 条中恰有 3 条 `raw_preserved=true`（`Skipping…`/`Start `/`FullＡ`），`Start`/`Ok` 为 false；OFF 的 selected 全部 false。
- 版本六文件升 **1.89.11**；README 发布说明链接更新。

## 验证（待本轮发布后补全 H/真实回归）
- Debug 自测 **1807/1807**（`rawSelectedFlags=True`）。
