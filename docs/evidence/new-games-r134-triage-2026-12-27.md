# 新导入样本只读 triage（2026-12-27，G0/G5）

- 方法：只读目录/文件头/PCK尾记录/已有文档；**未启动任何游戏、未提取/翻译/复制/改原件/H数据**；不测魔女。

## 温柔妹妹的调教拍摄记录（首次triage）
- 真实路径：`E:\Other\Game\F95Zon\GoDot\[RPG.官中] 温柔妹妹的调教拍摄记录`（目录名GoDot，含官中标注）。
- 文件：`優しい妹の調教撮影記録.exe` 403,324,464B（唯一PC exe）；`[安卓]温柔妹妹的调教拍摄记录.apk` 269,126,892B；`修复说明.txt` 74B（BUG修复：轮奸事件不触发，仅内容提示）；`save\`目录。无独立`.pck/.rpa/assets/www`顶层文件。
- 引擎线索：PE exe尾部12字节 `[u64 size=298,688,036][GDPC]`，嵌入PCK起始偏移104,636,416；PCK头`47 44 50 43 03 00 00 00 04 00 00 00 06 00 00 00 03 00 00 00 02 00 00 00 70...`→magic GDPC，pack format=3，version字段4.6.3，pack flags=2，file_base=0x70；**强线索为Godot 4.6.3（嵌入PCK，约285MiB，flags=2需GTBox解析器核验加密/相对基址）**。前2MB未找到明文字符串；尾记录确定。
- 状态/风险：官方中文版（目录+中文README线索，未运行验证正文）；已有`save`目录（未读写，未查看内容）；APK仅列文件不分析；**未用GTBox Godot适配器实测**→需下一步在隔离副本用现有`pck`/`extract`/`godotoverlay --check`（不启动原版；用户规则如需备份仅游戏文件夹内）确认flags2是否加密、4.6.3支持与字体缺口；若加密仅能native桥/OCR（G2.3/G7）；本样本含成人内容仅作技术兼容样本，不测试内容。
- 证据等级：只读静态/文件头，强引擎线索；无运行证据、无中文显示/提取验收。

## 其他新导入样本矩阵（依据已有报告/audit，不重新运行）
| 样本 | 引擎/版本线索 | 已知状态 | 未验/下一步 |
|---|---|---|---|
| Kingdom of Collars | MZ/NW.js0.48.4/Chromium85 | GTBox项目18262条(3/18262已译)；MZ CDP产品路径真实会话/真实GUI通过（标题3词OCR中文），engineHits3；作弊F8面板注入真实通过（未实玩） | 全量翻译/长文本/字体/多轮冷热；真实GUI作弊文案已验（.94原始证据） |
| Going To The Caves NTR | MZ/NW.js0.48.4 | 6320条英文；MZ CDP产品Core会话通过（OCR新游戏/继续/选项；engineHits3）；作弊CDP试点（不写plugins.js）通过标题级 | 同Kingdom；真实GUI仅Kingdom；全量/字体/多轮 |
| SRankBreeder 6.5 | Ren'Py自带schinese/korean | 10,828英文源；自带schinese约40文件/3.1MB，非纯英→中；修复CLI新工程路由可用于导出/overlay | 自带中文 vs native对比/字体；`renpyoverlay`已支持新gtbproj |
| 播种狂魔 | MV中文已汉化 | 25,655条(合并17,031)，97.5%CJK；自带`.gtbox/cache`中文未并入新项目；有插件命令/日文音效标签噪声 | 中文回归/字体/插件命令；不把已汉化当英→中验收 |
| 借金天国 / HakoniwaHaremColony 1.0.1 | Godot（PCK加密线索；Hakoniwa Godot4.7.1） | PCK加密 extract exit2；外置cache中文CLI不识别 | Godot原生桥/OCR边界（G2.3/G7）；不改原件包 |
| 温柔妹妹的调教拍摄记录 | Godot4.6.3线索（嵌入PCK flags2） | 本次只读triage；官中线索；未运行/未GTBox解析 | pck/extract/check确认加密与支持；字体/OCR边界 |

## G7字体/缺字后续优先建议
1) Godot 4.x：ThemeDB fallback/自定义字体覆盖/图集/位图字；印刷/加密PCK样本（借金天国/Hakoniwa/温柔妹妹）走native桥或OCR兜底；先做兼容审计。
2) MV/MZ/Electron Canvas/CSS字体fallback/中文度量/裁切：目前Kingdom/Caves标题中文可显示，但全量动态文本、半角假名/符号/生僻及长文本裁切未验收。
3) RGSS/Win32字体替换（Font.default_name/HFONT/DirectWrite）仍空白。
4) Unity TMP已有Noto动态fallback真机（H1.87.95）；UGUI/TextMesh动态字体、其它Unity/TMP版本、真实设置页/剧情待验；Ren'Py8默认宽字库已做，7/其他字体待验。
5) 缺字探针、布局度量工具已存在`tools/compat-font-r127`，后续每引擎门禁复用。
