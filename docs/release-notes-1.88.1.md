# GTBox 1.88.1 更新说明（Round138；本地构建，未 push/未 Release）

## G7：内置字体缺字探针 `fontprobe`（只读诊断）
- 新增`gtbox-cli fontprobe --font <ttf|otf|ttc> [--text ... | --text-file <UTF8> | --sample]`：按Unicode码点去重读取cmap，报告有字形/缺失/无法判断数量及缺失码点（含增补平面）；退出码0全有字形、2有缺失/无法判断、1参数/字体读取失败。内置样本覆盖常用/生僻汉字、标点、假名、符号、emoji、占位符。
- 实测Noto Sans CJK Regular系统字体内置样本：60唯一码点/54有字形/缺失6（U+20000、U+2A6A5、U+2714、U+1F600、U+1F3AE、U+25AF）；提醒Noto并非emoji/所有ExtB全覆盖。只读诊断，不判断实际渲染、图集、布局裁切、位图字或字体许可。
- 新增6条自测（含代理对/增补平面/缺失码点）；Debug selftest **1693/1693**；H release selftest见最终补记。报告`docs/evidence/round139-fontprobe-cli-2026-12-27.md`。未push/未签名。
