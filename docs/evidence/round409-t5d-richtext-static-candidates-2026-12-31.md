# Round310 证据：T5-D 2.2 Godot 4.7.x（Justan 4.7.0 / Mobhent 4.7.2）RichTextLabel 静态候选入口只读分析

日期：2026-12-31；轮次：Round310；产品/H **1.89.7**（本轮无代码/版本改动）；T5-D 文本覆盖（只读静态；**未启动游戏/未注入/未做作弊 UI 验收**）；审计 `r409-t5d-richtext-static-candidates`。

## 1. 方法（只读，不依赖 REA provider）
- 设备环境：REA 的 rizin/objdump provider 无法启动（rizin 未安装、配置 objdump 启动失败），改用 Python 自带 PE 解析 + 已安装 capstone 反汇编，仅读取 Justan/Mobhent exe，不修改任何样本/产品。
- Godot 4.7.x 仍保留 `RichTextLabel` 的类方法名表（NUL 分隔，位于 `.rdata` 文件偏移 0x534af46/0x536407e 附近）：`get_parsed_text`、`add_text`、`set_text`、`append_text` 等。
- 在 `.text` 中扫描 RIP-relative `lea` 对方法名串 RVA 的引用，找到 RichTextLabel 的 `_bind_methods` 类绑定片段；同片段中 `lea rax,[rip+disp]` 的 RIP 目标即被绑定方法的实现函数地址（随后 `lea rcx` 载入方法名、调用绑定函数）。
- 对每个候选：反汇编入口，按 native 桥约束（14 字节绝对跳转且 stolen 必须是完整指令边界）取首个 ≥14 字节的指令边界；核对 `.pdata` RUNTIME_FUNCTION 是否以该 RVA 为函数起点；对比两款 4.7.x 与现有 4.4/4.6 桶序言。

## 2. 结果（`candidates.json` / `candidates.txt`）
### 2.1 Justan 4.7.0（109,387,776B SHA `5AD34B…D723`）
| 方法 | 绑定 LEA VA | 候选函数 RVA | stolen | ExpectedHex | `.pdata` 函数起点 |
|---|---|---:|---:|---|---|
| RichTextLabel::add_text | 0x14193cba9 | **0x1965880** | **19** | `4157415641554154555756534881ecd8000000` | true |
| RichTextLabel::set_text | 0x14193cbd3 | **0x1970470** | **16** | `4883ec384989d1488b124989c84885d2` | true |
| RichTextLabel::append_text | 0x14193ff7a | **0x19664d0** | **19** | `4157415641554154555756534881ecf8020000` | true |
| RichTextLabel::get_parsed_text（参考，不钩） | 0x14193caf7 | 0x192bc30 | - | 序言 `5756534883ec20…` | true |

### 2.2 Mobhent 4.7.2（477,538,104B SHA `6908C8C7…58CE5`）
| 方法 | 绑定 LEA VA | 候选函数 RVA | stolen | ExpectedHex | `.pdata` 函数起点 |
|---|---|---:|---:|---|---|
| RichTextLabel::add_text | 0x141940ba9 | **0x1969900** | **19** | `4157415641554154555756534881ecd8000000` | true |
| RichTextLabel::set_text | 0x141940bd3 | **0x1974550** | **16** | `4883ec384989d1488b124989c84885d2` | true |
| RichTextLabel::append_text | 0x141943f7a | **0x196a550** | **19** | `4157415641554154555756534881ecf8020000` | true |
| RichTextLabel::get_parsed_text（参考，不钩） | 0x141940af7 | 0x192fcf0 | - | 序言 `5756534883ec20…` | true |

- 两款 4.7.x 的方法绑定代码整体相差 **+0x4000**，三个候选入口序言/ExpectedHex 完全一致；均通过 `.pdata` 函数起点校验。
- 与现有桶对比：`add_text` 4.6 前缀 `...81ecc8000000`，4.7.x 为 `...81ecd8000000`（栈帧 0xd8，比 4.6 大 0x10）；`append_text` 前缀与 4.4/4.6 相同（`...ecf8020000`）；`set_text` 4.7.x 序言从 4.6 的 `53 48 83 ec 30 49 89 d0 48 8b 12 48 89 cb`（stolen14）变为 `48 83 ec 38 49 89 d1 48 8b 12 49 89 c8 48 85 d2`（stolen16，且多了 r9/r8 相关 mov 与 test）。

## 3. 尚未实施（下一步）
- 本轮**仅静态分析**：未改 `GodotNativeBuckets`/native `bridge.cpp`/`injector.cpp`/`verify_bucket.py`，未重编二进制、未安装钩子、未启动游戏、未注入、未触碰 APPDATA；无产品改动、H 保持 1.89.7。
- 下轮实施需：扩展 native 钩子槽（当前 `kHookCount=10`；Justan/Mobhent 各新增 3 个 RichTextLabel 入口，需扩槽/或共享 detour）、`Hook*` 调用约定与 trampoline ABI 核对（尤其 4.7.x `set_text` 序言变化，不可直接照搬 4.6 钩子签名）、`injector.cpp` `hook_names[10]`、`GodotNativeBuckets.Hooks`（RVA/stolen/ExpectedHex）、`verify_bucket.py`/许可声明哈希/固定 PE 时间戳重编、selftest 桶表断言、Justan/Mobhent 隔离副本真机 capture 验证（确认游戏流程是否实际调用 RichTextLabel；若样本不调用则只能证明钩子安装/不崩/计数，capture 命中需另找场景）。
- 风险：静态候选虽通过绑定引用 + `.pdata` 起点校验，仍不等于 ABI/运行时安全；需动态验证后再宣布 RichTextLabel 4.7.x 覆盖。
- 本轮无 push（领先8，下一节点 Round315）。
