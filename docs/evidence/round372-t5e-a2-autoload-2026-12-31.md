# Round277 证据：T5-E A2 前置——Godot 4.7.0/4.7.2 外部 override.cfg [autoload] 可行性探针

日期：2026-12-31 08:1x；轮次：Round277；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，无代码改动）；非注入脚本/配置分支（不计入注入验收）；审计 `r372-t5e-a2-autoload`。

## 1. 背景
`godotscript` 产品仅支持 4.4.x（`--script`）与 4.6.x（override `[autoload]`）；对 4.7.x 默认拒绝（`--force` 仅按 `--script` 尝试）。Round276 已证 GoingFlat 4.4.1 读取 exe 旁 override.cfg。本轮验证 4.7.0 Justan 与 4.7.2 Mobhent 是否同样读取 override.cfg 并支持外部绝对路径 GDScript autoload，为 A2 字体 fallback 铺路。

## 2. 隔离与样本
- Justan：仅复制 `JustanNPC_0.2.exe`（109,387,776B SHA `5AD34BCF…0D723`）+ `JustanNPC_0.2.pck`（89,233,092B SHA `37247EB0…9C1C3`）；Mobhent：仅复制 `Mobhent.exe`（477,538,104B SHA `6908C8C7…58CE5`）。
- 子进程 `APPDATA`/`LOCALAPPDATA` 重定向到各自审计目录；真实 `%APPDATA%\Godot` 未被触碰（最新写入仍 2026/12/30 17:55）；未注入/未改 PCK/EXE；原样本哈希未变。
- 探针 `probe_autoload.gd`（extends Node）：`_ready()` 打印 `GTBOXAUTOLOADPROBE 4.7.0 ok` 并写 `user://gtbox_autoload_probe.txt`（内容同）。未包含字体逻辑，仅门禁探针。

## 3. 结果
### 3.1 Justan 4.7.0（三组，`run_autoload.py`）
| 组 | override.cfg | 窗口标题 MainWindowTitle | 探针 stdout/文件 |
|---|---|---|---|
| baseline | 无 | `JustanNPC` | 无命中 / 无文件 |
| title | `[application] config/name="GTBoxA2ProbeTitle"` | **`GTBoxA2ProbeTitle`** | 无命中 / 无文件 |
| autoload | 同上 name=`GTBoxA2ProbeAutoload` + `[autoload] GTBoxA2Probe="*G:/.../probe_autoload.gd"` | **`GTBoxA2ProbeAutoload`** | **stdout 命中 `GTBOXAUTOLOADPROBE 4.7.0 ok`**；文件 `appdata/Godot/app_userdata/GTBoxA2ProbeAutoload/gtbox_autoload_probe.txt` 内容同 |

- 结论：**Justan 4.7.0 读取 exe 旁 override.cfg，`[application]` 与 `[autoload]` 均生效**；外部绝对路径 GDScript autoload 实际执行。
- Justan 三组 stderr 均有相同 3 条基线即存在的错误：`Unrecognized UID: uid://cnlu56sld1i0u`、`No loader found for resource: res://`、`Failed to instantiate an autoload, can't load from path: .`（baseline 也有，非 override 引入；我们的 autoload 仍执行成功）。

### 3.2 Mobhent 4.7.2（`mobhentun-autoload`）
- override 仅 `[autoload] GTBoxA2Probe="*G:/.../mobhent/probe_autoload.gd"`（不改 name）。
- 结果：标题 `Mobhent`；**探针文件 `appdata/Godot/app_userdata/Mobhent/gtbox_autoload_probe.txt` 出现**、内容 `GTBOXAUTOLOADPROBE 4.7.0 ok`，stdout 也命中同一行；过程约 30s 内出现窗口与探针。
- stderr 仅 Vulkan loader/RGB8 既有警告，无字体/autoload 错误。

## 4. 结论与边界
- **4.7.0 Justan 与 4.7.2 Mobhent 均支持 exe 旁 override.cfg 与外部绝对路径 GDScript autoload**；A2 机制在 4.7.x 可行（4.4.1 override 读取已于 Round276 验证；4.6.3 autoload 历史已验）。
- 尚未实现/验证字体 fallback（本轮探针不含字体代码）；也**未**修改产品 `godotscript` 对 4.7 的版本门禁（仍默认拒绝/仅 4.6 autoload 支持），后续若要产品化需补 4.7 版本识别、override 临时写入/清理与安全回归并升版。
- 清理：work/appdata/localappdata 已删；残留进程 none；原样本哈希未变；真实 APPDATA 未触碰。
- 未 push（记录提交后本地领先3，下一节点 Round285）。
