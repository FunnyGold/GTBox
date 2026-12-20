# F-28 可选“仅精确匹配（File+Locator）”开关实现与验证报告

- 任务：`task-54`（F-28 剩余可选项）
- 日期：2026-12-20
- 基线：`main` HEAD `ad4f035`（1.87.8，工作树初始干净）
- 结论：**已实现并通过全部回归**。默认 `ExactOnly=false` 保持现有“精确优先、未命中按原文回填”行为；`ExactOnly=true` 仅接受 `File+Locator+Original` 精确命中，无精确命中的行保持未匹配（计入 `Missing`）、不回退按原文回填、不写任何段。未修改版本号，未 commit/push/Release/签名，未触碰 H 真实数据、外网或真实 Key；**未重建或修改 Debug 输出**（全部使用 `-c Release` 或 Release 产物；只读确认 Debug `GTBox.dll` 最后写入时间仍为会话前的 `2026-12-20 10:39:33`）。

## 1. 实现改动

### 1.1 Core：`src\GTBox.Core\Assets\GamePatch.cs`

- `GamePatchImportStrategy` 新增可选属性 `public bool ExactOnly { get; set; }`，默认 `false`（不写该字段的旧构造/旧式对象初始化/旧调用方保持默认回填行为）。
- `GamePatchImportResult` 新增 `public bool ExactOnly { get; set; }`，让预检/导入结果与摘要携带本次生效模式。
- `BuildPlan` / `BuildPlanFromSnapshot` 增加可选参数 `bool exactOnly = false`；`r.ExactOnly = exactOnly` 在语言对校验之前写入，语言不匹配结果同样带模式标记。
- `BuildPlanFromSnapshot`：
  - 第一遍精确匹配逻辑**未改动**：File 经 `NormalizeFile`（`\`→`/`、去前导 `./`、`OrdinalIgnoreCase`）+ Locator（`Ordinal`）+ Original（`Ordinal`）的 `ExactKey` 与索引、候选按项目原顺序应用均保持。
  - 第二遍 Original 回填整段由 `if (!exactOnly)` 守护；`ExactOnly=true` 时跳过该遍，剩余未处理行统一进入现有 `Missing` 统计（`MissingSamples` 仍最多 5 条）。因此 `MatchedByOriginalFallback=0`、`FallbackMatchedSegments=0`、`FallbackChangedSegments=0`、`FallbackCrossFileRows=0`、`FallbackCrossLocatorRows=0`、`FallbackMultiCandidateRows=0`、`FallbackAmbiguousRows=0`。
  - 控制码结构校验与跳过仍在匹配前执行，`ControlCodeSkipped` 两种模式一致；`Matched + Missing + ControlCodeSkipped == RowsTotal` 且 `Matched == MatchedExact + MatchedByOriginalFallback` 仍成立。
  - F-27 互斥最终状态分类、`Filled + Updated == ChangedSegments`、`ExistingChanged == Updated + ExistingKept` 等逻辑未改；F-28 风险统计字段保留，`ExactOnly=true` 时自然全为 0。
  - F-05 后台快照/`CapturePlanSnapshot`/`IsSnapshotCurrent`/`ExactKey`+`originalIndex`/`Task.Run` 规划、并发重规划与回滚路径全部保留；`exactOnly` 在 `ImportAsync` 入口捕获并传入后台规划、重试规划及同步兜底规划。
- `BuildSummary`：`r.ExactOnly=true` 时在“预检汉化补丁：/已导入汉化补丁：”后追加“**仅精确匹配（File+Locator）模式，未命中行不回退按原文回填；**”，其余分项沿用原格式（`精确匹配(File+Locator) X 行 / 按原文回填 0 行`），无回填风险提示；默认 `false` 的摘要文本不变（新 harness 逐字段/逐文本比对默认 null 与旧式策略，旧 harness 130/41/20 全部通过）。
- 说明：`originalIndex` 仍按原实现建立（未破坏 F-05 索引与未来复用），只是 `ExactOnly=true` 时不查询它做回填。

### 1.2 VM：`src\GTBox.App\MainViewModel.GamePatch.cs`

- 新增会话级属性 `GamePatchExactOnly`（默认 `false`，setter 触发 `OnPropertyChanged()`，相同值不重复通知）。
- **持久化选择：仅会话级，不写入 AppSettings、不新增设置 key。** 原因：旧 settings 完全兼容无需迁移；每次启动默认关闭即默认保持现有最保守/既有策略，需要时用户显式勾选。
- `PreviewGamePatchImport(string path, GamePatchImportStrategy? strategy = null)`：未显式传策略时使用 `new GamePatchImportStrategy { ExactOnly = GamePatchExactOnly }`；显式策略优先（旧调用不传策略仍源兼容）。
- `ImportGamePatchAsync`：未显式传策略时同样沿用 `GamePatchExactOnly`。
- 交互式 `ImportGamePatchInteractiveAsync`：选好补丁文件后立即捕获一次 `exactOnly = GamePatchExactOnly` 并构造同一 `strategy`，**预检、确认弹窗、真正导入共用该策略**，避免确认期间切换导致预检与落盘模式不一致；最终调用 `ImportGamePatchAsync(path, preview, strategy)`。
- 确认弹窗文案：`preview.ExactOnly=true` 时显示“· 匹配模式：仅精确匹配（File+Locator），只接受 File+Locator+原文 精确命中的行；未精确命中的行保持未匹配、不回退按原文回填，也不会写入任何段”+ 行匹配分项；默认模式仍沿用原回填风险提示与“行匹配分项”。预检无变更/语言不匹配/导入后提示均使用带模式的摘要。

### 1.3 UI：`src\GTBox.App\Views\ConstructivistShellWindow.xaml`

- 位置：游戏库顶部工具栏 `WrapPanel` 中，紧邻「导入汉化补丁…」按钮之后、「启用翻译记忆」之前，新增最小 `CheckBox`：
  - `x:Name="GamePatchExactOnlyCheckBox"`，复用 `CCheck` 样式，`IsChecked="{Binding GamePatchExactOnly, Mode=TwoWay}"`，`VerticalAlignment="Center"`、`Margin="2,0,8,2"`。
  - 文案「补丁仅精确匹配」（`Foreground="#17140F" FontSize="10.5"`，与相邻复选/按钮一致）；ToolTip 说明默认不勾选=现有精确优先+回填，勾选=仅精确匹配、未命中不回填不写段、仅本次会话有效；附 `AutomationProperties.Name="汉化补丁导入仅精确匹配"`。
  - 同处更新「导入汉化补丁…」按钮 ToolTip 说明该可选开关。
- 未改动布局容器/行结构/其它控件；工具栏本身为 `WrapPanel`，新增项按现有流式换行规则排布，视觉增量仅一个复选项。
- 未做真实 WebView2 UI 点击回归（按任务约定不改 Debug exe；已通过 Release XAML 编译 0 错误 + harness 静态绑定检查 + VM 交互路径反射测试覆盖）。

## 2. 测试与证据

新增 harness：`tools\quality-fixes-test\f28-exact\`（`F28ExactOnlyTest.csproj`、`Program.cs`；Reference Core+App；仅使用系统临时目录 `GTBoxF28ExactOnlyTest-*`，结束后清理）。

| 测试 | Release 命令（工作目录仓库根） | 结果 | 日志（位于 `tools\quality-fixes-test\f28-exact\`） |
|---|---|---|---|
| 新 F-28 ExactOnly harness | `dotnet run -c Release --project tools\quality-fixes-test\f28-exact` | **41/41 PASS** | `results.log`（`SUMMARY passed=41 failed=0`） |
| 旧 `game-patch-test` | `dotnet run -c Release --project tools\game-patch-test` | **130/130 PASS** | `logs\game-patch-test.log`（`SUMMARY passed=130 failed=0`） |
| `quality-fixes-test\misc`（F-18/25/…/F-27/F-28 既有断言） | `dotnet run -c Release --project tools\quality-fixes-test\misc` | **41/41 PASS** | `logs\misc.log`（`SUMMARY passed=41 failed=0`） |
| F-05 等价 harness | `dotnet run -c Release --project tools\quality-fixes-test\gamepatch -- <临时 outDir> --with-old-large` | **20/20 PASS** | `logs\f05-equivalence.log`（`SUMMARY passed=20 failed=0`） |
| App 内置 selftest（Release exe） | `Start-Process src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0\GTBox.exe -ArgumentList '--selftest' -Wait -RedirectStandardOutput ...` | **1399/1399 PASS**（exit 0） | `logs\selftest.log`（`[PASS]` 1399 行、`[FAIL]` 0 行） |
| Release 构建 | `dotnet build src\GTBox.App\GTBox.App.csproj -c Release --no-restore` | **0 错误**（41 个既有警告） | 终端输出 |

### 2.1 新 harness 覆盖要点（41 项）

- **默认兼容**：策略/结果默认 `ExactOnly=false`；旧式 `new GamePatchImportStrategy { ExistingPolicy = ... }` 兼容；默认 null 与旧式策略的预检字段、摘要完全一致；默认 skipExisting 下精确命中 3 行、按原文回填 2 行、填充 2 条、保留 2 条、变更 2 条；默认 overwriteExisting 下回填仍会把同原文段覆盖为回填译文。默认摘要保持旧格式、含风险提示。
- **ExactOnly=true 核心语义**：混合包（7 行：3 精确命中+2 仅回填候选+1 Original 大小写不同+1 控制码不一致）下 `MatchedExact=3`、`MatchedByOriginalFallback=0`、`Missing=3`、`ControlCodeSkipped=1`、`Filled=2/Updated=0/ExistingKept=0/AlreadySame=0/ChangedSegments=2`；回填命中/写入段/风险七项全为 0；摘要含“仅精确匹配（File+Locator）模式”“按原文回填 0 行”，无“风险提示”。
- **不写段**：ExactOnly 导入后仅精确命中的 `s0=新A`、`s3=新D` 被写；仅回填候选 `s1/s2` 旧译文原样、`s4` 空译文保持未译、`s5` 控制码跳过保持未译；`overwriteExisting` 下同样不碰 `s1/s2`，重复精确行按既有规则使 `s3=新D2`；ExactOnly 再预检幂等（0 变更，重复精确行计入 `ExistingKept=1`、精确已相同 `AlreadySame=1`）。
- **ExactKey 规范化保留**：项目 `File="Data\Map001.json"` 与补丁 `File="data/map001.json"` 精确命中（分隔符规范化+忽略大小写）；Original 大小写不同（`SameText` vs `sametext`）不精确命中且不回填。
- **重复/多候选安全**：重复项目段同 `File+Locator+Original` 在 ExactOnly 下全部精确命中；4 段同原文多候选包中回填行整行不命中（`Missing=1`）且回填译文“新3”从未写入，精确行分别得到“新1/新2/新1”；重复精确补丁行在 skipExisting 下首行生效、次行不改写（最终互斥 `Filled=1/Changed=1/段去重 1`），overwriteExisting 下最终为次行译文（`Filled=1/Updated=0`）；无回填候选包默认与 ExactOnly 的译文/计数完全一致，仅模式标记与摘要标签不同。
- **VM/UI 接线**：XAML 含双向绑定 `GamePatchExactOnlyCheckBox`；VM 默认 false、属性变更通知正确且同值不重复通知；`PreviewGamePatchImport` 跟随会话属性、显式策略优先（未设 ExactOnly 的旧策略仍走回填）、关回 false 恢复默认；交互默认模式确认框显示 3/2 分项与风险提示且取消不改项目；交互 ExactOnly 模式确认框显示“仅精确匹配（File+Locator）…不回退按原文回填”且无风险提示，确认后只写 `s0/s3`、`s1/s2` 保留旧译文、`s4/s5` 未译，`Ui.Info` 摘要带模式，重新 `ProjectStore.Load` 落盘结果仍保持 `s1/s2` 未被回填。

## 3. 改动/新增文件清单（均在授权写作用域）

- `src\GTBox.Core\Assets\GamePatch.cs`（修改）
- `src\GTBox.App\MainViewModel.GamePatch.cs`（修改）
- `src\GTBox.App\Views\ConstructivistShellWindow.xaml`（修改）
- `tools\quality-fixes-test\f28-exact\F28ExactOnlyTest.csproj`（新增）
- `tools\quality-fixes-test\f28-exact\Program.cs`（新增）
- `tools\quality-fixes-test\f28-exact\logs\*.log`、`results.log`（测试日志，`.gitignore` 已忽略）
- `docs\evidence\f28-exact-only.md`（本报告）

未修改：`MainViewModel.HiddenSettings.cs`（无需持久化设置）、版本号/csproj 版本、其它源文件/测试文件；未 commit/push/Release/签名。工作树中 `docs/evidence/h2-real-host-mv-realtime-top.png` 及其它非本作用域改动为其它 agent 产物，本任务未触碰。

## 4. 残余说明

- 真实 WebView2 桌面 UI 的勾选/导入点击未由本子任务执行（避免重建/干扰正在进行的 Debug 实机测试）；建议主代理在合并后实机 UI 回归中确认工具栏新增 CheckBox 实际换行/观感与勾选导入流程。
- 会话级开关不跨重启保留；若产品后续希望持久化，可在 `AppSettings` 增可选布尔字段并保持缺省 false（本任务未做以避免改设置模型）。
