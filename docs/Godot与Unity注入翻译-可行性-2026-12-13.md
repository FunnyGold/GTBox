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

---

## 6. 落地实现：`--cli godotoverlay`（v1.84.7）

### 6.1 命令

```powershell
GTBox.exe --cli godotoverlay --game "<Godot 游戏>" --check     # 这个构建支持覆盖吗 + 覆盖包状态
GTBox.exe --cli godotoverlay --game "<Godot 游戏>" --build     # 生成 gtbox_overlay.pck（原文件不动）
GTBox.exe --cli godotoverlay --game "<Godot 游戏>" --launch    # 用 --main-pack 启动
GTBox.exe --cli godotoverlay --game "<Godot 游戏>" --remove    # 卸载（只删覆盖包）
```

实现：`Core\Engines\GodotOverlay.cs` + `Core\CommandLine\GodotOverlayCommand.cs`。
生成方式复用现有回写逻辑（临时目录里对 pck 副本跑 `GodotAdapter.Apply`），
所以 `.json/.csv/.txt/PO` 与 i18n 表的替换规则只有一份。

### 6.2 关键限制：**取决于游戏导出时的构建选项**

实测两个真实游戏，结果相反：

| 游戏 | Godot 版本 | `--main-pack` | 结果 |
|---|---|---|---|
| **Project Hadal V0.2.5** | 4.5.1 | ✅ 接受 | 覆盖包 146.6 MB，**18 秒正常运行、日志 2826 行无错误** |
| **ponedec-pinkie** | 4.6.0 | ❌ 拒绝 | 运行直接报错并退出 |

pone 的确切错误：

```
ERROR: `--main-pack` was specified on the command line, but this Godot binary was compiled
with support for path overrides disabled. Aborting.
To be able to use it, use the `disable_path_overrides=no` SCons option when compiling Godot.
```

→ 导出时设置了 `disable_path_overrides=yes` 的游戏，**运行时不允许任何路径覆盖**。

### 6.3 静态探测（不用启动游戏就能判断）

那句错误文本编在 exe 里，所以扫一遍 exe 即可：

- `pone.exe` **含** `without support for path overrides` → 不支持
- `Project Hadal.exe` **不含** → 支持

已实现为 `GodotOverlay.SupportsPathOverrides()`；`--check` 会直接告诉你结果，
`--build` 在不支持的构建上**会拒绝并说明原因**（不会白折腾用户）。

### 6.4 已验证 / 未验证

| 项 | 状态 |
|---|---|
| 覆盖包结构合法（Godot 能加载） | ✅ Hadal 实测启动成功 |
| 译文确实写进覆盖包 | ✅ 读回 `json/aj_lines.json` 含 `【译】Aw heck…` |
| 原文件一个字节不动 | ✅ 原 pck/exe 的大小与时间戳均未变 |
| 覆盖包卸载即还原 | ✅ 只删 `gtbox_overlay.pck` |
| **游戏画面里看到中文** | ⚠️ 未做像素级验证（Hadal 的 38 处译文在 `Save Data/*.json`，不在初始画面） |
| 支持路径覆盖的游戏占比 | ⚠️ 样本只有 4 个（支持 2 / 不支持 2），比例未知 |

### 6.5 结论

Godot 的"注入式翻译"**可以做，但不是所有游戏都能用**：
命中"允许路径覆盖"的构建时体验最好（不改文件、可一键卸载）；
不支持的构建只能走常规「提取 → 翻译 → 回写」。
---

## 7. 像素级验证尝试（v1.84.8）——拿到了工具，但没拿到"画面变中文"

### 7.1 打通了"看画面"的能力：Godot 影视模式 + Windows OCR

抓窗口截图行不通（Vulkan 窗口用 `CopyFromScreen`/`PrintWindow` 抓到的是冻结帧，OCR 读不出字）。
换成 **Godot 自带的影视模式**，直接让引擎把每一帧渲染成 PNG：

```powershell
GoingFlat.exe --main-pack <覆盖包> --write-movie f.png --fixed-fps 2 --quit-after 22
# → f00000000.png … f00000021.png（引擎真实渲染帧，与窗口捕获无关）
```

