# P0-2 App 非视觉调用点接入报告（task-6）

日期：2026-12-19  
负责：storage-safety-dev  
范围：App 非视觉调用点接入 Core 的 `StorageWriteException`/禁写状态；未改 XAML、未改 Shell 视觉/文案、未改 RuntimeInjection/EngineDetector/Launching、未触碰 H 真实数据、未 commit/push。

## 一、本次修改的文件

| 文件 | 本次改动 |
|---|---|
| `src/GTBox.App/MainViewModel.cs` | 新增 `StorageWarning/HasStorageWarning/RefreshStorageWarning`、`TrySaveSettings`、`TrySaveLibrary`、`ReportStorageError`；接入所有 Settings/Library 保存、扫描、移除、启动记录等调用点。 |
| `src/GTBox.App/MainViewModel.Cover.cs` | 封面设置/清除/批量封面的 `Library.Save` 改为受控 helper，失败回滚 `CoverPath` 并不进入成功状态。 |
| `src/GTBox.App/Views/ConstructivistHostOverlayWindow.cs` | 悬浮按钮位置、引导“不再提示”、活动标签页偏好的保存失败不再 `catch {}` 静默；回滚内存偏好，写 `Log.Warn` 并 `ShowToast(..., true)`。 |

说明：`MainViewModel.Locale.cs` 和 `RuntimeHostWindow.xaml.cs` 在本次接手时已由其它 agent 做好异常控制（详见下），本次**未改**这两个文件；`ConstructivistShellWindow.xaml.cs` 也已由主代理接好，本次只读核对并列待补提示点。

## 二、新增 helper 与属性（供主代理 UI 使用）

位于 `MainViewModel.cs`：

- `public string StorageWarning { get; private set; }`：空串表示正常；否则为 Settings/Library 读取禁写或 Library 损坏留档信息（多行中文）。
- `public bool HasStorageWarning => StorageWarning.Length > 0;`
- 变更时触发 `PropertyChanged`（分别通知 `StorageWarning`、`HasStorageWarning`）。可在 Shell 订阅 `_vm.PropertyChanged` 或在初始化时读取，显示提示条/状态栏。
- `RefreshStorageWarning()` 读取：
  - `SettingsStore.IsWriteBlocked(Settings)` + `SettingsStore.LastLoadError`
  - `Library.IsWriteBlocked` + `Library.LastLoadError`
  - 非阻塞但曾损坏时 `Library.LastCorruptArchivePath`
- `private bool TrySaveSettings(string action, bool showDialog = true)`：调用 `SettingsStore.Save(Settings)`；捕获 `StorageWriteException` → `ReportStorageError` → 返回 false。
- `private bool TrySaveLibrary(string action, bool showDialog = true)`：调用 `Library.Save()`；捕获 `StorageWriteException` → `ReportStorageError` → 返回 false。
- `private void ReportStorageError(string action, Exception ex, bool showDialog = true)`：`Log.Error(action + "失败：" + ex.Message)`，`StatusText = action + "失败，原数据未被覆盖"`，`showDialog=true` 时 `Ui.Error(msg)`（内部再包一层 try/catch 防二次异常），刷新 `StorageWarning`。
- `showDialog:false` 仅用于设置防抖定时保存/无 Application 场景：仍写日志与 `StatusText`，不会静默，但不打断连续输入。

## 三、已接入的调用点

### MainViewModel.cs

1. **构造初始化**：`Settings=SettingsStore.Load()`、`Library.Load()` 之后调用 `RefreshStorageWarning()`；读失败/损坏留档失败时立即生成 `StorageWarning`，不会自动覆盖原文件。
2. **`SaveCalibrationToGameCommand`、`ClearCalibrationForGameCommand`**：`TrySaveSettings(...)` 失败直接 `return`，不弹“已保存/已清除”成功提示，不改 `StatusText` 为成功。
3. **`ResetHostOverlayPositionsCommand`**：保存前快照位置字典；`TrySaveSettings("重置悬浮按钮位置")` 失败恢复快照并返回，不弹成功提示。
4. **`SaveSettings()`**：改为 `TrySaveSettings("保存设置")`；无论设置保存成败仍继续保存术语/缓存，但失败已由 helper 显示并写日志（`OnClosing` 也走此路径，不再未处理异常）。
5. **`SaveSettingsDebounced()`**：`Application.Current is null` 与定时器 Tick 两处改为 `TrySaveSettings("保存设置", showDialog:false)`，移除原来的 `catch { }` 吞异常。
6. **`AddGameByPathAsync`**：`Task.Run` 内 `Library.AddOrUpdate(entry)` 捕获 `StorageWriteException`，通过 `App.Current.Dispatcher.Invoke(() => ReportStorageError(...))` 在 UI 线程显示错误后 `return`；Core 已回滚本次新增/修改，不进入“已添加”状态。
7. **`AddFolderByPathAsync`（批量扫描）**：
   - `AddOrUpdate(save:false)` / 最终 `Library.Save()` 抛 `StorageWriteException` 时分别由内层/外层 catch 处理；
   - 保存失败先 `Refresh()` 重读磁盘已落盘库，丢弃本次未保存的扫描合并结果；`ScanProgressPercent=0`、`ScanProgressText="扫描结果未保存"`，`ReportStorageError(...)`，不把扫描说成完成，不设置“扫描完成”成功状态；
   - 读阻塞（禁写）导致 `AddOrUpdate` 拒绝时同样走受控错误，无未处理异常。
