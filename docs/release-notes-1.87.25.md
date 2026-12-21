# GTBox 1.87.25 更新说明（新导入游戏兼容性第 5 轮 / Round 2）

本版收口 1.87.24 之后的真实缺口：Ren'Py 正文中文首次取得真机正证并修两个根因；Unity 提取大幅去噪并直接命中警告正文/短菜单；Electron 关闭不回主窗修复；GoingFlat 简体中文实际画面验证；Godot 原生桥 POC 扩到第二个版本桶并验证高频替换内存复用。仍为本地版本，未 push/Release/签名。

## 1. Ren'Py：正常 say 对白中文正证；引号说话人 + 中文字体回退
- **正证（Wife H1.87.24 真实注入）**：修后在隔离副本正常对白显示纯中文测试译文，OCR：旁白`【实测】三名冒险者穿过茂密的森林时…`、带角色名 say 框`【实测】你认真的吗？！翡翠少女居然离开了冒险者之路？！`、`【实测】隐退去当什么……酒馆女招待？！`、H observed 帧`【实测】没错，那位乡绅就是这么暗示的。`；修复前同流程是 4 个方框+英文原文（`□□□□ Lady Cassandra's legend…`）。
- **根因/修复 A（RenpyAdapter.cs）**：Wife 的 charactercreation.rpy 等是真正 say 语句，但 who 是带颜色标签的字符串字面量（`"{color=#BC544B}Voice of a Cocksure Warrior{/color}" "You're serious?!..."`），旧 SayLine 只认标识符→漏提。新 SayLine 支持带文本标签的引号 who，Speaker 回退取 whoq 原文；重新提取 Wife **74967（+820）**、BrokenSky **21585（+351）**；apply Wife 对白62570/UI86、BrokenSky 对白15498/UI113。
- **根因/修复 B（RenpyTranslationOverlay.cs）**：filter 确实命中（隔离探针 init1000 包装：prev_name=_gtbox_say_filter/module=store；run3 240调用/239 CHANGED=True/0 ERROR，含 `You're serious?!...`→中文测试句），但 Wife 原字体 gentium/philosopher、BrokenSky DejaVuSans **没有 CJK 字形**，中文显示为方框。新增 FontGroup 回退：apply 从 `C:\Windows\Fonts\simhei.ttf` 复制为 `game\gtbox_cjk_font.ttf`（9,753,388B，未进仓库），覆盖 default/say_dialogue/say_label/input/button_text/choice_button_text 等13个样式，CJK 区间用中文字体、其余保持原字体；卸载一并删除字体/覆盖层。
- **边界**：BrokenSky 本轮仅完成重新提取/apply/字体复制，**未重跑 H 真机/无 OCR**；TheHeroine 回归未跑；隔离 artifacts selftest 曾因夹具相对路径失败，主代理最终仓库根 Debug selftest **1440/1440 PASS**（含全部 Ren'Py 断言，包括卸载同时删字体）。报告 `docs\evidence\renpy-body-verify2-2026-12-21.md`、工具 `tools\compat-renpy-verify\`。

## 2. Unity 提取深化 + XUnity 后端/安装修复；Bastion 警告正文限制查明
- **UnityAdapter.cs**：扫描 `*_Data/levelN`（Bastion警告正文/菜单在level0等）；TMP 富文本先剥标签判自然语言、原文保留标签；短 UI 白名单+格式规则；TMP/Shader 属性/字体/对象名/emoji噪声过滤；跨文件去重；Mono短UI白名单。Bastion 新 extract **226条**（旧640；旧约500噪声）：警告富文本365字符完整1条入项目、Continue/Quit/New Game/High Scores/Gallery/Credits/Display Mode:/Full Window 8菜单直接命中；SourceLang=en。
- **Cli.cs/UnityXUnity.cs**：Extract 新建项目时显式写 SourceLang（--from优先；Unity 用 TextFilter.GuessLanguage），修掉新项目默认 ja；旧 ja 项目 Import 安全纠偏为 en（仅 Unity+空/auto/ja+≥20拉丁+0 CJK）；保留其它引擎/library/Apply改动。A Small Village 回归新 extract **100条/87唯一**（旧 raw121），**六菜单 NEW GAME/CONTINUE/SETTINGS/SCENE GALLERY/CREDITS/EXIT 全部直接命中（旧0）**；Language/English/Option B/C/QUICK LOAD/BASIC SETTINGS/CG GALLERY/BGM Volume 等找回；仍缺 `1. Empty`、`1280 x 720 @ 60Hz`（可走运行时缓存回填路径）。
- **Bastion XUnity 真机（隔离Debug，新后端18771）**：主菜单继续 OCR 到 `【GT译】New / The looming shape… / High Scores / Gallery / Credits` 测试标记；**18+警告标题+正文仍全英文**。根因实验：警告富文本已完整入项目；XUnity只向后端请求 `Attention!` 与 `v6d`，正文5句从未请求；把 Attention!+正文5句纯文本key写静态表后 Attention! 不再请求（静态命中）但画面仍全英文 → **XUnity5.6.1 对 TMP1.4.0 的 SetCharArray(int[],int,int) hook 失败/启动首场景富文本替换路径不可用**，需新版/补丁 hook 或离线本地化；非词典/导入/缓存遗漏。Logo `Bastion` 全过程无请求/资源无独立标题字符串，判定图片/Sprite美术Logo不可文本翻译（未纹理解码）。
- **安装/后端**：`XUnityInstallCommand` 首次 `--from` 自带XUnity时改述“XUnity：已随 BepInEx 一并复制安装完成”（不再误导已装跳过）；`XUnityBackendServer`+`XunityServeCommand` 增加命中/未命中 FIFO 队列 `TryTakeHit/TryTakeMiss`，CLI逐条打印不再500ms采样漏行，保留累计/200/LastHit语义。`SelfTest.Unity.cs`/`SelfTest.XUnity.cs` +10断言；主代理最终 Debug selftest **1440/1440 PASS**。
- 未验：未进 Bastion New Game 后剧情长对白；测试译文为标记非真实语义；未人工目检；未在最终H重放。报告 `docs\evidence\bastion-xunity-deepen-2026-12-21.md`。