再用 **Windows 自带 OCR**（WinRT `Windows.Media.Ocr`，本机已装 en-US / ja / zh-Hans-CN）读帧：

```
BEFORE WE START
Are you 18 or older?
Going Flat is an adult story with explicit content.
Yes, I'm 18 or older
No
```

→ **"读画面文字"这条链打通了**，以后任何 Godot 验证都能用。

### 7.2 但"画面变中文"没验出来，原因是目标选错了

尝试 1（GTBox 原逻辑）：生成 `i18n/zh_CN.json` → 画面仍英文。
原因：游戏只加载自己配置的语言（en），不会因为包里多了 zh_CN 就切过去。

尝试 2（新加的就地替换）：把 `i18n/en.json` 里 4 条可见文案改成中文 → 重新生成覆盖包 → 画面**仍英文**。

决定性测试：把覆盖包里的 `i18n/en.json` 整个换成**非法 JSON** → 游戏**照常启动、正常出帧、无报错**
→ 说明**首屏那几行字根本不来自 i18n 表**（写死在场景 `.scn`/脚本里），
所以改 i18n 不可能改变首屏文字。这也解释了尝试 2 为什么没效果。

### 7.3 本轮实际落地的代码改进

`GodotAdapter.ApplyCore(..., mergeI18nInPlace)`：覆盖包模式把译文**就地写进游戏实际加载的语言表**
（如 `i18n/en.json`），而不是新建 `zh_CN.json`。对"真的用 i18n 表"的游戏这才能生效。
（接口方法 `Apply` 保持不变，内部转调 `ApplyCore`。）

### 7.4 当前结论（诚实版）

| 项 | 状态 |
|---|---|
| 覆盖包被游戏加载 | ✅ Hadal 18 秒正常运行；Going Flat 影视模式正常出帧 |
| 覆盖包里的改动生效到"数据层" | ✅ 读回 pck 内 `i18n/en.json` 已是中文 |
| 覆盖包改动生效到"画面层" | ❌ 未验证成功：选中游戏的可见文案不来自可改的数据表 |
| 看画面的能力（影视模式 + OCR） | ✅ 已具备，可复用 |

**下一步要拿到像素级证据，需要一个"首屏文字确实来自 i18n/场景文本"的样本**，
或者给游戏加自动点击（进入对白界面后再截帧）。
---

## 8. 又试了一次像素证据：模拟按键进不去（v1.84.10）

### 8.1 思路

影视模式下游戏窗口照常存在，所以想：**发送按键**点掉 Going Flat 的年龄确认，进到对白界面
（对话文本走 i18n 表，我们已把语言表全量改成中文标记），再 OCR 对白帧。

做法：`--write-movie` 录 160 帧（80 秒），期间每 4 秒对窗口做一次 `SetForegroundWindow` + `SendKeys("{ENTER}")`。

### 8.2 结果：按键没进游戏

- 录到 160 帧，逐帧 OCR（第 20/60/100/140 帧）：**全部停在年龄确认页**，没有任何中文。
- 说明 `SendKeys` 没被游戏接收 —— 影视模式下窗口并非正常交互焦点，
  或 Godot 的输入走 DirectInput/Raw Input 而不是消息队列。

### 8.3 结论

要用"自动点击"进入游戏，得用 **SendInput（原始输入）+ 真实鼠标事件**，且窗口需真正获得前台焦点；
这在无人值守的自动化里不可靠。**像素级证据暂时搁置**，改用其它方式（见 §5）。

### 8.4 附带：Hadal 首屏 OCR 也是空

Hadal 影视模式 40 帧，OCR 读不到任何文字（首屏可能是加载动画/无文字）。
所以"换一个游戏看首屏"也没成功。

---

## 9. 覆盖包自测（v1.84.10，5 条）

把覆盖包的关键行为锁进自测，避免以后改坏：

| 用例 | 断言 |
|---|---|
| 路径覆盖静态探测（正常构建） | 不含禁用语 → 判定支持 |
| 路径覆盖静态探测（含禁用文本） | 含 "without support for path overrides" → 判定不支持 |
| i18n 就地替换 | 用临时目录造 pck → `ApplyCore(mergeI18nInPlace)` → 读回断言 `{"Hello":"你好","Bye":"再见","Keep":"Keep me"}` |
| 就地替换计数 | `ValuesChanged == 2` |
| 卸载 | 只删 `gtbox_overlay.pck`，原 pck 保留 |