8. **`Refresh()`**：`Library.Load()` 后刷新 `StorageWarning`；若 `Library.IsWriteBlocked`，`StatusText` 改为读取失败/禁写提示，不再显示“已刷新”。
9. **`RemoveGameAsync`**：改为 `Library.TryRemove(removing.Id, out var removeError)`；失败只 `ReportStorageError` 并返回，不执行后续 `Games.Remove`/清空 `SelectedGame`/成功状态；成功才移除 UI 条目。
10. **`LaunchGame`**：`Process.Start` 成功后单独处理 `Library.Save` 的 `StorageWriteException`；失败时回滚刚写入的 `LastLaunchAt`，提示“游戏已启动，但启动记录未保存（原游戏库未被覆盖）”，不会误报“启动失败”；启动前的异常仍由原外层 catch 显示启动失败。

### MainViewModel.Cover.cs

1. **`ApplyCover`**：快照旧 `CoverPath`；`TrySaveLibrary("保存封面记录")` 失败恢复旧路径、通知旧状态、`CoverStatus="封面未能保存：游戏库原记录未被覆盖"` 并返回，不改成功状态。
2. **`ClearCover`**：先保存 `CoverPath=""`，**成功后才调用 `CoverService.RemoveOld`**（避免保存失败时既丢记录又删了图片）；失败恢复旧路径并设失败 `CoverStatus`。
3. **`AutoCoverAllAsync`**：记录每个被改游戏的原 `CoverPath`；`TrySaveLibrary("保存批量封面记录")` 失败时全部恢复，`CoverStatus` 设为保存失败，不显示“批量封面：成功”/不弹成功 `Ui.Info`。

### ConstructivistHostOverlayWindow.cs

1. **悬浮按钮拖动落点保存**：保存前快照 `_hasCustomButtonPos/_customButtonRelX/_customButtonRelY/HostOverlayButtonPositions`；`SettingsStore.Save` 捕获 `StorageWriteException` 回滚这些内存偏好，`Log.Warn` + `ShowToast("悬浮按钮位置未保存：" + ex.Message, true)`；外层 `catch {}` 改为记录日志并 toast，不打断拖动/覆盖层使用。
2. **`CloseGuide(neverShow:true)`**：快照 `HostOverlayGuideNeverShow`；保存失败恢复旧值（不误记“以后不再显示”），`Log.Warn` + `ShowToast("未能记住“不再提示”...", true)`；原 `catch {}` 已移除。
3. **`PersistActiveTab`**：记录原字典项是否存在与旧 `LastTab`；保存失败恢复旧值（或移除本次新建项），`Log.Warn` + `ShowToast("标签页偏好未保存：...", true)`；原 `catch {}` 已移除。

## 四、只读核对：已经受控的调用点（无需本任务再改）

