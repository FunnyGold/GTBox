# BISHOP / BLUE GALE `FilePackVer3.0` 逆向记录

> 样本：`E:\Other\Game\RPG\[RPG.汉化] 鬼父\鬼父2`
> 目标：`GameData\data0..4.pack`（761 MB，5,976 个条目）
> 分析对象：`oni2.exe`（1,442,304 字节，PE32 x86，SHA-256 `36e66bfd…6d97d`）
> 工具：Ghidra 12.1.4（默认自动分析，只读，未执行游戏）
> 状态：**结构 100% 摸清 + 尾部签名密码已破并验证；索引加密尚未攻破**

---

## 1. 文件格式（已实测）

每个 `dataN.pack` 的尾部（最后 32 字节）是明文：

```
+0x00  u32   magic
+0x04  char[16] 版本串，定长、以两个 NUL 结尾，如 "FilePackVer3.0\0\0"
+0x14  u32   条目数
+0x18  u64   索引偏移
```

实测值：

| 文件 | 大小 | 条目数 | 索引偏移 |
|---|---:|---:|---:|
| data0.pack | 35.4 MB | 1,258 | 37,003,622 |
| data1.pack | 7.2 MB | 50 | 7,573,296 |
| data2.pack | 419.1 MB | 742 | 439,377,434 |
| data3.pack | 297.5 MB | 3,926 | 311,730,233 |
| data4.pack | 1.5 MB | — | **`KeyFile ver1.0` 密钥文件** |

注意 `data4.pack`：**头部**是 `"KeyFile ver1.0"`，但**尾部**却带一个 `FilePackVer1.0` 块 —— 只读尾部会把密钥文件误判成普通包（GTBox v1.84.2 已按"头部优先"修正）。

---

## 2. 关键函数（oni2.exe）

| 地址 | 作用 |
|---|---|
| `FUN_004c60c8` | 归档打开分发器：从 `size-28` 读 16 字节版本串 + u32 + u64，按 `filepackver1.0/2.0/3.0` 分派 |
| `FUN_004c5a20` | v1 handler |
| `FUN_004c5b8c` | v2 handler |
| **`FUN_004c5e14`** | **v3 handler（本样本用的就是这个）** |
| `FUN_0048110c` | 加/解密入口，`flag!=0` → `FUN_0048108c` |
| **`FUN_0048108c`** | **链式 64 位 XOR 密码（已完整还原并验证）** |
| `FUN_00481ac4` | 256 字节表的非标哈希（返回 u32；handler 里存到 `obj+0x50`） |
| `FUN_004c4128(&DAT_004c3f58, 1, 0x100)` | 用 256 字节表构造一个对象（`obj+4`） |
| `FUN_004c44b8(obj+4, indexBuf)` | 索引解析/解密（**未攻破**） |
| `FUN_00480f78(entry, 1, obj+0x50, &out)` | 用表哈希作 key 解码每个条目名（**未攻破**） |

### 2.1 v3 handler 的真实流程（`FUN_004c5e14`）

```
seek(size - 0x440)                      // 1088 字节尾部
read(tail, 0x440)
copy(tail[0x20 : 0x120], obj+0x54)      // 256 字节密钥表
h = FUN_00481ac4(obj+0x54, 0x100)       // 表哈希
obj+0x50 = h & 0x0FFFFFFF
FUN_0048110c(tail, 0x20, 1)             // 解码 32 字节签名
if (签名 == "8hr48uky,8ugi8ewra4g8d5vbf5hb5s6")
{
    seek(索引偏移); read(indexBuf, indexLen)
    obj+4 = FUN_004c4128(&DAT_004c3f58, 1, 0x100)
    FUN_004c44b8(obj+4, indexBuf)                    // 解析索引
    for (i = 0; i < 条目数; i++) {
        FUN_00480f78(entry_i, 1, obj+0x50, &name_i)   // 解码条目名（哈希）
        read(28 字节条目元数据 → obj+0xc + i*0x1c)
    }
}
```

所以尾部 1088 字节的布局是：

| 偏移 | 长度 | 内容 |
|---|---|---|
| +0x000 | 0x20 | 加密的签名（解出应为 `"8hr48uky,8ugi8ewra4g8d5vbf5hb5s6"`） |
| +0x020 | 0x100 | **256 字节密钥表**（后续用来解条目名） |
| +0x120 | 余下 | 索引长度等元数据（`local_42c`） |

---

## 3. 已攻破：链式 XOR 密码（`FUN_0048108c`）

反编译得到的核心循环（已省略 Ghidra 的 frame 噪声）：

