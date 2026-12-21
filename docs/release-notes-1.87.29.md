# GTBox 1.87.29 更新说明（新导入游戏兼容性第 9 轮 / Round 6，ponytail）

本版完成 Round 6：Electron 世界逐字 span 旁白用**只读字幕覆盖层**首次可读中文并真机推进7句；ponytail-review 发现并修复3个实测P1（Electron inline拆译被覆盖、Unity XUnity反斜杠转义、Ren'Py仅ui/runtime项目无CJK字体）；Ren'Py H1.87.28回归通过；LonaRPG“固定12s+稳定2s”候选不通过已回退（P0仍未关闭）；H库3个未测样本无并发复测全部通过（覆盖52已测/8部分/20未测）。仍为本地版本，未push/Release/签名。

## 1. Electron：Luminati逐字SPAN世界旁白只读字幕层（首次可读中文）
（ponytail最小：仅`RuntimeInjection.cs` +69行 + `SelfTest.Injection.cs` +1断言；未改游戏JS/canvas/ElectronAdapter）
- **只读JS分析**：`engine-BEE8ngog.js` dialog `_buildInto` 一次性建 `<span class="lu-c">`（空格为文本节点，词包`.lu-w`）；`_revealNext/_completeLine` 只 `classList.add('is-on')`；`_setLine` 清空`_textEl`重建全部span；`_finishClose`清空文本。实测t+180ms spans68/on0，t+1100ms on68/68。
- **实现**：只对`#luminati-ui .lu-dialog.is-open .lu-dialog__text`取完整`innerText`精确查词典；命中则在我们自己的 Shadow DOM 覆盖层`#__gtbox_type_overlay`（挂documentElement、pointer-events:none、深色底金字，覆盖原文文字rect并夹视口）显示整句译文，**完全不动原字符span/类/typewriter推进**；随换句/关闭/`__gtboxSetEnabled`显隐；`__gtboxDispose`移除host；stats新增`typewriterHits/typewriterOverlay`（hits每新句+1，不按字符灌水）；`shortcut:`注明仅`.lu-dialog__text`整句，不含ask/选项/说话人名/toast。
- **真机Debug app-r6（H1.87.28+改动）+21键种子**：
  - 标题hits19/选择hits26全中文且overlay不显示；真实按Space后line1 OCR zh=`【GT测试】五年来，伊森在城市工作——远离家乡，远离妻子克莱尔。`（en OCR仅`Sunmeadow Ranch`，无英文旁白）；line2/3各整句中文OCR；同时原DOM `text`仍是英文原句、firstSpan仍`<span class="lu-c is-on">T</span>`、on数line2 4→28→70、line3 74→86（typewriter正常）；hits 26→29→30→31、twHits1→2→3→4。
  - toggle off/on：overlay display none→block、twOverlay false→true、hits31/twHits3不重复计数。
  - 连续真实Space10次推进完整intro：line1/2/3/4/5/7有词典→中文overlay（twHits1→6、hits29→34）；line6 `...The farm looks just like I remember.`无键→overlay自动隐藏保持英文；第10次后对话自然关闭 `lu-root lu-root--story`、spans0、overlayDisplay=none、twOverlay=false，自由HUD出现（OCR zh阳光牧场/你的农场/旋转镜头/缩放/日志/存档/读档/日历等；HUD数值Mon·Spring1/Stamina/Feed/Water/Go inside…未映射仍英文，可后续加词典）。
  - DeepProbe line2：exception0、Log.entryAdded0、console仅游戏侧2条info/warning。关闭：`round6-overlay` WM_CLOSE PASS gameGone1805/overlayGone1805/mainFg1163/residual0；`round6-advance` gameGone1653/overlayGone1653/mainFg1071/residual0（末检OBSERVED因外部游戏B.0.10.4.1于t+9073抢前台，extra2s主窗回前）。
- **边界/未验**：仅覆盖`.lu-dialog__text`整句，不含ask/选项/说话人名/toast；覆盖式非并排双语；关闭动画~320ms可能短暂滞留；endgame按钮本轮未重跑（上轮PASS）；未做不同分辨率/真实译文质量。报告 `docs\evidence\electron-typerwriter-2026-12-22.md`。

