# Godot 输入控件支持 + `--text-map` × `--fallback-all` 自引用循环修复（2026-12-28，Round200）

- 起点：H 安装 1.88.30+9d6ac2218b330574f721b9587d13becda882b481（commit 9d6ac221）；本轮产品推进到 1.88.31（本地，未 push/未 Release/未签名）。
- 目标：G2.3/G7 —— 文本桥扩展到 `LineEdit`/`TextEdit`/`CodeEdit`；修复组合使用时的字体 fallback 循环缺陷。

## 1. 子智能体独立验收发现（1.88.30 安装版）
- 独立验收报告：`H:\File\DeepSeek\gtbox-audit-20261224\r200-h-463-verify\report.md`。
- 安装版 H 1.88.30 在 4.6.3 温柔妹妹标题页组合（`--text-map` + `--dump-labels` + `--overlay-text` + `--fallback-all` + `--eval-gd`）功能通过（CLI exit0、PID13400、override 临时出现后删除、OCR `故事模式/读取进度`、`labels.json` 5 条、目录哈希一致、无残留），但隔离 `godot.log` 出现 1 次 `ERROR: Cyclic font fallback.`（`set_fallbacks`）。
- 根因：`_apply_text_map()` 首轮把映射节点字体 override 为共享 `_cjk`，次轮 `--fallback-all` 对 `node.get_theme_font("font")`（此时即 `_cjk`）调用 `_append_fallback`，仅按 instance id 去重，未防 `_cjk` 自引用，于是 `arr.append(_ensure_font())` 将 `_cjk` 追加到自身 `fallbacks`，引擎拒绝并报错；`font_fallback_patched` 也被多计（1→2）。功能未崩溃但必须修。

## 2. 代码改动
- `src/GTBox.Core/Engines/GodotScriptBridge.cs`
  - `_apply_text_map` 白名单新增：`LineEdit`、`TextEdit`、`CodeEdit`（`get_class()` 判定；`--text-map`/`--dump-labels`/`--fallback-all` 共用）。
  - 三者及普通控件仍按 `font` 主题键处理：`--fallback-all` 取 `get_theme_font("font")` 追加 fallback；`--text-map` 替换后 `add_theme_font_override("font", _ensure_font())`。
  - `_append_fallback(f)` 增加保护：
    ```gdscript
    var fb = _ensure_font()
    if f == fb or fb.fallbacks.has(f):
        return false
    ...
    if arr.has(fb):
        return false
    arr.append(fb)
    ```
    仅当真实追加成功时由调用方计数。
- `src/GTBox.App/SelfTest.GodotScriptBridge.cs`
  - fallback 断言更新为保护后的 `fb`/`arr.has(fb)` 逻辑；新增 `LineEdit/TextEdit/CodeEdit` 白名单断言。
- `src/GTBox.Core/CommandLine/GodotScriptCommand.cs`：帮助/运行时提示更新白名单（含输入控件）。
- 字体键依据：Godot 4.4 与 4.6 `TextEdit.xml` 均只声明 `<theme_item name="font" data_type="font">`；`LineEdit` 亦为 `font`；`CodeEdit` 继承 `TextEdit`。

## 3. 验证证据
### 3.1 Debug selftest
- **1728/1728 PASS**（`r200-godot-bridge-work\selftest-debug2\logs\selftest-20261228-074153.log`）。

### 3.2 4.6.3 组合复测（修复后，Debug CLI）
- 目录：`r200-cycle-fix\`（脚本 `verify.py`）；游戏：《温柔妹妹的调教拍摄记录》标题页；隔离 `GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA`。
- 命令：`godotscript --launch --text-map map.json --dump-labels labels.json --overlay-text "GTBox Debug 循环修复：中文𠮷😀" --fallback-all --eval-target current_scene --eval-gd "get_class()"`。
- CLI exit0（7.62s）、PID18256、override 测试前不存在/CLI 返回时已删/最终不存在；按精确 PID 清理，无残留。
- `gtbox_runtime.log`：`initialize` / `font built fallbacks=2` / `overlay_added text_len=21` / `text_map_replaced=4` / **`font_fallback_patched=1`**（不再 2）/ `labels_dumped=5` / `eval_result=Node2D` / `eval_execute_error=` / `frames=90 current_scene=Title:<Node2D#129050347360>`。
- `godot.log`：**`Cyclic font fallback` 0 次**；ERROR 行 0 条；仅 1 条既有资源 UID WARNING（前序 r194/r197/r198 同样存在）。
- OCR：`温柔妹妹的调教拍摄记录` / `GTBox Debug循环修复：中文吉e` / `故事模式` / `读取进度`（OCR 将 `𠮷` 读作“吉”、emoji 读作 e，属 OCR 局限；h-463 对 1.88.30 的像素/ASCII 已证明实际渲染）。
- `labels.json` 5 条原文（`v1.0.0`、`剧情模式`、`自由模式`、`试玩版`、`读取存档`）；游戏目录前后清单哈希一致；截图 `title-overlay.png` + `title-overlay.ocr.json`。

