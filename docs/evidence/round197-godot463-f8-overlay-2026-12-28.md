# Godot 4.6.x autoload 失败语义修正 + overlay/F8/暂停/text-map/eval 组合真机验证（2026-12-28，Round197）

- 起点 H1.88.27/e9bea696；本轮产品推进到 **1.88.28**（本地；05:11 已按用户指令推送 GitHub 一次至 45d74f8f，此后新提交未再次 push；未 Release/签名）。
- 未测魔女；未改原件/真实 H/APPDATA；隔离 audit `r197-godot463-f8-overlay`；按 PID 清理无残留；未点击游戏剧情/读取存档（只点击 F8 面板按钮），温柔妹妹目录无 override.cfg。

## 1. 产品修正（1.88.28）
- `GodotScriptBridge.LaunchAutoload`：若 60 秒内未见脚本 marker（booted=false），原实现返回 `(true, "已启动但未见marker...")` 导致 CLI exit0；本轮改为 **返回 `(false, ...)` → CLI exit1**，消息仍如实说明“游戏可能仍在运行、临时 override.cfg 已删除、请检查日志/目录”。成功时仍返回 true/PID/清理信息。
- 无新增断言（计数保持 Debug 1725/H 1724）；为诚实错误语义修正。
- 使用文档/README/release notes 记录。

## 2. 4.6.3 安全组合真机（Debug CLI，隔离 env，未点击游戏剧情）
- 命令：
  `godotscript --game "<温柔妹妹>" --launch --text-map map.json --overlay-text "GTBox 4.6.3同屏：中文𠮷😀" --cheat-panel --cheat-rules rules-hotkey.json --eval-target current_scene --eval-gd "get_class()"`
  （`map.json`：剧情模式→故事模式、读取存档→读取进度、自由模式→自由游玩、试玩版→体验版；`rules-hotkey.json`：三倍速(F9→engine set time_scale=3.0)、主场景类(current_scene get_class)）。
- CLI exit0；PID3180；`override_after_cli=False`、`override_final=False`；未点击游戏按钮（仅点 F8 面板的暂停/继续）。
- 标题页（F8 前）OCR：`温柔妹妹的调教拍摄记录 / GTBox 4.6.3同屏：中文吉 / 温柔妹妹的 / 调教拍摄记录 / 故事模式 / 读取进度`
  → overlay 中文 + text-map 替换（故事模式/读取进度）同屏。
- 按 F8 后 OCR：`温柔妹妹的调教拍摄记录 / GTBox 4.6.3同屏：中文吉巴 / GTBox工具 (F8) / 温柔妹妹的 / 时间速度×1 / 调教拍摄记录 / 暂停游戏 / 三倍速 / 主场景类 / 结果：就绪 / 故事模式 / 读取进度`
  → overlay + F8 面板 + 规则按钮 + 替换后标题文字**全部同屏**（layer 250 overlay / 260 cheat panel + deferred 添加在此组合下正常）。
- 点击“暂停游戏”（OCR 框中心绝对 441,313）后 OCR：`... / 时间速度×1 / 继续游戏 / 三倍速 / 主场景类 / 结果：就绪 / 故事模式 / 读取进度`；日志 `cheat_paused=true saved_scale=1.0 time_scale=0.0`。
- 点击“继续游戏”（绝对 440,313）后 OCR：`... / 暂停游戏 / ... / 结果：就绪 / 故事模式 / 读取进度`；日志 `cheat_paused=false time_scale=1.0`。
- 日志 `appdata\Godot\app_userdata\温柔妹妹的调教拍摄记录\gtbox_runtime.log`：
  `initialize / font built fallbacks=2 / overlay_added text_len=18 / cheat_panel_built speeds=5 buttons=2 rules=2 initial_scale=1.0 / text_map_replaced=4 / eval_start target=current_scene code_len=11 / eval_result=Node2D / eval_execute_error= / eval_time_scale=1.0 / frames=90 current_scene=Title:<Node2D#...> / cheat_panel_visible=true / cheat_paused=true saved_scale=1.0 time_scale=0.0 / cheat_paused=false time_scale=1.0`
  → 4.6 autoload 模式下 `scene/current_scene` 目标（`get_class()`→Node2D）、text-map、overlay、F8、pause 均正常；override 运行中已删。
- 截图/OCR：`f0-title.png`、`f1-panel-overlay.png`、`f2-paused.png`、`f3-resumed.png` 及同名 `.ocr.json`。
- 按 PID 清理无残留；温柔妹妹游戏目录恢复仅原有 save/gtbproj/apk/修复说明/exe；未点击游戏内剧情/存档按钮，避免改动游戏存档。

## 3. 边界
- marker 超时返回 false 的路径本轮未在真机触发（正常路径已多次 marker 出现）；逻辑上 60s 未见 marker 即 exit1 并删除 override，游戏可能仍在运行。
- 游戏失焦/低帧率下 F8 输入可能漏检；组合中 overlay 与 cheat panel 有垂直重叠（overlay 0–74，panel 40+），实测 OCR 两者均可见；长文本/多规则面板更高时可能遮挡或超出窗口（未系统性验证）。
- 4.6.3 仅验证标题页安全操作；未点击“剧情模式/读取存档/自由模式/试玩版”进入后续场景，未验证 4.6 多页动态替换（4.4 GoingFlat 已验证三页）。
- 其它边界同前（仅单机离线、Expression 无沙箱、仅白名单控件、最多8规则、F8保留、4.6其它版本未测等）；未测魔女；未改真实 H/APPDATA；新提交未 push；未 Release/签名。
