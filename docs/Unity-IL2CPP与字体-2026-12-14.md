# Unity：IL2CPP 自动安装 + 中文字体（2026-12-14）

> 承接 `Unity-运行时翻译-最终验收-2026-12-14.md`。这一版补上两个"能用起来"的缺口。

---

## 1. IL2CPP 现在能自动装（BepInEx 6）

### 1.1 关键坑：GitHub Release 的 BepInEx 6 太旧

先用 `BepInEx-Unity.IL2CPP-win-x64-6.0.0-pre.2.zip` 试装，能装上但**游戏起不来**：

```
[Error] Failed to generate Il2Cpp interop assemblies:
        System.FormatException: Unsupported metadata version found! We support 23-29, got 31
```

`GALs_Naughty_Room` 是 **Unity 6000.0.71f1**，IL2CPP 元数据 **v31**；pre.2 里的 Cpp2IL 只认 23-29。

### 1.2 正确来源：官方 nightly 构建站

`https://builds.bepinex.dev/projects/bepinex_be` 的 **be.793**（`BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip`，32.7 MB）。

实测日志（同一游戏）：

```
[Message: Preloader] BepInEx 6.0.0-be.793 - GALs Naughty Room
[Info   : BepInEx] Running under Unity 6000.0.71f1
[Info   : Cpp2IL] [Library] Using actual IL2CPP Metadata version 31.1     ← 认得 v31 了
[Info   : Cpp2IL] [Library] Processed 100358 OK (218ms)
[Info   : InteropManager] Cpp2IL finished in 00:00:14.192
[Info   : BepInEx] Loading [XUnity Auto Translator 5.6.1]
[Info   : XUnity.AutoTranslator] Loaded XUnity.AutoTranslator into Unity [6000.0.71f1] game.
```

> IL2CPP 首次启动慢（Cpp2IL 生成 interop，约 15-60 秒），属正常。

### 1.3 设置里给了开关（默认关）

`设置 → 翻译` 里新增：

- **「允许自动安装 IL2CPP 修改器（BepInEx 6）」** —— 勾上后 `xunity --install` 才会自动下载约 33 MB 的 BepInEx 6；
  不勾只打印手动步骤（默认不勾，避免用户没预期就下大文件）。
- 命令行可临时覆盖：`--il2cpp-auto` / `--no-il2cpp-auto`。

配置落盘为 `settings.json` 的 `AllowIl2CppAutoInstall`。

---

## 2. 中文字体（方块字）——按 XUnity 的真实接口来

### 2.1 先踩了个坑

最初实现是"把 TTF 复制进游戏目录，再写 `OverrideFont=<文件名>`"。游戏起来后日志直接否掉：

```
[Error] The specified override font is not available.
        Available fonts: Arial, Arial Bold, Arial Italic, Arial Bold Italic ...
```

**XUnity 的 `OverrideFont` 要的是系统已装字体族名**（Unity 的 `Font.CreateDynamicFontFromOSFont` 也走系统字体），
不是文件路径；拷 19 MB 的 `msyh.ttc` 进游戏毫无作用。

### 2.2 现在怎么做

`xunity --install` 会：

1. 读注册表 `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts` 得到已装字体族；
2. 按优先级挑一个中文字体：`Microsoft YaHei` → `SimHei` → `SimSun` → `DengXian` → `Noto Sans SC` → `Microsoft JhengHei`；
3. 若用户给了 `--font`（族名或 ttf 路径，`msyh.ttc` 会映射成 `Microsoft YaHei`），优先用它；
4. 写进 `AutoTranslatorConfig.ini`：

```ini
[Behaviour]
OverrideFont=Microsoft YaHei
FallbackFont=Microsoft YaHei
```

实测：配置写好后重启游戏，**上面那条字体报错消失**（日志里再无 "override font is not available"）。

### 2.3 边界（要如实说）

- `OverrideFont` 只对 **UGUI/IMGUI 的旧版 Text** 生效。
- **TextMeshPro 需要 `OverrideFontTextMeshPro=<TMP 字体 asset bundle 路径>`**——那东西必须用 Unity 编辑器打，
  GTBox 无法凭空生成；所以 TMP 游戏的中文方块**仍未解决**（好在不少游戏自带 CJK 字库，实测 `A Small Village` 中文正常显示）。
- 设置页里可以把字体选成"清除"，即不写这两项。

---

## 3. 用户流程

```powershell
# 普通（Mono）Unity 游戏
GTBox.exe --cli xunity --install --game "<游戏>" --font "Microsoft YaHei"

# IL2CPP 游戏（Unity 6 之类）：先开设置里的开关，或加 --il2cpp-auto
GTBox.exe --cli xunity --install --game "<游戏>" --il2cpp-auto

# 之后照旧：extract → translate → xunity --export auto → 启动游戏
```

设置页新增两项（`设置 → 翻译`）：

| 设置 | 作用 |
|---|---|
| 允许自动安装 IL2CPP 修改器（BepInEx 6） | 默认关；开了才自动下 33 MB 的 BepInEx 6 |
| Unity 中文字体（可留空） | 选 ttf/otf 或留空；安装时自动挑系统族名写进配置 |

---

## 4. 自测

新增 `SelfTest.UnitySettings.cs`（4 条）：默认关闭、开关落盘、字体路径落盘、自测后恢复原值。
自测总数 **802 → 806**（Debug）。
