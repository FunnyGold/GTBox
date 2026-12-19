"""把 tools/h2-realtime-spike/h2_bridge.js（已在真实 MV 原型上跑通 harness 的同一份 JS）
逐字嵌入 src/GTBox.Core/Runtime/H2RealtimeBridge.cs 的 C# 原始字符串模板，保证“测过的就是交付的”。

用法：py -X utf8 sync_csharp.py [--check]
--check 只比较现有 C# 文件是否与 h2_bridge.js 同步，不写文件。
"""
from __future__ import annotations

import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
REPO = HERE.parent.parent
JS = HERE / "h2_bridge.js"
CS = REPO / "src" / "GTBox.Core" / "Runtime" / "H2RealtimeBridge.cs"

HEADER = '''using System.Text.Json;

namespace GTBox.Core.Runtime;

/// <summary>
/// H2 实时补译 PoC（默认关闭）配置。字段名以 camelCase 序列化进脚本。
/// 本类型只生成独立脚本，不改变 RuntimeInjection.BuildScript 的默认输出；宿主仅在用户显式开启且
/// RuntimeInjection 已以 enginePatch:true 安装后，才追加执行本脚本。
/// </summary>
public sealed class H2RealtimeOptions
{
    /// <summary>总开关，默认 false：脚本不挂任何原型、不发任何请求、不创建 window.__gtboxH2。</summary>
    public bool Enabled { get; set; } = false;
    /// <summary>false 时只暴露 window.__gtboxH2Install 供宿主/测试按需安装（库模式）。</summary>
    public bool AutoInstall { get; set; } = true;
    /// <summary>本机翻译服务 H2 专用端点，仅允许回环 http 地址（127.0.0.1/localhost/[::1]）。</summary>
    public string Endpoint { get; set; } = "";
    /// <summary>每会话随机 token（至少 16 字符），只放到 X-GTBox-H2-Token 请求头发给本机服务。</summary>
    public string Token { get; set; } = "";
    public int TimeoutMs { get; set; } = 4000;
    public int MinSourceChars { get; set; } = 2;
    public int MaxSourceChars { get; set; } = 300;
    public int MaxRequestsPerSession { get; set; } = 40;
    public int MaxCharsPerSession { get; set; } = 8000;
    public int MinIntervalMs { get; set; } = 250;
    public int MaxInFlight { get; set; } = 1;
    public int MaxQueue { get; set; } = 4;
    public int FailureCooldownMs { get; set; } = 15000;
    /// <summary>只把匹配该正则的纯文本送去翻译；默认仅含拉丁字母的句子（避免把已是中文的文本再送一次）。</summary>
    public string SourcePattern { get; set; } = "[A-Za-z]{2,}";
    /// <summary>按消息窗实际宽度给译文插入换行（MV/MZ 不会自动折行）。</summary>
    public bool Wrap { get; set; } = true;
    /// <summary>新消息到来/关闭开关时尽力取消旧的在途请求与排队。</summary>
    public bool AbortStale { get; set; } = true;
}

/// <summary>
/// H2 实时补译桥：在现有 RuntimeInjection 字典补丁外层再包一层 Window_Message.prototype.startMessage。
/// 预翻字典命中 → 完全走原逻辑；未命中 → 同步显示原文，异步请求本机翻译服务，成功且仍是当前消息时重启消息窗回填。
/// 脚本正文与 tools/h2-realtime-spike/h2_bridge.js 逐字一致（由 tools/h2-realtime-spike/sync_csharp.py 生成/校验）。
/// </summary>
public static class H2RealtimeBridge
{
    public const string Version = "h2-spike-0.1";
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private const string Template = """
'''

FOOTER = '''
""";

    /// <summary>生成可执行注入脚本（最后表达式返回安装回执 JSON 字符串）。</summary>
    public static string BuildScript(H2RealtimeOptions? options = null)
    {
        var opt = options ?? new H2RealtimeOptions();
        var json = JsonSerializer.Serialize(opt, JsonOpts);
        return Template.Replace("__H2_CONFIG_JSON__", json);
    }
}
'''


def build() -> str:
    js = JS.read_text(encoding="utf-8")
    if '"""' in js:
        raise SystemExit("h2_bridge.js 含有三连双引号，无法嵌入 C# 原始字符串模板")
    if "__H2_CONFIG_JSON__" not in js:
        raise SystemExit("h2_bridge.js 缺少 __H2_CONFIG_JSON__ 配置占位符")
    return HEADER + js + FOOTER


def main() -> int:
    content = build()
    if "--check" in sys.argv:
        cur = CS.read_text(encoding="utf-8") if CS.exists() else ""
        same = cur == content
        print("SYNC" if same else "OUT_OF_SYNC")
        return 0 if same else 1
    CS.write_text(content, encoding="utf-8", newline="\n")
    print(f"wrote {CS} ({len(content)} chars)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
