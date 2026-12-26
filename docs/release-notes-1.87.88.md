# GTBox 1.87.88 更新说明（Round124；修复 Ren'Py/Godot 常规嵌入在加载窗阶段误报“游戏窗口在启动完成前失效”）；本地构建，未 push/未 Release

## 问题
用户反馈 Ren'Py 和 Godot 选择「嵌入模式」时加载窗显示「启动失败：游戏窗口在启动完成前失效」。真机复现 BrokenSky Ren'Py 常规加载窗路径：游戏冷启动先出现临时窗口（约4:1），约9-10秒后句柄被销毁并由真正主窗口替换；`WaitStartupReadyAndRevealAsync` 每120ms检查，比 `_hwndWatch` 的1.5s恢复更早看到 `GameHwnd` 失效，`StartupLoadingPolicy.EvaluateStartupReadiness(true, false, ...)` 立即判 Gone 抛异常并关闭/清理本次游戏进程。但 `--embedhosttest`（autoTest 不跑就绪等待）同一游戏可成功靠定时器重找并重新嵌入，证明不是游戏本身无法嵌入，而是就绪等待与窗口恢复的竞态。

## 修复（4文件）
- `NativeEmbedSession.TryRecoverGameWindow(bool allowHiddenCurrent=false)`：运行期原行为不变；启动等待期允许旧窗口仍存在但已隐藏（引擎临时 splash/隐藏旧窗）时按同一 PID 重找可见新窗；避免无意义重嵌同一 HWND。
- `NativeHostWindow.WaitStartupReadyAndRevealAsync`：进程活着但窗口句柄临时失效/隐藏时，先每轮尝试按同一 PID 重找并重新嵌入、重排面板；不立即判 Gone，等待引擎重建窗口（恢复宽限=就绪最大等待 maxWait，默认12s）；只有游戏真实退出，或窗口失效持续到宽限上限才失败。自动重排/重绘/加载进度保留。
- `StartupLoadingPolicy.ShouldAbandonMissingStartupWindow(alive,invalidForMs,graceMs)` 纯策略；原 `EvaluateStartupReadiness` 运行期语义不变。
- `SelfTest.EmbedDisplay` 新增启动期窗口缺失宽限断言（debug构建0错）。

## 真机验证（Debug补丁版，隔离数据/副本）
- **BrokenSky Ren'Py**：修复前常规加载窗复现失败日志 `[22:40:08] WARN 启动失败：游戏窗口在启动完成前失效`，随后清理游戏PID17320；修复后同路径加载：`启动等待：游戏窗口被引擎替换，已按同一 PID 重找并重新嵌入`，22:47:46 `启动加载完成：宿主已显示（[VN] BrokenSky-V0.7.1-win，窗口1280×860 DIP，位置320,110）`，加载窗消失、宿主+游戏子窗存在；游戏子窗标题实测中文“破碎天空”（Ren'Py覆盖层生效），进程存活Responding。
- **Going Flat Godot**：补丁版隔离副本真实GUI选择嵌入：23:02:14嵌入宽高比，23:02:24 `启动加载完成：宿主已显示（Going Flat，窗口1280×860 DIP，位置320,110）`；无失败；游戏进程存活Responding，宿主加载窗关闭。完整冷启动（含覆盖包准备）约75s。
- Debug构建成功；完整 selftest/最终装包见补记。未在真实游戏原件上测试；真实用户存档/原件未写；测试进程只按精确PID清理。
- 若用户遇到的是其它 Godot 样本仍有失败（如游戏进程真实退出/独占全屏/加密PCK无法准备），新逻辑仍保留进程退出失败与宽限后失败，不再把活进程临时窗口替换当失败；建议带 `data\\logs\\gtbox-YYYYMMDD.log` 再反馈。

## 产物
- 版本1.87.88（本地，未push/未Release/未签名）；补丁文件见git diff；测试证据audit `r124-embed-debug`；详细文档见补记/P0。


## 最终验收补记
- publish.ps1 干净提交26d534ea构建通过；Setup/zip生成；安装到H后 `ProductVersion=1.87.88+26d534ea71838a263df946d7c28cfd17915861d7`；H1.87.88完整selftest **1614/1614 PASS**（比1.87.87+1新增窗口缺失宽限断言）；未push/未Release/未签名。
- 最终已安装H1.87.88隔离真实GUI（BrokenSky审计副本；GTBOX_DATA_DIR/APPDATA/TEMP/USERPROFILE全部audit）：23:15:06点击运行→嵌入确认；日志23:15:18宽高比4.000→1.778，23:15:21 `游戏窗口句柄失效：已重找 HWND=0x110A66 并重新嵌入` + `启动等待：游戏窗口被引擎替换，已按同一PID重找并重新嵌入`，23:15:22 `启动加载完成：宿主已显示（[VN] BrokenSky-V0.7.1-win，窗口1280×860 DIP，位置320,110）`；加载窗消失，宿主+覆盖层窗存在，BrokenSky PID21828 Responding=True；随后仅精确清理自启PID。日志audit `r124-embed-debug\\broken-after-gui-H188.log`。
- Debug补丁构建0错；先期补丁Debug版同路径BrokenSky成功与Godot Going Flat成功（23:02:14嵌入→23:02:24宿主显示，无失败）日志 `broken-after-gui.log`/`godot-after-gui.log`。
- 已知边界：Not every Godot/RenPy error is this race；若游戏进程真退出/独占全屏/加密PCK无法准备覆盖包/被安全软件终止，仍会按原逻辑失败并显示原因；其它新导入游戏未逐款实测；截图OCR不能可靠读GPU嵌入内容，以日志+子窗标题+进程状态为证据。
