# GTBox 1.89.21 发布说明（2027-01-02，本地发布；未 Release/签名）

性质：**G3.6-A 产品首切片——实验性 Win32 内存扫描 CLI（`gtbox-cli memscan`），默认禁用：必须设置 `GTBOX_MEMSCAN_EXPERIMENTAL=1`；扫描默认只读；写/恢复必须 `--confirm-own-offline`；写前记录原始字节日志、恢复前校验 PID+启动时间+映像路径；审计只记地址与摘要；仅单机离线自有进程，禁止联机/竞技/反作弊/DRM**。既有功能路径未改（仅在 CLI switch/help、selftest、版本号追加）。

## 变更（1.89.21）
- 新增 `src/GTBox.Core/Memory/Win32MemorySession.cs`：`MemoryScanGate`（`GTBOX_MEMSCAN_EXPERIMENTAL`）、`Win32MemorySession`（Open/ScanIntRange/ReadInt32/WriteInt32/ReadBytes/WriteBytes；扫描 `MEM_PRIVATE+MEM_IMAGE` 可读非 GUARD 区域 4 字节对齐 int32；候选≤1,000,000、字节预算 1..2048MB，超出置 truncated；会话记录 PID/启动时间 UTC ticks/映像路径；只读打开无 VM_WRITE）。
- 新增 `src/GTBox.Core/Memory/MemoryScanJournal.cs`：`MemoryScanJournal`（写前原始字节 base64、同址只保留首条、JSON 原子替换保存、`MatchesIdentity` 校验 PID+启动时间+映像路径、`FindForPid`）、`MemoryAudit`（`memory-audit.jsonl`：tsUtc/schema/family=`memory-scan`/pid/op/result/address/oldDigest/newDigest/note；摘要=SHA-256 前 16 hex，不记原始数值/内存内容；4MB 轮转）。
- 新增 `src/GTBox.Core/CommandLine/MemoryScanCommand.cs` + `Cli.cs` 接入 `memscan`（帮助 47→48 子命令）：
  - `gtbox-cli memscan --pid <pid> --scan-int <v> | --scan-min <min> --scan-max <max> [--max-hits N] [--max-mb N] [--json]`
  - `gtbox-cli memscan --pid <pid> --read-int <addr>`
  - `gtbox-cli memscan --pid <pid> --write-int <addr> <v> --confirm-own-offline`
  - `gtbox-cli memscan --pid <pid> --restore --confirm-own-offline`
  - 门禁：缺 `GTBOX_MEMSCAN_EXPERIMENTAL=1` → 拒绝（退出码 3，审计 refuse）；缺 `--confirm-own-offline` 的写/恢复 → 拒绝且不写（审计 refuse）；写前先保存 journal 再写并回读验证；`--restore` 逆序恢复原始字节、逐条回读验证、全部成功才删除 journal；`--json` 输出结构化结果（候选最多列 2000 个）。
- 新增 `src/GTBox.App/SelfTest.MemoryScan.cs` 4 项纯逻辑断言（门禁、地址解析、写日志往返/身份/同址首条、审计行字段与不含原始数值）；Debug 1920→**1924**、H 1919→**1923**。
- 版本 5 文件升 **1.89.21**（3 csproj + GTBox.iss + publish.ps1）。
- 未改既有功能路径（RGSS/Godot/Unity/MV-MZ/OCR/注入器等代码未动）；既有配置/数据/审计格式不变。

