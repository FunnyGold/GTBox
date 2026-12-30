# Round143 证据（注入主线，T5-B 起步）：Godot 原生桥 C# 只读版本桶校验 `godotnative --check/--list`（1.88.93）

日期：2026-12-30 15:2x–15:4x（Asia/Shanghai）
轮次：Round 143（承接 Round142 T5-A；非推送节点，下一节点 **Round145**，剩 Round144 准备）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r287-t5b-godotnative-check`
产品：**1.88.93**（`44c30c2e31e9f6e9f4016b20e2dbd6553c196dfe`）；H 安装 `1.88.93+44c30c2e31e9f6e9f4016b20e2dbd6553c196dfe`
性质：**注入主线（T5-B 起步）**：把 Godot 原生桥四精确桶的只读校验从实验 Python（verify_bucket.py）落到产品 C# CLI `godotnative`；仅只读校验，不注入/不启动/不写盘，未知桶 fail-closed。

## 1. 实现（`44c30c2e`，1.88.93）
- 新增 `src/GTBox.Core/Engines/GodotNativeBuckets.cs`：`GodotNativeHook`/`GodotNativeBucket`/`GodotNativeHookCheck`/`GodotNativeCheckResult`；`All` 四桶常量（与 verify_bucket.py 一致，2026-12-30 复核）：pone 4.6.0（`5DC964CB…F718BB8`, 104,437,248B, image 0x64f9000, 4 hooks）、Mobhent 4.7.2（`6908C8C7…6E58CE5`, 477,538,104B, 0x69b8000, Label）、GoingFlat 4.4.1（`6E1B3B97…0A23A`, 682,295,936B, 0x5e5a000, 4 hooks）、JustanNPC 4.7.0（`5AD34BCF…D723`, 109,387,776B, 0x69d3000, Label, NeedsEarlyInject=true）；`TryRvaToRaw`（va ≤ rva < va+max(vsize,rsize)，delta<rsize）；`Check(exePath)`：只读 SHA-256（流式）→ 按 SHA 找桶（未知→KnownBucket=false）→ 文件大小/PE machine 0x8664/magic 0x020b/SizeOfImage 校验 → 每 hook RVA→raw 读 stolen 字节比较期望十六进制 → `Matches=HeaderMatches&&EntryBytesMatch`；异常→Error/fail-closed。
- 新增 `src/GTBox.Core/CommandLine/GodotNativeCommand.cs`：`--list`；`--check --game <目录|exe>`（目录→EngineDetector 候选 exe）；逐项输出 + `结果：…（只读/未注入/未启动/未修改）`；退出码 0 匹配 / 3 未知桶 / 2 已知桶不匹配或非 PE/IO / 1 无参数。
- `Cli.cs` 新增 `godotnative` 路由与子命令清单；`SelfTest.cs` 注册新测试；新增 `src/GTBox.App/SelfTest.GodotNative.cs` 2 断言：`[PASS] Godot 原生桥桶表：4 精确桶 id/64hex SHA/大小/钩子数(4,1,4,1)/搬迁长度=入口字节长度/仅 Justan early` 与 `[PASS] Godot 原生桥 RVA→raw 映射与未知/非 PE fail-closed — map=True badErr=不是 PE：缺少 MZ`。
- 版本六文件 1.88.93；Debug **1792/1792**（`selftest-debug\logs\selftest-20261230-153133.log`）；H **1791/1791**（`verify\h-selftest\logs\selftest-20261230-153945.log`）。

## 2. 真机只读审计（H 1.88.93 CLI；`r287-t5b-godotnative-check`；未启动游戏/未加载 DLL/未改样本）
- `godot-cli godotnative --list` → **exit0**；输出四桶 id/sample/file/image/early/sha/逐 hook 行。
- 四桶 `--check`（`list.out.txt`/`check-1..4.out.txt`）：
  1. `E:\Other\Game\F95Zon\完结\ponedec-pinkie\pone.exe` → **exit0** `bucket=godot_4_6_0_x64 known_bucket=True header_matches=True entry_bytes_match=True`；4 hook matches=True；`结果：已知精确桶 godot_4_6_0_x64 校验通过（suspended-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`。
  2. `E:\Other\Game\F95Zon\未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4\Mobhent.exe` → **exit0** `godot_4_7_2_mobhent_x64`；`Label::set_text: rva=0x18911d0 raw=0x18905d0 stolen=14 bytes=415741565756534883ec404889cb matches=True`。
  3. `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe` → **exit0** `godot_4_4_1_goingflat_x64`；4 hook matches=True（含 Label rva=0x1621f90 raw=0x1621390 stolen=17）。
  4. `E:\Other\Game\F95Zon\未玩\JustanNPC0.2\JustanNPC_0.2.exe` → **exit0** `godot_4_7_0_justan_x64`；Label rva=0x188d1c0 raw=0x188c5c0 stolen=14；`结果：…（early-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`。
- 未知桶：`E:\Other\Game\合集\NTRMAN合集\A Small Village_v0.7\A Small Village.exe`（Unity 非 Godot 桶）→ **exit3**：`bucket=unknown known_bucket=False header_matches=False entry_bytes_match=False` / `结果：未知版本桶（SHA-256 不在已知桶中）→ fail-closed，后续不会注入/加载 DLL（未修改任何文件）`。
- 非 PE：`r287\notpe.txt` → **exit2**：`错误：不是 PE：缺少 MZ` / `结果：无法校验（fail-closed；未注入、未启动游戏、未修改任何文件）`。
- 无参数 → **exit1** 用法。

## 3. 边界
- **只读校验，不是注入**：本轮未接 `injector`/`DLL`、未实现 C# 会话控制面（start/health/stop/receipt）、未做 C# `project→map`/两阶段编排；实验 Python 仍是当前注入原型（四桶 verify/25 tests 见 Round142）。
- `godotnative` 现无任何注入/替换/启动能力；不替换默认 `godotscript`；不改产品默认行为。
- 未做安全评审清单正式产出（T5-B 的另一半）：异常/强杀/停止世界卸载/注入器被强杀恢复等仍以实验 M8/M13 证据为准；产品接线前需补齐评审与资源嵌入/构建方式。
- 样本只读：未启动游戏、未改 exe/pck/DLL/存档；无残留进程。

## 4. 门禁与状态
- Debug **1792/1792**（`selftest-debug\logs\selftest-20261230-153133.log`，两条 Godot 原生桥断言）；H **1791/1791**（`verify\h-selftest\logs\selftest-20261230-153945.log`）。
- H CLI bridge：PID 36404、`echo:h-r143`、exit 0、305ms；三游戏清单 same（sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B）。
- H 安装 `1.88.93+44c30c2e31e9f6e9f4016b20e2dbd6553c196dfe`；E dist **1.88.89–1.88.93**（保留最近 5 版，移除 1.88.88）；G/E 同步后 clean；未 push（远端 main `57380a42…`；提交后领先 **17** 提交；下一节点 **Round145**）；无残留/无 in_progress。
- 文档：本证据、`release-notes-1.88.93.md`、`计划-T5-Godot原生桥-2026-12-30.md` §7；README/交接/目标 §5.64/路线图/P0/主计划 §58。

## 5. 下一步（Round144）
- T5-B 余项：安全评审清单（注入器/DLL 嵌入与构建、异常/强杀/停止世界、资源不打包第三方声明）与/或 T5-C 起步（C# 会话控制面：调用自研 injector/DLL 的 start/health/stop/receipt；`godotnative --run` 等显式 opt-in、默认关闭、未知 fail-closed；隔离副本/无残留）。
- **Round145 推送节点**：G/E clean、ff 同步、ls-remote；仅从 E push origin main（含 Round135 之后全部提交与 1.88.89–1.88.93/T5 文档）；不 Release/tag/签名；记录新远端 SHA/范围并同步 E。
