# Ren'Py 覆盖层 FontGroup / runtime-only / Python2 兼容最小修复（2026-12-22）

> 状态：**P1/P2 已最小完整修复并验证**（先加载并遵循 ponytail）。改 `RenpyTranslationOverlay.cs` 一个文件 + 新增组合自测文件/一行调用；**Wife 完整项目真机/Debug 运行正常、runtime-only 真实 Ren'Py 运行中文正证、ui-only 真实 Ren'Py 运行无异常**；selftest 新增 8 条组合/兼容断言全 PASS，完整套件实际 **1463/1464**（唯一失败为其它并发代理正在改的 XUnity 用例，与本任务无关，详见 §5）。未改其它引擎/版本、未 commit/push/Release/签名、未改原件/H 真实数据、未联网。

## 1. 缺陷（ponytail-review 实测）
- 旧 `RenpyTranslationOverlay.AppendSayFilter` 只有 `say.Count > 0` 时才被调用，而 FontGroup/CJK 字体回退和 `_gtbox_wrap_font` 定义写在该函数内：
  - `ui-only`（只 `translate None strings`）与 `runtime-only`（只 `_gtbox_rt_translations`）项目不生成 `FontGroup`/`_gtbox_wrap_font`，无 CJK 回退；虽然 `EnsureCjkFont` 仍复制了字体文件但脚本不引用。
  - `runtime-only` 项目生成的 `_gtbox_text_init_rt`/`_gtbox_input_rt` 依赖 `_gtbox_string_types`/`_gtbox_wrap_font`，旧版缺失（`globals().get("_gtbox_wrap_font")` 虽防 NameError，但显式 font 场景不生效，且用 `isinstance(x, str)` 在 Ren'Py7/Python2 上对 unicode 恒 False）。
- 旧 runtime 钩子使用 `isinstance(text, str)` / `isinstance(prompt, str)`，`_gtbox_wrap_font` 使用 `isinstance(_gtbox_of, str)`：Ren'Py 7（Python 2）字符串字面量是 `unicode`，会漏翻译/漏包装字体。

## 2. 最小修复（`src\GTBox.Core\Engines\RenpyTranslationOverlay.cs`）
- 新增独立 `AppendFontFallback(StringBuilder sb)`（原 AppendSayFilter 后半段原样移出，单独 `init 999 python:` 块）：
  - 在 `PlanForProject` 任何非空输出（say/ui/runtime 任意组合）中，**先于** `AppendSayFilter` 和 `AppendRuntimeTexts` 无条件调用一次，确保 `FontGroup` 定义、`_gtbox_wrap_font`、style 列表（含 `input_prompt`）始终存在且只生成一次；字体文件路径判断仍在，无中文字体文件时返回原字体不报错。
  - 这样 `runtime-only` 的 Text/input 钩子使用已定义的 `_gtbox_wrap_font`；`ui-only` 无 say 也有样式 CJK 回退。
- Python2/Ren'Py7 兼容（只在生成脚本中）：
  - FontFallback 块开头：
    ```
    try:
        _gtbox_string_types = (str, unicode)
    except NameError:
        _gtbox_string_types = (str,)
    ```
  - 三处 `isinstance(...)`（Text `text`、`renpy.input` `prompt`、`_gtbox_wrap_font` `_gtbox_of`）统一改用 `_gtbox_string_types`。Ren'Py8/Python3 走 `except NameError` 得 `(str,)`，行为不变；Ren'Py7/Python2 同时接受 `str`/`unicode`。
- `AppendSayFilter` 不再含字体块（只写 say 字典/filter），避免重复/组合遗漏；`AppendRuntimeTexts` 的 `globals().get("_gtbox_wrap_font")` 保留作防御，但生成顺序已保证存在；`EnsureCjkFont`/`Remove` 删除字体/原有 say/strings 行为未改。
- 未改 `RenpyAdapter.cs`、其它引擎、版本文件；`SelfTest.cs` 仅加一行 `TestRenpyOverlayCombos();`（该文件另有其它代理并发改动，非本任务）。

