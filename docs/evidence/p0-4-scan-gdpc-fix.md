# P0-4 扫描 GDPC 误报 Godot 修复报告

- 日期：2026-12-19 00:15–00:27（Asia/Shanghai）
- 工作副本：`E:\Downloads\DeepSeek\GTBox`
- 对应审计：`docs/evidence/audit-2026-12-18-library-locale.md` H1
- 修改范围：仅 `src/GTBox.Core/Engines/EngineDetector.cs`、新增 `tools/scan-p0-gdpc-test/` 回归宿主与本报告/证据输出；未改 App/UI/XAML、未构建 App、未触碰 H 数据或存档（只读扫描/读取）、未 commit/push。

## 结论

- H 实扫从 **50 条降为 14 条**：36 条 `godot/80` 误报（GTBox CLI/自身与 34 份 pre-update 备份）全部消失，其余 14 条非 Godot 条目逐条保持。
- 真正的 Godot 内嵌 PCK exe、外部 `.pck` 仍被识别；新增回归 **37 PASS / 0 FAIL / 0 SKIP**。
- 回归证据：[regression.txt](p0-4-artifacts/regression.txt)、[H 扫描前](p0-4-artifacts/h-scan-before.txt)、[H 扫描后](p0-4-artifacts/h-scan-after.txt)。

## 根因

`EngineDetector.HasGodotMagic`（原 `src/GTBox.Core/Engines/EngineDetector.cs:222-242`）对候选 exe 的头、尾各 4 MiB 做原始字节搜索，只要出现 ASCII `GDPC` 就返回 true，`DetectInDirectory` 随即判成 `godot/80`。它没有验证：

1. `GDPC` 是否位于 Godot 内嵌包的标准页脚/包起点；
2. 页脚记录的 `uint64 pckSize` 是否非零且不越界；
3. 起点头部的 magic、pck 结构版本和 Godot 版本字段是否合理。

此外 `FindCandidateExesCore` 的坏词表不含 `gtbox`/`backup`，所以 `gtbox-cli.exe`、`backup-gtbox-cli.exe`、`backup-GTBox.exe` 会进入候选。实测根目录 `backup-gtbox-cli.exe` 和 `GTBox\gtbox-cli.exe` 的尾部窗口里确有 7 处普通 `GDPC` 字节（例如尾部窗口偏移 3182711），但它们不是内嵌 PCK，属于代码/嵌资源的偶然命中；`pre-update-manual-*` 下的 34 个旧 `gtbox-cli.exe` 同理，于是 36 条占满游戏库。

## 修复规则

### 1. 内嵌 PCK 结构校验（不再做任意 substring）

`TryFindEmbeddedGodotPack` 取代 `HasGodotMagic`/`IndexOf`：

- 只读文件尾 12 字节，按 Godot 标准内嵌格式 `[exe 前缀][pck 数据][u64 pckSize][u32 "GDPC"]` 解析；复用 `GodotPck.TryFindEmbedded`（与真正读取内嵌 pck 时相同的页脚/起点/边界逻辑）；
- 要求 `pckSize != 0`、`start = len - 12 - pckSize` 不下溢/不越界，且 `start` 位于文件内、至少留出 12 字节；
- 定位到 `start` 后再核对 20 字节头部：little-endian magic 必须为 `GDPC`；pck 结构版本必须为 `1..4`（与 `GodotPck` 读取器支持范围一致）；Godot `major/minor/patch` 字段须在合理范围（`major 1..99`、`minor/patch <= 999`）。

任意文件中间或尾部出现 `GDPC` 字样、只有 `GDPC` 尾巴、伪造 `pckSize=0`/超大 `pckSize`、头部版本非法或起点头不是 `GDPC`，都不会再被判为 Godot。正常识别只多读 12+20 字节，不整文件读取 650MB 级样本。

### 2. GTBox 自身/CLI/更新备份/缓存路径排除

