# GTBox 1.87.28 更新说明（新导入游戏兼容性第 8 轮 / Round 5，ponytail）

本版完成 Round 5：Electron 模板常量折叠与真正世界场景翻译边界实测；Ren'Py 自定义 screen 静态字面量 + `renpy.input` 名称提示首次中文正证；LonaRPG 嵌入式间歇停滞 P0 调查；H 库 80 条覆盖盘点与 5 个未测真实游戏 triage；Godot 原生桥 M7 控制器三桶真实回归。仍为本地版本，未 push/Release/签名。

## 1. Electron：常量折叠补齐版本行 + 真正进入世界场景的翻译边界
（ponytail：仅改 `ElectronAdapter.cs` +25/-7 含注释、更新 `SelfTest.Electron.cs`；未改 RuntimeInjection）
- **改动**：`ExtractTemplateUiTexts` 增加同文件简单字符串常量折叠解析 `${ident}`（如 `xn="0.38.2"` → `A GAME BY CHUNCHUNMARU DEV · v0.38.2`）；仍跳过复杂动态 `${who}` 模板并写 shortcut 注释。
  - 真实 extract **15,677 → 15,698 条**（JS 2,720→2,741、模板2,686→2,707）；版本行与旁白首句 `For five years, Ethan worked in the city —…`、`Then yesterday…` 也因常量折叠进入真实项目。
- **真实世界场景（H1.87.27 Release + 隔离Debug）**：真实鼠标 Continue→开局选择显示中文（`【GT测试】回到农场，回到她的身边` / `【GT测试】春春丸开发·patreon…` / `【GT测试】开发者工具` / `【GT测试】画面设置`），标题版本行顺带显示为 `【GT测试】春春丸开发 · v0.38.2版`。**真实按 Space 进入 3D 世界开场旁白**：
  - HUD 标签仍是可译 DOM：`【GT测试】阳光牧场 | 【GT测试】你的农场`；stats hits 28→30、enNodes169/enHits24、looked2700/misses2576/nodes1119、exception0。
  - canvas `luminati-canvas` 1108×602/1584×861 可见，1600×900像素 meanLuma≈100–101/colors≈2680–2730；3D 画面为 canvas 不可DOM翻译（未硬改游戏JS/Canvas）。
  - **世界旁白不是canvas而是逐字span**：DeepProbe 可见88个文本节点全是 `SPAN.lu-c.is-on` 单字符（拼接成 `They married just before he left…`）；即使整句已在测试词典(gtboxDictKeys=18)，`hits` 不再增长、OCR仍英文——**逐字span结构阻断当前逐节点DOM翻译**；按第2次真实Space下一句仍英文，timeOrigin不变/无页面重载。未冒险改 RuntimeInjection/未进入自由行走HUD（未验）。
  - 关闭保持：世界轮 `round5-world` gameGone/overlayGone/mainFg1478ms、`round5-world3`1492ms、`world2`1616ms，alive/residual全空 PASS；标题/欢迎页/段落/含Patreon/Continue中文保持。
- **边界/未验**：常量折叠正则不解析表达式/跨文件/遮蔽作用域；逐字span对话未修（建议专项 typewriter/组件级处理，本轮不冒险）；自由行走/HUD/游戏内多段对白未验；console结论来自DeepPobe 1.5s窗口(2条游戏侧info/warning+0 exception)。报告 `docs\evidence\electron-sunmeadow-world-2026-12-22.md`，证据 `docs\evidence\electron-sunmeadow\round5-world*`。