## 3. 组合断言（新增 `src\GTBox.App\SelfTest.RenpyOverlayCombos.cs`，`TestRenpyOverlayCombos()`）
对 `RenpyTranslationOverlay.PlanForProject` 生成内容逐组合断言，共 **8 条**：
1. `say-only`：say=1/strings=0/runtime=0，`_gtbox_wrap_font` 恰 1 次、`FontGroup()`、`_gtbox_string_types`、`gtbox_cjk_font.ttf`、style 赋值存在，且不含 strings/runtime 块。
2. `ui-only`：say=0/strings=1/runtime=0，仍有完整 FontGroup/wrapFont，且不含 say filter/runtime 块。
3. `runtime-only`：say=0/strings=0/runtime=1，仍有完整 FontGroup/wrapFont，**且 `def _gtbox_wrap_font` 位于 `_gtbox_rt_translations` 之前**。
4. `ui+runtime`：say=0/strings=1/runtime=1，同上顺序/字体/分支。
5. `say+runtime`：say=1/strings=0/runtime=1，同上。
6. `say+ui+runtime`：全 1，同上且 FontGroup 只生成一次。
7. `empty`：NeedsWrite=false、TotalEntries=0、Content 空（不生成字体/钩子）。
8. Python2 兼容：所有非空组合生成内容中不存在 `isinstance(x, str)` 的 str-only 判断，`isinstance(text|prompt|_gtbox_of, _gtbox_string_types)` 至少 4 处，含 `except NameError` 与 `(str,)` 回退。
- selftest 最终结果：**8 条新增断言全部 PASS**（日志 `fix\evidence\body7-verify\selftest-final.log`）。

## 4. 真实生成与 Ren'Py harness 验证（不改 H 安装版；隔离副本）
测试副本：`fix\games\wife2wench` 从干净源重置；`fix\artifacts7\bin\GTBox.Cli\debug\gtbox-cli.exe` 为含修复的隔离构建；Debug 宿主 `fix\artifacts7\bin\GTBox.App\debug\GTBox.exe`（`tools\compat-renpy-verify\host-run-debug7.ps1`，隔离 data/home/evidence `*-body7-dbg`），Ren'Py 8.3.4；非 H 安装版（H 1.87.28 GUI 时被其它 agent 占用，不冒充 H）。
### 4.1 runtime-only 组合（CLI 真项目 + 真 Ren'Py 运行）
- 构造项目 `fix\data\body7-runtime-only`：仅一个 `Kind=runtime` 段 `Original="Chapter 9.2 Beta"` → `Translated="【实测】第九章 9.2 测试版"`，无 say/无 ui。
- `gtbox-cli --cli apply` rc=0：`已生成 gtbox_translations.rpy（屏幕/输入常量 1 条（运行时）…）`；文件 **3,107 字节**：`hasWrapFont=True`、`hasFontGroup=True`、`hasRT=True`、`hasSay=False`、`hasStrings=False`、`orderWrapBeforeRT=True`；`gtbox_cjk_font.ttf` 已复制。
- 真实 Ren'Py 启动（`harness-runtime-only-host.log`）：生成并执行 `gtbox_translations.rpyc` **2,712 字节**（无语法/NameError）；主菜单 observed OCR：`... FromWifeToWench ... 第 九 章 9 ． 2 ， 测 试`（BOX x=792,y=503,w=342,h=56；即原自定义 screen 文本 `text "Chapter 9.2 Beta"` 经 runtime-only 钩子翻成纯中文并在显式 blackchancery 字体上通过 `_gtbox_wrap_font` CJK 回退显示，**无方框、无 traceback/errors.txt**）；关闭正常回主窗。
- 证明：旧版 runtime-only 缺 `_gtbox_wrap_font`/FontGroup 的 P1 已修；`Chapter 9.2 Beta` 纯中文显示成功（新版旧 `Chapter9.2 Beta` 英文/上轮前缀均被纯中文测试译文替换）。
### 4.2 ui-only 组合（CLI 真项目 + 真 Ren'Py 运行）
- 构造项目 `fix\data\body7-ui-only`：仅 2 个 `Kind=ui` 段（`History`→`【实测】历史记录`、`Preferences`→`【实测】偏好设置`），无 say/无 runtime。
- CLI apply rc=0：`已生成 gtbox_translations.rpy（界面字符串 2 条…）`；文件 **1,866 字节**：`hasWrapFont=True`、`hasFontGroup=True`、`hasStrings=True`、`hasSay=False`、`hasRT=False`。实际执行并编译 `gtbox_translations.rpyc` **2,234 字节**，主菜单启动正常，无 `traceback.txt`/`errors.txt`（`harness-ui-only-host.log`、`harness-ui-only-observed.zh.ocr.txt`）。
- 边界：本轮 ui-only OCR 主菜单只采到背景/支持者文本，未把 `历史记录/偏好设置` 两个具体标签识别出来（菜单按钮 OCR 未命中）；故 ui-only 的**无异常启动/编译、FontGroup 生成与样式挂接断言**已验证，单条 UI 文本显示未取到 OCR 正证，如实标注。其字体回退与 runtime-only/完整项目共用同一 `FontGroup` 生成，静态+selftest 证明组合完整。
### 4.3 保留完整 Wife 项目回归（say+ui+runtime 组合）
- 用最终 CLI 重新 apply 既有 `fix\data\body5-wife2wench` 到干净副本：rc=0，`对白/选项 62570、界面字符串 86、屏幕/输入常量 165`；overlay **8,473,110 字节**、`def _gtbox_wrap_font` 恰 **1** 次、hasSay=True/hasRT=True/hasStrings=True/hasGT=True、`isinstance(..., str)` 0 处；字体文件 9,753,388 字节。
- 真实 Debug 宿主启动到主菜单：overlay 编译 `gtbox_translations.rpyc` **3,935,232 字节**、无 traceback/errors；observed OCR `... FromWifeToWench ... 〖 实 测 〗 Chaptcß 9 。`（原 `Chapter 9.2 Beta` 中文前缀正常，无方框；`harness-full-wife-host.log`、`harness-full-wife-observed.*`）。
- `renpyoverlay --remove` rc=0 删除 `gtbox_translations.rpy`、`.rpyc`、`gtbox_cjk_font.ttf`，删除后 gtbox 文件数 **0**；`scripts.rpa` hash 与干净源一致 `50AC80D6…9941A049`（`harness-remove-wife.txt` / `harness-remove-full-wife.txt`）。
- 未在 H1.87.28 安装版上重跑完整 BrokenSky/Wife 长流程（H GUI 并发占用；这是生成脚本结构重构，完整项目真实 Ren'Py 运行 + 上轮 H1.87.28 回归证据保留在 `*-prev`/`renpy-regression-18728-2026-12-22.md`）。逻辑上仅在非空时新增一个独立的 init 999 字体块，say/strings/runtime 分支未改；Wife 主菜单/生命周期实测通过。

