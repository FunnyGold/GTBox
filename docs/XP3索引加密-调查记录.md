# Kirikiri 加密 XP3 调查记录（2026-12-12）

> 对象：`E:\Other\Game\RPG\[RPG.汉化] 鬼父\鬼父after ～濡れ透け愛莉と雨やどり編～\after`
> 目的：解开 `data.xp3` 的文件表（index），让这两部能提取 + 回写（目标 C）
> 状态：**未解决**。已排除若干假设，定位到了承载 xp3 读写的函数，但解密逻辑尚未读懂。

---

## 1. 已确认的事实（可复现）

### 1.1 两个 xp3 的头部

| 文件 | 前 12 字节 | +11 处 int64（= indexOffset） |
|---|---|---|
| `additional.xp3`（116,980 B，可被 GTBox 解析） | `58 50 33 0D 0A 20 0A 1A 8B 67 01` | **159,207**（有效，接近文件尾） |
| `data.xp3`（608,513,538 B） | 同上 | **23**（无效） |
| `core.xp3`（155,644 B，after2） | 同上 | **23**（无效） |

- 魔数是 11 字节的 `XP3\r\n \n\x1a\x8bg\x01`（比标准 KiriKiri 多一个 `\n`，属该分支变体），GTBox 的 `Xp3Archive.Magic` 已按此变体写。
- 因此**不是"魔数不匹配"问题**，GTBox 的判据与引擎一致。

### 1.2 索引确实加密/混淆

- `data.xp3` / `core.xp3` 全文搜索：`File` 标签 **0 处**、`info` **0 处**、`eliF` **0 处**、UTF-16 文件名 0 处。
  （`additional.xp3` 各有 1 处 `File`/`info`，所以它能被解析。）
- 末尾 256 KB 里原样 / 逐字节取反 / XOR 0xFF,0xAA,0x55,0x80,0x7F 都没有 `File` 标签。
- 熵：前 64 KB = 7.82、末 64 KB = **7.99** bits/byte → 整包内容基本都压缩过（KiriKiri 逐条目压缩）。

### 1.3 里面确实有明文脚本，但极少

在 `data.xp3` 偏移约 `0x041A9922`（68.9 MB）处能直接读到未压缩的 TJS 脚本：

```
// このファイル名を [設定ファイルリスト.ini] に記載しても意味はない。
// このファイルの読み込みを実行する。
```

→ 说明"条目"里有一部分是明文，但**与压缩数据混在一起，无法可靠区分**。

### 1.4 已彻底排除的方案：原始字节扫描（目标 B）

三种判据都试过，没有可用中间态：

| 判据 | 产出 | 问题 |
|---|---|---|
| 按 NUL 切分 + 能解码 | 10,329 / 10,803 条 | 真实脚本是连续大块（无 NUL），被长度上限跳过；剩下全是压缩数据解出的乱码（含 U+E000–U+F8FF 私有区字符） |
| 合法字符区间滑动 + "像人话" | 160k / 200k 条（撞上限） | 压缩字节在宽松判据下"全都合法"，全量垃圾 |
| 假名占比 ≥30% 强判据 | 2 / 10 条 | 真实 TJS 夹在大段二进制中，整段解码后假名占比被拉低，**真文本也被滤掉** |

结论：**不要再尝试原始扫描**。

---

## 2. exe 侧调查（REA + Ghidra 12.1.4）

目标：`after\oni_after.exe`（3,656,192 B，x86，Borland C++）
SHA-256：`667838bf97a8e566246806db8d3d7e240c851a4199171f71291cf7bc657b5bef`

### 2.1 静态字符串/RTTI（有效线索）

搜 `XP3` 命中的关键串：

| 地址 | 值 |
|---|---|
| `0x5ff80c` | `tTVPXP3Archive *` |
| `0x5ff850` | `tTVPXP3Archive::tArchiveItem` |
| `0x5ff898` | `tTVPXP3Archive::tArchiveItem *` |
| `0x602614` | `tTVPXP3ArchiveStream *` |
| `0x603e40` | `tTVPXP3ArchiveStream` |
| `0x603fb4` | `tTVPXP3Archive` |
| `0x603f2c` | `std::vector<tTVPXP3ArchiveSegment,...>` |
| `0x710910` | `(info) Trying to read XP3 virtual file system information from : ` |
| `0x71b27d` | `data.xp3` |
| `0x730606` | `TVPCannotFindXP3Mark`（找不到魔数时抛的错误） |