### 3.3 输入控件合成探针（4.4.1 GoingFlat 引擎，`r200-godot-input-probe\`）
- 探针 `input_probe.gd`：4 个控件（`LineEdit` 无 fallback、`LineEdit` +fallback、`TextEdit` +fallback、`CodeEdit` +fallback），字体为 PCK Barlow Latin（关闭 system fallback）；`latin_before fallbacks=0`、`latin_after fallbacks=1`、`cjk fbs=2`；日志 `node=LineEdit/TextEdit/CodeEdit class=... font_ok=true text_len=23`、`built=4`。
- 截图 `input-probe.png`（556×999）；逐行像素带：y118–174（无 fallback LineEdit）、y336–383、y527–577、y744–790（后三行彩色高饱和文字）。
- 全图 OCR：`Going Flat` / `圖fallback圖` / `LineEdit` / `LineEdit 加fallback: 中` / `TextEdit 加fallback: 中` / `CodeEdit加fallback:中`；3x 裁剪 OCR：`LineEdit 加fallback: 中`、`CodeEdit 加fallback :中`（TextEdit 裁剪 OCR 为空，但全图可读）。无 fallback 的 `LineEdit` 中文前缀成为缺字/占位形状，追加 fallback 的三个控件均能显示中文。
- 说明：探针经 `--script` 运行，窗口出现后约 4–5 秒主菜单才被合成控件覆盖；早期截图会抓到游戏主菜单，最终证据为等待 6.5s 后的截图。测试后按精确 PID 清理，无残留。

## 4. 最终门禁（已收尾）
- 从干净 HEAD 5243afd4 重建 publish+setup 成功；H 安装 `1.88.31+5243afd4be2bcde1652208a39c4ca82ea4f52457`；H release selftest **1727/1727 PASS**（`r200-cycle-fix\h-selftest\logs\selftest-20261228-081238.log`）；Debug selftest **1728/1728 PASS**。
- 安装版 H 1.88.31 4.6.3 组合复测（`r200-h-18831-e2e\`，同 r200-cycle-fix 命令，overlay 文本 `GTBox H1.88.31 复测：中文𠮷😀`）：CLI exit0、PID 见 `cli.stdout.txt`、override 测试前不存在/CLI 返回已删/最终不存在；runtime.log 12 行含 `font_fallback_patched=1`、`text_map_replaced=4`、`labels_dumped=5`、`eval_result=Node2D`、`frames=90 current_scene=Title:<Node2D#129050347360>`；`godot.log` 11 行、`Cyclic font fallback` 0、ERROR 0（仅 1 条既有 UID WARNING）；OCR `GTBox H1.88.31复测：中文吉` + `故事模式`/`读取进度`；labels 5 条；游戏目录前后哈希一致；按精确 PID 清理、无残留、无 override。
- 本地镜像/dist 同步 1.88.31；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 5. 边界与诚实声明
- `LineEdit`/`TextEdit`/`CodeEdit` 仅处理 `text`；不处理 `placeholder_text`、`secret` 掩码显示、IME 组合文本；输入控件处于编辑态时每 300ms 的精确匹配替换可能干扰用户输入；`TextEdit`/`CodeEdit` 的 dump 无长度上限，大文本可能写大 JSON。
- 真实游戏样本 GoingFlat/温柔妹妹标题页未发现 `LineEdit/TextEdit/CodeEdit` 被替换的运行证据；产品路径为代码级+自测+合成探针验证，真实游戏输入控件验收待补。
- 仍未做：自定义 `_draw`/位图字/i18n、主题级 fallback/原生 GDExtension hook、BBCode 布局/中文度量/换行/裁切。
- 共享字体全局生效、退出即失，无运行时回滚；系统字体仅本机可用。
- 仅单机离线自有游戏；未测「魔女」；未改真实 H/APPDATA；未 push/Release/签名。