## 2. ponytail只读代码审查：3个实测P1已全部修复，P2留待下轮
审查报告 `docs\evidence\ponytail-review-18728-2026-12-22.md`，证据 `tools\ponytail-review-round6\evidence.txt`（ponytail-review / 无产品改动；P0无）。
- **P1-A Electron RuntimeInjection.walkInline拆译被同步applyNode覆盖（已修）**：HEAD实测 `Play now <b>Patreon</b>` 且词典含整句→原应`现在开始支持 Patreon`，实际被片段覆盖成`立即 Patreon`。修复：inline区块新增`inlineOwned` WeakSet；applyNode见inlineOwned启用时直接返回；关闭按orig还原、重开由walkInline重拆；同时walkInline支持锚点词自身词典译文（整句译文不含原文token但含`dict[norm(token)]`时用该译文定位并替换内联元素文字、保留`<b>`）。真实Node假DOM跑真实生成脚本**16/16 PASS**（T1整句正确、T2 `Click <b>here</b> to continue`→`点击这里继续`、换行/toggle/`<b>`保留；同harness旧脚本6 FAIL复现→修复PASS）；真实Electron DOM（app-r7+冲突种子）：`【GT测试】在 <b>【测试】赞助平台</b> 关注开发进展…`无`【P1冲突】`，bold=`【测试】赞助平台`，off还原英文/ bold Patreon；标题/版本行等仍中文，OCR确认中文；WM_CLOSE PASS 1458/1586ms residual0；自测+2。
- **P1-B UnityXUnity反斜杠转义（已修）**：旧`Escape`未先转义反斜杠→尾部`\`键Export→Import丢失，含`\=`键切错。修复：`Escape`先`\`→`\\`再换行→`\n`、`=`→`\=`；`Unescape`支持`\\`→`\`（单遍互逆）；`TrySplitEntry`成对跳过逻辑正确（`\\=`=转义反斜杠+分隔符，`\\\=`=key字面`\=`）仅更新注释。实测修前CLI导出2条只回1条且`Has \`丢失→修后2/2还原`Has \`→`译\`、`two\\`→`贰\\`；+5自测（尾单/双反斜杠、含反斜杠+等号、字面`\n`、真实旧缓存Bastion3行/A Small Village45行Import/Purge/Export旧缓存0B且真译文保留）；A Small Village六菜单仍直通。报告 `docs\evidence\xunity-escape-fix-2026-12-22.md`。
- **P1-C Ren'Py仅ui/仅runtime项目无CJK字体/未定义_gtbox_wrap_font（已修）**：FontGroup/_gtbox_wrap_font/input_prompt样式从AppendSayFilter移出为独立`AppendFontFallback(sb)`，在PlanForProject任何非空say/ui/runtime组合均先于say/runtime无条件调用一次（不再依赖say>0、不重复）；生成脚本用`try: _gtbox_string_types=(str,unicode) except NameError: _gtbox_string_types=(str,)`，Text/prompt/_gtbox_wrap_font三处isinstance统一用该类型元组（Ren8行为不变，Ren7/Python2 unicode可匹配）；+8组合断言（say-only/ui-only/runtime-only/ui+runtime/say+runtime/全组合/empty/Python2）。真实Ren'Py8.3.4 harness：runtime-only apply rc0 3107B hasFontGroup/hasWrapFont=True/order正确→真实运行编译rpyc2712B、主菜单OCR `第 九 章 9 ． 2 ， 测 试`纯中文无方框/traceback；ui-only apply rc0 1866B hasFontGroup/strings=True、真实运行编译rpyc2234B到主菜单无traceback/errors（具体History/Preferences标签未OCR命中，仅证启动/编译/字体生成）；完整Wife重新apply rc0 8,473,110B、def _gtbox_wrap_font恰1次、observed主菜单中文前缀正常；卸载删rpy/rpyc/font、scripts.rpa哈希50AC80…41A049一致。报告 `docs\evidence\renpy-fontgroup-fix-2026-12-22.md`。
- **P2剩余（本轮未修，记录下轮）**：①UnityAdapter新噪声规则过宽，harness实测误删`Press X to continue.`、`Press Z to interact with objects.`、`Visit example.com for more information.`、`Attack Enemy`、`Plan B failed…`、`Do you know what e.g. means?`、`She graded it a C yesterday.`；建议限制单字母/点号/TitleCase规则到短对象名，放过句子，加必须保留用例。②XUnityBackendServer `_hitHistory/_missHistory`仅CLI消费，GUI路径RuntimeTranslationPrep不drain→单会话累积（5请求排2hit3miss，再200未命中queuedMisses=203）；建议有界512或显式opt-in。③GodotRunCopy旁置递归复制无大小/数量上限（大截图/存档/mods可能撑爆磁盘/耗时，未实测）；GodotPatchStats把Excluded计入FilledTotal（旧问题）；Generic `.md`扩展死代码、Apply重过滤options不一致、InspectI18n重复扫描。④Electron历史常量折叠已在本轮修（仅JS代码区，不再折HTML属性`id="app"`；真实extract15698→15689，剔除9条旧误折残句如Harvest warm/Good morning…/THREE. etc；有效版本行/旁白保留）。证据/报告见上。

## 3. 合并集成与回归（主代理）
- Round6最终代码含上述Electron/Unity/RenPy P1修复及H1.87.28已过改动；全量Rebuild Debug0错误；仓库根+全新隔离数据 selftest **1468/1468 PASS**（round33-selftest-debug/logs selftest-20261222-055724.log）。
- Ren'Py H1.87.28回归（task121，报告`docs\evidence\renpy-regression-18728-2026-12-22.md`）：TheHeroine H1.87.28真机extract1261/apply对白1135/UI112→主菜单/开始→正文`（实测）雨点落在青石街面上…`+属性栏/快捷栏/observed`岁月荏苒…`，原SourceHanSansLite正常无方框无traceback/errors/关2934ms残留0；BrokenSky H1.87.28真机extract21841(message20709/choice755/ui121/runtime256新增皆角色属性资料面板静态字面量，debugEq0/路径噪声0；原say/menu/UI条数不变)/apply对白15498/UI113/屏幕常量255→NOTICE中文前缀/主菜单Start→角色名say `Wistala 〖实测〗Hi! I'm Wistala…`等H observed三行清晰/无traceback/关3057ms残留0；Wife H在05:07被其他代理占用，改用同HEAD隔离Debug宿主：Chapter9.2Beta中文前缀/名称提示中文+Cassandra/正常say仍中文/关3070ms残留0（明确非H安装）；三游戏`renpyoverlay --remove`删rpy/rpyc/font、gtbox文件0；BrokenSky29rpy哈希差异0、TheHeroine archive.rpa/SourceHanSansLite.ttf/script_version/exe差异0、Wife scripts.rpa哈希一致。代理自测1450/1450（旧树；集成后1468）。
- 其他：Lona候选及库复测见下。