## 3. Electron：关闭游戏后不回主窗 P0 修复（Sunmeadow Ranch 真机）
- **旧版复现（H1.87.24）**：注入运行独立窗口1600×900正常，WM_CLOSE游戏窗后gameGone=1711ms/overlayGone=1711ms但 **mainForeground=-1**（主窗始终没回前台）。
- **修复（`src\GTBox.App\ElectronHostController.cs` +3行）**：`OnOverlayClosed` 调用 `NativeHostWindow.ReturnShellToFront(_overlay)`。
- **修复版Debug四路真机**：
  - WM_CLOSE游戏窗：gameGone=1655ms、overlayGone=1655ms、**mainForeground=1655ms**、主窗可见前台、residual=[]。
  - 真实鼠标点悬浮按钮→结束游戏→确认框「结束游戏进程？」→overlayGone=0ms/mainForeground=0ms，Electron主+GPU+utility+renderer 4进程全退 gameGone=855ms、residual=[]。
  - 关闭工具栏：按设计仅断开CDP、游戏继续运行（确认文案已说明），overlayGone=0ms/mainForeground=0ms；脚本清理后0进程，非残留。
  - overlay自身WM_CLOSE：overlayGone=3ms/mainForeground=3ms，游戏按设计继续；脚本清理后0。
