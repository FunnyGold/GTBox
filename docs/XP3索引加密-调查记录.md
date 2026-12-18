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

### 2.2 已定位的函数（第二轮修正：两个都是"异常消息管理器"，不是解析器）

**教训：不要跟着字符串 xref 直接当解析器。**

- `TVPCannotFindXP3Mark` @ `0x730606` 的 xref 是 `0x677757`/`0x677768`，落在 `FUN_00676988`
  （`0x676988`–`0x678b5f`，8,664 B）——它是 **TVP 异常消息的批量注册函数**：
  每块都是 `lea ecx,[ebx+偏移]` 取消息串 → `mov [DAT_007e76xx], ecx` → `call 注册`。
  读前 7,000 字符伪代码可见它在注册 `TVPScriptExceptionRaised`、`TVPCannotLoadPlugin`… 一整串。
- 通过指令解码拿到该消息的全局槽位：`0x677757` 处是
  `lea ecx,[ebx+0x2de2]`(=0x730606) → `mov [0x7e7698], ecx`，即 **`DAT_007e7698` 存这条消息**。
- `xrefs 0x7e7698` → `0x677741`（本函数内）、`0x679d33`/`0x679d3c`。
  后者落在 `FUN_00678b60`（`0x678b60`–`0x67ab0b`，8,108 B，577 个基本块）——
  但它同样是**消息清理函数**（伪代码是一长串 `if (DAT_007e76xx) FUN_0050b824(...)` 逐个释放）。
- 结论：`TXP3Archive` 的解析代码**还没定位到**。消息是"注册-释放"两处引用的，
  真正的抛错点用的是这些 DAT_ 全局，**需要找 `throw` 路径而不是字符串 xref**。


### 2.3 已排除

- exe 里**没有** XP3 魔数的连续字节数组（`.rdata` 中 0 处 `58 50 33 0D 0A 20 1A 8B 67 01`）→ 比较用立即数完成。
- exe 里 **没有** `eliF` 串 → 该分支可能不支持 KiriKiri 标准的"加密索引"标记，加密应是自定义的。
- `oni_after.cf`（1,054 B）解码后只有 `datapath`/`debugwin`/热键/`contfreq` 等常规项，**没有 xp3 过滤器/密钥配置**。
- `plugin/` 只有 `krflash.dll`、`krmovie.dll`、`wuvorbis.dll`（常规插件，无 xp3 filter）。
- `additional.xp3` 里是 CG 图（`back_1`、`back_2`、`ai`、`cg` 等条目名），不是配置文件。
- 本机 **没有安装 rizin**（`execute_rizin_command` 报 `ERR_REA_WINDOWS_NATIVE`），只能用 Ghidra。

### 2.4 第 4 轮追加：可疑常量 0x30F900（拿到"长什么样"，但定位不到使用点）

在 exe 里搜魔数的"立即数形态"，命中：

| 模式 | 位置 |
|---|---|
| `58 50 33 0D`（"XP3\r"） | `0x30F900` |
| `8B 67 01` | `0x30F909` |

该区域实际字节（**注意 +8 处插入了一个 `FF`**）：

```
30F900: 58 50 33 0D 0A 20 0A 1A FF 8B 67 01 FF 01 00 00   XP3.. ....g.....
30F910: 54 1B 40 00 04 00 00 00 08 00 00 00 ...
```

而 `data.xp3` 文件头是**完整且无 FF** 的 `58 50 33 0D 0A 20 0A 1A 8B 67 01`。所以：

- 这段**不是**"整块 11 字节魔数"，引擎要么分段比较，要么这是另一张常量表的一部分；
- 前后有 `A0 06 71 00`、`54 1B 40 00` 这类**地址常量**（0x007106A0 / 0x00401B54），
  像是 Delphi 的常量池/描述表，不是纯字节数组；
- 搜 `00 F9 30 00`（该地址的绝对引用）→ **0 处**，说明通过"基址+偏移"访问，
  **纯静态字节搜索定位不到使用点**。

### 2.5 三条定位路线都没命中（这就是 C 的卡点）

| 路线 | 结果 |
|---|---|
| 跟错误串 `TVPCannotFindXP3Mark` 的 xref | 落到"异常消息注册/清理"两个函数（见 §2.2） |
| 搜魔数立即数 / 常量数组 | 找到 `0x30F900` 的疑似常量，但无绝对引用，定位不到使用点 |
| RTTI 类名 `tTVPXP3Archive` @ `0x603fb4` 的 xref | **0 处**（RTTI 走指针表，Ghidra 看不到直接引用） |

### 2.6 环境开销（重要）

- `oni_after.exe` 在 Ghidra 里首次导入分析**约 13 分钟**；默认 330 秒会超时。
- 已把 `ghidra.startup_timeout_ms` 调到 **900000**（REA 运行时设置，重启 REA 后失效，需重设或改 `REA_GHIDRA_STARTUP_TIMEOUT_MS`）。
- 因此每轮分析成本高，**要一次会话内把问题问完**。

---

## 3. 下一步（继续 C 时从这里接）

### 3.0 已试过、别再重复的两条路

- ❌ 跟 `TVPCannotFindXP3Mark` 的 xref → 只会落到消息注册/清理函数（见 §2.2）。
- ❌ 跟 `data.xp3` 字符串的 xref → 落到启动时拼路径的逻辑。

### 3.1 推荐的下一步（RTTI 虚表法）

`tTVPXP3Archive` 的 RTTI 串在 `0x603fb4`。Delphi/C++ 的 RTTI 结构里，
字符串前 4 字节是 `vftable` 偏移/typeinfo 指针。做法：

1. `read_bytes 0x603f90`（RTTI 串前 0x24 字节）找到指向 `??_R4`/vftable 的引用。
2. 用 `xrefs` 找该 vftable 地址的引用 —— **构造函数**会把 vftable 写进对象，通常就是
   `tTVPXP3Archive::tTVPXP3Archive` 或 `::Open`。
3. 拿到构造函数后再 `analyze_function` + 分页伪代码，重点找：
   - 读 `+11` 处的 int64（indexOffset）
   - 对索引缓冲区的逐字节变换（XOR / ROL / 自定义表）
4. 若 vftable 法不通，退而求其次：搜 `search_bytes` 找形如
   `C7 45 ?? 58 50 33 0D`（`mov dword [ebp-x], 0D335058h`）的魔数立即数写栈指令。

### 3.2 验证与实现

1. 找到变换后，用 Python 在**副本**上验证：对 `data.xp3` 的索引区做该变换，
   看能否解出 `File` 标签（这是唯一的成功判据）。
2. 验证通过再改 `Xp3Archive.Parse` 支持该分支；**回写必须先在副本上验证往返一致**。

## 4. 参考（KiriKiri 源码线索）


上游 KiriKiri2/TVP 的 `xp3.cpp` 里有 `tTVPXP3Archive::Open`、
`tTVPXP3Archive::ReadIndex`，加密索引分支用 `eliF` chunk + 可插拔 filter
（`TVPXP3Filter`）。本分支没有 `eliF` 串，说明作者改过，需按 exe 实际逻辑来。
