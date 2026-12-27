# Godot 运行时代码执行桥 `godotscript --eval-gd`（Expression + 目标对象）真机验证（2026-12-28，Round182）

- 起点 H1.88.17/a4823f5c；本轮产品推进到 **1.88.18**（本地，未 push/Release/签名）。未测魔女；未改原件/真实 H/APPDATA；测试 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 均隔离 audit `r182-godot-eval`；按 PID 结束，final 无 GoingFlat 残留；无 override.cfg/未写游戏目录。
- 对象：GoingFlat.exe（Godot 4.4.1；main_scene=`res://ui_alt/main.tscn`）。

## 1. Expression 基础探针（r182 eval_probe/eval_probe2）
- `Expression.new().parse(code)` + `execute([], base)`：
  - `base=self`（SceneTree）：`root.get_child_count()` → 5；`root.get_node_or_null('Game') != null` → true；`1+2*3` → 7。
  - `base=self` 下 `Engine.set(...)` / `OS.get_name()` 失败：`Invalid named index 'Engine' for base type Object`（Expression 不解析全局单例名；需要相应 base）。
  - `base=Engine`：`set('time_scale', 2.0)` → parse=0、result=null、exec_err 空；`get('time_scale')` → 2.0；`Engine.time_scale=2.0`。
  - `base=root.get_node_or_null("Game")`（autoload）：`get_class()` → `Node`。
  - 结论：**指定 base 对象**即可访问 Engine / autoload / current_scene / SceneTree root；Expression 仅支持表达式（方法调用/属性访问/运算），不是任意语句块。

## 2. 产品改动（1.88.18）
- `GodotScriptBridge.BuildBootScript/Generate` 新增 `evalCode`、`evalTarget`：
  - 生成 `const EVAL_TARGET = "..."`、`const EVAL_CODE = "..."`（字符串转义）；空则 `EVAL_CODE=""` 不执行。
  - `var _start_ms`（_initialize 记 `Time.get_ticks_msec()`）、`var _eval_done`。
  - `_resolve_eval_target()`：`engine`→`Engine`；`scene`/空→`self`；`current_scene`→`current_scene`；`autoload:Name`→`root.get_node_or_null(Name)`；`node:Path`（支持 `/root/...` 去前缀）→`root.get_node_or_null(path)`；其它→null。
  - `_run_eval()`：写 `eval_start target=... code_len=...`；target 空写 `eval_target_null`；`Expression.new().parse(EVAL_CODE)` 失败写 `eval_parse_error=...` 并返回；否则 `expr.execute([], base)`，写 `eval_result=...`、`eval_execute_error=...`、`eval_time_scale=...`。不因解析/执行错误中断脚本。
  - `_process`：启动约 2s 后（`Time.get_ticks_msec()-_start_ms >= 2000`）执行一次；`engine`/`scene`/`autoload:` 到点即执行；`current_scene`/`node:` 等 `current_scene != null`，最多到 8s 仍执行（可能 target null/log）。
- `GodotScriptCommand` 新增 `--eval-gd <表达式>` + `--eval-target <scene|engine|current_scene|autoload:Name|node:Path>`：
  - 未提供 `--eval-gd` 不执行；`--eval-gd` 无值 exit1 并提示示例；默认 target=scene。
  - 帮助/提示注明：单机离线自有游戏、作弊/修改风险自担、解析/执行错误只记日志不崩、current_scene/node 等待主场景最多至8秒。
- `SelfTest.GodotScriptBridge.cs` 新增第 5 条断言：`EVAL_TARGET="engine"`/`EVAL_CODE="set('time_scale', 2.0)"`/`Expression.new()`/`expr.parse(EVAL_CODE)`/`expr.execute([], base)`/engine 分支/`eval_execute_error=`/`eval_time_scale=`/`>=2000` 扫描条件。Debug selftest **1716/1716 PASS**（日志 `r182-godot-eval\selftest-debug\logs\selftest-20261228-015607.log`）。

## 3. 真机 E2E（Debug CLI；均 `--no-overlay` 隔离环境）
### 3.1 engine 目标：设 time_scale=2.0
- 命令：`godotscript --game "<GoingFlat>" --launch --no-overlay --eval-target engine --eval-gd "set('time_scale', 2.0)"`
- CLI exit0；启动 PID34492；日志（`ev-engine-appdata`）：
  `initialize / eval_start target=engine code_len=22 / eval_result=<null> / eval_execute_error= / eval_time_scale=2.0 / change_scene_to_file res://ui_alt/main.tscn => 0`
- 说明：低帧率下 eval 在 2s 时先于第2帧主场景加载执行（engine 目标无需等场景）；`time_scale` 实际变为 2.0。按 PID 清理无残留。
### 3.2 autoload 目标：Game.get_class()
- 命令：`--eval-target autoload:Game --eval-gd "get_class()"`
- CLI exit0；PID5904；日志：`initialize / eval_start target=autoload:Game code_len=11 / eval_result=Node / eval_execute_error= / eval_time_scale=1.0`；无残留。
### 3.3 current_scene 目标：等主场景加载
- 命令：`--eval-target current_scene --eval-gd "get_class()"`
- CLI exit0；PID29392；日志：
  `initialize / change_scene_to_file res://ui_alt/main.tscn => 0 / eval_start target=current_scene code_len=11 / eval_result=Control / eval_execute_error= / eval_time_scale=1.0 / frames=90 current_scene=AltMain:<Control#...>`
  → 等待主场景确实生效，结果为 `Control`（AltMain）；无残留。
- 首次低帧率下旧实现会在 2s 先于场景加载执行；本轮已改为 current_scene/node 等场景加载（最多至8s）后验证。

## 4. 边界与安全
- **仅单机离线自有游戏**；`--eval-gd` 在游戏进程内执行用户提供的 GDScript 表达式，属于修改游戏运行时状态/作弊的执行层底座；严禁用于联机/竞技/反作弊/DRM；后果/风险由使用者承担。
- Expression 只支持单个表达式（方法调用/属性访问/运算等），不支持语句块/循环/import；无沙箱/权限隔离；能调用游戏对象方法（如 autoload 的 call）即拥有该对象能力；产品只记录日志，不内置任何具体游戏作弊规则/自动执行/持久化。
- `engine`/`scene`/`autoload:` 约 2s 执行；`current_scene`/`node:` 等待主场景加载最多 8s；低帧率下时机可能更晚；target 为空记 `eval_target_null`；执行错误/解析错误只写日志（Godot 自身可能同时向 stderr 打印），游戏可能继续也可能因用户表达式改变状态而异常。
- 无 F8 面板/热键 UI、无 CheatBridge IPC/独立命令协议、无多表达式/批量规则、无回滚；仅 GoingFlat/Godot 4.4.1 实测；4.6.3 `--script` 不生效（Round179）；系统字体运行时加载不打包。
- 未测魔女；未改真实 H/APPDATA；未 push/Release/签名。
