# Godot / Unity 的"注入翻译"可行性（实测报告）

> 时间：2026-12-13　结论：**Godot 有一条可行路线（已实测验证入口），Unity 目前没有低成本方案**
> 用户提问："Godot 和 Unity 的注入翻译呢？可以参考我之前说的软件"（游戏一键汉化工具 / MTool）

---

## 1. 先看竞品怎么做的（已有调研，见竞品分析文档）

`游戏一键汉化工具` 的目录里有：

| 文件 | 作用 |
|---|---|
| `cheater\CheatInject32.exe` / `CheatInject64.exe` | **把 DLL 注入目标进程**（DLL 注入 / 远程线程） |
| `cheater\CheatAgent64.dll`（15 MB，加壳） | 注入后在游戏内运行，改游戏状态/文本 |
| `cheater\CheatMemory32.exe` / `CheatMemory64.exe` | **直接读写目标进程内存**（JSON 描述内存操作） |

MTool 同理：它把 `loader.bin.*` 换掉，在引擎加载阶段接管。

**共同点**：都是"原生进程注入 + 内存/代码改写"，**不是**浏览器式的 DOM 注入。
GTBox 现在的注入（MV/MZ/Twine/Electron）全靠 WebView2/CDP，属于完全不同的一条技术路线，
所以 Godot/Unity 不能沿用。

---

## 2. Godot：实测结论

### 2.1 样本形态

| 游戏 | 形态 |
|---|---|
| Going Flat | 单 exe 650 MB（内嵌 pck） |
| Project Hadal V0.2.5 | 单 exe 239 MB（内嵌 pck） |
| ponedec-pinkie | exe 99.6 MB + **独立** `pone.pck` 25.5 MB |

### 2.2 实测 ①：exe 旁放同名 `.pck` 会不会被加载？——**不会**

在 `Project Hadal V0.2.5.exe` 旁放一个 256 字节的非法 `Project Hadal V0.2.5.pck`，带 `--verbose` 启动：

- 游戏正常启动并跑完 15 秒（从**内嵌 pck** 加载资源）
- 2826 行 verbose 日志里**没有任何**关于这个旁挂 pck 的记录（只有 `Backpack.res` 这类资源名）

→ **内嵌 pck 的 exe 会忽略旁挂同名 pck。**

### 2.3 实测 ②：`--main-pack` 指到外部 pck 会不会被采纳？——**会**

用同样的非法文件当 `--main-pack` 启动，Godot 立刻报：

```
ERROR: Cannot open resource pack 'E:\LinShi\AI\_bad_overlay.pck'.
       at: _setup (core/config/project_settings.cpp:643)
Error: Couldn't load project data at path ".". Is the .pck file missing?
If you've renamed the executable, the associated .pck file should also be renamed
to match the executable's name (without the extension).
```

→ 说明 **`--main-pack` 确实替换了主数据包**，只是我们给的文件非法。

### 2.4 因此 Godot 的可行注入路线：**外部覆盖 pck（`--main-pack`）**

做法：

1. 用 GTBox 把原 pck（内嵌的也行）**完整读出**
2. 把译文写进文本条目（`.json/.csv/.txt/.translation`），生成 `gtbox_overlay.pck`
3. 启动游戏时加参数 `--main-pack <overlay.pck>`

特点：

| 项 | 说明 |
|---|---|
| 改原文件吗 | **不改**（只新增一个 pck，和 Ren'Py 覆盖层同一思路） |
| 代价 | **完整复制**一份游戏数据（Hadal 239 MB、Going Flat 650 MB） |
| 可行性 | ✅ 入口已实测（错误信息证明参数被采纳） |
| 待做 | ①GodotPck 写出（要支持把所有条目从源 pck 拷进新 pck）②启动参数注入 ③验证画面出现中文 |

> 顺带一条知识：**非内嵌 pck 的 Godot 游戏**（如 pone）会自动找"与 exe 同名"的 pck，
> 所以那种游戏只要改 pck 就行（GTBox 已支持）。

### 2.5 另一条更"原生"的路：内存改写

Godot 4 的 `String` 内部是 **UTF-32**，游戏运行时字符串在堆里。理论上可以：
读进程内存 → 找原文（UTF-32）→ 写入译文（长度受限，或改指针指向新分配的内存）。

- 好处：不改文件、不占额外磁盘、和 MTool 一致
- 坏处：要写 `ReadProcessMemory/WriteProcessMemory` + 内存扫描 + 版本适配，**脆弱**；
  Godot 的 String 是写时复制（COW），改内存可能触发复制导致失效

**建议**：先做 2.4（确定能成、可验证），内存改写留作以后增强。

---

## 3. Unity：暂时没有低成本方案

### 3.1 样本是 IL2CPP，不是 Mono

```
GALs Naughty Room.exe     0.64 MB
GameAssembly.dll         48.68 MB   ← IL2CPP
UnityPlayer.dll          32.52 MB
（没有 *_Data\Managed\Assembly-CSharp.dll，没有 MonoBleedingEdge）
```

### 3.2 三条可能的注入路线与代价

| 路线 | 做法 | 代价 / 风险 |
|---|---|---|
| **BepInEx 6 (IL2CPP)** | 放 `winhttp.dll` 代理 + BepInEx 目录，运行时用 Il2CppInterop 动态生成 interop，插件里 hook `UnityEngine.UI.Text.text` / TMP | 要随 GTBox 分发 BepInEx（十几 MB），**每个游戏首次启动都要生成 interop（慢、可能失败）**；不同 Unity 版本兼容性差异大 |
| **内存改写** | 同 Godot 2.5，扫描 IL2CPP 堆里的 UTF-16 字符串并改写 | 通用但脆弱，找字符串/写入成本高 |
| **资源改写（回写）** | 解析 `*_Data` 里的 SerializedFile/AssetBundle，把 TextAsset/字体文本换掉 | 不叫注入，但**确定性最高**；GTBox 目前 Unity 是只读，就是因为没做这层解析 |

### 3.3 结论

Unity **不适合**现在做注入。若要推进，性价比排序是：
**① 先把 Unity 资源文本提取+回写打通（确定性）** → ② 再考虑 BepInEx 注入。

---

## 4. 建议的落地顺序

1. **（推荐）Godot 外部覆盖 pck**：`--main-pack` 已实测可用，GTBox 已有 pck 读写能力，
   只差"生成完整 overlay pck + 带参数启动 + 画面验证"。
2. 之后看你要不要：Unity 资源解析（大工程，确定性）、或 Godot 内存改写（通用但脆弱）。

---

## 5. 复现实验命令

```powershell
# 实验 1：旁挂同名 pck 是否被加载（结论：不加载）
#   在内嵌 pck 的 exe 旁放 <exe名>.pck（随便什么内容），--verbose 启动，日志里没有它

# 实验 2：--main-pack 是否被采纳（结论：采纳）
& "...\Project Hadal V0.2.5.exe" --main-pack "<任意 pck>" --verbose
#   → ERROR: Cannot open resource pack '...'  ← 证明参数生效
```
