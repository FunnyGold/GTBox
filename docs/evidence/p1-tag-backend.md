# P1-D 标签库重命名/改色后端交接（task-14）

日期：2026-12-19  
负责：storage-safety-dev  
范围：仅改 `src/GTBox.Core/Storage/TagStore.cs`、`src/GTBox.App/SelfTest.LibraryTags.cs`，新增隔离测试工具 `tools/tag-backend-p1-harness/` 与本报告；**未改 UI/XAML、未提交/推送、未触碰 H 真实数据。**

## 一、新增公开 API（LibraryTagStore）

```csharp
public bool TryRename(string? id, string? name, out string error)
public bool TryUpdateColor(string? id, string? color, out string error)
public bool TryUpdate(string? id, string? name, string? color, out string error)
```

- 返回 `true` 表示成功（含规范化后无需改动的空操作），此时 `error == ""`。
- 返回 `false` 时 `error` 为可直接显示的简体中文原因，内存与磁盘均保持原值。
- 三个方法：`TryRename` 只改名称；`TryUpdateColor` 只改颜色；`TryUpdate` 先完整校验名称和颜色，全部合法后一次保存，任一非法则**两者都不改**（不会出现只改名称或只改颜色）。
- 只修改 `tags.json` 中的标签 `Name` / `Color`；**Id 始终不变**，`library.json` 的游戏 `TagIds` 引用完全不受影响，无需改动游戏库。

### 成功与校验规则

- 名称：去首尾空白后为空 → 拒绝；长度 > `LibraryTagStore.MaxNameLength`（20）→ 拒绝；与**其它**标签忽略大小写重名（`ContainsName(cleanName, tag.Id)`）→ 拒绝。自身大小写变更允许（例如 `ColorTag` → `colortag`），只要不与其它标签冲突。
- 颜色：去首尾空白后必须匹配 `#[0-9A-Fa-f]{6}`，并规范成大写保存（如 `#a1b2c3` → `#A1B2C3`）；**非法颜色明确拒绝，不回退默认红色**。空/空白、`red`、`#12345`、`#GGGGGG`、`#1234567` 均拒绝。
- 空名称/超长/重名/非法颜色/不存在 Id 的校验全部在任何内存修改或写盘之前。
- **未改动不写盘**：名称（trim 后）与原名称 `Ordinal` 相同、颜色规范成大写后与原颜色 `OrdinalIgnoreCase` 相同，则直接返回 true，不调用 Save、不改变文件时间戳。`TryUpdate` 两者都未变化时同样不写盘；仅一个变化时照常一次保存。

### error 文案（精确）

| 场景 | error |
|---|---|
| 名称空或全空白 | `标签名称不能为空。` |
| 名称超过 20 字 | `标签名称不能超过 20 个字符。` |
| 与其它标签重名（忽略首尾空白/大小写） | `标签「{去空白后的名称}」已存在（不区分大小写）。` |
| 非法颜色 | `标签颜色必须是 #RRGGBB 格式（例如 #2563EB）。` |
| Id 为空/不存在/已删除 | `标签不存在或已被删除。` |
| 标签库读失败或损坏留档失败处于禁写 | `LastLoadError`；没有时 `标签库尚未成功读取，已禁止写入以避免覆盖原文件。请稍后重试。` |
| 写盘失败 | `LastWriteError`（如 `写入标签库失败：...。原标签库未被覆盖，请检查 data 目录写入权限或磁盘空间。`）；没有时 `无法写入标签库，请检查 data 目录的写入权限。` |

### 与既有安全语义一致

- 与 `TryCreate/TryDelete` 相同：若 `IsWriteBlocked`，先调用 `Load()` 尝试一次安全重读；仍禁写则返回 false + 上述 error。
- 写入继续走 `Save()`：跨进程 `.lock` 独占、读取磁盘当前内容、与基线三方合并、同目录唯一临时文件刷盘原子替换、损坏唯一留档、禁写拒绝覆盖均未改动。
- 成功后才替换内存 `Tags` 为新合并结果；若 Save 失败，恢复当前内存标签的旧 `Name/Color`（磁盘原文件未被覆盖、`LastWriteError` 保留）。
- 多实例合并增强（`MergeTags`）：同一标签两端都相对基线改了不同字段时按字段合并——本地改过的字段用本地，否则采用磁盘；因此“本实例改颜色”不会覆盖“另一实例刚重命名”。同一字段两端同时改仍为最后写入者胜（与 P0-2 既有策略一致）。

### UI 调用提示（主代理视觉部分）

- 编辑弹窗先校验本地输入或直接调用 API，并展示返回的 `error`；成功后调用 `RefreshLibraryCards()` / `RebuildTagEditorRows()` 刷新。
- **成功保存后 `Tags` 可能已替换为合并后的新对象**（尤其有并发新增时）；请用 `FindById(tagId)` 取最新标签对象或直接刷新列表，不要长期保留旧的 `LibraryTag` 引用。
- `TryUpdate(id, name, color, out error)` 适合“一次保存名称+颜色”的表单；只改单项时用 `TryRename` / `TryUpdateColor` 更贴切。
- 保存失败不要清空输入框/隐藏弹窗后显示成功；错误文案可直接放在标签编辑器消息区（`ShowTagEditorMessage`）。本次没有改任何 Shell/XAML 代码。

## 二、改动文件

1. `src/GTBox.Core/Storage/TagStore.cs`
   - 新增 `TryRename`、`TryUpdateColor`、`TryUpdate` 与内部 `TryUpdateCore`、`RestoreFields`。
   - `MergeTags` 增强为“同一标签双端都改时按 Name/Color 字段合并”。
