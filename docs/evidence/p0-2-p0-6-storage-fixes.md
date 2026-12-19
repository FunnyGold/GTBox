# P0-2 / P0-6 本地存储与备份恢复可靠性修复报告

日期：2026-12-19  
负责：storage-safety-dev（task-2）  
工作副本：`E:\Downloads\DeepSeek\GTBox`  
范围：仅修改 Core 存储/AppEnvironment 与新测试工具/报告；**未改 XAML/UI、RuntimeInjection/EngineDetector/Launching，未构建 App，未触碰真实 H 盘数据，未 commit/push。**

## 一、改动文件

| 文件 | 说明 |
|---|---|
| `src/GTBox.Core/Storage/StorageSafety.cs`（新增） | `StorageWriteException`；跨进程文件锁、共享读、刷盘原子替换、唯一损坏留档（毫秒时间戳+随机后缀，`CreateNew` 防覆盖）；对象/带 Id 对象数组的三方 JSON 合并。 |
| `src/GTBox.Core/Storage/TagStore.cs` | 区分读失败与 JSON 损坏；读失败/留档失败禁写；损坏唯一留档；写入时基线合并；暴露 `LastLoadError`、`LastWriteError`、`IsWriteBlocked`、`LastCorruptArchivePath`。 |
| `src/GTBox.Core/Storage/Stores.cs` | `LibraryStore` 加跨进程锁、三方合并、唯一损坏留档、失败禁写/不覆盖；`Save/Remove/AddOrUpdate` 失败抛 `StorageWriteException` 并回滚内存；新增 `TrySave`、`TryRemove`、状态属性。`ProjectStore.RestoreBackup` 强制备份成功，否则中止并如实报告；不再把备份失败说成已备份。 |
| `src/GTBox.Core/AppEnvironment.cs` | `SettingsStore` 加跨进程锁、读改写三方合并、唯一损坏留档；读失败/留档失败返回禁写的默认实例且不写盘；`Save` 失败抛 `StorageWriteException`；新增 `LastLoadError`、`IsWriteBlocked(settings)`。 |
| `src/GTBox.Core/Storage/LibraryTagCoordinator.cs`（新增） | 标签删除（先引用后定义 + 失败补偿）、新建标签并分配游戏的跨文件协调接口。 |
| `src/GTBox.Core/Storage/BackupService.cs` | `RestoreSaveBackup` 新旧格式均改为“全量暂存校验 → 带回滚事务提交”；失败逆序恢复已覆盖/新增文件、清理新建空目录；回滚失败保留原文件备份并明确报错。 |
| `tools/storage-p0-harness/`（新增） | 隔离宿主 `storage-p0-harness.csproj`、`Program.cs` 与原始运行日志 `run1.log`。 |
| `docs/evidence/p0-2-p0-6-storage-fixes.md` | 本报告。 |

## 二、关键行为与接口（现有调用兼容）

### 1. LibraryTagStore（M1）
- `Load()`：
  - 文件不存在 → 空库，可写；
  - 读失败（锁/共享冲突、目录读取被拒）→ `IsWriteBlocked=true`、`LastLoadError` 给出原因、`Tags` 为空但**不归档、不写盘**；`TryCreate/TryDelete` 会重新 `Load()` 重试，仍失败返回中文错误；`Save()` 返回 false；
  - JSON 真损坏 → `StorageFiles.TryArchiveCorrupt` 唯一留档成功后才按空库继续；留档失败（如目录拒绝新建文件）→ 禁写，原损坏文件保持不变。
- 写入：`.lock` 跨进程独占 + 读取当前磁盘 + 与上次成功加载/保存的基线合并 + 唯一临时文件刷盘原子替换。成功后才更新内存基线。保留旧 API 返回值 `bool`，新增 `LastWriteError` 等属性。

### 2. SettingsStore
- `Load()` 签名不变，返回 `AppSettings`：
  - 读失败 → 返回默认实例但标记禁写，不归档、不写默认值；`SettingsStore.LastLoadError` 可查；`SettingsStore.IsWriteBlocked(settings)` 为 true。重新 `Load()` 成功后才恢复。
  - 确认 JSON 损坏 → 在锁内再次核对原始字节未变 → 唯一留档 → 落盘默认设置；留档/恢复失败 → 禁写返回，不覆盖原文件。
