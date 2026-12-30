# Round177 证据：H 1.88.96 自检门禁重跑（隔离 data；无产品改动；未启动游戏/未碰 APPDATA）

- 2026-12-30 19:28；`GTBox.exe --selftest`（GTBOX_DATA_DIR=`gtbox-audit-20261224\r308-h-selftest-r177`）→ exit0；`logs\selftest-20261230-192800.log`：`结果：通过 1796 / 1796  ✔ 全部通过`；无 [FAIL]。
- 状态：产品/H 1.88.96（`4a970c4f…`）；H selftest 1796/1796；E dist 1.88.92–1.88.96；远端 main `f5107ffd…`（Round175 推送）；未 push（本轮 docs 提交后领先 3，下一节点 Round185）；无残留/无 in_progress。

## Round178 补充：三游戏清单只读复核
- `r308-h-selftest-r177/three-games.json`：sayoko 4086/450,027,368B same=True；rux 1965/518,701,725B same=True；hent 292/274,799,599B same=True；只读哈希不启动游戏/未碰 APPDATA。

## Round179 补充：实验桥二进制/源码哈希只读复核
- 对照 `r297-t5c-cleanroom-integrity/audit.json`：`experimental/godot_bridge/out` 三二进制（DLL 567d88b6…、injector 6e58ccd4…、host_stub 42d0b684…）与 `src` 四文件（bridge.cpp/injector.cpp/shm_ring.h/host_stub.cpp）size+SHA-256 全部一致（binaries_same=True, src_same=True）；只读未启动/未改文件。

## Round180 补充：四桶 SHA 常量只读复核
- 产品 `GodotNativeBuckets.cs` 与 `tools/compat-godot-native/verify_bucket.py` 四桶 SHA-256 常量对比 → 4/4 一致（all_match=True）；只读未启动/未改文件/未碰 APPDATA。

## Round181 补充：C# `godotnative --map` 确定性只读回归（H 1.88.96）
- `r309-map-regen`：Mobhent 项目（`new-godot-i18n-verify\data-mobhent\projects\7449…project.json`）+ M10 `mobhent-baseline-ui\capture.jsonl` → `gtbox-cli godotnative --map …` exit0；`mobhent.map` 45B SHA `1a864879c81d3081025a6cfc638cbf5ce55135bfca85251898c0588b9d6075bc`，与历史（Round147/148/149）一致；`mobhent.stats.json` 生成；只读未启动/未注入/未碰 APPDATA。

## Round182 补充：C# `--map` Justan 确定性只读回归（H 1.88.96）
- `r309-map-regen`：Justan 项目 + M9 `raw-early-inject-check\capture.jsonl` → `godotnative --map` exit0；`justan.map` 1,441B，SHA `781b1e88b46882471abc920e570c8fd3c945d4d075bd14b2daa8785ade8d4690`（与 Round147/148/150 一致）；只读未启动/未注入/未碰 APPDATA。

## Round183 补充：C# `--map` GoingFlat 确定性只读回归（H 1.88.96）
- `r309-map-regen`：GoingFlat 项目 + M7 `goingflat-controller\capture.jsonl` → `godotnative --map` exit0；`goingflat.map` 510B，SHA `94b0cbcf793761861940d1d3036137cb4ed73764cc22979235ad0ff275d5dc36`（与 Round147/149 一致）；只读未启动/未注入/未碰 APPDATA。

## Round186 补充：`--map` 无效项目 fail-closed 只读回归（H 1.88.96）
- `gtbox-cli godotnative --map --project "r302-t5c-run-project-failpaths\bad.project.json" --out "r309-map-regen\bad-map.map"` → **exit2**：`godotnative map 错误：not a GTBox TranslationProject: expected object with Segments array`（`r309-map-regen/bad-map.out.txt`）；未启动/未注入/未碰 APPDATA。

## Round187 补充：`--map` 非法 UTF-8 项目 fail-closed 只读回归（H 1.88.96）
- `gtbox-cli godotnative --map --project "r291-t5c-godotnative-map\diff\invalid-bytes.project.json" --out "r309-map-regen\invalid-utf8.map"` → **exit2**：`godotnative map 错误：project is not valid UTF-8`（`r309-map-regen/invalid-utf8.out.txt`）；只读未启动/未注入/未碰 APPDATA。

## Round188 补充：`--map` 缺项目文件 fail-closed 只读回归（H 1.88.96）
- `gtbox-cli godotnative --map --project "r309-map-regen\absent-project.json" --out "r309-map-regen\absent.map"` → **exit2**：`godotnative map 错误：Could not find file '…absent-project.json'.`（`r309-map-regen/absent.out.txt`）；只读未启动/未注入/未碰 APPDATA。

## Round189 补充：`--map` 缺 `--out` 参数校验（H 1.88.96）
- `gtbox-cli godotnative --map --project "r302…\empty.project.json"`（缺 `--out`）→ **exit1**：`用法：godotnative --map --project <TranslationProject JSON> --out <file.map> [--capture <capture.jsonl>] [--report <stats.json>]`（`r309-map-regen/map-noout.out.txt`）；未启动/未注入/未碰 APPDATA。