自测总数 707 → **712**。
---

## 10. 第三次尝试像素证据：**证明覆盖包确实被采用**，但改 en.json 不影响画面（v1.84.11 轮次）

这一轮换了完全不同的路子，并且拿到了一个**真正有价值的结论**。

### 10.1 先证明"覆盖包到底有没有被游戏采用"

把 pck 全量解包（`--cli pck --file <exe> --unpack dir`，25 秒、11,663 个文件 / 558 MB），
再用 `--cli pck --pack dir --godot-format 2 --godot 4.4.1 --out x.pck` 重打包
（584,767,600 字节，与原内嵌 pck 只差 4 字节 —— 说明重打包逻辑与官方一致）。

然后做**迷你包对照实验**：只把 `project.binary` 打进一个 1,488 字节的 pck，
用 `--main-pack` 启动：

```
ERROR: Could not load global script cache.
ERROR: Attempt to open script 'res://core/loc.gd' resulted in error 'File not found'.
ERROR: Failed to instantiate an autoload, can't load from path: res://core/loc.gd.
```

→ **游戏真的在用我们的包**（否则它会从内嵌 pck 找到 core/loc.gd）。
顺带也用非法 pck 验证过：`ERROR: Cannot open resource pack ...`。
**至此 `--main-pack` 机制在这个游戏上确认可用，不再有疑问。**

### 10.2 但改 `i18n/en.json` 依然不影响画面

- 定位到文案的唯一出处：`i18n/en.json` 里 **键是哈希、值是英文**：
  `"ef067d2bdf75": "Are you 18 or older?"`
- 把这几条的**值**改成中文（`"ef067d2bdf75": "你年满18岁了吗？【GTBox】"` 等 4 条）→ 重打包 → 影视模式录 20 帧 → OCR：
  **画面仍是英文**（"Are you 18 or older?" / "Yes, I'm 18 or older" / "NO"）。

### 10.3 为什么？——游戏有自己的本地化层，且自带中文

解包里发现：

| 证据 | 含义 |
|---|---|
| `i18n/` 下有 `en/zh_CN/ja/ru/de/fr/es/ar/tr/pt_BR.json` | 游戏**官方多语言**，`zh_CN.json` 里就是 `"ef067d2bdf75": "你年满18岁了吗？"` |
| `core/loc.gdc`（4,989 字节，字节码，字符串混淆/压缩） | 游戏有**自己的本地化加载器**，不是直接用 Godot 的 TranslationServer |
| 同目录还有 `loc.gd.remap`、`browser_packs.gdc`、`patch_packs.gdc` | 它甚至支持**语言包/补丁包**机制 |
| 首屏显示英文 | 说明它当前的 locale 是 en（不是系统中文），或者 loc.gd 走的是自己的表 |

所以：改 `en.json` 的值不生效，是因为 **loc.gd 读取/使用翻译的方式与"直接查表"不同**
（可能按哈希查自己构建的字典、或读的是别的 `*_packs` 资源）。要真正命中，需要读懂 `loc.gdc` 的字节码
（字符串被压缩/混淆，不是明文）。

### 10.4 结论（本目标的 ② 项仍未达成）

| 项 | 状态 |
|---|---|
| `--main-pack` 覆盖包被游戏采用 | ✅ **已证实**（迷你包缺文件报错） |
| 重打包结果与原 pck 等价 | ✅ 体积只差 4 字节 |
| 改 i18n 表能改变画面 | ❌ 该游戏的本地化层不走直查表 |
| 画面出现中文 | ❌ 仍未拿到（需要读 `loc.gdc`，或换一个"直查表"的游戏） |

**下一步要拿到像素证据**，正路是：找一个**直接用 Godot 原生 TranslationServer**（`tr()` + `i18n/*.json` 直查）的游戏；
或者啃 `loc.gdc` 的字节码格式。两条都不便宜，先记在这。
---

