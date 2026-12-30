# GTBox 1.88.97 发布说明（Round216，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T5-C 修复）**：`GodotNativeMap.Write` map/report 写入事务化——先写 `map.tmp` 与（可选）`report.tmp`，两者均成功后再**先替换 report、最后替换 map**（map 存在即报告已成功）；任一步失败清理 `.tmp`、不替换目标文件。修复 Round206 发现：`--report` 不可写时旧实现 exit2 但 map 已先写入（非事务）。
产品提交：`0aca88826b3362b500c17db42b67512d201ef82d`（1.88.97）；H 安装 `1.88.97+0aca88826b3362b500c17db42b67512d201ef82d`。
上次 GitHub 推送：Round215（`44d703ab`）；下次推送节点：Round225。

## 变更（1.88.97）
- `src/GTBox.Core/Engines/GodotNativeMap.cs`：`Write` 改为先分别 `WriteTemp` 到 `outPath+".tmp"` 与 `reportPath+".tmp"`（目录自动创建移至 WriteTemp）；均成功后 `File.Move(reportTmp→report)` 再 `File.Move(mapTmp→map)`；catch 时 `TryDelete` 两个 tmp 并 rethrow；移除旧 `WriteAtomic`（单文件先写后替换的顺序对 map 不再适用）。
- 版本六文件 1.88.97；Debug **1797/1797**、H **1796/1796**（既有断言全通过）。

## 验证（`r318-t5c-map-write-transaction`；H 1.88.97 CLI）
- report 不可写（fresh）：`--out fresh.map --report blocker.txt\sub.json` → **exit2**，`fresh.map` 不存在（`map_exists=False`），无 `.tmp`。
- 已有 map 后 report 失败：先正常生成 `keep.map`（exit0，45B SHA `1a864879…`），再以坏 report 重跑同一 map → **exit2**，`keep.map` 仍 45B `1a864879…` 未被替换/破坏，`*.tmp` 为空。
- H selftest：**1796/1796**（`selftest-20261230-223317.log`）。

## 边界
- 同盘文件系统上 report 与 map 仍是两次 rename（非跨文件原子事务），但顺序保证 map 存在 ⇒ report 已成功；跨卷/外部并发仍非事务；`--run-project` 未重新真机（本轮仅 CLI `--map` 路径验证，行为等价调用同一 `Write`）。