## 4. LonaRPG嵌入间歇停滞：固定“12s+稳定2s”候选不通过，已回退；P0仍未关闭
报告 `docs\evidence\lonarpg-embed-fix-2026-12-22.md`；`NativeEmbedSession.cs`/`SelfTest.EmbedDisplay.cs`已回退到HEAD（diff为空），未进入本版。
- 候选实现：窗口出现后≥12s且rect/style稳定≥2s再嵌入；自测1453/1453含2新断言。真机隔离Debug Lona：
  - fix-r1 嵌入t+13.26（等待12.2s/稳定5.3s），CPU停0.75s/WS35.5MB贯穿t20→90；
  - fix-r2 嵌入t+13.04（12.0s/稳定7.3s），CPU停0.69s/WS35.1MB贯穿t20→55+；
  - fix-r3 嵌入t+12.83（12.1s/稳定9.6s），CPU0.84→4.64s缓慢爬升、WS35→95MB，t90仍LOADING（未冻结但极慢，控制台继续打印脚本/数据加载）；
  - fix-r4 冻结CPU0.77s/WS39.1MB t90 LOADING；r5 t62仍LOADING（CPU2.44s/WS96MB中止）；r6未跑。
  - **5轮无一到标题**，对照同负载裸启bare-2正常到标题（t50.37首亮 luma61.93/colors285；t66标题菜单）。
- **新根因线索**：裸启bare-2也有正常静默期（t7.49变640×360后CPU0.64→0.69s/WS35~36MB持续至t17.21；**t21.31自切1926×1100后才加速**并t50.37到标题）。候选t12–13嵌入把静默期误判为稳定就绪→冻结/慢爬；固定12s不可靠。
- **下一步方向（未实现）**：等游戏明确离开静默期（CPU活动度持续>20–25%单核/CPU时间明显增长）或此类大工程先保持外部窗到标题后嵌入；仍需多轮A/B+rux/sayoko/HeNTeRia回归。未执行回归（按要求立即停止），不宣称其他引擎无影响。P0未关闭。