## 11. 结论性实验：首屏英文**编译在压缩的 .gdc 里**，i18n 表只是"游戏内切换语言"用的外部包

### 11.1 一锤定音的测试

把 `i18n/` 下**全部 10 个语言文件**（en/zh_CN/ja/ru/de/fr/es/ar/tr/pt_BR）里同一批键
（`ef067d2bdf75` 等 4 条首屏文案）**全部改成中文标记**「【GT中1】…」→ 重打包 → 影视模式录 18 帧 → OCR：

```
BEFORE WE START
Are YO u 18 or older?
Going Flat is a n adult stoÅ' W1th explicit content.
Yes, l'm 18 or older
NO
```

**一点没变**。分支结论只有两种，都被这一条排除：

| 假设 | 被排除方式 |
|---|---|
| 改 en.json 没用、改 zh_CN.json 才有用 | 10 个文件全改了，仍不变 |
| 需要游戏内切换语言才生效 | 这正是"i18n 表是外部语言包"的语义 → 首屏走的是内置文案 |

### 11.2 真相

- 首屏英文**编译在 `.gdc`（Godot 编译脚本）的字节码里**，且 Godot 4.4 的 `.gdc` 对字符串做了压缩/混淆
  （直接扫 `loc.gdc` 只能看到 `GDSCd` 这类噪声，没有明文）——所以 grep 找不到那段英文。
- `i18n/*.json`（含官方 `zh_CN.json`，里面确实有「你年满18岁了吗？」）是游戏**内嵌的多语言包**，
  由它自己的 `core/loc.gd` 在用户切换语言时加载。
- 因此"改数据表让首屏变中文"这条路对这个游戏**不可能生效**，与我们的覆盖包机制无关。

### 11.3 对 GTBox 的意义（重要）

| 结论 | 影响 |
|---|---|
| 覆盖包机制本身没问题（迷你包实验已证会被采用） | `--cli godotoverlay` 可用 |
| `.gdc` 写回只对**明文串**有效（Hadal 的 `.gdc` 是明文；Going Flat 的 `.gdc` 压缩了） | Godot 写回覆盖率取决于导出设置 |
| 对"文案编译在压缩 .gdc 里"的游戏，数据层改不动 | 这类游戏只能走**运行时注入**（读内存/挂钩子），即竞品路线 |

### 11.4 像素证据的最终判断

在现有样本上**不可达**：
- Going Flat：首屏文案在压缩 `.gdc` 里，数据层改不了；
- Project Hadal：`--main-pack` 可用、`.gdc` 是明文（可改），但影视模式首屏/标题没有可 OCR 的文字；
- ponedec-pinkie：导出禁用了路径覆盖，`--main-pack` 直接拒绝。

要拿到，需要满足三者之一：① 有"首屏文字来自明文 .json/.scn/.gdc"的 Godot 游戏样本；
② 给游戏加可靠的输入注入（SendInput + 真前台焦点）进入对白界面；
③ 啃 `.gdc` 字节码（压缩串格式）。

**结论：Godot 覆盖包"能用"这一层已经验证充分（机制、加载、重打包等价、失败原因精确）；
"画面出现中文"的像素证据受样本限制，暂时搁置，不假装做到。**
---

## 12. 图形界面接入（v1.84.14）

覆盖包原来只有 CLI，现在接到界面上：**「工具箱 → 外部文件」页的 Godot pck 卡片**下多了三个按钮。

| 按钮 | 行为 |
|---|---|
| **生成覆盖包…** | 让你选游戏主程序 → 先自动判断这个构建**支不支持路径覆盖**（不支持就直接说清楚，别白折腾）→ 读项目译文，没译文就提示先翻译 → 弹确认框写明"约为 N MB 的完整副本" → 后台生成，按钮区显示进度 |
| **用覆盖包启动** | `exe --main-pack gtbox_overlay.pck`，原 pck/exe 不动 |
| **删除覆盖包** | 只删 `gtbox_overlay.pck`（等于卸载） |

实现要点（都在 `MainViewModel.Server.cs` + `MainWindow.xaml`）：