## 5. selftest 实际结果（含并发说明）
- 隔离构建 `artifacts7`：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug -p:ArtifactsPath=fix\artifacts7 --disable-build-servers` **0 错误**；`GTBox.Cli` 同 ArtifactsPath **0 错误**。
- 构建输出临时复制到仓库内 `tools\compat-renpy-verify\selftest-run\`（定位 `tests\fixtures`，运行后已删除），`GTBOX_DATA_DIR=fix\data\body7-selftest`，工作目录仓库根执行 `GTBox.exe --selftest`：**退出码 1，通过 1463 / 1464，失败 1**；唯一失败：
  `[FAIL] XUnity 转义往返：尾部反斜杠 key（单个/两个）不丢失  — count=2 matched=2 entries=2`
  该用例属 **XUnity**，与本任务 Ren'Py 无关；构建时工作树有其它代理并发修改 `SelfTest.XUnity.cs`/`UnityXUnity.cs`/`SelfTest.Electron.cs` 等（`git status` 可见），非本任务改动造成。**Ren'Py 相关全部断言 PASS，含本任务新增 8 条组合/兼容断言**；不得宣称整套全绿。
- 日志：`fix\evidence\body7-verify\selftest-final.log`（171,974 字节）；首次构建曾因新增断言子串误写 `_gtbox_cjk_font.ttf`（少了一个下划线关系，实际文件名为 `gtbox_cjk_font.ttf`）导致 6 条断言误报，已修正断言为 `gtbox_cjk_font.ttf` 后重编重跑（最终如上）；产品生成代码无该问题。

## 6. 改动文件
- `src\GTBox.Core\Engines\RenpyTranslationOverlay.cs`：移出/新增 `AppendFontFallback`、无条件且先于 say/runtime 调用一次；`_gtbox_string_types` 兼容元组；三处 isinstance 改用元组。`RenpyAdapter.cs`、`Renpy*.cs` 其它文件未改。
- `src\GTBox.App\SelfTest.RenpyOverlayCombos.cs`（新增）：8 条组合/Python2断言；`src\GTBox.App\SelfTest.cs` 仅加 `TestRenpyOverlayCombos();` 一行（文件另有并发代理改动）。
- `tools\compat-renpy-verify\host-run-debug7.ps1`（新增，隔离 Debug 宿主，仅本轮 harness 用）；其它工具未改（`host-run-debug6.ps1`、`drive-game.ps1` 为前轮已有）。
- 未改其它引擎/版本，未 commit/push/Release/签名、未联网/接 Provider、未改原件/H 数据。

## 7. 证据路径（仓库外根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\`）
- `evidence\body7-verify\selftest-final.log`、`selftest-full.log`
- `evidence\body7-verify\harness-{runtime-only-host,ui-only-host,full-wife-host}.log`、`harness-ui-only-observed.{png,zh.ocr.txt}`、`harness-full-wife-observed.{png,zh.ocr.txt}`、`harness-remove-wife.txt`、`harness-remove-full-wife.txt`
- `evidence\wife2wench-body7-dbg\`（最后一次为完整 Wife 运行 observed；runtime-only/ui-only 的 observed 已被后续覆盖但 console 日志保留完整 OCR/结果）
- 数据：`data\body7-{ui-only,runtime-only,selftest}`（两个最小真实 harness 项目）、`data\body5-wife2wench`（完整测试项目）；`data\body7-selftest\logs\`。
- 构建/工具：`fix\artifacts7\`、`tools\compat-renpy-verify\host-run-debug7.ps1`。