2. `src/GTBox.App/SelfTest.LibraryTags.cs`
   - 在原有标签库自测后新增 11 项 P1-D 回归（见下）。
3. `tools/tag-backend-p1-harness/`
   - 隔离构建输出 `artifacts/`、`build.log`、`selftest.log`、`selftest.err.log`（仅验证产物，未改主构建目录）。
4. `docs/evidence/p1-tag-backend.md`（本报告）。

## 三、新增自测用例与结果

新增 11 项（全部 PASS）：
1. 空名、超 20 字、不存在 Id（Rename/UpdateColor/Update）明确拒绝且不改内存/磁盘。
2. 非法颜色（空、`red`、`#12345`、`#GGGGGG`、`#1234567`）明确拒绝不回退默认色；联合修改名称合法但颜色非法时两者都不改。
3. 忽略大小写的重名明确拒绝；联合修改被拒时不偷偷改颜色。
4. 名称/颜色规范化后未变化时不写盘（raw 与最后写入时间都不变）。
5. 重命名去首尾空白并持久化，Id、颜色不变，其它标签保留。
6. 改色规范为大写并持久化，Id、名称不变。
7. 统一 API 同时更新名称与颜色，Id 稳定。
8. 多实例合并：B 读取后 A 新增标签，B 再重命名，另一实例新增标签与重命名结果都保留（count=3）。
9. 同一标签两端同时编辑：C 改名、D 改色，字段级合并两者都保留。
10. 真实写失败（允许共享读但禁止替换 `tags.json`）返回 false/明确 `LastWriteError`，内存字段与磁盘字段均回滚原值。
11. 以上编辑操作后无 `.tmp` 残留。

### 原始测试命令与结果

```powershell
# 隔离 artifacts（在仓库 tools 目录下，能向上找到 tests/fixtures；不使用主构建输出）
dotnet build E:\Downloads\DeepSeek\GTBox\src\GTBox.App\GTBox.App.csproj --nologo -v:q `
  -p:UseArtifactsOutput=true -p:ArtifactsPath="E:\Downloads\DeepSeek\GTBox\tools\tag-backend-p1-harness\artifacts"
# 已成功生成；30 个警告（均为既有文件）；0 个错误

# 以临时 GTBOX_DATA_DIR 直接运行隔离构建的 GTBox.exe --selftest（stdout 为 GBK 编码）
# exit=0
# 结果：通过 1332 / 1332  ? 全部通过
# pass=1332 fail=0（较 task-9 的 1321 项新增 11 项）
```

原始日志：`tools/tag-backend-p1-harness/selftest.log`（GBK/CP936 编码）、构建日志 `tools/tag-backend-p1-harness/build.log`。关键原始行（解码后）：

```text
[PASS] 标签库：损坏后仍可重建，不覆盖留档  — archives=2 / intact=True / count=1
[PASS] 标签库编辑：空名/超20字/不存在 Id 明确拒绝且不改内存/磁盘  — empty=标签名称不能为空。 / long=标签名称不能超过 20 个字符。 / missing=标签不存在或已被删除。
[PASS] 标签库编辑：非法颜色明确拒绝（不回退默认色），联合修改任一非法则两者都不改  — 标签颜色必须是 #RRGGBB 格式（例如 #2563EB）。
[PASS] 标签库编辑：忽略大小写的重名明确拒绝，联合修改被拒时不偷偷改颜色  — second= / dup=标签「colortag」已存在（不区分大小写）。 / combo=标签「COLORTAG」已存在（不区分大小写）。
[PASS] 标签库编辑：名称/颜色规范化后未变化时不写盘  — name= / color= / combo=
[PASS] 标签库编辑：重命名去首尾空白并持久化，Id 与颜色不变、其它标签保留
[PASS] 标签库编辑：改色规范为大写并持久化，Id 与名称不变
[PASS] 标签库编辑：统一 API 同时更新名称与颜色，Id 稳定
[PASS] 标签库编辑：多实例合并保留另一实例并发新增的标签与本次重命名  — add= / rename= / count=3
[PASS] 标签库编辑：两实例同改一标签的不同字段（名称 vs 颜色）都保留  — name= / color=
[PASS] 标签库编辑：保存失败返回 false/明确错误，内存与磁盘字段均回滚（不显示假成功）  — rename=写入标签库失败：...原标签库未被覆盖... / color=写入标签库失败：...原标签库未被覆盖...
[PASS] 标签库编辑：以上操作后无 .tmp 残留  — tags.json, tags.json.corrupt-..., tags.json.lock
```

回归 P0 存储安全隔离宿主（Core 行为）：`dotnet run --project tools\storage-p0-harness\storage-p0-harness.csproj --nologo` → `PASS=49 FAIL=0`，exit=0（未受 `MergeTags` 增强影响）。

## 四、残余边界

- 并发同一字段（如两个实例同时把同一标签改成不同名称）仍为最后写入者胜；同一标签不同字段已合并。不同标签在两个实例同时改名为同一个新名称的极端竞态未做跨文件唯一性再校验（与 P0-2 既有“本地校验 + 最后写入”策略一致），如需要可后续增加保存后冲突检测。
- 禁用/损坏留档失败语义复用既有 P0-2 路径（既有回归覆盖）；本次 P1 自测未额外用 ACL 模拟只读目录，只模拟了“共享读但拒绝替换”的真实写失败。
- 自测在本机隔离 artifacts 下为 1332 项全过；主代理接视觉 UI 后如再增自测，总数会继续增加。未做真实 UI 按钮/弹窗/视觉验收。