- `Save(AppSettings)` 签名不变（`void`）：
  - 每次锁内读取当前磁盘，以 Load 时的基线做三方合并（对象逐键递归、Providers 等带 Id 数组逐项递归合并），故两实例改不同字段/不同 Provider 字段均保留；合并结果回填传入对象，调用方对象保持有效。
  - 失败（锁超时、内存锁文件不可写、当前磁盘不可读/损坏、替换失败）抛 **`GTBox.Core.Storage.StorageWriteException`**，消息可直接展示给用户。不再吞异常。
  - 未经过 `Load()` 直接构造的 `AppSettings` 仍按旧语义整份保存（兼容 CLI/新设置对象）。

### 3. LibraryStore
- `Load()` 签名不变：
  - 读失败 → `IsWriteBlocked=true`、保留已有内存（首次为空）、不归档不写盘；
  - 真损坏 → 唯一留档成功才按空库继续；留档失败禁写；
  - `LastLoadError`、`LastCorruptArchivePath` 可查。
- `Save()` 仍为 `void`，但失败抛 `StorageWriteException`；新增 `TrySave(out string error)` 返回 bool，不抛异常给 UI。
- `Remove(string)` 仍为 `void`，但失败抛 `StorageWriteException` 并恢复原内存顺序与对象值；新增 `TryRemove(string, out string error)` 返回 bool。
- `AddOrUpdate(...)` 原签名/返回值不变；内部调用 `Save()`，失败抛 `StorageWriteException` 并回滚本次新增/修改（磁盘不变）。
- 成功保存基于基线三方合并：两个实例各加不同游戏都保留；同一游戏不同字段（如 Favorite/Notes）都保留；`Games` 中本地对象引用尽量保持（UI 的共享对象可继续用）。

### 4. LibraryTagCoordinator（替代 UI 直接跨文件两步写）
- `TryDeleteTag(LibraryStore library, LibraryTagStore tags, string? tagId, out string error)`：
  先移除游戏库引用并 `library.TrySave`，成功后再 `tags.TryDelete`；前者失败恢复引用，后者失败恢复引用并回存游戏库；返回 false 时 error 可直接展示。
- `TryCreateTagForGame(LibraryStore library, LibraryTagStore tags, string gameId, string? name, string? color, out LibraryTag? created, out string error)`：
  先建标签，再保存游戏引用；引用保存失败则补偿删除新标签并恢复内存引用；失败时 `created=null`。

### 5. ProjectStore.RestoreBackup
- 签名 `(bool ok, string message, TranslationProject? project)` 不变。
- `BackupBeforeSave` 区分“原文件不存在（无需备份）”与“备份失败”并校验副本大小。`RestoreBackup` 在备份失败时返回：
  `false`，消息 `恢复前备份当前项目失败，已中止恢复（未改动当前项目）：<原因>`；不写当前项目、不动旧备份。
- 成功消息按实际情况：新建覆盖前备份才说“覆盖前的版本也备份了”；原本无当前文件则说“当前项目原先不存在，无需备份”。
- 普通 `Save` 的保存前备份仍为尽力而为（保持旧语义，日志告警），仅 `RestoreBackup` 改为强制成功或中止。

### 6. BackupService.RestoreSaveBackup
- 公开签名不变 `(bool ok, string message)`，UI 现有 `if (ok) Ui.Info else Ui.Error` 无需改调用。
- 新格式：预检通过后先把全部源复制到目标卷独立 `.gtbox-restore-stage-*` 并校验 SHA-256/大小；全部成功才提交。旧格式沿用全量暂存校验。
- 提交（新老共用 `CommitStagedFiles`）：目标已存在先同卷 Move 到回滚目录 → 暂存文件 Move 到目标；任一失败逆序恢复已替换/删除的新增文件，并删除本次新建空目录；成功后清理回滚/暂存目录。
- 失败消息明确 `（已回滚，目标文件保持还原前状态）`；若回滚自身失败，保留 `.gtbox-restore-orig-*` 原文件备份并在错误中给出目录，不静默清理。

## 三、隔离实测命令与原始结果

