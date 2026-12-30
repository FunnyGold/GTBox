# Round216 证据（注入主线，T5-C 修复）：`GodotNativeMap.Write` 事务化写入 + 1.88.97 真机验证

日期：2026-12-30 22:2x–22:4x；审计 `r318-t5c-map-write-transaction`；产品 `0aca88826b3362b500c17db42b67512d201ef82d`；H `1.88.97+0aca8882…`；Debug1797/H1796。
- 实现：`Write` 先 `WriteTemp` map.tmp/report.tmp，成功后先 `Move(reportTmp→report)` 再 `Move(mapTmp→map)`；异常清理 `.tmp` 并 rethrow；删除旧 `WriteAtomic`。六文件 1.88.97。
- 验证（H 1.88.97 CLI，未启动/未碰 APPDATA）：① `--out fresh.map --report blocker.txt\sub.json` → exit2、`map_exists=False`；② 正常 `keep.map` exit0（45B SHA 前缀 `1a864879c81d3081`），随后坏 report 重跑 → exit2、`keep.map` 仍 45B `1a864879…`、`tmp_files=[]`；③ H selftest 1796/1796（`verify/h-selftest/logs/selftest-20261230-223317.log`）。Debug selftest 1797/1797（`selftest-debug/logs/selftest-20261230-222356.log`）。
- 边界：两次 rename 非跨文件原子事务，但顺序保证 map 存在⇒report 已成功；跨卷/并发仍非事务；其余状态未变（E dist 1.88.93–1.88.97 待同步；未 push）。

## Round217 补充：1.88.97 CLI bridge 门禁回归
- `gtbox-cli inject-g1 --exe native/g1/bin/x64/gtbox_g1_target.exe --bridge --bridge-args h-r217 --wait-exit --json` → exit0、success=true、processId=26764、commandPayload=`echo:h-r217`、targetExitCode=0、elapsedMs=343（`r318/cli-bridge-h217.out.txt`）；仅测试目标/不启动游戏/未碰 APPDATA。

## Round218 补充：1.88.97 三游戏清单只读复核
- `r318/three-games.json`：sayoko 4086/450,027,368B same=True；rux 1965/518,701,725B same=True；hent 292/274,799,599B same=True；只读哈希不启动游戏/未碰 APPDATA。

## Round219 补充：1.88.97 `godotnative --check` Mobhent 只读回归
- `gtbox-cli godotnative --check --game "E:\Other\Game\F95Zon\未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4\Mobhent.exe"` → exit0：`已知精确桶 godot_4_7_2_mobhent_x64 校验通过（suspended-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`（`r318/check-mobhent-h97.out.txt`）；只读未启动/未碰 APPDATA。

## Round221 补充：1.88.97 `godotnative --check` pone 只读回归
- `gtbox-cli godotnative --check --game "E:\Other\Game\F95Zon\完结\ponedec-pinkie\pone.exe"` → exit0：`已知精确桶 godot_4_6_0_x64 校验通过（suspended-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`（`r318/check-pone-h97.out.txt`）；只读未启动/未碰 APPDATA。

## Round223 补充：1.88.97 CLI bridge 门禁回归（h-r223）
- `gtbox-cli inject-g1 --exe native/g1/bin/x64/gtbox_g1_target.exe --bridge --bridge-args h-r223 --wait-exit --json` → exit0、success=true、processId=42728、commandPayload=`echo:h-r223`、targetExitCode=0、elapsedMs=308（`r318/cli-bridge-h223.out.txt`）；仅测试目标/不启动游戏/未碰 APPDATA。

## Round226 补充：1.88.97 `godotnative --check` GoingFlat 只读回归
- `gtbox-cli godotnative --check --game "E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe"` → exit0：`已知精确桶 godot_4_4_1_goingflat_x64 校验通过（suspended-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`（`r318/check-goingflat-h97.out.txt`）；只读未启动/未碰 APPDATA。
