# GTBox 1.88.93 发布说明（Round143，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T5-B 起步）**：Godot 原生桥 **C# 只读版本桶校验**进入产品 CLI——新增 `godotnative --list` 与 `godotnative --check --game <游戏目录或exe>`：解析 PE、流式 SHA-256、文件/映像大小与各 hook 入口字节，与 `tools/compat-godot-native/verify_bucket.py` 的四精确桶（pone 4.6.0 / Mobhent 4.7.2 / GoingFlat 4.4.1 / JustanNPC 4.7.0）对齐；未知哈希 exit3（fail-closed）、已知桶但不匹配/非 PE/读取失败 exit2、匹配 exit0。**只读**：不注入、不加载 DLL、不启动游戏、不改 exe/pck/存档；默认行为不变。
产品提交：`44c30c2e31e9f6e9f4016b20e2dbd6553c196dfe`（1.88.93）；H 安装 `1.88.93+44c30c2e31e9f6e9f4016b20e2dbd6553c196dfe`。
上次 GitHub 推送：Round135（`57380a42`）；下次推送节点：工作轮 Round145（剩 Round144 准备）。

## 变更（1.88.93）
- 新增 `src/GTBox.Core/Engines/GodotNativeBuckets.cs`：
  - `GodotNativeHook`（Name/Rva/StolenLength/ExpectedHex）、`GodotNativeBucket`（Id/Sample/Sha256/FileSize/ImageSize/Hooks/NeedsEarlyInject）、`GodotNativeCheckResult`。
  - `All`：四精确桶常量（与 `verify_bucket.py` 一致；Justan `NeedsEarlyInject=true`，其余 suspended）。
  - `TryRvaToRaw(sections, rva, out raw)`：按 verify_bucket 规则（va ≤ rva < va+max(vsize,rsize)，delta < rsize）。
  - `Check(exePath)`：只读流式 SHA-256 → 找已知桶（SHA 不匹配即 `KnownBucket=false`）→ 校验文件大小/PE machine 0x8664/magic 0x020b/映像大小 → 对每 hook 映射 RVA→raw 读 stolen 字节并与期望十六进制比较；`Matches = HeaderMatches && EntryBytesMatch`；任何异常写入 `Error` 并 fail-closed。
- 新增 `src/GTBox.Core/CommandLine/GodotNativeCommand.cs`：`--list`（列桶/哈希/钩子）；`--check --game <目录|exe>`（目录时用 EngineDetector 找候选 exe；输出 `file/bytes/sha256/machine/magic/size_of_image/bucket/known_bucket/header_matches/entry_bytes_match` 与逐 hook 行）；退出码：0 匹配、3 未知桶、2 已知桶不匹配/非 PE/IO、1 无参数；文案明确“只读：未注入/未启动/未修改”。
- `src/GTBox.Core/CommandLine/Cli.cs`：新增 `godotnative` 路由 + 子命令清单；`SelfTest.cs` 注册 `TestGodotNativeBuckets()`。
- 新增 `src/GTBox.App/SelfTest.GodotNative.cs`：2 断言——桶表完整性（4 桶 id/SHA 64hex/文件与映像大小/钩子数 4,1,4,1/搬迁长度=入口字节长度/仅 Justan early）与 RVA→raw 映射 + 非 PE fail-closed（Debug **1792/1792**、H **1791/1791**）。
- 版本六文件 1.88.93。

## 真机只读审计（`r287-t5b-godotnative-check`；H 1.88.93 CLI）
- `gtbox-cli godotnative --list` → exit0；列出 4 桶（pone 4.6.0 4 钩子、Mobhent 4.7.2 1、GoingFlat 4.4.1 4、JustanNPC 4.7.0 1/early=yes）。
- `godotnative --check --game <exe>`（只读）：
  - `E:\Other\Game\F95Zon\完结\ponedec-pinkie\pone.exe` → **exit0** `bucket=godot_4_6_0_x64 … 校验通过（suspended-inject 计划；本轮仅只读校验，未注入/未启动/未修改）`；4 hook matches=True；
  - `E:\Other\Game\F95Zon\未玩\Mobhent-0.2.4-pc\Mobhent-0.2.4\Mobhent.exe` → **exit0** `godot_4_7_2_mobhent_x64`；Label 入口 `raw=0x18905d0` bytes=`415741565756534883ec404889cb` matches=True；
  - `E:\Other\Game\F95Zon\完结\Going Flat\GoingFlat.exe` → **exit0** `godot_4_4_1_goingflat_x64`；4 hook matches=True；
  - `E:\Other\Game\F95Zon\未玩\JustanNPC0.2\JustanNPC_0.2.exe` → **exit0** `godot_4_7_0_justan_x64`；`（early-inject 计划；…）`；Label raw=0x188c5c0 matches=True。
- 未知桶：`A Small Village.exe`（Unity、非已知 Godot 桶）→ **exit3** `bucket=unknown known_bucket=False…结果：未知版本桶（SHA-256 不在已知桶中）→ fail-closed，后续不会注入/加载 DLL（未修改任何文件）`；非 PE 文本文件 → **exit2** `不是 PE：缺少 MZ`；无参数 → exit1 用法。
- 全程未启动任何游戏、未加载 DLL、未改样本/产品文件（仅读取 exe 头部与 SHA）；无残留进程。

## 边界与下一步
- 本轮仅 **C# 只读桶校验**：尚未把实验 `injector`/`DLL` 接入产品、未实现 C# 会话控制面（start/health/stop/receipt）与 `project→map`/两阶段编排；实验 Python 仍为当前可运行的注入原型（四桶 verify 通过/25 tests OK）。
- `godotnative` 目前不是注入入口，也不替换默认 `godotscript`；不宣称任何 Godot 原生注入/字体/作弊验收。
- 下一步 Round144：T5-C 起步（C# 会话控制面/或先安全评审清单与注入器/DLL 资源嵌入设计）或完成 T5-B 安全评审；Round145 推送节点（G/E clean/ff 同步/ls-remote/仅 E push）。
- 证据：`docs/evidence/round287-t5b-godotnative-check-2026-12-30.md`。
