# Round278 证据：T5-E A2 多字体 fallback 原型（Justan 4.7.0 外部 autoload；严格 A/B）

日期：2026-12-31 08:2x；轮次：Round278；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，无代码改动）；非注入脚本/配置分支（不计入注入验收）；审计 `r373-t5e-a2-fontprototype`。

## 1. 原型与隔离
- Justan 4.7.0 隔离副本（exe 109,387,776B `5AD34BCF…0D723` + pck 89,233,092B `37247EB0…9C1C3`）；APPDATA/LOCALAPPDATA 重定向到审计目录，真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；未注入/未改 PCK/EXE。
- 原型 autoload（extends Node）自建 fallback 链：`SystemFont`（font_names=`Microsoft YaHei`/`SimHei`/`Noto Sans CJK SC`/`Source Han Sans CN`，`allow_system_fallback=false`）+ `FontFile.load_dynamic_font("C:/Windows/Fonts/seguiemj.ttf")` + `FontFile.load_dynamic_font("C:/Windows/Fonts/simsunb.ttf")`，`cjk.fallbacks=2`。
- 文本映射样本：`Start→开始游戏`、`Load→读取存档`、`Gallery→画廊𠮷😀`、`Options→选项设置✔★`、`Exit→退出游戏`；每 0.3s 扫描 `current_scene` 白名单控件，将 `_cjk` 追加到其现有 Font `fallbacks`，再替换 Label 文本（均为测试样本，非正式翻译）。

## 2. 运行与结果
### 2.1 基线（无 override）
- 窗口 `JustanNPC`；OCR：`JustanNPC / Just an NPC / start / Load / atteg / Gallery / Options / Exit / yer: 0.2`（原生英文菜单）。

### 2.2 普通对照（不修改原字体系统回退属性）
| 组 | 行为 | 日志/字体 | OCR |
|---|---|---|---|
| control | 仅替换文本，不追加 fallback | `a2_ready apply=false`；Label font=`Open Sans SemiBold`，`fallbacks=0` | **开始游戏 / 读取存档 / 画廊吉 / 选项设置 / 退出游戏**（已能显示中文） |
| fallback | ThemeDB 默认主题换为 `_cjk`，白名单控件现有字体追加 `_cjk` | `theme_applied default_theme=true project_theme=false`；Label font=`Microsoft YaHei fallbacks=2`；OptionButton `Pixels` **patched fallbacks=1** | 同上五项目中文 |

- 结论：Justan 默认 Open Sans 自身 `allow_system_fallback` 允许系统回退，所以**普通 UI 上不追加 fallback 也能显示中文**；A2 在本 UI 的可见增益不能被普通对照证明。

### 2.3 严格 A/B（禁用原字体系统回退，隔离追加 fallback 的作用）
两组都在扫描时将命中字体的 `allow_system_fallback` 置 `false`：
| 组 | 行为 | 日志 | OCR |
|---|---|---|---|
| **strict_control** | 禁用系统回退，**不追加** fallback | `disabled_system_fallback class=Button font=Open Sans SemiBold`、`class=OptionButton font=Pixels`；7 次 mapped；**无 appended_fallback** | 仅 `JustanNPC / Just an NPC / yer: 0.2`——**菜单中文全部缺字不可读** |
| **strict_fallback** | 禁用系统回退 + **追加** `_cjk` fallback | 同禁用；`appended_fallback class=Button font=Open Sans SemiBold fallbacks=1`、`class=OptionButton font=Pixels fallbacks=1`；7 次 mapped | **开始游戏 / 读取存档 / 画廊吉(𠮷) / 选项设置 / 退出游戏**——五项均可读 |

- **结论：追加 msyh+SegoeUIEmoji+SimSun-ExtB 多字体 fallback 链确实修复了禁用系统回退后的 CJK 缺字**；严格对照在 Justan 4.7.0 上通过。
- 边界：OCR 将 `𠮷` 识别为“吉”、未识别 emoji `😀`；`fallbacks=2` 证明 extb/emoji 字体加载成功，但增补平面/emoji 的最终像素/字形外观仍待裁剪看图或人工确认；本轮仅标题菜单样本，不是正文长文。原型仅改内存字体/文本，未落盘改游戏/PCK；非注入分支。

## 3. 踩坑与数据保护
- 首次原型 `var _log: File = null` 报 `Parse Error: Could not find type "File"`（Godot 4 应为 FileAccess/无类型），导致 autoload 未实例化、两组 OCR 未变；改为无类型 `_log` 后重跑得到上述结果。
- Justan 各组 stderr 均有 3 条基线已存在的 UID/autoload 错误（Round277 已记录），与本次原型无关；strict 组加载日志确认我们的 autoload 已执行。
- 清理：work/appdata/localappdata 已删；无残留进程；原 exe/pck 哈希未变；真实 APPDATA 未触碰；未 push（记录提交后本地领先4，下一节点 Round285）。
