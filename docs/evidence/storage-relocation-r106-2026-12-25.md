# Round106 Phase2B 存储位置后端实现与验证（2026-12-25）

工作树：`H:\File\DeepSeek\GTBox`（base `cc7e9366`，未提交/未 push/未改版本）。
作用域：`AppEnvironment.cs`、`Storage/GameStorage.cs`（新）、`Storage/BackupService.cs`、`Assets/TranslationMemoryStore.cs`、`Translation/TranslationService.cs`（仅 `TranslationCache`）、`SelfTest.StorageRelocation.cs`（新）与 `SelfTest.cs` 单行注册。未改 `Stores.cs` / `Models.cs` / `MainViewModel*` / XAML / CLI。

## API / 设置

`AppSettings` 新增（旧 settings 缺字段或非法值统一为 `game`）：
- `CacheStorageMode = "game"`：机翻缓存位置；`"game" | "appdata" | "off"`。
- `TmStorageMode = "game"`：人工翻译记忆位置；`"game" | "appdata" | "off"`（off=TM 关闭）。
- `BackupStorageMode = "game"`：回写历史备份位置；`"game" | "appdata" | "off"`。

`SettingsStore.Load` / `Save` 自动调用 `GameStorage.ApplySettings`；`Save` 成功后立即生效。UI 在切换选中游戏时需调用 `GameStorage.SetActiveGame(gameId, rootDir)`，离开游戏/无选中时调用 `SetActiveGame(null,null)` 或 `ClearActiveGame()`。

`GameStorage` 公开接口：
- `ApplySettings(AppSettings?)`、`SetActiveGame(string? gameId, string? rootDir)`、`ClearActiveGame()`、`ActiveGame`。
- `NormalizeMode(string?)`；常量 `ModeGame="game"`、`ModeAppData="appdata"`、`ModeOff="off"`、`GameDataDirName=".gtbox"`。
- `ResolveCacheFile(gameId?, rootDir?)`、`ResolveMemoryFile(gameId?, rootDir?)`、`ResolvePatchBackupsRoot(gameId?, rootDir?)`、`ResolveGameBackupsDir(gameId, rootDir?)`。
- `IsPatchBackupDisabled`、`MigrateLegacyStorageForGame(gameId?, rootDir?) -> StorageMigrationResult`。

## 路径布局