运行环境：Windows，.NET SDK 10.0.403；临时根目录 `%TEMP%\GTBoxStorageP0-*` 由宿主自行创建与清理，全部测试数据为合成假路径/假存档。

```powershell
dotnet build E:\Downloads\DeepSeek\GTBox\src\GTBox.Core\GTBox.Core.csproj --nologo -v:q
# 0 个错误；13 个警告均在既有 ProjectSaveQueue.cs / DataMigration.cs / 其它既有文件，本次改动文件无新增警告。

dotnet run --project E:\Downloads\DeepSeek\GTBox\tools\storage-p0-harness\storage-p0-harness.csproj --nologo
# exit=0；汇总：PASS=49 FAIL=0
```

完整原始日志：`tools/storage-p0-harness/run1.log`。最终原始尾部：

```text
[PASS] M1 复现：tags.json 被独占锁时 Load 标记禁写而不是空库可用
[PASS] M1 复现：锁定期间 TryCreate 拒绝
[PASS] M1 复现：绕过 TryCreate 直接 Save 也拒绝
[PASS] M1 复现：锁定期间所有写入均未改动旧标签文件
[PASS] 解锁后重新 Load 恢复旧标签并解除禁写
[PASS] 解锁后新建标签成功
[PASS] 两次同秒损坏留档路径互不相同
[PASS] 两次损坏内容分别归档且未互盖
[PASS] 归档目录不可写时：损坏留档失败→禁写且原坏文件不变
  留档失败错误：标签库文件损坏，且唯一留档失败（Access to the path '...\tag-archive-fail\tags.json.corrupt-...' is denied.）；已禁止写入，原文件保持不变。
[PASS] 双实例不同字段不丢更新
[PASS] Providers 按 Id 递归合并，两边修改都保留
[PASS] Settings 损坏：恢复默认并生成唯一留档（原坏内容在留档中）
[PASS] Settings 同秒再次损坏不会覆盖上次留档
[PASS] Settings 读失败：不归档、Save 抛异常
[PASS] Settings 读失败：不写默认覆盖原文件
[PASS] Settings 目标被占用：Save 抛出 StorageWriteException 且原文件不变
[PASS] 两个 LibraryStore 实例各加一个游戏后两边都保留
[PASS] 同一游戏对象不同字段并发修改都保留（对象按 Id 递归合并）
[PASS] Library TrySave 真实写入失败返回 false 并给出原因
[PASS] Library Remove 失败：返回 false、内存恢复被删条目、磁盘不变
[PASS] 旧 API Remove 失败抛出 StorageWriteException（不再静默）且内存回滚
[PASS] AddOrUpdate 保存失败抛异常且回滚内存新增项
[PASS] Library 损坏：唯一留档路径存在且内容保留，尚无写操作原文件不动
[PASS] Library 读失败：禁写、AddOrUpdate 抛异常、无 .corrupt
[PASS] Library 读失败：原文件未被覆盖
[PASS] 删除标签时游戏库写入失败：返回 false、引用恢复、标签定义未删、磁盘不变
[PASS] 标签定义写失败：补偿恢复游戏库引用，定义仍存在，两侧一致
[PASS] 新建标签后游戏库保存失败：撤销新定义、引用回滚，两侧保持原样
[PASS] 正常删除标签：引用与定义同时移除
[PASS] 正常新建并分配标签：定义与引用都保存
[PASS] 备份写入失败：RestoreBackup 返回 false、不修改当前项目、不谎称已备份
  失败消息：恢复前备份当前项目失败，已中止恢复（未改动当前项目）：Access to the path '...\projects\.backups\project-1\20261219-002611-573.json' is denied.
[PASS] 备份目录可写后恢复成功、内容为旧备份且确实新增覆盖前备份
  成功消息：已恢复到 20261219-000000-000.json（覆盖前的版本也备份了）
[PASS] 批量恢复后续文件失败：返回 false 并说明已回滚
[PASS] 回滚后目标目录所有文件字节与恢复前完全一致（前面已改的 save1/save2 也恢复）
[PASS] 回滚后无 .gtbox-restore-* 临时/回滚目录残留
  部分失败消息：还原存档失败：The process cannot access the file because it is being used by another process.（已回滚，目标文件保持还原前状态）
[PASS] 解除占用后重试恢复成功，三个文件为新内容且无关文件保留
[PASS] 旧格式备份恢复成功回归（新增 legacy2、覆盖 legacy1）
[PASS] 旧格式恢复也使用事务提交（无 .gtbox-restore-* 残留）

汇总：PASS=49 FAIL=0；隔离根目录=C:\Users\Administrator\AppData\Local\Temp\GTBoxStorageP0-20261219-002610-3512fc
```

