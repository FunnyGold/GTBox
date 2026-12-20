# 游戏库隐藏游戏真实 UIA 核对（1.87.15 Debug，主代理）

- 被测：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`，ProductVersion `1.87.15+6363bb84d6981bdb170789a747d5980414287408`（17:31 后 Debug 构建，含隐藏功能 XAML/VM/Models/AppSettings）。
- 隔离数据：`E:\Downloads\DeepSeek\gtbox-audit-20261218\hidden-uia`（library.json/settings.json 复制自 `favorite-uia`：Alpha/Beta/Gamma 三个游戏，Gamma Favorite=true；旧 settings 无 LibraryShowHidden 字段）。
- 页面：`GTBOX_NEWFRONT_PAGE=0`（游戏库）。
- 初始 UIA：3 个 `CardHideButton` Name“隐藏”，x=809/1119/1429；3 个 `CardFavoriteButton`；CheckBox `LibraryShowHiddenCheck` Name“显示已隐藏”；`CardHiddenBadge` 查询数量 0（该元素为 Border，UIA 树不暴露）。
- 操作 1：对 x=1119（排序第二张，Alpha）真实 `InvokePattern.Invoke()` 点“隐藏”→ 1.5 秒后 `CardHideButton` 与 `CardFavoriteButton` 均 **3→2**（x=809/1119），隐藏卡片从默认列表消失。
- 操作 2：真实 `TogglePattern.Toggle()` CheckBox“显示已隐藏”→ 1.5 秒后 `CardHideButton` 3 个：x809“隐藏”、x1119 **“取消隐藏”**、x1429“隐藏”；`CardFavoriteButton` 3 个 → 隐藏项在原排序位置重现，按钮变为“取消隐藏”。
- 操作 3：真实 `InvokePattern.Invoke()` 点 x=1119“取消隐藏”→ 1.5 秒后 `CardHideButton` 3 个全部 Name“隐藏”→ 隐藏取消、列表仍 3 个。
- 正常 `WindowPattern.Close` 后读取隔离数据：`library.json` Alpha/Beta/Gamma `Hidden=false`（Gamma Favorite 仍 true）；`settings.json` `LibraryShowHidden=true`（切换后已落盘）。
- 未观测/未验证：`CardHiddenBadge`（Border 红条）与标题灰化未在 UIA 中直接观察，红条/灰标题仅由 XAML DataTrigger 静态检查与 Release harness 176/176 覆盖；未像素验收 52px 按钮/红条/灰标题；未 UIA 触发保存失败。
