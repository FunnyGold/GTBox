# GTBox 1.88.1 更新说明（Round138；本地构建，未 push/未 Release）

## G7：内置字体缺字探针 `fontprobe`（只读诊断）
- 新增`gtbox-cli fontprobe --font <ttf|otf|ttc> [--text ... | --text-file <UTF8> | --sample]`：按Unicode码点去重读取cmap，报告有字形/缺失/无法判断数量及缺失码点（含增补平面）；退出码0全有字形、2有缺失/无法判断、1参数/字体读取失败。内置样本覆盖常用/生僻汉字、标点、假名、符号、emoji、占位符。
- 实测Noto Sans CJK Regular系统字体内置样本：60唯一码点/54有字形/缺失6（U+20000、U+2A6A5、U+2714、U+1F600、U+1F3AE、U+25AF）；提醒Noto并非emoji/所有ExtB全覆盖。只读诊断，不判断实际渲染、图集、布局裁切、位图字或字体许可。
- 新增6条自测（含代理对/增补平面/缺失码点）；Debug selftest **1693/1693**；H release selftest见最终补记。报告`docs/evidence/round139-fontprobe-cli-2026-12-27.md`。未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 31d0401f重建publish+setup成功；H安装`1.88.1+31d0401f5e48582cd774205709f543cb6e1c9400`；H release selftest **1692/1692 PASS**；Debug selftest **1693/1693**；安装版`gtbox-cli.exe fontprobe`实测Noto样本缺6码点（退出2）；H/镜像dist同步为1.88.1；未push/Release/签名。
## 追加：G0温柔妹妹PCK复核（推翻了“疑似加密”线索）
- 隔离只读诊断`gtbox-cli.exe pck --file <exe> --list` exit0（421ms）：`pck 格式 v3 · Godot 4.6.3 · 18873 个文件`，标志`相对偏移`；flags=2只表示REL_FILEBASE，PACK_DIR_ENCRYPTED(0x1)未置位，所有条目flags=0，无加密。`pck --unpack`到audit隔离目录exit0，落盘18,873文件/250,542,067B（与文件表逻辑大小一致，抽查7关键文件MD5一致）；原件3文件/大小/mtime/EXE SHA前后一致（`11fcae6f…`）。提取元数据：project.binary可见项目名/版本1.0.0/features4.6/Mobile/fallback=zh/language_filter=en,ja,zh；包内已有中文`lang/lang.zh.translation`293,455B、`lang/ui.zh.translation`11,783B（en/ja共6翻译文件）；字体8个.fontdata（ZLabsBitmap_12px_CN/HC/JP及fallback、ChillBitmap_16px.ttf、pixel_cn.ttf、RobotoMono-Regular.ttf），项目字体`res://resource/fonts/ui_multilingual.tres` FontVariation引用；实际显示/切换语言未启动验证。→温柔妹妹不需要按加密包退回native/OCR；可走GTBox pck解析/提取/覆盖路线；字体为位图字体/自定义FontVariation，G7 Godot fallback需另行实测。报告`docs/evidence/g0-wenrou-pck-probe-2026-12-27.md`+`tools/compat-other-games-r127/evidence/wenrou-pck-*`。