→ KiriKiri 的 `TXP3Archive` 类没被剥离，**这是继续分析的正确入口**。

### 2.2 已定位的函数

- `TVPCannotFindXP3Mark` 的 xref：`0x677757`、`0x677768`
- 所在函数：**`FUN_00676988`**，`0x676988`–`0x678b5f`，8,664 字节
  - 1,838 条汇编指令、伪代码 36,307 字符、**CFG 只有 1 个基本块**（大量内联/未结构化，说明它是宏展开很重的大函数）
  - 引用 249 个字符串、1,494 个名字，调用 2 个被调函数
  - 判断：这就是 `tTVPXP3Archive` 的打开/装载流程（含魔数校验与索引读取）
- `0x6776d0` 起的一段是**异常对象构造**（`lea ecx,[ebx+0x2d00]` 之类加载消息串），不是魔数比较。

### 2.3 已排除

- exe 里**没有** XP3 魔数的连续字节数组（`.rdata` 中 0 处 `58 50 33 0D 0A 20 1A 8B 67 01`）→ 比较用立即数完成。
- exe 里 **没有** `eliF` 串 → 该分支可能不支持 KiriKiri 标准的"加密索引"标记，加密应是自定义的。
- `oni_after.cf`（1,054 B）解码后只有 `datapath`/`debugwin`/热键/`contfreq` 等常规项，**没有 xp3 过滤器/密钥配置**。
- `plugin/` 只有 `krflash.dll`、`krmovie.dll`、`wuvorbis.dll`（常规插件，无 xp3 filter）。
- `additional.xp3` 里是 CG 图（`back_1`、`back_2`、`ai`、`cg` 等条目名），不是配置文件。
- 本机 **没有安装 rizin**（`execute_rizin_command` 报 `ERR_REA_WINDOWS_NATIVE`），只能用 Ghidra。

### 2.4 环境开销（重要）

- `oni_after.exe` 在 Ghidra 里首次导入分析**约 13 分钟**；默认 330 秒会超时。
- 已把 `ghidra.startup_timeout_ms` 调到 **900000**（REA 运行时设置，重启 REA 后失效，需重设或改 `REA_GHIDRA_STARTUP_TIMEOUT_MS`）。
- 因此每轮分析成本高，**要一次会话内把问题问完**。

---

## 3. 下一步（继续 C 时从这里接）

1. `open_binary` 打开 `oni_after.exe`（等 ~13 分钟）。
2. 取 `FUN_00676988` 的伪代码，**分页读**：
   `analyze_function 0x676988` → 用返回的 `parent_evidence_id` 调
   `inspect_analysis_view` `{kind:"native", facet:"pseudocode", offset:N, limit:M}`。
   重点找：读 `+11` 处 int64、比较 11 字节魔数、以及**在读取索引前对缓冲区做的变换**（XOR/ROL/自定义表）。
3. 若伪代码不可读（CFG 未结构化），改用 `procedure_assembly` 分页看，围绕 `0x677757` 前后找魔数比较的立即数：
   预期形如 `mov dword [ebp-x], 0x0D335058`（"XP3\r"）、`0x1A0A200A`（" \n\x1a\x8b"）等。
4. 找到变换后，用 Python 在**副本**上验证：取 `data.xp3` 的索引区做该变换，看能否解出 `File` 标签。
5. 验证通过再改 `Xp3Archive.Parse` 支持该分支；**回写必须先在副本上验证往返一致**。

## 4. 参考（KiriKiri 源码线索）

上游 KiriKiri2/TVP 的 `xp3.cpp` 里有 `tTVPXP3Archive::Open`、
`tTVPXP3Archive::ReadIndex`，加密索引分支用 `eliF` chunk + 可插拔 filter
（`TVPXP3Filter`）。本分支没有 `eliF` 串，说明作者改过，需按 exe 实际逻辑来。
