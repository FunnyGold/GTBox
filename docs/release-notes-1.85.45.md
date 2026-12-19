# GTBox 1.85.45 更新说明

本版新增 **可分享汉化补丁包 `.gtboxpatch`**（导出/预检/安全导入合并到当前项目），并完成 H1 屏幕 OCR/剪贴板取词技术验证。

## 可分享汉化补丁包
- 翻译中心次级操作栏新增 **“导出汉化补丁…”** 与 **“导入汉化补丁…”**（`ExportGamePatchCommand` / `ImportGamePatchCommand`）。
- `.gtboxpatch` 为 ZIP：仅 `manifest.json` + `translations.jsonl`（format=`gtbox-patch` v1）。清单含游戏标题/引擎/源目标语言/可选 GameId 提示/条目计数/逐文件大小与 SHA-256；每行含 Original/Translated/File/Locator/Kind。
- 导出只取当前项目**已译非空且未排除**的句子；跳过空译、排除、控制码结构不一致、不安全路径；File 仅安全相对路径；不导出游戏资源、存档、API Key、绝对路径或设置；原子落盘、去重排序。
- 导入：先校验并生成**预检**（不写数据）→ 主代理交互命令展示预检并确认 → 合并到当前项目并 await 项目保存队列落盘。
  - 语言对不符 0 变更并提示；匹配两遍：先 File+Locator+Original 精确，再同 Original 的全部出现位置；
  - 默认 `skipExisting` 保留已有译文；可选 `overwriteExisting` 覆盖；控制码结构不一致的行跳过不写；
  - 统计 Matched/Missing/Filled/Updated/ExistingKept/AlreadySame/ExistingChanged/ControlCodeSkipped；未匹配原样忽略并报告；
  - 不修改游戏文件，用户确认译文后可再点“写回游戏文件…”；
  - 保存失败/版本冲突回滚内存并抛 `GamePatchSaveException`，UI 显示错误，不假成功；预检后包被替换→`patch_changed` 拒绝；坏哈希/路径穿越/清单外/过大/版本过新/坏 JSON 先拒且项目不变。
- 后端测试 **130 PASS / 0 FAIL**（独立 harness）；既有完整 selftest **1399/1399 PASS**；Debug 构建 0 错误；真实 Debug UI 隔离数据下“导出/导入汉化补丁…”按钮可见且启用。

## H1 Spike（只读研究，不参与生产构建）
- 实测本机 Windows OCR：en-US、ja-JP、zh-Hans-CN 可用；英文/中文清晰样本正确，日文合成对白有漏字与逐字空格，需要去空格归一化+用户可修正；OCR 无置信度，用错语言会乱码。
- 验证全局热键（注册/冲突1409/WM_HOTKEY 52–90ms/注销）、剪贴板读写监听恢复、PrintWindow/CopyFromScreen 截图 OCR 一致，以及 OCR→Core 本地翻译→Mock OpenAI 的缓存/术语/预算链路闭环（首轮 4 请求/168 tokens，二次缓存命中，预算 210/210 返回 502 未发请求）。
- 报告 `docs/evidence/p0-h1-ocr-spike.md`；原型 `tools/ocr-spike/`（独立控制台，只读生产代码）。

## 限制 / 未验证
- 补丁包匹配仅精确文本（不做模糊/归一化）；默认不覆盖已有译文；真实文件对话框与真实项目导入 UI 未点按验证（后端 harness 覆盖真实落盘/冲突回滚）。`overwriteExisting` 选项暂未在交互式确认中暴露（默认 skipExisting）；未加 SelfTest 注册（独立 harness）。
- OCR Spike 仅合成样本/本机原型；真实游戏实拍、多显示器 DPI、悬浮层贴游戏窗口、真实翻译质量未验证。
- 未推送 GitHub、未发 Release、未做签名证书。