测试手段说明：真实文件独占句柄模拟 `tags.json/settings.json/library.json` 被其它进程占用；`icacls` 在临时目录拒绝 `WD,AD` 模拟损坏留档/备份目录不可写（测试结束即移除拒绝并清理）；独占/禁止删除的句柄模拟批量恢复提交中途失败。每个场景均用全新隔离子目录。

## 四、仍需主代理接线的 UI 点（本次未改 UI）

1. **`GTBox.Core.Storage.StorageWriteException` 必须接到可见错误提示**。这类错误在 Core 不再打印后吞掉：
   - `MainViewModel` 中所有 `SettingsStore.Save(Settings)`（例如常规保存、关闭/启动补写、更新设置等）和 `Library.Save()` / `Library.Remove(...)` / `Library.AddOrUpdate(...)`（如添加游戏、扫描批量保存、移除游戏、记录 LastLaunchAt 等）都可能抛出；请用 `try/catch (StorageWriteException ex)` 把 `ex.Message` 送到现有 `Ui.Error(...)`/状态栏，不要声称已保存。对未捕获的 WPF 事件，异常会走 UI 未处理异常路径。
   - 同一位置若为 `Remove`/`AddOrUpdate` 失败，Core 已恢复库对象；UI 的 `Games`/`SelectedGame` 等集合不要在成功前先移除/添加，或捕获后刷新。
2. **Settings 启动读取状态**：`Settings = SettingsStore.Load()` 之后可检查 `SettingsStore.IsWriteBlocked(Settings)`（或 `LastLoadError`）。为 true 表示返回的是禁写的默认实例，应提示“设置文件暂时无法读取，本次不会覆盖原文件，可稍后重试/重启”并禁止把默认值当已保存；重新 `Load()` 成功后可继续用。`SettingsStore.Save` 对此会抛异常。
3. **Library 读取/保存状态**：`MainViewModel.Refresh` 的 `Library.Load()` 后可查 `Library.IsWriteBlocked`、`LastLoadError`、`LastCorruptArchivePath`，向用户显示原因（尤其“损坏且留档失败，已禁写”）；写操作失败时 `TrySave(out error)` / `TryRemove(out error)` 适合直接展示。
4. **ConstructivistShellWindow 的删除游戏入口**（`OnCardDeleteClick` 等）：当前 `_vm.Library.Remove(id)` 是 `void`，现在失败会抛异常。请用 `if (!_vm.Library.TryRemove(id, out var error)) { Ui/提示 error; return; }`，成功后再从 `_vm.Games`/`FilteredGames` 移除并刷新；或捕获 `StorageWriteException` 后不执行后续 UI 移除。
5. **标签删除入口 `OnTagEditorDeleteTagClick`**：不要再“先 `_tagStore.TryDelete` → 再移除游戏引用 → `_vm.Library.Save`”。请改为：
   ```csharp
   if (!LibraryTagCoordinator.TryDeleteTag(_vm.Library, _tagStore, tag.Id, out var error))
   {
       ShowTagEditorMessage(error);
       return;
   }
   // 成功后：清 _tagFilterId、RefreshLibraryCards/RebuildTagEditorRows 等现有刷新逻辑
   ```
   `LibraryTagCoordinator` 会先保存游戏库引用、再删定义；任一步失败恢复引用/定义，避免只删一侧。注意 UI 的 `_vm.Games` 与 `_vm.Library.Games` 共享条目引用，协调器修改的是库中同一对象；如 UI 有独立副本需在成功后刷新。
6. **新建标签入口 `TryAddTagFromEditor`**：建议改为调用
   `LibraryTagCoordinator.TryCreateTagForGame(_vm.Library, _tagStore, game.Id, NewTagNameBox.Text, _newTagColorHex, out var created, out var error)`；失败 `ShowTagEditorMessage(error)` 并保持输入框；成功再清空名称、重建行与刷新卡片。若必须保留“仅新建标签定义不分配”路径，旧的 `_tagStore.TryCreate` 仍兼容，但保存失败时返回 false 和具体 `error`，不要假设写入成功。