## 验证
- Debug 构建 exit0；Debug 隔离 selftest **1924/1924 PASS**（1.89.20 的 1920 + 4 项 G3.6-A 内存扫描产品断言：门禁严格 `"1"`、地址解析、写日志原始字节/身份/同址首条、审计行不含原始数值与摘要 16hex）。首跑 1922/1924：门禁实现 trim 与断言不符→改为不 trim 精确匹配；审计样例摘要 `0123456789abcdef` 恰含子串 `123456789` 引发误判→改用不含原值数字的摘要样例，修正后全过。
- 发布构建：clean `50068f06b0425a92388bac9f9461aca6da83fdff`；`publish.ps1` exit0（176,584ms）→ app **74,855,743B** / CLI **76,634,537B**，ProductVersion `1.89.21+50068f06b0425a92388bac9f9461aca6da83fdff`；`build_setup.ps1` exit0（53,206ms）→ Setup **101,038,724B** sha256 `a298938a2809cfda40e6593fee368d7ab5971a0b20971c958c1b9693ccfe636e`、zip **112,127,664B** sha256 `b5e5e72973a838fa4130bf7f97bfad5061bbf39a786fb700ce16fd861efa7eed`；静默安装 H exit0（33,578ms）→ **H `1.89.21+50068f06b0425a92388bac9f9461aca6da83fdff`**；E dist 保留 **1.89.17–1.89.21**（移除最旧 1.89.16）；`dist/gtbox-update.json` 仍 1.89.14。
- **H 隔离 selftest 1923/1923 PASS**（含 4 项 G3.6-A 断言）。
- **H `gtbox-cli memscan` 对自有合成 x86 子进程（`MemScanChild32.exe`，来自 audit r575；PID 59620，ints=0x004130F0）全链路 24/24 PASS（r578，exit0，9.7s，无残留）**：
  - `gtbox-cli --version` = `GTBox CLI 1.89.21`；门禁：未设置/`0`/`" 1 "` → rc=3 拒绝（提示需 `GTBOX_MEMSCAN_EXPERIMENTAL=1`）；门禁关闭时 `--write-int ... --confirm-own-offline` 仍 rc=3 且子进程值保持 123456789。
  - 扫描（门禁=1）：`--scan-int 123456789 --json` → count=1、候选 `0x4130F0=123456789`；`--scan-min 123456000 --scan-max 123457000` → 含已知地址；`--scan-min 1 --scan-max 2000000000 --max-hits 50` → count=50、truncatedByCandidates=true；`--read-int 0x4130F0` → 123456789。
  - 写：无 `--confirm-own-offline` → rc=3 拒绝、子进程仍 123456789、无 journal；带确认 → rc=0、`--read-int` 与子进程 `GETI 0` 均 **222222222**；journal 1 个（Pid=59620，原始字节 base64 → 123456789）。
  - 恢复：无确认 → rc=3 拒绝（值仍 222222222）；带确认 → rc=0、`--read-int` 与子进程均回 **123456789**、journal 删除；再次写 333333333 后强制结束子进程 → `--restore --confirm-own-offline` rc=4（目标进程不存在）、journal 保留、审计记录 `open failed`。
  - 审计 `memory-audit.jsonl` **16 行**全部 `family=memory-scan`（ops：refuse×4、scan×3、read、write、read、restore、read、write、open 等）；写/恢复 ok 行含 address 与 oldDigest/newDigest（16hex）；不含原始数值（123456789/222222222/777777777）与 `value`/`oldValue` 字段。
- 基线：1.89.20 的 H 默认 OFF（r571 8/8、ALL_MATCH、序列=r560）与正常 G1（r572 8/8、ALL_MATCH、69 行 g1-named-pipe）未在本轮重跑（1.89.21 未改既有功能路径）；H selftest 1923/1923 覆盖既有全部自测。

## 边界与状态
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍 1.89.14。真实 Release 上传需用户明确授权并重跑 DryRun。
- 本命令是**实验性单机内存扫描**：仅精确/范围化 int32、4 字节对齐、`MEM_PRIVATE+MEM_IMAGE`、候选/字节上限；无浮点/未知初值任意全候选/指针链/结构体/区间增量扫描/冻结（产品 CLI 未含）/时间加速/权限提升/反作弊对抗；不写游戏文件、不联网、不改 APPDATA/H；仅对自有离线单机进程使用。
- 真实跨进程验证：H `gtbox-cli memscan` 对自有合成子进程（audit r575 `MemScanChild32.exe` x86）验证门禁拒绝、扫描、写（需确认）、回读、恢复原始字节、身份/退出拒绝与审计；x64 目标机制已由实验 M2（r575/r576）验证 31/31。**不是游戏作弊 UI 验收**（无 GTBox GUI 入口/游戏状态读回）。