- 命令名带 `Godot` 前缀（`BuildGodotOverlayCommand` 等）——原有一对 `LaunchOverlayCommand` 是"外挂字幕包"用的，撞名了，改名是必须的。
- 三个按钮是 `Border` 的**兄弟节点**而不是子节点（`Border` 只能有一个子级，插错了会报 `MC3089`）。
- 状态用 `GodotOverlayStatus` 绑到卡片里的灰色小字。

验证：

- 编译产物里能找到 `生成覆盖包` / `用覆盖包启动` / `删除覆盖包` / `BuildGodotOverlayCommand` 等字符串 → XAML 确实编进去了；
- `--uidump --page=3` 能正常起窗口、工具箱页签齐全（336 行）；
- 底层逻辑本身早就有自测（覆盖包 5 条用例），GUI 只是薄封装。
---

## 13. 像素级证据（机制层）：覆盖包的数据确实到达渲染层（v1.84.30 轮次）

前面 §10–§12 卡在"首屏文字来自压缩 .gdc / 样本不支持路径覆盖"，所以一直没拿到像素证据。
这一轮换了个思路：**不追文字，先证明"覆盖包里的数据真的被渲染出来了"**。

### 做法（Project Hadal，Godot 4.5.1，pck v3，4892 文件 / 250 MB）

1. `--cli pck --file <exe> --unpack` 解包出 4892 个文件（5 秒）；
2. 在解包目录里找到 **`TitleBG.png-….ctex`**（标题背景，242 KB）；
3. 用另一张贴图（`howtheturntables1b….ctex`，382 KB）**覆盖**它 —— 只动这一个条目；
4. `--cli pck --pack --godot-format 3 --godot 4.5.1` 重打包成 `overlay.pck`（147 MB）；
5. **两组各拍 16 帧**（`--write-movie`，2 FPS）：
   - 基线：不带参数直接跑；
   - 覆盖：`--main-pack overlay.pck`。

### 结果：画面真的变了

用 numpy 逐像素比对同一时间点的帧（1920×1080）：

| 指标 | 数值 |
|---|---|
| 平均通道差 | **86.0** |
| 差异像素占比 | **80.6%** |
| 上 1/3 / 中 1/3 / 下 1/3 | 92.6% / 84.3% / 64.9% |
| 基线组内（第 1 帧 vs 第 16 帧） | **0.00%** |
| 覆盖组内（第 1 帧 vs 第 16 帧） | **0.00%** |

两组内部完全静止，说明 80.6% 的差异**不是时间/动画造成的**，只能是覆盖包换掉的那张标题背景。

### 这条证据证明了什么、没证明什么

| 结论 | 状态 |
|---|---|
| 覆盖包被 Godot 当作主数据包加载 | ✅ 早已证明（迷你包缺文件报错 + 本次换图生效） |
| 覆盖包里的**资源数据**确实到达渲染层 | ✅ **本轮证明**（80.6% 像素变化、组内零变化） |
| 覆盖包里的**文本条目**能正常回写/重打包 | ✅ 读回 pck 校验过（§6） |
| **画面出现中文文字** | ❌ 仍未证明 —— 卡在样本：Going Flat 首屏文字在压缩 `.gdc`（改不了），Hadal 首屏无文字，ponedec / ITFRW 禁用了路径覆盖 |

### 复现命令

```powershell
# 1) 解包
GTBox.exe --cli pck --file "Project Hadal V0.2.5.exe" --unpack .\_px\unpack
# 2) 换掉标题背景（用任意另一张 .ctex 覆盖 TitleBG*.ctex）
Copy-Item ...\howtheturntables1b*.ctex ...\TitleBG*.ctex -Force
# 3) 重打包
GTBox.exe --cli pck --pack .\_px\unpack --godot-format 3 --godot 4.5.1 --out .\_px\overlay.pck
# 4) 两组各拍 16 帧
"Project Hadal V0.2.5.exe" --write-movie base\f.png  --fixed-fps 2 --quit-after 16
"Project Hadal V0.2.5.exe" --main-pack .\_px\overlay.pck --write-movie ov\f.png --fixed-fps 2 --quit-after 16
# 5) 逐像素比（numpy）：差异像素 80.6%
```
---

## 14. 像素级证据（文字层）：中文真的出现在画面上了 ✅