- `MainViewModel.Locale.cs:17-27`：`TryLaunchGameInJapanese` 的 `Library.Save()` 在 `try` 内，`catch (Exception ex)` 将“保存启动记录失败”追加到 `message`，仍返回 true（进程已成功创建），不会未处理异常。
- `RuntimeHostWindow.xaml.cs:445-459`：`SaveGameSpeedPreference` 的 `SettingsStore.Save(latest)` 在 `try` 内，`catch (Exception ex)` 写日志“保存游戏变速偏好失败：...”，不会未处理异常。
- `Views/ConstructivistShellWindow.xaml.cs`（主代理已接入）：
  - `OnCardJapaneseToggleClick`：约 534-542，失败恢复 `RunInJapanese`、`RefreshLibraryCards`、`ThemedDialog.Error` 提示原设置不变；
  - `OnCardDeleteClick`：约 563-568 使用 `_vm.Library.TryRemove`，失败弹错误并返回，成功后才移除 UI 集合；
  - `OnTagEditorTagCheckChanged`：约 719-727 使用 `_vm.Library.TrySave`，失败恢复 TagIds/CheckBox；
  - `TryAddTagFromEditor`：约 763-768 使用 `LibraryTagCoordinator.TryCreateTagForGame`，失败 `ShowTagEditorMessage`；
  - `OnTagEditorDeleteTagClick`：约 789-793 使用 `LibraryTagCoordinator.TryDeleteTag`，失败 `ShowTagEditorMessage`。

## 五、全仓库 App grep 审计

执行（仅读）：

```text
grep "SettingsStore\\.Save|Library\\.Save\\(|Library\\.Remove\\(|Library\\.AddOrUpdate\\(" src/GTBox.App/**/*.cs
grep "AddOrUpdate\\(|\\.Save\\(\\)|\\.Remove\\(|StorageWriteException|LibraryTagCoordinator" src/GTBox.App/**/*.cs
```

生产 App 的匹配分类：

| 位置 | 状态 |
|---|---|
| `MainViewModel.cs` 的 `TrySaveSettings`/`TrySaveLibrary` 内原调用（约 1440/1456） | 已由 helper 捕获 `StorageWriteException`。 |
| `MainViewModel.cs` `AddOrUpdate`（约 1528/1616）、`Library.Save`（约 1625） | 均在显式 `try/catch (StorageWriteException)` 内。 |
| `MainViewModel.Locale.cs:21` | 既有 `try/catch` 包裹，已受控。 |
| `RuntimeHostWindow.xaml.cs:456` | 既有 `try/catch` 包裹日志，已受控。 |
| `Views/ConstructivistHostOverlayWindow.cs:388/663/708` | 本次新增 `try/catch`，失败回滚并 toast/日志。 |
| `Views/ConstructivistShellWindow.xaml.cs` | 当前工作副本已无直接 `Save/Remove/AddOrUpdate`，全部为 `TrySave/TryRemove/Coordinator` 并已有错误提示（见上）。 |

仅剩的非生产匹配（不在 task-6 writeScopes，未改）：

- `SelfTest.PerGameCalib.cs:46,53,65`、`SelfTest.UnitySettings.cs:32,35,41,44,49,58`：自测代码直接 `SettingsStore.Save`，正常隔离数据目录下不会失败；若模拟存储异常，应由自测 runner 的通用异常捕获处理，不属于用户操作路径。
- Core CLI `CommandLine/EmbedCalibCommand.cs:48,64` 的 `SettingsStore.Save` 仍直接调用（CLI 而非 App，异常会使 CLI 以失败退出；本轮未要求/未改）；`CommandLine/Cli.cs` 等多处只有 `Load`，读失败返回禁写默认实例。
- 其它 `Glossary.Save/Cache.Save/pkg.Save` 为各自独立存储，不在 P0-2 本次 Core 异常类型范围内。

## 六、Shell 待主代理补的提示点（Shell xaml.cs 本次未改）

Shell 的写失败交互已由主代理接好；目前只缺**启动/读取阶段的禁写和损坏留档状态提示**：

1. **`ConstructivistShellWindow` 构造约 110 行 `_tagStore.Load()` 之后**：目前不检查 `_tagStore.IsWriteBlocked` / `LastLoadError` / `LastCorruptArchivePath`。建议：
   - 提供状态栏/标签编辑器顶部提示：例如 `"标签库文件暂时无法读取或留档失败，已暂停标签写入以保护原文件。请关闭占用程序后重试。"`，细节用 `_tagStore.LastLoadError`；
   - 若 `LastCorruptArchivePath` 非空，可提示“损坏的标签库原文件已留档到：<路径>”；
   - `OpenTagEditor` 打开时若 `_tagStore.IsWriteBlocked`，建议显示 `ShowTagEditorMessage(_tagStore.LastLoadError ?? "标签库暂时无法读取，已禁止写入")`（避免看起来只是空标签库）；新标签/删除操作目前已会被 `LibraryTagCoordinator` 返回原因并 `ShowTagEditorMessage`。