- 新增 `IsGtBoxOwnExecutable`：按文件名首个点号前的完整产品名识别 `gtbox`、`gtbox-cli`、`backup-gtbox`、`backup-gtbox-cli`（大小写不敏感，覆盖 `GTBox.exe`、`gtbox-cli.exe`、`backup-gtbox-cli.exe`、`backup-GTBox.exe` 及 `gtbox-cli.exe.1.85.32.bak` 等版本化备份名）；不按子串匹配，避免误伤名字仅含 `gtbox` 的普通游戏。
- `FindCandidateExesCore` 先排除 GTBox 自有 exe 和当前进程自身（`Environment.ProcessPath`）；`Detect`/`DetectInDirectory` 直接遇到这类 exe 也直接返回 `generic/0`（原因“GTBox 自身/CLI/更新备份，不是游戏”），不会进入扫描结果。
- `ScanFolder` 的目录跳过表新增 `pre-update-*`（GTBox 更新回滚备份目录）与 `webview2`（运行时缓存）；原有的点目录、`node_modules`、`__pycache__` 等跳过规则保留。

外部 `.pck` 的 `HasFile("*.pck") -> godot/88` 规则未改；真实内嵌 exe 的 `godot/80` 原因、置信度、`ExePath`/`Title` 行为保持不变。

## 验证命令与结果

回归宿主：`tools/scan-p0-gdpc-test/ScanP04Harness.csproj` + `Program.cs`（`ProjectReference` 到 `GTBox.Core`，临时夹具只写系统临时目录，不写 H/仓库数据）。

```powershell
cd E:\Downloads\DeepSeek\GTBox
# 独立构建 Core（避免占用并行 agent 的默认 bin/obj）
dotnet build src\GTBox.Core\GTBox.Core.csproj --artifacts-path tools\scan-p0-gdpc-test\artifacts --no-restore -v:q
# 回归（37 PASS / 0 FAIL / 0 SKIP）
dotnet run --project tools\scan-p0-gdpc-test\ScanP04Harness.csproj --artifacts-path tools\scan-p0-gdpc-test\artifacts -- test
# H 只读全量扫描
dotnet run --project tools\scan-p0-gdpc-test\ScanP04Harness.csproj --artifacts-path tools\scan-p0-gdpc-test\artifacts -- scan H:\Game\Other
```

> 注：回归/扫描使用的 `artifacts`、`bin`、`obj` 构建产物在验收后已清理；上面的命令可重新生成。Core 最终构建结果为 0 警告/0 错误；完整回归输出见证据文件。

### H 实扫前后

| 项目 | 修复前 | 修复后 |
|---|---:|---:|
| 总条数 | **50** | **14** |
| `godot` | **36**（全为误报） | **0** |
| `mv` | 6 | 6 |
| `vxace` | 2 | 2 |
| `kirikiri` / `mz` / `renpy` / `tyrano` / `vx` / `twine` | 各 1 | 各 1 |
| 耗时 | 8875 ms | 3729 ms |

- 修复前 36 条 `godot/80`：H 根 `backup-gtbox-cli.exe`、`GTBox\gtbox-cli.exe`，以及 `GTBox\data\pre-update-manual-*\gtbox-cli.exe` 34 份备份。
- 修复后无任何 `godot` 条目、无 `gtbox`/`backup` exe 条目；14 条非 Godot 条目与修复前基线完全一致。
- 说明：这 14 条是基线原本就存在的 GTBox 内部夹具/备份，不是真实安装游戏：12 条在 `GTBox\selftest-work\*`、1 条在 `GTBox\tests\fixtures\DemoMv`、1 条是 `GTBox\data\backups\...\Ashfall RPG v0.6.4.html`（Twine）。它们不属于本次 36 条 Godot exe 误报；按“真实数量约 14”的验收口径保留，未扩大到跳过整个 GTBox 安装树（见残余边界）。

### 回归覆盖（`regression.txt`）

- **有效内嵌 PCK v1/v2/v3/v4**：用 `GodotPck.FromDirectory(...).Build()` 生成真实结构的包并按标准页脚附加到 exe，`Detect` 均为 `godot/80`，`ScanFolder` 均收录 1 条（4 个版本各一组，共 8 PASS）。
- **真实内嵌 PCK exe（只读 `E:\Other` 既有真机样本）**：`Detect=godot/80` 且页脚起点可解析：
  - Going Flat（v2，682,295,936 字节，pckStart 97,528,320）
  - InterdimensionalTFRogueWIN（v3，204,292,256 字节，pckStart 104,887,296）
  - ZombieSurvivalGame（v4，98,556,872 字节，pckStart 84,874,240）
  - Project Hadal V0.3141（262,593,976 字节，pckStart 96,684,032）