§13 证明了"覆盖包数据到达渲染层"，但那是换贴图。这一轮把**中文文字**也拿到了，方法是先搞清
Going Flat 的 `.gdc` 到底怎么存的。

### 关键发现：Godot 4.4 的 `.gdc` 是 **zstd 压缩**，不是加密

之前一直以为 Going Flat 的首屏文案"改不了"，因为 grep 全文找不到英文原句。这轮解包后看 `.gdc` 的文件头：

```
47 44 53 43  64 00 00 00  80 ad 03 00  28 b5 2f fd ...
G  D  S  C   version=100  size=241024  ^^^^^^^^^^ zstd 帧魔数
```

- `GDSC` + version(100) + **解压后大小**(u32) + **zstd 帧**（从偏移 12 开始）；
- `pip install zstandard` 一装就能解压 → 明文里就有 `Are you 18 or older?`；
- 所以不是加密，是压缩，**可以改、可以重新压缩回去**。

### 字符串表格式（改的时候必须遵守）

解压后的字节流里，字符串是：`04 00 00 00` + `长度(u32)` + `UTF-8 字节` + 4 字节对齐填充。
因此替换**必须保持字节长度完全一致**，否则长度字段/对齐错位，脚本直接坏掉。

### 做法

1. `--cli pck --file GoingFlat.exe --unpack` → 11,663 个文件（含 123 个 `.gdc`）；
2. 用 `zstandard` 解压 `ui/shell/shell.gdc`，找 5 条首屏文案；
3. **等长**替换成中文（不够长用半角空格补齐）：
   - `Are you 18 or older?`(20B) → `你满18岁了吗？`(20B)
   - `This story is intended for adults.`(34B) → `本作含成人内容请确认年 `(34B)
   - `Yes, I am 18 or older`(21B) → `是的我已满18岁 `(21B)
   - `No, exit`(8B) → `退出  `(8B)
   - `A NOTE BEFORE YOU START`(23B) → `开始前的注意事  `(23B)
   （另在 `ui_alt/alt_menus.gdc` 换了 1 条）
4. 用 `zstd level=3` 重新压缩，前面 12 字节头原样保留（解压后大小没变）→ 写回；
5. `--cli pck --pack --godot-format 2 --godot 4.4.1` 重打包成 **558 MB 覆盖包**（13 秒）；
6. `GoingFlat.exe --main-pack gf_overlay.pck --write-movie f.png --fixed-fps 2 --quit-after 20` 拍帧；
7. WinRT `Windows.Media.Ocr` 读帧，**同一时间点**与基线对照。

### A/B 结果（同一画面、同一帧号）

| 基线（无覆盖包） | 覆盖包（改 shell.gdc） |
|---|---|
| `13:18` | `13：16` |
| `BEFORE WE START` | `BEFORE WE START` |
| **`Are you 18 or older?`** | **`亻 尔 满 18 岁 了 吗 ？`** ← 中文 |
| `Going Flat is an adult story with explicit` | 同左（这句不在这两个脚本里，未替换） |
| `Yes, I'm 18 or older` | 同左 |
| `No` | `NO` |