7. **标签勾选入口 `OnTagEditorTagCheckChanged`**：`_vm.Library.Save()` 现在可能抛异常；请捕获并显示 `ShowTagEditorMessage(ex.Message)`，失败时恢复 CheckBox 状态或 `Library.Load()` 重读（直接 `Save()` 失败不会自动回滚调用方已改的 TagIds）。
8. **卡片日区开关 `OnCardJapaneseToggleClick`**：其中 `_vm.Library.Save()` 同上；失败需恢复 `RunInJapanese` 并提示。
9. **`RestoreBackup`**：调用点（CLI `ProjectCommand`、可能的主界面入口）已通过 `(ok,message)` 判断；失败时 message 已明确“恢复前备份当前项目失败，已中止恢复（未改动当前项目）”，UI 不要再额外加“已备份”提示。CLI 会打印 message 并按 ok 处理，无需改签名。
10. **`RestoreSaveBackup`**：现有 MainViewModel 已是 `if (ok) Ui.Info(msg) else Ui.Error(msg)`，无接口改动；失败消息现在会包含“已回滚”或保留的回滚目录，直接显示即可。

## 五、残余边界与未验证项

- **未构建 App、未做真实 WPF 弹窗/截图验收**：上述 UI 异常处理、标签协调器替换需主代理接入并跑 App 验证；在此之前，UI 若仍忽略返回/未 catch 异常，错误提示不会自动出现在界面上（Core 行为已不再静默）。
- **并发测试是同一测试进程内两个 Store 实例 + 真实 OS 文件锁句柄**，并另用独占句柄模拟其它进程占用；未做两个独立 `GTBox.exe`/两个独立测试进程的并发压力与长时间锁等待测试。锁文件使用 `FileShare.None` 跨进程语义，进程退出由系统释放。
- **合并策略**：不同字段/不同 Provider 字段、不同记录新增均保留；同一标量字段两边同时修改为 last-writer-wins，不检测语义冲突；`TagIds` 等非“带 Id 对象数组”的列表在两端同时改同一游戏时由最后保存者覆盖（不丢整库，可能丢同一 TagIds 并发变更）。如需要更强冲突提示，应另行设计版本号/冲突 UI。
- **标签写失败补偿**：`TryCreateTagForGame` 新建定义成功但游戏库保存失败时，补偿删除新标签；若补偿删除本身也失败（例如 tags.json 在两步之间被占用），错误会明确同时报告引用保存失败与撤销失败，极端情况下可能暂时留下未被引用的新标签定义，不会丢旧数据。
- **归档/备份目录 ACL 模拟**用于测试留档/备份失败分支；恢复失败场景测试了后续文件被独占锁定导致替换失败并完整回滚（新格式）；旧格式仅做成功回归，未单独强制中途失败（但新旧格式共用同一个 `CommitStagedFiles` 事务提交器）。
- **回滚自身失败**（例如回滚途中又发生权限/磁盘变化）无法保证零残留：实现会保留 `.gtbox-restore-orig-*` 原文件副本并在返回消息列出路径；该“回滚失败”分支未做真实强制故障注入，仅按代码路径保证不静默删除备份。
- **持久化边界**：正式写入使用同目录唯一临时文件 `Flush(flushToDisk:true)` + `File.Replace/Move`，但未实际模拟磁盘满/断电；目录级断电原子性依赖 NTFS，跨卷不适用（暂存/回滚目录与目标同卷）。
- **日志/锁文件**：数据集旁会留下零字节 `.lock` 文件（预期设计，供所有实例共享锁）；损坏留档为 `<原文件>.corrupt-<yyyyMMdd-HHmmss-fff>-<8位随机>`，不自动删除任何旧的用户损坏留档或备份。
- **ProjectStore 普通 Save 的保存前备份**仍是尽力而为并记日志（只改了 `RestoreBackup` 为强制备份成功）；如果希望普通翻译保存也在备份失败时中止，需要另定产品策略/兼容评估。