## 2. Ren'Py：自定义 screen 静态字面量 + `renpy.input` 名称提示翻译（首次正证）
（ponytail最小：RenpyAdapter.cs +42、RenpyTranslationOverlay.cs +?，SelfTest.cs +2断言；原.rpy/.rpa不改、卸载清理不变）
- **根因**：Wife 的 `customscreens.rpy`/`screens.rpy` 里 `text/textbutton "静态字面量"`（无 `_()`）Ren'Py不自动走strings（如主菜单 `text "Chapter 9.2 Beta"` 显式 font blackchancery、`Enabled!`、章节标题）；`renpy.input("Enter the name of the famed Maiden of Jade...")` 的 prompt 也未提。纯图片（Wife disclaimer1..6 在 `images.rpa` 烧烤进PNG；BrokenSky主菜单 `gui/main_menu_new/*.png` hover字）为不可文本翻硬边界。
- **改动**：
  - `RenpyAdapter.ExtractFromSourceText` 追加 pass 提取 `ScreenTextLine`（行首 text/textbutton/label + 双引号；跳过 `+` 拼接/format/replace；过滤 `= `等调试HUD，经 `IsSafeOverlayText markedUi:false` 去掉4条调试+1重复）与 `renpy.input("...")` 静态 prompt → `Kind=runtime`。Wife extract **75133**（message73791/choice1079/ui97/runtime166→有效165=2 input+163唯一screen，2条重复宠物名合并）。
  - `RenpyTranslationOverlay`：新增独立 `_gtbox_rt_translations` 字典（不混 say/strings），init999 最小包装 `renpy.text.text.Text.__init__`（仅精确命中运行时text；显式font kwarg经 `_gtbox_wrap_font` 做CJK FontGroup回退）与 `renpy.input` prompt替换；不命中保留原值；正常say/menu仍走原filter；Remove/字体逻辑不变。发现 `input_prompt` 样式未包CJK导致首轮提示不显示，已加入FontGroup样式并重apply。
- **真机OCR正证（隔离Debug宿主，同最新源码；H1.87.27 GUI被其他代理占用，未冒充H安装版）**：
  - 主菜单 `Chapter 9.2 Beta`（无_()/显式font）现OCR `〖实测〗ChaptCl' 9·CBct` 中文前缀可辨、非方框。
  - 名称屏 `renpy.input` 提示现OCR `〖实测〗请输入那位闻名遐迩的翡翠少女（也就是你的妻子）的名` + 默认名 Cassandra（无方框；此前英文Enter the name...）。
  - 正常say仍中文：`〖实测〗三名冒险者穿过茂密的森林时…`、带角色名 `〖实测〗你认真的吗？！翡翠少女居然离开了冒险者之路？！`、后续前缀+英文可读；无 traceback/errors；Debug宿主关闭 gameGone3159ms、residual0、returnedToMain=True。
- **边界/未验**：纯PNG图片（Wife协议/条款 disclaimer、BrokenSky imagebutton hover）不能文本翻；动态拼接/变量/f-string不提取；164条screen字面量只覆盖提取+主菜单/名称屏正证，未逐条真机；H1.87.27安装版未实跑；BrokenSky/TheHeroine真机未复跑。主代理最终集成Debug selftest **1452/1452 PASS**。报告 `docs\evidence\renpy-screen-text-2026-12-22.md`。