```c
key  = 0xA73C5F9DA73C5F9D;                       // 初始 key
seed = (uVar2 duplicated) ^ 0xFEC9753EFEC9753E;  // uVar2 = 本次长度 + 额外值
prev = seed;
for (i = 0; i < len >> 3; i++) {
    key  = incr(key) ^ prev;                     // incr: 高低 32 位各加 0xCE24F523（即 -0x31DB0ADD）
    plain = cipher[i] ^ key;                     // 8 字节块
    prev = plain;                                // 下一块的 key 依赖这一块的**明文**
}
```

即 `incr(k) = (((hi(k) + delta) & 0xFFFFFFFF) << 32) | ((lo(k) + delta) & 0xFFFFFFFF)`，`delta = 0xCE24F523`。

### 3.1 已验证（决定性证据）

用真实 `data0.pack` 的 `tail[0:0x20]`（密文 `e9 da e6 bc e9 c7 ff f1 …`）：
当 `uVar2 = 0x33C932F` 时，解出 **恰好等于**签名常量：

```
8hr48uky,8ugi8ewra4g8d5vbf5hb5s6
```

对 4 个包分别反推 `uVar2`（由签名的第一块明文倒推，因为 `seed` 高低位相同所以唯一）：

| 文件 | uVar2 |
|---|---|
| data0.pack | `0x33C932F` |
| data1.pack | `0x2F42A6C` |
| data2.pack | `0xD835E70` |
| data3.pack | `0x81BA63F` |

→ **密码算法本身已经 100% 正确**，四个包都能用各自的 `uVar2` 解出同一个签名。

---

## 4. 尚未攻破（三个未解点）

1. **`uVar2` 是怎么来的？** 它由"长度 + 额外值"组成（`FUN_0048108c` 里 `uVar2 = len + *(int*)(frame+8)`），
   而 handler 里恰好先算了 `FUN_00481ac4(密钥表, 0x100)` 并存进 `obj+0x50` —— 强烈怀疑额外值就是这个表哈希。
   但该哈希是**非标的 16 位分段累加**（Ghidra 输出里满是 `CONCAT22/CONCAT24/CONCAT26`），
   我按 CRC32/adler32/求和等多种常见形态比对 4 个包都不匹配，需要忠实移植那段代码才能确认。
2. **索引用的是另一套加密**（`FUN_004c44b8`）。实测拿上面的密码直接解索引区，熵从 5.95 升到 7.76，
   说明不是同一个 cipher（或 seed/分块方式不同）。
3. **条目名解码**（`FUN_00480f78`，以 `obj+0x50` 为 key）。文件名只存哈希、不存明文，
   所以即使解开，能拿到的也是**哈希名**，无法还原 `xxx.ks` 这种原始路径 ——
   但对提取正文来说，只要能定位到 `.ks` 脚本的数据块就够用（靠内容特征而非文件名）。

---

## 5. 复现脚本（本次用过的 Python 片段）

```python
import struct
INIT, DELTA, XORC = 0xA73C5F9DA73C5F9D, 0xCE24F523, 0xFEC9753E
M32, M64 = 0xFFFFFFFF, 0xFFFFFFFFFFFFFFFF

def incr(k):
    return ((((k >> 32) & M32) + DELTA & M32) << 32) | ((k & M32) + DELTA & M32)

def decode(buf, uvar2):
    seed = (((uvar2 & M32) << 32) | (uvar2 & M32)) ^ 0xFEC9753EFEC9753E
    out = bytearray(buf); key = INIT; prev = seed
    for i in range(len(buf) >> 3):
        off = i * 8
        key = incr(key) ^ prev
        plain = (struct.unpack_from("<Q", out, off)[0] ^ key) & M64
        struct.pack_into("<Q", out, off, plain)
        prev = plain
    return bytes(out)

data = open(r"...\GameData\data0.pack", "rb").read()
tail = data[-0x440:]
assert decode(tail[:32], 0x33C932F) == b"8hr48uky,8ugi8ewra4g8d5vbf5hb5s6"   # ✓ 已验证
```

---

## 6. 下一步（如果要继续）

按性价比排序：

1. **忠实移植 `FUN_00481ac4`**（约 20 行汇编）→ 验证 `uVar2 = len + hash(表)`。
   一旦成立，签名与尾部就完全可解，密钥表也就能按需取用。
2. **攻 `FUN_004c44b8`（索引解析）**：这是拿条目偏移/长度的唯一途径。
   观感上它是"用 256 字节表构造对象 → 解索引"，很可能是表驱动流密码或位流解压。
3. 跑通后，按条目偏移读数据块，用**内容特征**（`.ks` 脚本的 `*label`/`@`/全角日文）筛出脚本文本，
   走 GTBox 现有的 KiriKiri 文本提取路径。

