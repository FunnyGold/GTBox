# GTBox P5 总览与验收（v1.80.0）

> 生成时间：2026-12-09 01:20（Asia/Shanghai）
> 仓库：`E:\LinShi\AI\Qoder\软件\GTBox`　当前版本：**1.80.0**　自测：**604 / 604**

---

## 一、P5 做了什么（三个版本）

| 版本 | 主题 | 主要交付 |
|---|---|---|
| **1.78.0** | 汉化完整性（正确性） | 残翻扫描器；Twine 片段/属性提取回写；运行时属性+弱匹配+UI 词典；RGSS Marshal float 修复 |
| **1.79.0** | 界面统一与串联（体验） | 设计系统（令牌/PageHeader/EmptyState/自绘弹窗）；游戏库「汉化流水线」；状态栏「下一步」；术语/备份/运行联动 |
| **1.80.0** | 效率（阶段 3） | Ctrl+K 命令面板；导航分组；运行页进度条；Electron JS/HTML 只读文案 |

---

## 二、1.78.0：汉化完整性

### A. 残翻扫描器（新功能）
- 翻译中心页头「残翻扫描」→ 列出「未提取 / 未翻译 / 解析失败」三类
- CLI：`GTBox.exe --cli audit --game <路径> [--out 报告.json]`
- Twine 额外扫：标签属性 + JS 拼接 HTML 片段里的文本/属性
- 「把未提取项加入项目」一键补提取（去重）

**实测（Ashfall 原版）**
```
未提取 1171 条 / 未翻译 0 / 解析失败 0
来源：引擎可提取但项目没有 46；JS 拼接 HTML 属性 44；JS 拼接 HTML 文本 1081
命中：Bathroom、Storeroom、Bunkhouse、Riverbank、Dog tags…
```

### B. Twine 片段/属性：能真正回写
- 只替换标签之间的文字和属性值（title/aria-label/placeholder/alt）
- 标签名、属性名、选择器、引号结构不动

**实测（Ashfall 原版 19.1 MB）**
```
提取 16,299 段（message 15,084 + ui 1,215）
写回 18,992 处
<button 173→173   class=" 4121→4121   addEventListener( 64→64
</script> 40→40   <span 801→801
写回后的 twine-user-script：node --check 通过
```

### C. 运行时
- 属性翻译、大小写/尾部标点弱匹配、SugarCube UI 词典、`Created by X` 动态规则、1.2s×40 补扫
- 统计新增 `attrHits/uiHits/enNodes/enHits`

**实测（Ashfall 标题页可见英文文本节点）**：7 个可见节点中 6 个已译（≈86%，目标 ≥50%）。
唯一剩下的是页脚 `Ashfall RPG`——项目里这条译文与原文相同（用户未译），属数据问题。

### D. RGSS 修复（根因）
Ruby float 编码是 `f` + **长度** + ASCII 数字，旧解析器按「扫到 \0」处理，导致后续 ivar 位置错位，
表现为 `Classes/Enemies/States` 报「期望 symbol，实际 'u'/'?'」。

**修复后（sayoko）**
```
338 个数据文件全部解析，提取 64,173 → 64,285，无解析警告
```

---

## 三、1.79.0：界面统一与串联

### E. 设计系统
- 字号令牌 11/12/13/16/22；间距 4/8/12/16/24；圆角 8
- `Controls/PageHeader`（翻译中心/运行/术语表已用）
- `Controls/EmptyState`（残翻空态）
- 所有系统 MessageBox → 自绘 `ThemedDialog`（Electron/原生宿主/残翻/运行宿主/主程序）

### F. 控制台与操作链
- 游戏库右侧「汉化流水线」：① 提取 ② 翻译 ③ 回写 ④ 运行 还原最近备份 残翻扫描
- 卡片同时显示 总计/已译/待译/失败 + 备份占用
- 状态栏「下一步」：没提取→提取；有待译→去翻译；译完→回写；刚回写→还原最近备份；出错→打开日志

### G. 联动
- 术语表 ↔ 翻译中心 页头互跳
- 运行页签左栏「已译 X/Y」
- 回写成功 → 操作链直达「还原最近备份」

---

## 四、1.80.0：效率

