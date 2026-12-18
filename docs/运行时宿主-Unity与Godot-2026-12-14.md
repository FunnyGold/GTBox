# Unity / Godot 的「运行时宿主」（2026-12-14）

> 目标：让 Unity / Godot 也像 RPG Maker MV/MZ 那样——**在 GTBox 里内嵌运行，并且翻译在运行时生效**。
> 结论：不需要写引擎钩子也能做到，关键是把「翻译机制」编排好。

---

## 1. 为什么不需要引擎钩子

MV/MZ 能"边跑边翻译"是因为它们是网页：GTBox 用 WebView2 加载、在 JS 层替换文本。
Unity/Godot 没有这一层，但它们各自有**现成的运行时翻译机制**：

| 引擎 | 现成机制 | GTBox 要做的 |
|---|---|---|
| Unity | BepInEx + XUnity.AutoTranslator（运行时替换文本） | 确认已装 → 把译文导出到 `BepInEx\Translation\<语言>` → 起本地后端补给未翻的串 |
| Godot | 覆盖包 pck + `--main-pack`（不动原文件） | 生成本覆盖包 → 启动时带上参数 |

所以这一版没有碰引擎内部，而是把上面这些**自动化**，并和内嵌宿主`NativeHostWindow` 串起来。

## 2. 实测（Unity · A Small Village_v0.7）

宿主日志：

```
[17:47:11] 启动游戏并等待主窗口…
[17:47:11] 翻译准备：Unity：已导出 6 条到 GTBox.txt（zh）；后端已起 http://127.0.0.1:57646/（没翻的串会现查，不缓存）
[17:47:14] 游戏主窗口 HWND=0x17022A
[17:47:14] 已嵌入游戏窗口
[17:47:14] 父窗口=0x2F0EB4（宿主子窗口=0x2F0EB4）
嵌入=True
```

一句话：**点「运行」→ 自动导出译文 → 自动起后端 → 启动游戏 → 把窗口嵌进 GTBox**。
截图 `docs\evidence\unity-embedded-runtime-zh.png`（左侧日志里能看到这一串准备动作）。

## 3. 新增的两块代码

| 文件 | 作用 |
|---|---|
| `Core/Runtime/XUnityBackendServer.cs` | 可复用的 XUnity 后端（TcpListener，Custom 协议 + Google 兼容端点；`MissStatus=503` 让未命中的串不被缓存）；`xunity-serve` 命令和 GUI 都用它 |
| `Core/Runtime/RuntimeTranslationPrep.cs` | 按引擎准备翻译：Unity=导出+起服务；Godot=建覆盖包并返回 `--main-pack` 参数；其它引擎=退回"启动前写回" |

接入点：

- `NativeEmbedSession.StartAsync(..., extraArgs)`：把 Godot 的 `--main-pack` 拼进启动参数。
- `NativeHostWindow`：启动前跑 `RuntimeTranslationPrep`，把结果写进日志；关闭窗口时 `Dispose` 掉后端。

## 4. 顺带修的两个启动问题

内嵌测试时暴露出来的，都影响真实用户：

| 问题 | 现象 | 修法 |
|---|---|---|
| `UseShellExecute=true` 卡死 | `Process.Start` 迟迟不返回，报「启动游戏进程超时」 | 改用 `UseShellExecute=false`（直接 CreateProcess），失败再退回 shell |
| 超时误杀 | 老代码超时后会把"迟到的进程"杀掉 | 超时后按 exe 名接管已在跑的进程；45 秒仍找不到才报错 |

## 5. 各引擎现在的"运行"体验

| 引擎 | 内嵌 | 运行时翻译 | 备注 |
|---|---|---|---|
| MV / MZ | ✅ WebView2 宿主 | ✅ JS 注入 | 最完整 |
| Twine / Electron | ✅ | ✅ | |
| **Unity（Mono/IL2CPP）** | ✅ 原生窗口嵌入 | ✅ 自动导出 + 后端 | 需要先 `xunity --install` |
| **Godot** | ✅ 原生窗口嵌入 | ✅ 覆盖包（支持 `--main-pack` 的构建） | 生成失败会退回写回 |
| Ren'Py / KiriKiri / RGSS | ✅ | 启动前写回 / 脚本注入 | |

## 6. 已知边界

- Unity 的译文生效依赖 **XUnity 已安装**；没装时宿主只启动游戏并提示去装。
- Godot 覆盖包受之前的安全闸限制：`pck v1（Godot 3）`、`Godot 4.5+ 改 .gdc`、`禁用路径覆盖` 的构建会被拦，自动退回写回。
- 内嵌仍受"独占全屏/反作弊全屏"影响（Unity/Godot 已自动带窗口化参数）。
- 后端只服务本机（127.0.0.1）；关掉宿主窗口后端就停。
