# GTBox 1.87.22 最终 H 安装版独立复核报告（2026-12-21）

- 验收对象：`H:\Game\Other\GTBox\GTBox.exe`（最终 1.87.22 安装版，ProductVersion `1.87.22+b6991bd6d949c358149ad663421358d80890a123`，SHA256 `C1F7AB8F…DF`；CLI SHA256 `2E450245…2D`；由主代理指定由最终 H 版独立验收子代理 release-18722-verifier 执行）
- 方法：真实 H 安装版 exe + `tools\compat-verify-18722\` 下独立隔离数据/副本（MZ 2535文件/712MB、hero4 24文件/643MB、taimanin 163文件/2.34GB，复制自 triage 隔离样本）+ 独立 APPDATA/TEMP/GTBOX_DATA_DIR；真实 UIA 点击「注入运行」/关闭宿主、Win32 进程/窗口/几何采样、截图像素统计、Windows Media OCR（zh-Hans-CN/en-US）。不碰原件/H 真实数据/不联网。测试脚本 `verify-gui.ps1`、`verify-bare-taimanin.ps1`；证据 `tools\compat-verify-18722\evidence\`。
- 纯文本模型未人工目视截图；以像素统计/OCR/几何/UIA/日志/进程表为证。

## 1. 结果总览

| 项目 | 结果 | 关键证据 |
|---|---|---|
| MZ Mogitate 内置宿主播放过黑屏 | **PASS** | 等待34.55s，宿主1280×860：meanLuma **92.97**、std100.93、darkRatio **0.4796**、distinctColors **1112**（修前mean9.39/darkRatio.9395/37色）；zh OCR：`Mogitate Bearing Fruit v1.01 / 重新开始 / 继续游戏 / 选项 / 回想模式 / 阅读我`；关宿主490ms后 game/host 清空、主窗回前台 |
| 被侵犯的勇者IV launcher→子进程接管嵌入 | **PASS** | launcher PID29632 → 唯一子PID29684接管，日志“已锁定启动器子进程…接管为会话真正游戏进程”；宿主内嵌入 TTVPWindowForm（客户1024×768）可见，OCR：`START / LOAD / OPTION / GAME MODE / REPLAY / GAME END`；无第二子进程/无重试；关宿主3285ms后child清空、宿主消失、主窗回前台 |
| 对魔忍雪风：嵌入真 TTVPWindowForm、原生4:3居中不拉伸 | **PASS** | 嵌入 TTVPWindowForm（窗口1028×772，客户1028×772=4:3）含TScrollBox（客户1024×768）；默认容器1264×822内左右各118、上下各25对称；最大化后宿主1920×1080/容器1904×1042，游戏窗口仍居中（左右438、上下135）；OCR `PLEASE SELECT A LANGUAGE / 体中 / 繁體中 / ALWAYS ASK / ENGLISH`（裸启动对照证据 `evidence\kiri-taimanin-bare-h18722\`）；关宿主3379ms后无游戏残留、宿主消失、主窗回前台 |
| H CLI XUnity 配置写 CustomTranslate | **PASS** | H `gtbox-cli.exe --cli xunity --install --game <隔离A Small Village副本> --from <离线BepInEx5> --port 18731` exit0（配置“已新建”）：`[Service] Endpoint=CustomTranslate`，`[Google] ServiceUrl=http://127.0.0.1:18731/`，`[Custom] Url=http://127.0.0.1:18731/`，`Language=zh/FromLanguage=en`（`evidence\unity-xunity-h18722\`） |

## 2. 证据路径
- MZ：`tools\compat-verify-18722\evidence\mz-mogitate-h18722\`（`03-observed.png`、`03-observed.zh.ocr.txt`、`03-observed.geometry.json`、`04-before-close.*`、`gtbox-final.log` 等）
- kiri-taimanin：`tools\compat-verify-18722\evidence\kiri-taimanin-h18722\`（`03-observed.*`、`03-maximized.*`、`03-restored.*`、`result.json`、`03-processes.json`、`gtbox-final.log`）；裸启动 `evidence\kiri-taimanin-bare-h18722\`
- kiri-hero4：`tools\compat-verify-18722\evidence\kiri-hero4-h18722\`（`result.json`、`timeline.txt`、宿主UIA/窗口/进程/截图/OCR/日志）
- Unity 配置：`tools\compat-verify-18722\evidence\unity-xunity-h18722\`（`AutoTranslatorConfig.ini.after`、`cli-install.stdout.log`、`installed-files.txt`、`00-invocation.json`）

## 3. 限制/未验证
- 本最终 H 复核未重新启动 A Small Village Unity 游戏（仅验证 H CLI 安装配置；Unity 真机OCR/后端命中由 task80 在隔离 Debug 验证：六菜单全【GT译】、hits3/misses0、BepInEx0Error）。
- MZ 为无翻译项目/原文运行的宿主路径（与 triage 一致）；真实译文/字体未在本复核单独验证。
- 对魔忍裸启动对照已完成 OCR/相对坐标对照（`kiri-taimanin-bare-h18722`）；嵌入态游戏自身确认框“是/否”未点验（关宿主路径已验）。
- H 验收过程未修改产品/版本/未commit/push/未碰原件/H真实数据。
