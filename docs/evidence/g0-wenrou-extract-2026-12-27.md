# G0/G5 温柔妹妹：H1.88.1 产品 CLI extract 实测（2026-12-27，Round139）

- 背景：沿用`docs/evidence/g0-wenrou-pck-probe-2026-12-27.md`已证实PCK未加密/Godot4.6.3；本轮用H1.88.1安装版`gtbox-cli.exe extract --game <温柔妹妹原件目录>`做**产品提取链路**实测（GTBOX_DATA_DIR隔离到audit`r140-wenrou-extract\data`；未复制/新建游戏；未启动游戏；未测魔女；用户新规则允许直接改原件，若备份仅在游戏文件夹内；本次未做任何备份）。
- 结果：exit0；stdout/audit `extract.stdout.log`：
  - `正在提取：[RPG.官中] 温柔妹妹的调教拍摄记录（Godot）`
  - `扫描 654 个资源（pck 内共 18873 个文件），提取 4103 条`
  - 资源按文件列出脚本/资源条目（.gdc/.res/.scn/.json等；例script/manager/schedule_manager.gdc68条、slot_machine/assets/reactions_zh.json98条、script/tool/dev_console_commands.gdc100条）
  - 警告：`检测到标准Godot编译翻译表（8个.translation/.remap）：运行时读取编译后的翻译资源，i18n/*.json源表只用于导入，纯文本回写不会在游戏生效；标准Godot编译i18n纯文本安全副本不可用，已跳过i18n表提取（需原生桥/重新编译方案）。`
  - 警告：pck来源exe内嵌，Godot4.6.3/pck v3；扫572二进制资源+82文本文件，其中i18n译文表单独处理（收下0条）。
  - 警告：Godot写回——文本条目与i18n语言表可重打包；.scn/.res只能定长替换（译文不能比原文长）；内嵌exe的pck会整体重写exe（写前自动备份）。
- 项目落盘：CLI在游戏目录新建`[RPG.官中] 温柔妹妹的调教拍摄记录.zh-CN.gtbproj`（**新文件1,836,230B；2026-12-27 18:26:20**）——不是audit data目录（audit`data\projects`为空）；原件目录由3个文件（不含save）变为新增该gtbproj；`優しい妹の調教撮影記録.exe` SHA-256前后一致`11FCAE6F5523293492FB9B9E1E1038DF65DA11EE343B3E232F91033365F808C1`，APK/修复说明/原save目录时间未动（未读写save内容）。→用户允许直接改原件；本次仅新增提取项目文件，未改EXE/APK/原资源；未创建备份到H/audit外层。
- 只读检查新增gtbproj JSON：FormatVersion/Revision等；`Segments`共**4103**（与CLI摘要一致）；Original非空4103、其中含CJK3585；Translated全部为空（0）；样本如“开始音频/伴随音频/确定要花费”等来自脚本/资源标签（已含中文，源文本并非纯英）。
- 含义：温柔妹妹官方中文主要存在于**8个编译后的.translation/.remap**（如lang.zh.translation、ui.zh.translation）及已中文化的二进制资源/脚本文本；GTBox产品extract能成功扫描并提取4103条可识别文本，但**纯文本回写/i18n JSON对编译翻译表无效**，会被明确警告并跳过（i18n0条）；要汉化/替换官方翻译文本或改中文某语言表需重编译/原生桥（G2.3）或改源后重新导出；G7字体：项目已用自定义FontVariation（ZLabsBitmap_12px_CN/HC/JP、ChillBitmap_16px.ttf、pixel_cn.ttf等），本轮未运行/未显示验证。
- 证据：`docs/evidence/g0-wenrou-extract-2026-12-27.md`、audit`r140-wenrou-extract\extract.stdout.log`（58,476B）、审计日志`data\logs\gtbox-20261227.log`（89B）；原件新增gtbproj仅列路径/大小/摘要，未复制大文件进仓库。
- 未验：未运行游戏/未验证中文实际显示/未验证译文写回/重打包；未用`audit`/`translate`；不将提取成功等同于可翻译回写成功；未改产品代码/未commit/push（Lead归档文档除外）；未测魔女。
