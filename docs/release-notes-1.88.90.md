# GTBox 1.88.90 发布说明（Round140，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**GUI 缺陷修复（Round140 真机发现）**：设置页“安装/更新 XUnity 汉化包…”与“一键准备…”按钮在**选中游戏后项目加载期间**因全局 `Busy=true` 被禁用；项目加载完成 `Busy=false` 时没有刷新 `CanInstallXUnity/CanPrepareXUnity`（只在 `SelectedGame/Project/XUnityInstallBusy` 变化时刷新），导致两个按钮一直保持禁用。修复：`OnXUnityInstallPropertyChanged` 增加 `nameof(Busy)` 分支，刷新 `CanInstallXUnity`/`CanPrepareXUnity`/`XUnityInstallBlockReason` 并 `RaiseCanExecuteChanged()`（两个命令）。
产品提交：`b2c55dbd13e65a980fbcbd5bddfc8d83b902958b`（1.88.90）。

## 变更（1.88.90）
- `src/GTBox.App/MainViewModel.XUnityInstall.cs`：`OnXUnityInstallPropertyChanged` 新增 `case nameof(Busy)`；不清空安装状态/日志尾行，仅刷新可用性、禁用原因与命令可执行性。
- 版本六文件 1.88.90；Debug **1789/1789**、H **1788/1788**（无新增断言）。
- 验证：Round140 GUI 真机（见 `round284-t4c-gui-prepare-2026-12-30.md`）：修复前一键准备按钮 `enabled=false`（原因文本“请先选择一个游戏…”在选中后仍未刷新）；修复后选中 Bastion → 项目加载完成 → 按钮 `enabled=true`，点击/确认/执行成功。
