using System.Globalization;
using System.Text.Json;

namespace GTBox.Core.Engines;

/// <summary>
/// T2 RGSS(VX Ace) 悬浮层修改器：由 GTBox 悬浮层按钮触发，宿主经注入桥（RgssInjectionClient.Eval）
/// 在游戏主线程执行 Ruby 命令并把真实状态写 JSON 回读；不安装/不写脚本文件，不依赖游戏内 F8 面板。
/// </summary>
public static class RgssModifier
{
    public const string ActionGoldAdd10000 = "gold_add_10000";
    public const string ActionToggleGod = "toggle_god";
    public const string ActionToggleWall = "toggle_wall";
    public const string ActionToggleNoEncounter = "toggle_no_encounter";
    public const string ActionSpeedPrefix = "speed_set:";
    public const string ActionRestoreAll = "restore_all";

    /// <summary>把悬浮层动作转换为注入 Ruby；未知动作/越界参数返回 false（不抛异常）。</summary>
    public static bool TryBuildActionRuby(string? action, out string ruby, out string label)
    {
        ruby = ""; label = "";
        var a = (action ?? "").Trim();
        switch (a)
        {
            case ActionGoldAdd10000:
                // VX Ace 的 Game_Party#gold 只有读取器；加钱必须走 gain_gold（与 RgssCheats F8 面板一致）。
                ruby = "$game_party.gain_gold(10000)"; label = "金钱 +10000"; return true;
            case ActionToggleGod:
                ruby = "::GTBoxCheats.god = !::GTBoxCheats.god?"; label = "无敌开关"; return true;
            case ActionToggleWall:
                ruby = "::GTBoxCheats.noclip = !::GTBoxCheats.noclip?"; label = "穿墙开关"; return true;
            case ActionToggleNoEncounter:
                ruby = "::GTBoxCheats.no_encounter = !::GTBoxCheats.no_encounter?"; label = "不遇敌开关"; return true;
            case ActionRestoreAll:
                ruby = "::GTBoxCheats.god = false; ::GTBoxCheats.noclip = false; ::GTBoxCheats.no_encounter = false; ::GTBoxCheats.speed = 1";
                label = "全部恢复默认（无敌/穿墙/不遇敌/移速）"; return true;
            default:
                if (a.StartsWith(ActionSpeedPrefix, StringComparison.Ordinal))
                {
                    var s = a.Substring(ActionSpeedPrefix.Length);
                    if (int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 1 && n <= 4)
                    {
                        ruby = "::GTBoxCheats.speed = " + n.ToString(CultureInfo.InvariantCulture);
                        label = "移速 " + n + "×";
                        return true;
                    }
                }
                return false;
        }
    }

    /// <summary>生成只读状态查询 Ruby：把真实游戏状态写 JSON 到 statePath（供宿主回读；不依赖游戏内 UI）。</summary>
    public static string BuildStateRuby(string statePath)
    {
        var p = EscapeRubySingleQuoted(statePath);
        return """
# encoding: UTF-8
begin
  _ingame = (defined?($game_party) && $game_party && defined?($game_map) && $game_map && defined?($game_player) && $game_player ? true : false)
  _g = (($game_party.gold rescue 0) || 0).to_i
  _gd = (defined?(::GTBoxCheats) && ::GTBoxCheats.respond_to?(:god?) ? (::GTBoxCheats.god? ? true : false) : false)
  _w = (defined?(::GTBoxCheats) && ::GTBoxCheats.respond_to?(:noclip?) ? (::GTBoxCheats.noclip? ? true : false) : false)
  _ne = (defined?(::GTBoxCheats) && ::GTBoxCheats.respond_to?(:no_encounter?) ? (::GTBoxCheats.no_encounter? ? true : false) : false)
  _sp = (defined?(::GTBoxCheats) && ::GTBoxCheats.respond_to?(:speed) ? (::GTBoxCheats.speed || 1).to_i : 1)
  _map = (defined?($game_map) ? $game_map : nil)
  _mid = (_map ? _map.map_id.to_i : 0)
  _mname = ""
  begin
    if _map && defined?($data_mapinfos) && $data_mapinfos && $data_mapinfos[_map.map_id]
      _mname = $data_mapinfos[_map.map_id].name.to_s
    end
  rescue Exception
    _mname = ""
  end
  _px = (defined?($game_player) && $game_player ? $game_player.x.to_i : -1)
  _py = (defined?($game_player) && $game_player ? $game_player.y.to_i : -1)
  _mod = (_gd ? 1 : 0) + (_w ? 1 : 0) + (_ne ? 1 : 0) + (_sp > 1 ? 1 : 0)
  _json = "{\"ok\":true,\"inGame\":#{_ingame},\"gold\":#{_g},\"god\":#{_gd},\"wall\":#{_w},\"noEncounter\":#{_ne},\"speed\":#{_sp},\"mapId\":#{_mid},\"mapName\":#{_mname.inspect},\"playerX\":#{_px},\"playerY\":#{_py},\"modifiedCount\":#{_mod}}"
  File.open('__PATH__','wb'){|f| f.write(_json)}
rescue Exception => e
  begin
    _err = "{\"ok\":false,\"error\":#{(e.class.to_s + ': ' + e.message.to_s).inspect}}"
    File.open('__PATH__','wb'){|f| f.write(_err)}
  rescue Exception
  end
end
""".Replace("__PATH__", p);
    }

    /// <summary>解析状态 JSON；格式错误/缺失返回 null，ok=false 时带 Error。</summary>
    public static RuntimeModifierState? ParseState(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) return null;
            var st = new RuntimeModifierState { IsRgss = true };
            st.Ok = r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;
            if (!st.Ok)
            {
                st.Error = r.TryGetProperty("error", out var err) ? (err.GetString() ?? "未知错误") : "状态读取失败";
                return st;
            }
            st.Gold = r.TryGetProperty("gold", out var g) && g.TryGetInt32(out var gi) ? gi : 0;
            st.InGame = r.TryGetProperty("inGame", out var ig) && ig.ValueKind == JsonValueKind.True;
            st.God = r.TryGetProperty("god", out var gd) && gd.ValueKind == JsonValueKind.True;
            st.Wall = r.TryGetProperty("wall", out var w) && w.ValueKind == JsonValueKind.True;
            st.NoEncounter = r.TryGetProperty("noEncounter", out var ne) && ne.ValueKind == JsonValueKind.True;
            st.Speed = r.TryGetProperty("speed", out var sp) && sp.TryGetInt32(out var spi) ? spi : 1;
            st.GameSpeed = st.Speed;
            st.MapId = r.TryGetProperty("mapId", out var mi) && mi.TryGetInt32(out var mii) ? mii : 0;
            st.MapName = r.TryGetProperty("mapName", out var mn) ? (mn.GetString() ?? "") : "";
            st.PlayerX = r.TryGetProperty("playerX", out var px) && px.TryGetInt32(out var pxi) ? pxi : -1;
            st.PlayerY = r.TryGetProperty("playerY", out var py) && py.TryGetInt32(out var pyi) ? pyi : -1;
            st.ModifiedCount = r.TryGetProperty("modifiedCount", out var mc) && mc.TryGetInt32(out var mci) ? mci : 0;
            return st;
        }
        catch { return null; }
    }

    private static string EscapeRubySingleQuoted(string s) => s.Replace("\\", "\\\\").Replace("'", "\\'");
}
