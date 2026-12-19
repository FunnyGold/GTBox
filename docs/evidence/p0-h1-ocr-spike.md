# H1 屏幕 OCR / 剪贴板取词工作台技术验证 Spike（2026-12-19）

> 性质：独立原型/只读核查，不改生产源码；原型 `tools/ocr-spike/`（.NET 10 控制台，不引用 GTBox.App），原始日志/样本/构建产物在 `E:\Downloads\DeepSeek\gtbox-audit-20261218\ocr-spike`，未提交二进制。所有 Mock 译文都是规则生成模拟文本，不是真实翻译质量证据。

## 1. 现有能力核查

- `OcrService` / `OcrCommand` / `SelfTest.Ocr` / CLI bindings 存在；现有 OCR 仅 `--cli ocr` 隐藏入口、按原文精确匹配已有项目译文，不进行新翻译。
- 本机 `OcrEngine.AvailableRecognizerLanguages` 实际可用：`en-US`、`ja-JP`、`zh-Hans-CN`（已安装；其余 NotPresent）。Windows.Media.Ocr 返回行/词与 `BoundingRect` 坐标；`OcrResult/OcrLine/OcrWord` **无置信度**。**用错语言引擎会乱码**（ja 引擎读中文 / zh 引擎读日文），必须让用户显式选语言。
- 系统有 Yu Gothic/Meiryo/MS Gothic 字体与 .NET 10 SDK；样本为 System.Drawing 合成图（不是游戏实拍）。

## 2. 实测结果（Windows OCR + Win32 原型）

| 项目 | 结果 |
|---|---|
| 日文白底 780×300 对白 | 冷启动 209ms，热中位 27ms；4 行 41 词；原始输出逐字带空格（例 `勇 者 よ 、 目 を 覚 ま せ 。`），**有漏字**（ここは→こ は） |
| 日文深色底英文样本 | Gold 被识别为 Go（旧样本结果） |
| 英文 en-US | 14 字/行级文本完全正确；冷 17ms 热 17ms |
| 中文 zh-Hans-CN | 完全正确；冷 19ms 热 19ms |
| PrintWindow(PW_RENDERFULLCONTENT=2) | 21ms；与 CopyFromScreen(14ms) OCR 输出一致（4 行 35 词） |
| 全局热键 Ctrl+Alt+Shift+F9 | RegisterHotKey 成功；重复注册返回 1409；真实注入按键后 52–90ms 收到 WM_HOTKEY；注销后可重注册；测试后已自动释放 |
| 剪贴板监听 | ContainsText/GetText、备份→写入→WM_CLIPBOARDUPDATE 2ms→读回→恢复均通过；仅纯文本类格式操作，不打印原内容 |
| OCR→Core 翻译链路 | 真实 GTBox.Core `LocalTranslationServer`+隔离数据目录+127.0.0.1 Mock OpenAI：4 行首轮 4 次 provider=168 token、二次全部缓存命中（0–1ms）、预算 210/210 返回 502 且未发请求；已补术语表与日文去空格归一化后重跑 |

**结论**：Windows OCR 对英文/中文清晰文本足够好；日文对话有明显漏字/插空格，需 CJK 去空格归一化 + 用户确认/可编辑，不能宣称高准确率。全局热键/剪贴板/截图/翻译链路/预算与缓存复用均技术可行。

## 3. 最小可用工作台设计建议

1. **剪贴板翻译（最低成本先做）**：全局热键读取剪贴板文本 → 复用现有翻译服务/术语/预算/TM → 悬浮结果卡（置顶、可编辑原文、复制译文、关闭）；无 OCR 依赖。
2. **屏幕框选 OCR**：热键进入全屏遮罩/或 PowerShell/C# 原型选区域 → 截图 → Windows.Media.Ocr（显式语言：ja-JP/zh-Hans-CN/en-US）→ 行合并+日文去空格归一化 → 翻译 → 悬浮层展示原文/译文；标注“OCR 可能有误”并允许修正后重译。
3. **翻译复用**：复用 GTBox.Core 翻译服务（非绕过预算的直连 HTTP）；缓存/术语/预算/TM/用量均沿用；本地 Mock 验证首轮计费、二次缓存、预算熔断有效。
4. **与主程序集成**：先做工具菜单/热键触发的独立悬浮窗；后续再考虑与 RuntimeHostOverlay/游戏窗口联动。注册热键失败（冲突 1409）要提示并可改键/关闭。

## 4. 里程碑与风险

- M1（1–2 天，小）：剪贴板取词→翻译→悬浮卡 + 全局热键设置/冲突提示。
- M2（中）：框选/当前窗口截图 OCR→翻译→悬浮层；语言选择、去空格、原文可修正、隐私提示；需在多显示器/DPI/日语准确率上实机验证。
- M3（中后）：悬浮译文覆盖/贴附游戏窗口、OCR 文本缓存/术语增强、可选仅读取不写游戏。
- 风险：日文 OCR 漏字/深底误识别；DPI 多屏坐标；全局热键冲突；抓屏隐私（只在用户主动触发时截取、不保存图片）；OCR 引擎语言包缺失回退；PowerShell/C# 原型 UX 限制。
- 未验证：真实游戏画面/全屏/多显示器/DPI 混合实拍、剪贴板非纯文本格式、OCR 浮窗叠加游戏、真实翻译质量（本轮仅 Mock/合成样本）。Spike 不参与生产构建。
