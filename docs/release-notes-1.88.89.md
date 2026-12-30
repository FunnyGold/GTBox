# GTBox 1.88.89 发布说明（Round140，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**T4-C/T4-B GUI 产品化**：在新主壳「设置 → 运行参数 → Unity / XUnity 安装选项」新增 **一键准备（安装 + 导出译文 + 健康检查）** 按钮/命令/确认框——调用真实 CLI `xunity --prepare`（事务化安装/配置，失败自动回滚 → 导出项目译文到 `BepInEx\Translation\<语言>` → 健康检查摘要；不启动游戏/后端），复用既有 XUnity 安装的确认/子进程/取消/防重入/日志尾行 UI。
产品提交：`6a1db56612cdd1e770e92cdbc8a1756dcdd5c158`（1.88.89）。
上次 GitHub 推送：Round135（`57380a42`）；下次推送节点：工作轮 Round145。

## 变更（1.88.89）
- `XUnityInstallRunner.BuildCliArguments(..., string verb = "--install")` 与 `BuildPlan(..., string verb = "--install")`：支持替换 `xunity` 动作（`--install` 默认 / `--prepare`），其它参数（`--game/--port/--font/--tmp-font/--il2cpp-auto|--no-il2cpp-auto`）与宿主解析不变；现有调用方无需改动。
- `MainViewModel.XUnityInstall.cs`：新增 `PrepareXUnityCommand`、`CanPrepareXUnity`、`PrepareXUnityAsync(hostExeOverride)`、`BuildXUnityPrepareConfirmText(hostExeOverride)`；`BuildXUnityInstallPlan(..., string verb = "--install")`；`InstallXUnityAsync` 与 `PrepareXUnityAsync` 共用 `RunXUnityVerbAsync(verb, ...)`（同一 `XUnityInstallBusy`/`AcquireBusy`/取消/日志尾行/状态，按操作名显示“升级/安装”或“一键准备”）；确认框说明 ① 事务安装/配置（游戏内 `_gtbox_backup\xunity-<时间戳>` 备份、失败回滚）② 导出 `BepInEx\Translation\<语言>\Text\GTBox.txt` ③ 健康检查摘要；不启动游戏/后端、不删除安装项以外文件；下载 zip 校验 SHA-256；IL2CPP 默认关闭时会被拒绝且不写盘。
- `ConstructivistShellWindow.XUnity.cs`：`OnPrepareXUnityClick`（CanExecute/原因提示 → `Ui.Confirm` 确认 → `PrepareXUnityAsync`）。
- `ConstructivistShellWindow.xaml`：设置页 Unity 区新增按钮 **“一键准备（安装 + 导出译文 + 健康检查）…”**（`SettingsButtonSignal`，`IsEnabled={Binding CanPrepareXUnity}`，`AutomationProperties.Name="一键准备XUnity汉化包"`）及说明文字。
- `SelfTest.XUnity.cs` 新断言：`[PASS] XUnity 安装/准备参数：默认 --install；--prepare 时替换为 xunity --prepare 且保留 --game/--port/--font/--no-il2cpp-auto`（Debug **1789/1789**，H **1788/1788**）。
- 版本六文件 1.88.89。

## 验证
- 真机（`r284-t4c-gui-prepare`，H 1.88.89/1.88.90/1.88.91）：UIA 实际点击主壳 → 设置 → 运行参数 → “一键准备XUnity汉化包” → 确认框（`确认一键准备 XUnity 汉化包`，取消/确定）→ 确定 → CLI 子进程 `--prepare` 完成；过程中发现并修复两个缺陷（1.88.90 按钮 Busy 刷新、1.88.91 `GTBox.exe --cli` UTF-8 输出）；最终 1.88.91 真机通过（备份/导出/插件/日志中文/无残留）。
- 边界：本轮 GUI 仅在“BepInEx/XUnity 已装”的 Bastion 副本上验证（安装步骤跳过、未走 GUI 下载）；GUI 取消/未安装全新下载路径未真机；GUI `--play` 入口未做；见 Round140 证据。