## Round190 补充：C# `--map` 无 capture（project_order 64 条）确定性只读回归（H 1.88.96）
- `r309-map-regen`：Mobhent 项目（无 `--capture`）→ `godotnative --map` exit0；`mobhent-nocap.map` 7,912B，SHA `ac6c3cb8008c92681c15513173e7e2b259d257e25f28db4165d2ccdaeb065905`（与 Round147 差分一致）；只读未启动/未注入/未碰 APPDATA。

## Round191 补充：C# `--map` 无 capture Justan 确定性只读回归（H 1.88.96）
- `r309-map-regen`：Justan 项目（无 `--capture`）→ `godotnative --map` exit0；`justan-nocap.map` 6,783B，SHA `5f12e61c192a429265f586c7a8720bd3bdfd5c086a2379bfb410d118ea06a205`（与 Round147 差分一致）；只读未启动/未注入/未碰 APPDATA。

## Round192 补充：C# `--map` 无 capture GoingFlat 确定性只读回归（H 1.88.96）
- `r309-map-regen`：GoingFlat 项目（无 `--capture`）→ `godotnative --map` exit0；`goingflat-nocap.map` 5,349B，SHA `f73605954a160dbe1c01e566cbd63c5aa88f44971e3d49a150239c69e0303a5e`（与 Round147 差分一致）；只读未启动/未注入/未碰 APPDATA。

## Round193 补充：C# `--map` 无 capture pone 确定性只读回归（H 1.88.96）
- `r309-map-regen`：pone 项目（无 `--capture`）→ `godotnative --map` exit0；`pone-nocap.map` 8,008B，SHA `1beb47fb5e9d425673aa92a6a35823117484c9f15a201ff441bdef96a9bf7223`（与 Round147 差分一致）；只读未启动/未注入/未碰 APPDATA。

## Round196 补充：`--run-project` 缺 `--project` 参数校验（H 1.88.96）
- `gtbox-cli godotnative --run-project --game <H GTBox.exe 占位> --injector … --dll … --out-dir …`（缺 `--project`）→ **exit1** 用法（`r309-map-regen/rp-noproj.out.txt`）；未启动/未注入/未碰 APPDATA。

## Round197 补充：C# `--map` M13 满 64 槽 Mobhent 合成项目确定性只读回归（H 1.88.96）
- `r309-map-regen`：`godot-native\evidence\m13\mobhent-full64.project.json`（无 capture）→ `godotnative --map` exit0；`m13-mobhent-full64.map` 2,535B，SHA `051c4c71f6a70b092fc3037b824882b0c03ea90f445d100f86aec05ee201aad5`（与 Round147 差分一致）；只读未启动/未注入/未碰 APPDATA。

## Round198 补充：C# `--map` M13 满 64 槽 Justan 合成项目确定性只读回归（H 1.88.96）
- `r309-map-regen`：`godot-native\evidence\m13\justan-full64.project.json`（无 capture）→ `godotnative --map` exit0；`m13-justan-full64.map` 2,938B，SHA `bdcc3fd0a8ac801cc6d8b7e5659478c119b12b3c47b4f047b170309128bc0b5c`（与 Round147 差分一致）；只读未启动/未注入/未碰 APPDATA。

## Round199 补充：`--run-project` 缺 `--game` 参数校验（H 1.88.96）
- `gtbox-cli godotnative --run-project --project … --injector … --dll … --out-dir …`（缺 `--game`）→ **exit1** 用法（`r309-map-regen/rp-nogame.out.txt`）；未启动/未注入/未碰 APPDATA。

## Round200 补充：`--run-project` 无参数校验（H 1.88.96）
- `gtbox-cli godotnative --run-project`（无其他参数）→ **exit1** 用法（`r309-map-regen/rp-noargs.out.txt`）；未启动/未注入/未碰 APPDATA。

## Round201 补充：`--run-project` 的 `--game` 指向空目录（H 1.88.96）
- `gtbox-cli godotnative --run-project --project … --game "r309-map-regen\emptydir" --injector … --dll … --out-dir …` → **exit2**：`目录里没有找到 exe：…emptydir`（`r309-map-regen/rp-emptydir.out.txt`）；未启动/未注入/未碰 APPDATA。

## Round202 补充：`--run-project` 的 `--game` 传目录（H 1.88.96）
- `gtbox-cli godotnative --run-project --project … --game "H:\Game\Other\GTBox" --injector … --dll … --out-dir … --baseline-capture <m9 capture>` → **exit2**：`目录里没有找到 exe：H:\Game\Other\GTBox`（`r309-map-regen/rp-gamedir.out.txt`）；未启动/无残留/未碰 APPDATA。**观察/边界**：CLI 对目录走 EngineDetector.FindCandidateExes 候选筛选，安装目录未被识别为游戏候选 → 直接 exit2；实际真机运行应显式传隔离副本 exe（Round150–151 即如此），不依赖目录自动挑选。