| 类型 | game（默认） | appdata | off |
|---|---|---|---|
| 缓存 | `<GameRoot>\.gtbox\cache\translation-cache.json`（`.gen` 同路径旁路） | `AppPaths.CacheFile` | 不读写磁盘，保留内存 |
| TM | `<GameRoot>\.gtbox\tm\translation-memory.json` | `AppPaths.DataDir\translation-memory.json` | TM 关闭，不读写磁盘 |
| 回写备份 | `<GameRoot>\.gtbox\patch-backups\<gameId>\`（锁 `.gtbox\patch-backups\.backup.lock`） | `AppPaths.BackupsDir\<gameId>`（锁 `AppPaths.BackupsDir\.backup.lock`） | 不创建历史备份；Create 返回空清单并 Warn；List/Restore/Delete/Usage/GC/Prune 安全空操作 |

回退与隔离：
- 无活动游戏、根为空/不存在、`.gtbox` 不可写（权限/被同名文件占位）时回退旧 AppData 路径并 `Log.Warn`（同一原因只提示一次）；不崩。
- 活动游戏未设置时旧测试 fake id 继续走旧路径，旧备份/旧缓存测试期望不变。
- `TranslationCache(string? filePath=null)`：显式路径固定且不受三模式影响；未显式时按当前 GameStorage 路径解析。实例首次访问前不读盘（保持旧“新实例仅内存”语义）；`Load` 过的实例或路径变化时丢弃旧路径内存，已 Load 过则自动载入新路径；未 Load 过的新实例不自动读盘。Load/Save/Clear/GenerationPath/损坏 Quarantine/命名锁全部使用同一 `_currentPath`。off 下 Save/Clear 仅内存无磁盘。
- `TranslationMemoryStore.FilePath`：显式路径固定；`Shared` 动态 `GameStorage.ResolveMemoryFile() ?? ""`。`EnsureFreshLocked` 发现路径变化自动重载新库，旧内存不写入新路径，累计 `HitCount` 不重置。off 时 FilePath 为空、查询恒 false、Enabled false、Merge/ReplaceAll/Clear/Enabled setter 安全无操作不崩。
- `BackupService` 的 `GameDir/BlobsDir/BlobPath` 都走 `GameStorage.ResolveGameBackupsDir`；回写锁根与实际目录同根。存档备份（`SaveBackupsDir`）不受 BackupStorageMode 影响，仍用 `SaveBackupsDir\.backup.lock`。

## 旧数据迁移（仅显式）

`MigrateLegacyStorageForGame(gameId, rootDir)` 不自动调用、不删除/改写旧文件、失败返回结果和日志不抛：
1. 缓存：旧 `translation-cache.json` 在目标不存在时原样复制（含 `.gen`）；旧缓存 key 是 `SHA1(provider/src/dst/variant/text)` 哈希，不含 gameId、无法判定归属，因此整份安全复制，旧文件保留。
2. TM：目标不存在时只复制 `GameId` 为空（全局）或等于本 `gameId` 的条目，目标已存在整份跳过（不覆盖不合并）。全局条目原本对所有游戏生效，复制进显式迁移的每个游戏库可保留全局语义；其它游戏条目跳过，旧 TM 文件仍保留供其自己的游戏迁移。
3. 旧回写备份不自动迁移（体积大、清单/blob跨位置引用）；旧备份目录保持原样可用，后续需要由用户显式确认迁移。
4. 无旧缓存/TM 时不创建任何 `.gtbox` 目录/文件。

## 验证

- 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug` → **0 error**（H 工作树当前）。
- 隔离运行：`GTBOX_DATA_DIR=H:\File\DeepSeek\gtbox-audit-20261224\r106-storage-relocation\storage\data2`，运行 H Debug `GTBox.exe --selftest`。
- 存储位置新增自测：**13/13 PASS**（旧 settings 默认 game；game 路径布局；缓存写入游戏目录；TM 写入并可查；切换游戏路径隔离；切回重载不串写且 HitCount 保留；备份/锁落 `.gtbox\patch-backups`；appdata 旧路径；off 不落盘/安全返回；无活动游戏与根不可写回退不崩；迁移复制缓存+TM(本游戏+全局)并跳过其它游戏且不删源；目标已存在不覆盖；无旧数据不建文件）。
- 全量结果：**1589 / 1593 通过，4 失败**。剩余失败为：`DemoMv 试翻预览`、`DemoMv 本次备份与写回`、`整包：产生了请求耗时记录`、`整包：翻完询问回写并落盘`。日志显示失败直接原因均为 `ProjectSaveQueue` 版本冲突“磁盘版本 r0，基线 r4”，项目文件在保存时缺失（如 `保存项目回写备份标记失败`），发生在 `MainViewModel`/`ProjectSaveQueue` 范围；本分支在存储自测运行前的活动游戏为空且模式默认，缓存/TM/备份路径与旧实现一致，未触碰该队列。另有此前由本次缓存改造引入的 `缓存并发安全`（新实例自动读盘导致 4001 条）与 `缓存损坏留档`（Load 双重读取产生 2 份）已修复，本次回归均 PASS。
- 证据：`tools/compat-other-engine/evidence/storage-r106/selftest-run2-utf8.txt`、`selftest-summary.txt`、`storage-scoped.diff`、`GameStorage.cs`、`SelfTest.StorageRelocation.cs`。

## 未完成 / 后续接线

- **需要 Lead/chona 在 `SelectedGame` 切换处调用 `GameStorage.SetActiveGame(gameId, rootDir)`**；当前 H 工作树内尚无任何调用，因此真实 UI/CLI 在接线前仍全部走旧 AppData 回退路径（不会自动切到游戏目录）。
- 项目 `.backups`（`Stores.cs`）按约定未改；项目工程/旧项目备份是否迁游戏目录由 core/UI 后续决定。
- 存档备份 `save-backups` 不在三模式开关内，保持旧位置。
- 旧回写备份未自动迁移；旧缓存/TM 迁移只有显式 API，尚未接设置页“首次迁移确认”弹窗/按钮。
- 全局旧 TM 在迁入某游戏库后对该游戏生效；其它游戏需各自显式迁移旧 TM 才能继续命中全局条目（旧文件不删）。
- 本次运行使用 H 仓 `bin\Debug` 产物 + 独立 `GTBOX_DATA_DIR`，未另建外部 audit 构建目录。
