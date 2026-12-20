# 游戏库收藏真实 UIA 核对（1.87.13 Debug，主代理）

- 被测：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`，ProductVersion `1.87.13+57c04c3bc24478ec4ca90ca1dd27f76dad22d0c0`（16:13 后 Debug 构建；含收藏 XAML/VM）。
- 隔离数据：`E:\Downloads\DeepSeek\gtbox-audit-20261218\favorite-uia`（settings 复制自 r14-1879 隔离 echo；library.json 含 3 个游戏：Alpha Game LastLaunchAt=1797739200000，Beta=1797739100000，Gamma=1797739050000，Favorite 全 false；RootDir 指向 r14 隔离 DemoMv 副本，未碰 H 真实数据）。
- 页面：`GTBOX_NEWFRONT_PAGE=0`（游戏库）。
- 初始 UIA：排序说明文本“排序：收藏优先 · 最近启动 ↓”；3 个 `CardFavoriteButton`，Name=“收藏”，x=809/1119/1429（依次对应 Alpha/Beta/Gamma）。
- 操作：对 x>1400 的 Gamma 收藏按钮调用真实 `InvokePattern.Invoke()`；等待 2 秒：
  - `CardFavoriteButton` 顺序：x809 Name **“取消收藏”**、x1119 Name“收藏”、x1429 Name“收藏” → **Gamma 收藏后卡片置顶**；
  - `library.json`：Gamma Game `Favorite=true`；Alpha Game/Beta Game 仍 false；LastLaunchAt 未被改写。
- 正常 UIA `WindowPattern.Close` 关闭并重启同一隔离数据后：
  - x809 Name“取消收藏”、x1119/x1429 Name“收藏” → 收藏状态与置顶在重启后保持。
- 未做：截图目视核读（按钮视觉红底由 XAML DataTrigger 及静态检查/harness 覆盖，非本 UIA 直接观测）；未在 UIA 中执行取消收藏（Release harness 63/63 覆盖）；未操作真实 H 数据。