## Round203 补充：`--map` 输出路径不可写 fail-closed 回归（H 1.88.96）
- `gtbox-cli godotnative --map --project "r302…\empty.project.json" --out "r309-map-regen\blocker.txt\sub.map"` → **exit2**：`godotnative map 错误：Cannot create '…blocker.txt' because a file or directory with the same name already exists.`（`r309-map-regen/map-unwritable.out.txt`）；未启动/未注入/未碰 APPDATA。

## Round206 补充：`--map` 的 `--report` 不可写路径 fail-closed 回归（H 1.88.96）
- `gtbox-cli godotnative --map --project <Mobhent项目> --capture <M10 capture> --out r309-map-regen\report-unwritable.map --report "r309-map-regen\blocker.txt\sub.json"` → **exit2**：`godotnative map 错误：Cannot create '…blocker.txt' because a file or directory with the same name already exists.`（`r309-map-regen/report-unwritable.out.txt`）；**注**：map 已先写入（`report-unwritable.map` 存在，45B），报告写入失败非事务性回滚——已如实记录；未启动/未注入/未碰 APPDATA。

## Round207 补充：`--check` 缺失游戏路径 fail-closed 回归（H 1.88.96）
- `gtbox-cli godotnative --check --game "r309-map-regen\absent-game.exe"` → **exit2**：`找不到文件：…absent-game.exe`（`r309-map-regen/check-absent.out.txt`）；只读未启动/未注入/未碰 APPDATA。

## Round208 补充：`--map` 正常生成与 `.tmp` 清理只读回归（H 1.88.96）
- `gtbox-cli godotnative --map --project <Mobhent项目> --capture <M10 capture> --out r309-map-regen\atomic.map --report r309-map-regen\atomic.stats.json` → exit0；map 45B SHA 前缀 `1a864879c81d3081`（同历史）、report 存在；目录 `*.tmp` 残留=[]；未启动/未注入/未碰 APPDATA（首次统计命令误用 `Count` 已修正为 Python glob 复核）。

## Round209 补充：`GodotNativeMap.Write` 写入顺序静态复核（H 1.88.96 源码；无执行）
- `src/GTBox.Core/Engines/GodotNativeMap.cs` 第312–316行：`Write(...)` 先 `WriteAtomic(outPath, result.MapText)`（315），再 `if reportPath WriteAtomic(reportPath, …)`（316）——与 Round206 实测一致：map 先落盘，report 写入失败时 map 保留（非事务、不回滚）。未改动代码；仅记录，待后续决策（如先写 report 或失败清理 map）。

## Round210 补充：`--check` 的 `--game` 空目录回归（H 1.88.96）
- `gtbox-cli godotnative --check --game "r309-map-regen\emptydir"` → **exit2**：`目录里没有找到 exe：…emptydir`（`r309-map-regen/check-emptydir.out.txt`）；只读未启动/未注入/未碰 APPDATA。

## Round211 补充：`--run-project` 非法 UTF-8 项目 map_failed（H 1.88.96）
- `gtbox-cli godotnative --run-project --project "r291…\invalid-bytes.project.json" --game H GTBox.exe --injector … --dll … --out-dir r309-map-regen\rp-badutf8 --baseline-capture <m9 capture>` → **exit2**：`project→map 失败：project is not valid UTF-8`、`结果：两阶段编排失败（status=map_failed；未伪造 clean…）`（`r309-map-regen/rp-badutf8.out.txt`）；未进入 live/无残留/未碰 APPDATA。

## Round212 补充：`--map` 自动创建输出父目录回归（H 1.88.48/1.88.96）
- `r309-map-regen`：`--out r309-map-regen\newdir\sub\created.map --report r309-map-regen\newdir\sub\created.stats.json`（目录事先不存在）→ exit0；map 与 report 均生成（exists=True report=True）；只读未启动/未注入/未碰 APPDATA。

## Round213 补充：map/report 写入顺序修复决策（文档，不改代码）
- 依据 Round206 实测（`--report` 不可写时 exit2 但 map 已写入 45B）与 Round209 源码确认（`GodotNativeMap.cs` 312–316：先 `WriteAtomic(outPath)` 后 `WriteAtomic(reportPath)`）。
- 决策建议（待实施）：`Write` 改为先分别写 `outPath+".tmp"` 与 `reportPath+".tmp"`（报告路径存在时）；两临时文件都成功后再 `File.Move(reportTmp→report)` 再 `File.Move(mapTmp→map)`（map 最后替换，保证 map 存在时 report 已成功；失败时清理两者 .tmp，不替换目标）；报告不可写时 map 也不写入；或明确保留“map 先写”为非事务契约并文档化。倾向前者，作为下一次产品小版本（1.88.97）候选并补自测断言（report 失败不落 map）。
- 本轮仅决策记录；产品/H 保持 1.88.96；未启动/未注入/未碰 APPDATA；未 push（领先9，下一节点 Round215）。