2. **`_vm.StorageWarning` / `HasStorageWarning`**：Shell 构造 `_vm = new MainViewModel(...)` 之后可读取一次；当前 PropertyChanged 订阅只专门监听部分属性，建议增加 `nameof(MainViewModel.StorageWarning)`（或 `HasStorageWarning`）更新一个非模态提示条/状态栏。提示文案示例：
   - Settings：`"设置文件暂时无法读取或损坏留档失败，本次不会覆盖原文件，请稍后重试。"` + `SettingsStore.LastLoadError`；
   - Library：`"游戏库文件暂时无法读取或损坏留档失败，本次不会覆盖原文件，请稍后重试。"` + `Library.LastLoadError`；
   - 已恢复但曾损坏：`"游戏库文件曾损坏，原文件已留档到：<LastCorruptArchivePath>"`。
   这些文案已经由 `StorageWarning` 生成，可直接绑定/显示。
3. `OnClosing` 已由 Shell `try { _vm.OnClosing(); } catch { }` 包裹；`_vm.SaveSettings()` 内部已改受控，不会抛未处理异常。若关闭时有存储错误，`Ui.Error` 可能弹窗，这是预期“不静默”。
4. 建议 Shell 在标签编辑器打开时对 `_tagStore` 的禁用状态做提示，不再需要改删除/勾选/日区开关的现有 `Try*/ThemedDialog.Error` 代码。

## 七、编译验证（隔离 artifacts，不干扰主构建）

```powershell
$art = Join-Path $env:TEMP 'gtbox-p0-2-app-artifacts'
dotnet build E:\Downloads\DeepSeek\GTBox\src\GTBox.App\GTBox.App.csproj --nologo -v:q -p:UseArtifactsOutput=true -p:ArtifactsPath="$art"
```

原始结果（完整日志：`tools/storage-p0-harness/app-build-task6.log`）：

```text
已成功生成。
    15 个警告
    0 个错误
exit=0
```

说明：警告为 App 既有文件（SelfTest.HiddenUpdate/ProjectLoad/NativeHostWindow/Shell/RuntimeHostView/Overlay 未使用字段等）；本次接入前出现的 `ConstructivistHostOverlayWindow.cs(717) CS8601` 已通过 `oldTab ?? ""` 修正，最终构建无该警告。使用 `UseArtifactsOutput=true + ArtifactsPath=%TEMP%`，没有在主工作树生成/覆盖常规 App 构建产物。另执行 `git diff --check`（本任务修改的 MainViewModel.cs/MainViewModel.Cover.cs/ConstructivistHostOverlayWindow.cs）无空白错误。

## 八、残余边界/未验证项

- **未做真实 UI 运行时测试**：没有点按钮/弹窗/拖动悬浮按钮的实机回归；已验证编译与调用点静态审计。顶部 StorageWarning 提示条/HasStorageWarning 绑定需主代理按上文接入（未改 XAML）。
- **SelfTest 与 Core CLI 仍有直接 SettingsStore.Save**：非 task-6 scope、非用户 UI 路径，已列在审计中；CLI 可能以未处理异常结束而非友好消息。
- **扫描保存失败后若磁盘同时仍被独占读失败**：`Refresh()` 可能保留 Library 内存里尚未落盘的合并项用于展示，此时 Library 已禁写且状态/弹窗提示“扫描结果未保存”；正常可读情况下会重读磁盘丢弃未保存项。
- **封面失败回滚只恢复库记录**：已生成的临时封面文件/截图文件不主动删除（用户素材不擅删）；`ClearCover` 已改为先保存记录成功后才删除旧图，避免保存失败丢图。
- **Overlay 错误提示依赖底部 toast 可见性**：面板关闭/被隐藏时 toast 可能不在可视区域，但始终写 `Log.Warn`；没有新增独立错误对话框，遵循不重排视觉约束。
- **RuntimeHostWindow 变速偏好保存失败仅日志**：沿用另一 agent 已有 `try/catch`，不弹错误、不回滚内存 `prefs.GameSpeed`；不影响进程运行，后续成功保存可能把内存值写入，属可接受降级。若要求严格回滚，可在该 catch 内加，但不在本次修改范围。
- **Settings 读阻塞时 MainViewModel 仍以默认设置运行**：仅通过 `StorageWarning`/后续 `Save` 的 `StorageWriteException` 提示，不阻止启动/不自动重试后台循环；需要用户重试或重启。主代理如需启动即弹窗，应读取 `StorageWarning`/`SettingsStore.IsWriteBlocked`。