**工作量估计**：第 1 步 1 次会话内可完成；第 2 步不确定（可能 2–4 次会话，也可能卡住）。
对比：加密 XP3 那次跑了 4 轮未破，本次同样属于"可能不划算"的深水区。

---

## 7. 结论

- **已交付**：完整格式与流程、密码算法（**用真实数据验证通过**）、四个包的 `uVar2`、所有关键函数地址。
- **未交付**：能真正解包的工具。缺的是"表哈希 → seed"这一步和索引加密。
- GTBox 侧目前只做**识别 + 精确说明**（v1.84.2），不做解密 —— 与本文档一致，不吹牛。

---

## 8. 补记（第 2 轮实验）：尾部完全打通

上一节的 `uVar2` 是靠"假设签名为明文"倒推出来的，属于**猜**。本轮把
`FUN_00481ac4` 的汇编读明白并忠实移植，seed 的来历已经**确定**，不再需要猜。

### 8.1 尾部的真实布局（修正）

| 偏移 | 长度 | 内容 |
|---|---|---|
| +0x000 | 0x20 | 加密的 32 字节签名 |
| **+0x020** | **4** | **u32 索引长度 L** |
| **+0x024** | **0x100** | **256 字节密钥表**（上一节误写为 +0x20） |
| +0x124 | 余下 | 其它元数据 |

**索引区起点 = `文件大小 - 0x440 - L`**，不是尾部 +0x18 那个 u64（那个值另有含义）。
实测：data0 的 L=36,366 → 起点 37,101,442。

### 8.2 `FUN_00481ac4` 是 MMX 16 位分段累加（已移植并验证）

```
MM3 = 0x03070307 复制成 4 个 16 位 lane（每 lane = 0x0307）
循环（每 8 字节）: MM2 += 0x0307（逐 lane 不回绕到相邻 lane）
                  MM1  = block ^ MM2
                  MM0 += MM1（逐 lane）
最后: MM0 ^= MM0 >> 32，取低 32 位
```

### 8.3 seed 公式（4/4 包验证通过）

调用点汇编（`0x4c5e98` 起）非常明确：

```
CALL FUN_00481ac4(&obj[0x54], 0x100)   ; 表哈希
AND  EAX, 0x0FFFFFFF                    ; h
PUSH h                                  ; ← 密码的栈参数
CALL FUN_0048110c(tail, 0x20, 1)        ; → uVar2 = 0x20 + h
```

验证结果：

| 文件 | `h = hash(表) & 0x0FFFFFFF` | 用 `uVar2 = 0x20 + h` 解签名 |
|---|---|---|
| data0.pack | `0x33C930F` | ✓ 等于 `8hr48uky,8ugi8ewra4g8d5vbf5hb5s6` |
| data1.pack | `0x2F42A4C` | ✓ |
| data2.pack | `0xD835E50` | ✓ |
| data3.pack | `0x81BA61F` | ✓ |

（`h` 与上一节倒推的 `uVar2 - 0x20` 完全一致 —— 反过来证明上一节的倒推没错。）

### 8.4 已固化成工具

`tools/filepack_probe.py`：读尾部、算表哈希、解签名并校验，输出
版本 / 条目数 / 索引长度与起点 / 表哈希 / 签名是否通过。
对 4 个 v3 包全部 ✓；`data4.pack`（`KeyFile ver1.0`）尾部布局不同，工具会跳过 v3 校验。

```
data0.pack  37,138,896 字节
  版本        : FilePackVer3.0
  条目数      : 1,258
  表哈希 h    : 0x33c930f
  索引        : 长度 36,366，起点 37,101,442
  签名        : ✓ 正确  b'8hr48uky,8ugi8ewra4g8d5vbf5hb5s6'
```

### 8.5 索引：新线索，但仍未解开

- 按 `FUN_004c44b8`：索引头 0x20 字节先被读出并比较 `hashver1.2` / `hashver1.3`，
  然后对**剩余部分**整体解一次。
- 我用"假设头 8 字节明文为 `hashver1`"反推 seed，**四个包得到同一个常数 `0x8BA821DE`** ——
  这说明索引头确实是加密的、且用固定 seed（与尾部那套按文件变化的 seed 不同）。
- 但链式解下去第 2 块就乱了，说明索引用法与尾部不完全一致（可能分块独立、或先解压再解）。
  这是下一轮要攻的点。

### 8.6 修正一句话

上一节写"密码已破但索引未解"仍然成立，但现在**尾部是 100% 打通的**：
签名可验证、密钥表可取、索引位置可精确定位。剩下只差索引那一步。