| 功能 | 说明 |
|---|---|
| Ctrl+K 命令面板 | 搜索页面/动作，↑↓ 选择、回车执行、Esc 关闭；8 页 + 9 个动作 |
| 导航分组 | 游戏（游戏库/运行）、翻译（翻译中心/术语表/外部文件）、工具（修改器/设置/关于） |
| 运行页进度条 | 已译 X/Y + 6px 进度条 |
| Electron JS/HTML 文案 | `Kind=runtime` 只读条目（不改 asar）；Sunmeadow 12,957 → 12,991（JS 32 + HTML 2） |

**踩坑并修复**：`ProgressBar.Value` 默认 TwoWay，绑定只读属性必须 `Mode=OneWay`，否则启动即抛异常。

---

## 五、验证方式与结果

```
自测：GTBox.exe --selftest → 604 / 604（发布版 603，少一条依赖仓库文件的既有用例）
界面：GTBox.exe --uidump --page=N
  page=0：导航三组 + 全部条目，异常词 0
  page=1：翻译中心 PageHeader，异常词 0
  page=5：设置页（验证导航 SelectedValue 双向绑定），异常词 0
  page=7：运行页，异常词 0
残翻：--cli audit --game <路径>
真机样本：Ashfall（Twine）、sayoko（RGSS）、Sana（MV）、Sunmeadow（Electron）
```

---

## 六、发布产物（1.80.0）

```
dist\GTBox-1.80.0-Setup.exe     77.80 MB
dist\GTBox-1.80.0-win-x64.zip   96.16 MB
Release: https://github.com/FunnyGold/GTBox/releases/tag/v1.80.0
用户机器: H:\Game\Other\GTBox → 1.80.0
提交: d77f6fc3（功能）+ df8154fb（推源码）
```

---

## 七、手工验收清单（建议按顺序点）

1. 启动 GTBox → 左栏确认三组导航；点「设置」确认能切页
2. 任意页按 **Ctrl+K** → 输入「回写」「术语表」「运行」看过滤与执行
3. 游戏库选中一个游戏 → 右侧「汉化流水线」卡片是否完整显示（提取/翻译/回写/运行/还原/残翻）
4. 状态栏右侧是否出现「下一步」按钮；执行一次提取后看它是否变成「② 去翻译」
5. 打开 Ashfall 项目 → 翻译中心「残翻扫描」→ 列表是否显示 1,171 条未提取
6. 打开 sayoko（RGSS）→ 提取 → 是否还有「Classes/Enemies/States 解析失败」警告（应该没有）
7. 「运行」页签 → 进度条是否显示「已译 X/Y」
8. 更新弹窗注意：点「知道了」= 稍后；要立即升级点「确定」

---

## 八、遗留

- Ren'Py 没有样本，残翻扫描/运行时未在该引擎验证（需要 `renpy.exe` 路径）
- Electron JS/HTML 只提到 34 条（游戏 UI 多为运行时模板字符串）
- 修改器/外部文件/设置/关于 页头仍是手写；备份页单行还原未加
- 命令面板与流水线卡片没有自动化点击测试（只能人工验）
- MV/MZ 的插件参数/资源名不会进项目（残翻扫描会如实列为「未提取」，属噪音）

---

## 九、关键文件索引（仓库内）

```
src\GTBox.Core\Audit\ResidueScanner.cs        残翻扫描
src\GTBox.Core\Engines\TwineMarkup.cs         Twine 片段/属性
src\GTBox.Core\Engines\TwineAdapter.cs        提取/回写（1b/1c/2b 新增）
src\GTBox.Core\Runtime\RuntimeInjection.cs    运行时（属性/弱匹配/UI 词典/补扫）
src\GTBox.Core\Rgss\Marshal.cs                float 解析修复
src\GTBox.App\Controls\PageHeader.xaml        PageHeader 组件
src\GTBox.App\Controls\EmptyState.xaml        EmptyState 组件
src\GTBox.App\CommandPalette.cs               Ctrl+K 命令面板
src\GTBox.App\MainViewModel.NextStep.cs       状态栏操作链
src\GTBox.App\MainViewModel.Stage3.cs         导航分组/进度/面板数据
src\GTBox.App\ResidueWindow.xaml.cs           残翻窗口
docs\使用说明.md  docs\架构与实现.md  docs\自测报告.md  docs\交接文档.md
```
