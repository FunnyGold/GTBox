using System.Text.Json;
using System.Text.Json.Serialization;

namespace GTBox.Core.Launching;

/// <summary>
/// GTBox 自研日区启动（GTBox.Locale）在目标进程内生成的回执。
/// 回执由 Hook DLL 的工作线程在目标进程内通过真实系统 API 重新读取实际值后写成；
/// 只有拿到且校验通过的回执，调用方才能向用户显示“日区启动成功”。
/// 这里的所有字段都只是数据，不代表对任意程序的运行兼容性承诺。
/// </summary>
public sealed class OwnLocaleReceipt
{
    public int Schema { get; set; }
    public int Pid { get; set; }
    public string Token { get; set; } = "";
    public string Arch { get; set; } = "";
    public string HookDll { get; set; } = "";
    public int HookCount { get; set; }
    public List<string> HookFailures { get; set; } = new();

    /// <summary>除固定字段外的所有进程内实测值（getAcp、getOemCp、tzBias、getDateFormatW_... 等）。</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement> Observed { get; set; } = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static bool TryParse(string json, out OwnLocaleReceipt? receipt, out string error)
    {
        receipt = null;
        error = "";
        try
        {
            var r = JsonSerializer.Deserialize<OwnLocaleReceipt>(json, JsonOptions);
            if (r is null)
            {
                error = "回执为空";
                return false;
            }
            receipt = r;
            return true;
        }
        catch (Exception ex)
        {
            error = "回执 JSON 解析失败：" + ex.Message;
            return false;
        }
    }

    /// <summary>读取一个字符串型实测值（取不到返回 null）。</summary>
    public string? GetString(string key)
        => Observed.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>读取一个整数型实测值（取不到返回 null）。</summary>
    public long? GetInt64(string key)
    {
        if (!Observed.TryGetValue(key, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var n)) return n;
        return null;
    }

    public int? GetInt32(string key)
    {
        var n = GetInt64(key);
        return n is null ? null : unchecked((int)n.Value);
    }

    /// <summary>回执的固定字段与关键实测值是否自洽（不涉及进程退出后的状态）。</summary>
    public bool LooksConsistent => Schema == 1 && HookCount > 0 && Pid > 0 && Token.Length > 0;
}