- **真实外部 `.pck`**：`魅魔庄园 - SUCCUBUS MANORV0.97\Succ.pck` 所在目录识别为 `godot/88`；合成有效外部 `.pck` 同样为 `godot/88` 且扫描收录 1 条。
- **GTBox 自有 exe 防回归**：把完全合法的内嵌 Godot 包分别写成 `GTBox.exe`、`gtbox-cli.exe`、`backup-gtbox-cli.exe`、`backup-GTBox.exe`，四个名字均不进入候选，直接 `Detect` 也不判 Godot；同字节改名为 `Game.exe` 的对照组仍识别为 `godot` 并收录 1 条（证明是文件名排除独立生效，不是靠结构校验碰巧挡住）。
- **目录跳过**：`pre-update-20261219-000000`、`webview2`、`node_modules`、`.cache` 下的合法 Godot 夹具被跳过；普通子目录 `data\real-game` 的夹具保留。
- **负向边界**：`harmless-GDPC-string` 的普通二进制、中间有完整有效 PCK 但无页脚的 exe、仅伪造尾部 `GDPC`、`pckSize=0`、`pckSize` 溢出、起点头部非 `GDPC`、结构版本 99、Godot 版本 0.0.0/4000.x 的伪造头——全部不识别为 `godot` 且 `ScanFolder` 返回 0 条。
- **H 自有 exe 只读验证**：`backup-gtbox-cli.exe`、`GTBox\gtbox-cli.exe`、`GTBox.exe`、`backup-GTBox.exe` 的 `Detect` 均为 `generic/0`；扫描所在目录均不收录它们（`listed=False`）。

## 残余边界

1. **H 的 14 条夹具残留**：为了严格对照 50→14 的基线并避免影响 GTBox 自测，未把 `selftest-work`、`tests\fixtures`、`data\backups` 整体从扫描排除；用户若扫描安装目录父目录，仍可能看到这些夹具条目。如产品要求“GTBox 安装树内一律零结果”，需另立规则在扫描根/祖先为 GTBox 安装目录时跳过其内部夹具目录，或同步调整自测夹具位置；本轮未扩大范围。
2. **非标准内嵌包**：只认 Godot 标准 `[exe][pck][u64 size]["GDPC"]` 页脚；被外层压缩/自解压封装、二次签名在页脚后追加数据、或 pck 嵌在 PE 资源节而非文件尾的变体不会识别（`GodotPck` 解析器本身也不支持这些变体）。结构版本 >4 的未知未来格式同样不识别（与 `GodotPck` 当前支持范围 1..4 一致）。
3. **不校验完整条目表/内容哈希**：检测只验证页脚、长度/边界和包头部，不逐条解析目录或校验 MD5（避免扫描大包耗时，也允许目录加密包被识别为 Godot）。因此刻意构造“标准页脚 + 合法假头”的极端对抗样本理论上仍可命中；这远高于原任意 4 字节匹配的门槛，实战误报风险可忽略。
4. **名称/目录规则是保留名约定**：首个点号前为 `gtbox`/`gtbox-cli`/`backup-gtbox`/`backup-gtbox-cli` 的 exe，以及名为 `pre-update-*`/`webview2` 的目录会被排除；若合法游戏恰好使用这些名字/目录会被漏掉（已用“完整产品名而非子串”把误伤面压到最小）。`webview2` 因大小写不敏感也会跳过名为 `WebView2` 的目录。
5. **真实样本覆盖范围**：真实内嵌回归来自本机 `E:\Other` 既有 Godot 2/3/4 样本；H 当前目录中没有真实 Godot 游戏（修复前 36 条 Godot 全是 GTBox 自身/备份），因此“H 修复后无 Godot”表示误报清零，不代表 H 真实 Godot 游戏的召回率；该召回由上述 4 个真实内嵌样本和合成 v1–v4 夹具覆盖。

## 修改文件清单

- `src/GTBox.Core/Engines/EngineDetector.cs`（核心修复）
- `tools/scan-p0-gdpc-test/ScanP04Harness.csproj`、`tools/scan-p0-gdpc-test/Program.cs`（新增回归/只读扫描宿主）
- `docs/evidence/p0-4-scan-gdpc-fix.md`（本报告）
- `docs/evidence/p0-4-artifacts/regression.txt`、`h-scan-before.txt`、`h-scan-after.txt`（证据）