## 3. LonaRPG（VX Ace）嵌入式间歇停滞 P0 调查（未修，候选待验证）
报告 `docs\evidence\lonarpg-loading-2026-12-22.md`，工具 `tools\compat-lonarpg\`，隔离根 `gtbox-compat-20261221\lonarpg\`：
- **裸启动**：约 **59.7s** 到标题（t+0.06 RGSS Player 550×445 → t+6.52自切1926×1100无边框；t12–56深色LOADING OCR SCRIPT LIST/LONA PORTRAIT；t59.70首亮 luma61.67/colors287；t70完整中文标题菜单稳定至t126）。不是无限卡死，是大型VX Ace工程约60s冷加载。
- **H1.87.27默认（env未设）`host-default1`**：t7.12嵌入 → t10/20/30/45 LOADING(luma0.86–1.0) → **t60.5到标题 luma62.03/colors290，中文OCR「新的冒险/继续冒险/系统设定/成就列表/功德名簿/赞助我/MODS/离开」**，稳定到t300(luma61.3–63.4)；t190 pingOk=True/hung=False/Responding=True；关闭501/502/502ms residual0；data\tmp空无探针**默认未RGSS注入**。
- **复跑 `host-default2`（显式 `GTBOX_RGSS_INJECT=0`，干净baseline）**：**间歇停滞复现**：t20–180宿主OCR一直LOADING SCRIPT LIST，子窗luma2.34/dark.9822/colors35；t≈135–142s进程累计CPU仅1.34375→1.359375s停摆、WS40.6MB、Threads8、Responding=True；关闭372/374/374ms residual0。**2次H运行1成1停滞**；两腿均未RGSS注入，不是探针问题。
- **根因线索**：H VX Ace 6s等待在点击后t+6.98/7.12做SetParent+WS_CHILD+MoveWindow(1264×711)，正好撞游戏自身t≈6.5s切全屏/初始化窗口竞态；成功run约10s CPU5.92s/WS108.5MB、20s达344MB，停滞run CPU/WS无增长。未抓到线程栈，具体阻塞函数未钉死。
- **修复候选（未实现/未验证）**：VX Ace预嵌入等待改为“窗口可见后至少10–12s且rect/style稳定≥2s再嵌入”，或此类首启保持外部窗到标题后嵌入；需≥5–10次真机A/B并回归rux/sayoko/HeNTeRia，本轮不仓促上线。未测 env=1 F8。
- **风险**：间歇停滞是未关闭P0级兼容性风险，需下轮重点验证候选。

## 4. H库80条覆盖盘点 + 5个未测真实游戏 triage
报告 `docs\evidence\library-coverage-triage5-2026-12-22.md`，覆盖清单 `tools\compat-library-triage5\coverage.md`（**已测49 / 部分11 / 未测20**），工具/外部证据同前。H1.87.27真实版隔离副本：
- **Genes_of_Glory**（generic/Construct3 WebView2包装）：裸启OK；H注入嵌入WindowsWebview2Wrapper→Chrome_RenderWidgetHostHWND 1264×711/1.778，子窗meanLuma47.6/163色 OCR `Load New Game Settings Quit`；关闭 gameGone408/host409/mainFg409ms residual0 PASS。仅启动/画面/关闭，翻译未验。
- **Above The Immortality Realm**（Unity IL2CPP GameAssembly.dll）：裸启OK；H嵌入UnityWndClass 1264×711，luma153.94/1711色 OCR含标题+DLsite；关闭915ms回主窗 residual0 PASS。未装IL2CPP插件、未验翻译/点击正文。
- **Portals Of Phereon（Unity Mono + BepInEx doorstop）— P0候选（单轮）**：裸启OK约24s中文免责声明OCR/19993色；H能嵌入UnityWndClass1264×711，但t8/t16/t24子窗截图像素 hash 完全相同，1264×711 meanLuma21.61/std3.02/28色/OCR全空，≥27s仍近黑静止；关闭1550ms回主窗 residual0。根因候选：BepInEx/Doorstop与重父/启动参数冲突或加载>27s；需延长60–90s、裸启带同参数对照、禁doorstop对照复现。
- **Mother's Lessons**（Unity Mono+Naninovel+预装ReiPatcher/XUnity）：裸启OK24s菜单OCR；H嵌入后t8近黑→t16亮→t24整窗OCR变成`LonaRPG`(并发另一H进程pid11556)，foregroundAfter非自身、returnedToMain=False → **本轮受并发污染作废，P0未定，需无并发重测**。
- **The Lust Voyage**（普通Unity Mono对照）：裸启OK24s菜单OCR（Language English/Start/Continue/Gallery/Config/Credits/Quit/59204色）；**H两次因其它子任务H占用中止，未执行，全部H项未验**。
- 重要提醒：H测试须串行，前台判定要求foregroundAfter.pid==自身appPid；并发会污染截图/前台。
- 未验：无人工目视；Genes/Above未验翻译；Portals/Mother's/Lust需后续无并发复测。

## 5. Godot 原生桥 M7（experimental）：控制器三桶真实回归
报告 `docs\evidence\godot-native-bridge-m7-2026-12-22.md`，证据 `tools\compat-godot-native\evidence\m7\`；仅更新README，无控制器/二进制改动（仍M6最终哈希：DLL `021B8D55…ECA24` / injector `6FB98AC1…F76D29`；4个mock单测仍过）。
- **Mobhent4.7.2**（m4-472-clock-zh.map，run16s）：verify→`running`/bucket `godot_4_7_2_mobhent_x64`/pid44936/hooks_installed/target_alive→**捕获78=78、applied34=34**（`08:00 上午`×23、`9月1日 星期一 上午`×11）、drop0/坏0→stop.control后exit0，alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload全true、目标与injector退出；Hook均值9.34µs/max39.4µs；pinned alloc2/reuses32/release2/left2；挂起70线程恢复入口。
- **GoingFlat4.4.1**（m5-441-onboard-zh.map，run20s）：`running`/bucket `godot_4_4_1_goingflat_x64`/pid25488→**捕获32=32、applied1=1**（`Are you 18 or older? → [GTBOX-441] 你是否已年满18周岁？`seq26）→stop clean exit0，各卸载/存活字段true、无残留；Hook均值7.41µs/max26.4µs、消费滞后16ms；pinned alloc1/release1/left1；挂起52线程。
- pone4.6 M6证据：181=181、applied1（Auto→自动档）、clean exit0。→**三个精确版本桶(4.6.0/4.7.2/4.4.1)现均有控制器真实闭环**。
- 未扩 RichTextLabel/Font/第四桶；本轮未重抓OCR（可见中文OCR证据仍M3–M5同映射截图，回执 text_applied 已证正确写入）；未接真实Provider/产品csproj/默认流程；实验级挂起/停止世界卸载风险仍在；报告注明并行出现非本次目标Mobhent pid31476未擅杀。

## 6. 最终交付（待构建补齐）
- 版本1.87.28；主代理集成Debug构建0错误、仓库根+全新隔离数据 selftest **1452/1452 PASS**（round32-selftest-debug/logs selftest-20261222-043206.log）；待Release/Setup/H安装/H selftest/UIA冒烟/commit/dist补记。


## 7. 最终交付记录（2026-12-22 04:50）
- 代码提交 `c29058252e3548ef65d8be89671ed64e8eaf56af`（1.87.28，干净树构建）；docs收尾提交后续补记。
- Debug 1.87.28+源码构建0错误；仓库根+全新隔离数据 selftest **1452/1452 PASS**（selftest-20261222-043648.log，round32-selftest-final）。
- H 安装版（Setup来自干净c290582）GUI/CLI **1.87.28+c2905825…**；H selftest **1451/1451 PASS**（selftest-20261222-044742.log）；H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round32-uia-smoke-H18728，一次通过，ToolTip过滤修复保持）。
- 产物：GTBox-1.87.28-Setup.exe 384,846,497B；zip 419,969,501B。**安装包比1.87.27增大**，原因是publish会打包`docs/evidence`，本轮Electron世界真机证据新增约114MB原始PNG（round5-world*/world2/3/4，已入库）；功能二进制未相应增大。两处dist保留 **1.87.27/1.87.28**；dev/main+主仓库clean。**1.87.19–1.87.28均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机为H1.87.27隔离验收/H1.87.28最终H仅selftest+UIA冒烟；Ren'Py screen正证为同源码隔离Debug宿主，非H安装版；Bastion无新真机；LonaRPG间歇停滞P0未关闭（候选待下轮5–10次A/B）；Portals Of Phereon P0候选/Mother's Lessons并发作废/The Lust Voyage未跑需下轮无并发复测。
- 清点残留：已尝试终止外部隔离`gtbox-compat-20261221\godot-native\m4-mobhent\Mobhent.exe` pid31476（Stop-Process后对象显示HasExited=True/Threads0，但进程表仍见壳）；无GTBox/injector/其它游戏窗口残留。
