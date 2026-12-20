# F-25 补测：3005 条已译项目在 3000 条界面筛选范围下的截断警告

- 结论：**PASS**（F25 子项 18/18 PASS；同次 Release harness 合计 43/43 PASS，failed=0，退出码 0）
- 补测时间：2026-12-20 15:31（Asia/Shanghai）
- 工作副本：`E:\Downloads\DeepSeek\GTBox`，基线 `1c9ef46`（GTBox 1.87.11，Release `GTBox.dll` 文件版本 1.87.11.0）
- 测试性质：Release 进程内控制台 harness，STA 线程，隔离临时 `AppPaths` 根目录；**不启动任何 WPF 窗口/GUI、不联网、不读写真实项目数据或 Key、不修改产品源码/版本号**
- 原始输出：
  - `tools/quality-fixes-test/f25-large/results.txt`（本次全量控制台输出，43 项 PASS，SHA-256 `f401547ddbecf959edf340ecdbe79bcb3382a4f80aea9d7b3c41045e8ba98ce6`）
  - `tools/quality-fixes-test/f25-large/f25-results.txt`（同一报告副本，SHA-256 `3f6176ee33d502f77783b1047ccd9351670a353bc14524a9b226bb83ba999119`）
- Harness 源码：`tools/quality-fixes-test/f25-large/Program.cs`（`RunF25`，第 89 行起）、`tools/quality-fixes-test/f25-large/F25LargeVerify.csproj`、`run.ps1`

## 复现命令

```powershell
cd E:\Downloads\DeepSeek\GTBox
dotnet build tools\quality-fixes-test\f25-large\F25LargeVerify.csproj -c Release -v minimal
$here = (Resolve-Path 'tools\quality-fixes-test\f25-large').Path
& (Join-Path $here 'bin\Release\net10.0-windows10.0.19041.0\F25LargeVerify.exe') $here
# 退出码 0；完整输出见 results.txt / f25-results.txt
```

> 仅构建 Release：`GTBox.Core`/`GTBox.App` 的 Release 产物到 `src\*\bin\Release\...`，未重建或触碰 Debug exe，未启动 H 安装版或任何 GTBox GUI。

## 场景与断言（实际运行结果）

准备：在隔离临时目录写入 `TranslationProject`（`GameId=f25-large-3005`，3005 条 `Segment`，`Translated = 苹果_0 ... 苹果_3004`，`Original = 源_0 ... 源_3004`），经 `ProjectStore.Save` 落盘后 `ProjectStore.Load` 重读；新建 `MainViewModel(new HarnessUi())`，设置 `Project=loaded`、`FindReplaceFind=苹果`、`FindReplaceWith=梨`、`SetFindReplaceCurrentFilteredCount(3000)`。

| 编号 | 断言 | 实际结果 |
|---|---|---|
| F25-01 | 已保存 3005 条已译项目到隔离临时目录 | PASS，`%TEMP%\GTBoxF25LargeVerify-20261220-153104-70b159\projects\f25-large-3005.project.json` |
| F25-02 | 重新加载 3005 条且译文均含查找词 | PASS，`segments=3005 first=苹果_0 last=苹果_3004` |
| F25-03 | 界面筛选后的 `Segments` 受 3000 条上限截断 | PASS，`Segments.Count=3000 project.Segments.Count=3005` |
| F25-04 | 切到当前筛选范围后范围说明为 3,000/3,005 | PASS，`当前筛选范围：3,000/3,005 条（仅当前翻译列表筛选结果/显示上限内条目；恢复“整个项目范围”可处理全部）` |
| F25-05 | 筛选范围预览 `ScannedSegments==3000` | PASS，`ScannedSegments=3000` |
| F25-06 | 筛选范围预览 `AffectedSegments==3000` | PASS，`AffectedSegments=3000` |
| F25-07 | `TotalMatches==3000` 且 `HasError=false` | PASS，`TotalMatches=3000 HasError=False Error=` |
| F25-08 | `Warnings` 含精确 3000 截断提示 | PASS，`warningCount=1 exact=True` |
| F25-09 | `VM.FindReplaceScopeWarning` 与摘要同步显示 | PASS，`scopeWarningLen=68`，摘要含 `注意：当前范围是界面筛选后的前 3,000 条（项目共 3,005 条，列表已截断）` |
| F25-10 | 筛选预览未修改内存译文 | PASS，`first=苹果_0 last=苹果_3004` |
| F25-11 | 筛选预览未改磁盘（SHA-256/大小/mtime 不变） | PASS，`sha256=D6671BE858C76FB6…` |
| F25-12 | 切回整个项目范围使旧预览失效且说明为 3,005 条 | PASS，`整个项目：3,005 条（不受筛选/列表显示上限影响）` |
| F25-13 | 全项目预览 `ScannedSegments==3005` | PASS，`ScannedSegments=3005` |
| F25-14 | 全项目 `AffectedSegments==3005` 且 `TotalMatches==3005` | PASS，`AffectedSegments=3005 TotalMatches=3005` |
| F25-15 | 全项目预览无截断/子集警告 | PASS，`warningCount=0 scopeWarning=''` |
| F25-16 | 全项目预览仍只读 | PASS，`last=苹果_3004`，磁盘 SHA-256/大小/mtime 不变 |
| F25-17 | 从磁盘重读仍为原译文 | PASS，`first=苹果_0 last=苹果_3004` |
| F25-18 | 再次切回筛选范围时 3000 截断警告重新出现且不误报全项目 | PASS，`scanned=3000 affected=3000`，警告文案同 F25-08 |

### 实际截断警告（逐字）

`pvFiltered.Warnings[0]` 与 `vm.FindReplaceScopeWarning` 均为：

> 当前范围是界面筛选后的前 3,000 条（项目共 3,005 条，列表已截断）；如需处理全部条目请先清除筛选，或恢复默认的整个项目范围。

全项目预览实际输出：

> 命中 3005 处，可替换 3005 处，涉及 3005 条（扫描 3005 条）。

（`FindReplaceScopeWarning` 为空串，`pvAll.Warnings.Count==0`。）

## 对应产品实现（只读核对，未修改）

- `src/GTBox.App/MainViewModel.FindReplace.cs:282-290`：`FindReplacePreviewForDefaultScope` 在 `FindReplaceScopeAllProject=true` 时传 `project.Segments`，否则传 `(currentFilteredScope ?? Segments).ToList()`。
- `src/GTBox.App/MainViewModel.FindReplace.cs:304-317`：`CurrentFiltered` 且 `visible < total && visible >= 3000` 时添加截断警告；`AllProject` 不进入该分支。
- `src/GTBox.App/MainViewModel.FindReplace.cs:324-327`：有警告时把警告拼接到摘要并 `RememberPreview`。

## 范围与限制

- 本次只读验证**预览**路径与警告/摘要展示，不调用应用（Apply），因此“未改磁盘”是设计内断言而非应用后回滚测试；应用/撤销路径由本任务外的其他证据覆盖。
- 未创建真实窗口或绑定/WPF 数据绑定渲染；验证对象为 Release `GTBox.dll` 中 `MainViewModel` 的真实方法及其进程内状态，足够覆盖 F-25 的截断判定与文案。
- `results.txt` 中 F07/F23 的其它 PASS 项不属本报告结论范围，见各自报告。

**F-25 判定：PASS（18/18）。**