## 5. H库新3样本无并发复测：全部通过，Portals Of Phereon旧P0候选撤回
报告 `docs\evidence\library-coverage-triage6-2026-12-22.md`，覆盖清单更新为 **已测52 / 部分8 / 未测20**（tools\compat-library-triage5\coverage.md）；H1.87.28+c290582真实版，无并发干净轮：
- **Portals Of Phereon — PASS；旧1.87.27≥27s近黑候选在1.87.28未复现，撤回为版本差异**。H长采样t10–110（8时点）：嵌入UnityWndClass1264×711/1.7778，子窗均meanLuma37.60/std20.81/**455色**，OCR完整中文免责声明“本游戏仅限成人游玩…满18岁…退出游戏/开始”；8帧PNG同SHA256 `4D8DA915…`(静态免责声明页)；全程Responding=True、CPU3.89→3.94s、WS470.1→239.9MB、线程106→103；foreground各时点仅本游戏/本H/foreignGtbox=[] 8/8；关闭1473ms、returnedToMain=True、foregroundAfterIsOwnPid=True、残留0。裸启同参数(-screen-fullscreen0 -screen-width1264 -screen-height711)窗口1280×750客户区1264×711，t≈8s中文免责声明luma37.21/402色至42s稳定；禁Doorstop副本(只改副本doorstop_config.ini enabled=false，备份.task120-orig)裸启t≈14s正常中文免责声明36.96/451色，H干净r2 t10–34嵌入1264×711/luma37.60/449色/中文免责声明/四帧同hash/关1651ms回主窗/无残留；r1禁Doorstop一度灰屏+H并发污染作废不作结论。未做1.87.27→28代码A/B，只定性未复现。
- **Mother's Lessons — 无并发干净轮PASS（仅到主菜单；翻译未验）**：新副本H PID41336/游戏PID37748嵌入UnityWndClass1264×711；t8/t16过渡，t24/36/50稳定菜单 luma69.48/69.60/69.49、495/489/494色，OCR `V1.0 (ENG) Mother's Lessons…开始 加载 画廊 制作人员 退出 仅限成人/版权所有`；全程Responding=True、CPU0.72→6.83s、WS114.7→343.8MB；foreignGtbox=[]/fg仅本游戏或本H；关983ms回主窗/ownPid/残留0。注意菜单中文裸启也存在，不能归因H翻译；预装XUnity是否生效未验；未点正文。
- **The Lust Voyage v1.04 — H首次干净注入PASS（到英文主菜单；未翻译/未点Start）**：干净r2 H PID49312/游戏PID37580嵌入UnityWndClass1264×711；t8/t16过渡；t24/30/36稳定英文主菜单 luma70.66/70.50/70.74、643/628/624色，OCR `Language: English / Start / Continue / Gallery / Config / Credits / Quit / ©2023 NTRMAN`；全程Responding=True、CPU0.73→6.34s；foreignGtbox=[]/fg自身；关975ms回主窗/ownPid/残留0。r1被外来调试GTBox污染作废。
- 未验：仅免责声明/主菜单，未点击/存档/缩放/游戏内翻译；无人工目视（OCR+像素+哈希+进程）；library5本轮0残留。

## 6. 最终交付（待构建补齐）
- 版本1.87.29；主代理集成Rebuild Debug0错误、仓库根+全新隔离数据 selftest **1468/1468 PASS**（round33-selftest-debug/logs selftest-20261222-055724.log）；待Release/Setup/H安装/H selftest/UIA冒烟/commit/dist补记。


## 7. 最终交付记录（2026-12-22 06:16）
- 代码提交 `fc08fd96c67415f356e8e1133943cad10d38ef0e`（1.87.29，干净树构建）；docs收尾提交后续补记。
- Debug 1.87.29+源码构建0错误；仓库根+全新隔离数据 selftest **1468/1468 PASS**（selftest-20261222-060226.log，round33-selftest-final）。
- H 安装版（Setup来自干净fc08fd9）GUI/CLI **1.87.29+fc08fd96…**；H selftest **1467/1467 PASS**（selftest-20261222-061316.log）；H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round33-uia-smoke-H18729，一次通过）。
- 产物：GTBox-1.87.29-Setup.exe **436,563,425B**；zip **476,900,967B**。安装包继续增大（上版384.8MB），原因是publish把`docs/evidence`全部原始PNG证据打包，本轮新增Electron round6/7、M7/最近库证据等共约51MB；功能二进制正常。已连续两轮记录该膨胀；建议下轮把开发证据从发布包排除或压缩（尚未改publish，以免超范围）。两处dist保留 **1.87.28/1.87.29**；dev/main+主仓库clean。**1.87.19–1.87.29均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮真机均在隔离Debug/隔离副本/独立数据/H1.87.28上完成；最终H1.87.29只做H selftest+UIA冒烟。Electron typewriter overlay真实会话/patch后inline真实DOM与RenPy runtime-only真机均为隔离Debug（含最新源码），非H1.87.29安装版；Lona候选已回退未进本版；P0间歇停滞未关闭。清点仅剩外部隔离Mobhent pid31476的已退出壳（HasExited=True/Threads0），无GTBox/Game/注入器活动窗口。