截图与 OCR 原文存在 `docs\evidence\`：
- `godot-overlay-baseline.png`（基线，英文）
- `godot-overlay-chinese.png`（覆盖包，中文）
- `godot-overlay-ocr.txt`（两个引擎的 OCR 原文）

### 结论

| 结论 | 状态 |
|---|---|
| 覆盖包被 Godot 加载为主数据包 | ✅ |
| 覆盖包数据到达渲染层（贴图实验，80.6% 像素变化） | ✅ |
| **覆盖包里的中文文本真的渲染在画面上** | ✅ **本轮证明（OCR A/B）** |
| GTBox 自动流水线能产出这种覆盖包吗 | ❌ **还不能** —— `.gdc` 是 zstd 压缩，GTBox 的扩展名扫描（`.scn/.res/.gdc`）只按"uint32 长度+UTF-8"读明文，压过的读不出；要支持需先加 zstd 解压/重压缩 |

### 下一步（产品化）

给 Godot 适配器加 **zstd 压缩脚本支持**：
1. 识别 `GDSC` + zstd 帧 → 内存解压 → 按既有规则扫字符串（`Kind=binary`）；
2. 写回时解压 → 等长替换 → 重新压缩 → 保留 12 字节头（解压后大小不变）；
3. 需要 .NET 侧的 zstd 实现（NuGet `ZstdSharp.Port` 或 P/Invoke libzstd）。

这样 Going Flat 这类"4.4 压缩脚本导出"的游戏就能走**自动流程**，而不用手工 Python 替换。
---

## 15. 产品化：GTBox 自己就能处理 zstd 压缩的 `.gdc`（v1.84.31）✅

§14 是手工 Python 改出来的证据。这一轮把它变成了**产品能力**。

### 代码改动

| 位置 | 改动 |
|---|---|
| 新文件 `GodotScriptBin.cs` | `IsGdScript` / `FindFrame` / `TryUnwrap`（头 12 字节 + zstd 帧 → 明文）/ `Wrap`（明文 → 头 + 重新压缩，level 3）；依赖 NuGet **ZstdSharp.Port 0.9.1** |
| `GodotAdapter.ScanBinaryStrings` | 新增 `prefix` 参数：压缩脚本用 **`z<偏移>:<长度>`** 定位符（偏移是**明文**里的），普通二进制仍用 `o…` |
| `GodotAdapter.Extract` | `.gdc` 先 `TryUnwrap` 再扫；解不开就按普通二进制扫 |
| `GodotAdapter.TryParseOffset` | 接受 `o` 与 `z` 两种前缀 |
| `GodotAdapter.Apply` | 压缩脚本：解压 → 现有"定长替换"逻辑改明文 → `Wrap` 重压缩；头原样保留（解压后大小不变）；pck 重打包照旧 |
| 自测 `SelfTest.GodotGdc.cs` | 造一个 GDSC+zstd 的 mini pck，验证：解压/回包往返、能扫出文案（z 前缀）、写回后仍是合法 zstd 且明文长度不变、译文已写入。4 条 |
| 自测总数 | 765 → **769** |

### 真机验证：Going Flat（Godot 4.4.1 / pck v2 / 内嵌 exe 682 MB）

| 步骤 | 结果 |
|---|---|
| 提取（改动前） | 22,204 条（`.gdc` 一条都没有） |
| 提取（改动后） | **23,451 条（+1,247 条来自 `.gdc`）** |
| 首屏那句 | `pck|ui/shell/shell.gdc  z38052:20  'Are you 18 or older?'`（偏移与手工实验完全一致） |
| 填 3 条等长中文 → `--cli apply` | `已更新 2 个文件、3 处文本`，**20 秒重写 682 MB exe** 并自动备份（650.7 MB） |
| 启动拍帧 + OCR | **`亻尔满18岁了吗，？`**（= 你满18岁了吗？）← 中文出现在画面上 |
| `--cli backup --restore` | `已还原 1 个文件`；**还原后 exe SHA-256 与原始逐字符一致**（`6E1B3B97…A23A`，682,295,936 字节） |

证据：`docs\evidence\godot-gtbox-pipeline-chinese.png`、`godot-gtbox-pipeline-ocr.txt`。

### ⚠ 定长约束仍然存在

`.gdc` 是二进制字节码，字符串表带长度字段，所以译文**不能比原文长**（超出会被跳过并提示）。
中文比英文省字节，通常放得下；放不下的只能靠换行/缩写，或将来做"重建脚本"（风险高，暂不做）。

### 现在 Godot 覆盖包路线能覆盖哪些样本

| 样本 | 覆盖包可用 | 文案可提取 | 说明 |
|---|---|---|---|
| Project Hadal | ✅ | ✅ | `.scn` 明文，常规路径 |
| Going Flat | ✅ | ✅ **（本轮）** | `.gdc` 是 zstd 压缩，现已能扫能写 |
| ponedec-pinkie | ❌（禁用路径覆盖） | 部分 | 只能用常规回写 |
| InterdimensionalTFRogueWIN | ❌（禁用路径覆盖） | 部分 | 同上 |
| ZombieSurvivalGame | ❌ | 加密 pck 未破 | — |