# Round98 Godot 显式“附加运行中游戏”翻译能力诚实性真实验收（H1.87.69）

## 结论
- **显式附加 Godot 只接管窗口，不注入运行时译文**；H1.87.69 确认框已真实、明确告知此边界（原文见下），附加后页面仍英文原文，overlay 无“运行时翻译”开关；无虚假承诺/无需代码改动。
- 测试真实样本：Going Flat（Godot4.4.1）不带 `--main-pack` 直接启动 PID34608 hwnd0x13809F0，原文英文年龄门；H1.87.69 PID35360 main0x1C108EC UIA点`附加运行…`→确认框→确定→同PID嵌入host `GTBox · Going Flat` 0x300C9C rect320,110,1280×860；Overlay names：`GTBOX·运行覆盖层 | Going Flat | 原生嵌入·Godot | … | 应用译文 | 还原最近备份 | 重新嵌入 | 对齐游戏分辨率 | 跟随宿主面板 | 脱离窗口 | 强制重排 | 截图 | 断开附加 | 关闭宿主`，**无运行时翻译状态开关**（不同于Electron CDP附加的`运行时翻译：开`）；日志相关[原生嵌入·Godot | 应用译文 | 断开附加]。
- 附加后截图OCR仍英文：`Going Flat / No game running / Are you 18 or older? / Going Flat is an adult story with explicit content... / Yes, I'm 18 or older`（无【译】/中文）；doc/窗口标题英文。

## 确认框原文（UI正则 exactRuntimeNote=True/hasNoGuarantee=True/hasTakeover=True/hasNoKill=True/hasPid=True/hasGoingFlat=True）
检测到正在运行的游戏（将附加第一个候选，其余保持运行）：
1. PID 34608 · Going Flat · 启动于 21:59:25
提示：若游戏仍停在启动/Loading/黑屏阶段，请先等它进入标题或主菜单后再附加，避免接管到尚未就绪的窗口。
只会接管现有窗口和悬浮工具栏，不会重写游戏文件；
该引擎的运行时译文通常依赖启动前准备/写回；单纯附加不会注入译文。
运行时翻译仅在游戏已写回译文 / 已由 GTBox 启动前准备时生效，单纯附加不保证注入译文。
取消或关闭只解除附加，不结束你已经打开的游戏。
继续附加…？

## 如实限制
- 本轮继续点`断开附加`脚本未触发确认（overlay compact/控件rect空），不能声称本轮断开恢复通过；历史R60/R12已验多引擎显式附加断开/恢复/不杀（Godot明确附加也曾在历史覆盖），属脚本时序未定论产品bug。H与GoingFlat随后由脚本清理，当前0；原游戏文件/overlay未改。
- 仅验证Going Flat这个Godot4.4.1样本；其他Godot4.5+/Unity/RenPy显式附加确认文案走同一逻辑，未逐一复测；`应用译文`按钮在附加模式是否可用/是否写回不属本轮验证，未点。
- 证据：外部audit `r98-godot-explicit-attach-honesty\evidence\H18769-Godot-ExplicitAttachHonesty`；repo副本 `tools\compat-godot-translation\evidence\library-r98\H18769-Godot-ExplicitAttachHonesty\`；脚本`run-r98-attach-honesty.ps1`（外部audit，未复制）。无产品改动/未push/Release/签名。