- **画面/CDP**：独立窗口 PrintWindow+CopyFromScreen 1600×900；加载页→标题欢迎页 OCR `A GAME BY CHUNCHUNMARU DEV · v0.38.2 / SUNMEADOW RANCH / Support on Patreon / Continue`（非黑/白）；CDP `/json/version` Chrome/130 Electron/33.4.11 SunmeadowRanch/0.38.2；`/json/list` 1 page `app://game/game.html?campaign=sunmeadow-ranch`；Runtime.evaluate 只读 title/readyState/htmlLen≈443k/canvases=33/bodyText与OCR一致；本轮空库 `__gtboxStats=NO_GTBOX_STATS` 未验翻译注入。
- 未验：Continue后实际游玩、翻译统计/截图按钮、`--electronhosttest`、最终H安装版未重建（修复版为隔离Debug）。报告 `docs\evidence\electron-sunmeadow-2026-12-21.md`，证据 `docs\evidence\electron-sunmeadow\`，工具 `tools\compat-electron-sunmeadow\`。

## 4. Godot GoingFlat：选简体中文后中文实际显示已证
- 1.87.24新run-copy：zh_CN.json 21388键/21357标记、en.json 0标记；实际启动round28隔离副本（563×1011、独立APPDATA、PrintWindow+WinOCR）真实穿过年龄→CONTENT NOTE→更新说明→主菜单→Language（等滚轮停稳后按简体中文BOX点击）→约4秒后设置页 OCR到 `汉化测试文本：Language / 汉化测试文本：Back`（cjk17，2x裁剪同样识别）；点Back回主菜单多项 OCR `【中】汉化测试文本：New game / Saves / Settings / Desk mode / Language / Quit / Support on Patreon / Patreon`（cjk70/69）；再进Language仍中文。**无需重启、无需改zh_CN语言名/无缓存问题**，中文可显示非方框；验证的是确定性测试标记，不是真实译文质量/长文排版。Windows OCR把`【中】`形近识成`〖中〗/〔中〗`，但“汉化测试文本”稳定读出，en-US不认中文。
- 回归（新Debug CLI）：Sachiko run-copy8文件657处启动1360×795 title中文测试标记/WM_CLOSE0.5s；Mobhent7987/8693（少706未加warn）启动1616×939/年龄英文/关1.0s；BDCC构建210处但启动34s内无可见窗未证；Byte复用修复副本经旁置DLL/data到DesktopPets→EULA Menu/关1.0s；selftest Debug1430/1430（由本任务代理跑，主代理整合后总1440）。
- 报告 `docs\evidence\godot-i18n-goingflat-verify-2026-12-21.md`、证据目录同名；工具 `tools\compat-godot-i18n\drive_goingflat_lang.py`。

## 5. MZ回归复核（H1.87.24真机）：Mogitate不是回归
- 1.87.23回归中Mogitate luma155/1536色但整窗OCR空疑回归；实测结论：stretch shim按设计把无NW插件MZ canvas从1.87.22的816×624居中变成**1074×822水平居中（等比系数1.3173）**；canvas内平均亮度均≈181.8（同帧），H1.87.24四帧(t+37/54/66/81s) luma155.3–155.5/colors1526–1539稳定无裁切/错位/闪烁；整窗OCR在t30部分、t45–75空，但**裁剪菜单区(x900..1100,y465..770)直接OCR四帧全部得到“重新开始/继续游戏/选项/回想模式/阅读我”**，canvas×2或缩回816×624也可识别→是整窗OCR对放大布局漏识别，不是等待晚/画面缺失；无需代码修改。
- H1.87.24真机顺带：NTR Hunter标题OCR正常/luma100.23/dark.1271/colors927-944/0 ReferenceError，关宿主830ms回前无残留；连公主三帧canvas1028×822居中完整/无裁切，关1717ms；PokeBreeder t40截图SHA与修前完全一致未二次缩放，关670ms。Abyssal/MV/Twine本轮未重跑。报告 `docs\evidence\mz-recheck-1.87.24-2026-12-21.md`，工具 `tools\compat-mz-recheck\`。

## 6. Godot clean-room 原生桥 POC M4（实验，未进产品）
报告 `docs\evidence\godot-native-bridge-m4-2026-12-21.md`，源码 `experimental\godot_bridge\`，证据 `tools\compat-godot-native\evidence\m4\`：
- **第二个版本桶 Godot4.7.2 Mobhent**：clean-room 静态定位 Label::_bind_methods RVA0x188c0a0→Label::set_text RVA0x18911d0；双桶DLL按exe名+映像大小+入口字节校验选中4.7.2；真实隔离副本捕获 `CHAT/GALLERY/FEED/CHAPTERS/SAVES/Nothing opened yet/免责声明` 等文本；72捕获/72消费，丢包0。
- **4.7.2可见中文回填**：免责声明中 `All characters are fictional...` 替换为`[GTBOX-472] 所有角色均为虚构且已成年。如有雷同，纯属巧合。`；RapidOCR基线英文两行→修后同位置识别`[GTBOX-472]`+整句中文，其余英文/Continue/Exit保持；81捕获/81消费/applied1/存活卸载。
- **高频与内存复用**：每映射槽缓存1个自建Godot String并复用，卸载停止世界阶段归还本桥初始引用；95秒真实Mobhent时钟/日期每秒更新：**315次调用、271次实际替换**，pinned_allocations=2/pinned_reuses=269/release_decremented=2/left_to_engine=2，drop/unconsumed/坏事件0，Hook均值13.86µs/最大62.9µs，挂起64线程后卸载存活；运行中内存单点值不作泄漏曲线，主证据是分配/复用/归还计数。
- **本地映射文件 `--map-file`**：UTF-8每行`原文=>译文`，#注释/空行/BOM/最多8条，写入自有共享内存配置；已用于Mobhent压力与pone4.6回归（Auto→自动档，182捕获/applied1/存活卸载）。仍启动时加载，非运行中热更新、非真实Provider/网络。
- 边界：仍只覆盖`Label::set_text`两个精确版本桶(4.6.0 pone/4.7.2 Mobhent)，未做Font::draw_string*/4.7 RichTextLabel；4.7.2中文截图来自缓存优化前首版DLL，最终缓存版经过315/271压力与4.6回归；无产品接线。最终二进制 DLL SHA `68AED992…CEFF8D`，injector `5983C485…7E3952`。

## 7. 最终交付（待构建补齐）
- 版本1.87.25；Debug构建0错误；主代理仓库根全新隔离数据 selftest **1440/1440 PASS**（round29-selftest-debug/logs selftest-20261221-231757.log）；待Release/Setup/H安装/H selftest/UIA冒烟/commit/dist补记。


## 8. 最终交付记录（2026-12-21 23:39）
- 代码提交 `3fd6718958a42558900e394ea0557c55c2180599`（1.87.25，干净树构建），docs收尾提交后续补记。
- Debug 1.87.25+源码构建0错误；仓库根+全新隔离数据 selftest **1440/1440 PASS**（selftest-20261221-232325.log，round29-selftest-final）。
- H 安装版（Setup来自干净3fd6718）GUI/CLI **1.87.25+3fd67189…**；H selftest **1439/1439 PASS**（selftest-20261221-233630.log）；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round29-uia-smoke-H18725）；H库仍 **80条/失效0**。
- 产物：GTBox-1.87.25-Setup.exe 250,869,896B；zip 278,774,919B；两处dist保留 **1.87.24/1.87.25**；dev/main+主仓库clean。**1.87.19–1.87.25均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机验证均为隔离Debug/隔离副本/独立数据；最终H只做H selftest+发布UIA冒烟，未逐款在最终H重放Ren'Py/Electron/Bastion/GoingFlat等。未验项见§1–6与各报告。
