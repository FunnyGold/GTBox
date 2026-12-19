using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// P1-2：RGSS（XP / VX / VX Ace）实时地图的数据协议。
/// 作弊脚本（RgssCheats 的 Ruby 模板）里挂一个只读 MapProbe，在 Scene_Map#update 中按需把当前地图快照写到
/// GTBox 数据目录的 live-map\&lt;gameId&gt;.json；GTBox 侧读文件后用与 MV/MZ 相同的 RuntimeMapSnapshot 渲染。
/// 只读 $game_map / $game_player；不写游戏存档、不改内存。装/卸仍走现有 RgssCheats 安装链路（会写 Scripts.gtbox.*）。
/// </summary>
public static class RgssMapProbe
{
    public static string OutputPath(GameEntry g) =>
        Path.Combine(AppPaths.DataDir, "live-map", g.Id + ".json");

    public static string CommandPath(GameEntry g) =>
        Path.Combine(AppPaths.DataDir, "live-map", g.Id + ".cmd");

    public static string OutputDir(GameEntry g) =>
        Path.Combine(AppPaths.DataDir, "live-map");

    public static string BuildRubySnippet(GameEntry g)
    {
        var path = OutputPath(g).Replace("\\", "\\\\").Replace("'", "\\'");
        var cmd = CommandPath(g).Replace("\\", "\\\\").Replace("'", "\\'");
        return RubyTemplate.Replace("__MAP_OUT__", path).Replace("__MAP_CMD__", cmd);
    }

    /// <summary>兼容 Ruby 1.8（XP/VX）与 Ruby 1.9+（VX Ace）；无外部 gem 依赖。</summary>
    private const string RubyTemplate = """
module GTBoxCheats
    module MapProbe
    OUT = '__MAP_OUT__'
    CMD = '__MAP_CMD__'
    @map_id = nil
    @cells = ""
    @map_name = ""
    @w = 0
    @h = 0
    @last_tick = 0
    @last_sig = nil
    class << self
      def tick
        now = Time.now.to_f
        return if now - @last_tick < 0.25
        @last_tick = now
        return unless $game_map && $game_player
        consume_command
        mid = $game_map.map_id
        rebuild(mid) if @map_id != mid
        px = $game_player.x
        py = $game_player.y
        dir = $game_player.direction
        evs = []
        begin
          events = $game_map.events || {}
          events.each do |id, ev|
            begin
              nm = ""
              begin
                raw = ev.instance_variable_get(:@event)
                nm = raw.name.to_s if raw && raw.respond_to?(:name)
              rescue
                nm = ""
              end
              if nm.empty?
                begin
                  nm = ev.name.to_s if ev.respond_to?(:name)
                rescue
                  nm = ""
                end
              end
              evid = id
              begin
                evid = ev.id if ev.respond_to?(:id) && !ev.id.nil?
              rescue
                evid = id
              end
              pc = 0
              pi = -1
              tr = -1
              ct = false
              cond = ''
              begin
                raw2 = ev.instance_variable_get(:@event)
                pgs = raw2.pages if raw2 && raw2.respond_to?(:pages)
                if pgs
                  pc = pgs.size
                  cur = ev.instance_variable_get(:@page)
                  if cur
                    pi = pgs.index(cur) || -1
                    tr = cur.trigger.to_i if cur.respond_to?(:trigger)
                    ct = true
                    begin
                      cnd = cur.condition
                      cp = []
                      if cnd
                        cp << "开关 #{cnd.switch1_id} = ON" if cnd.respond_to?(:switch1_valid) && cnd.switch1_valid
                        cp << "开关 #{cnd.switch2_id} = ON" if cnd.respond_to?(:switch2_valid) && cnd.switch2_valid
                        cp << "变量 #{cnd.variable_id} ≥ #{cnd.variable_value}" if cnd.respond_to?(:variable_valid) && cnd.variable_valid
                        cp << "独立开关 #{cnd.self_switch_ch} = ON" if cnd.respond_to?(:self_switch_valid) && cnd.self_switch_valid
                        cp << "持有道具 #{cnd.item_id}" if cnd.respond_to?(:item_valid) && cnd.item_valid
                        cp << "角色 #{cnd.actor_id} 在队" if cnd.respond_to?(:actor_valid) && cnd.actor_valid
                      end
                      cond = cp.empty? ? '无条件' : cp.join(' · ')
                    rescue
                      cond = ''
                    end
                  end
                end
              rescue
              end
              evs << [evid, ev.x, ev.y, nm, pc, pi, tr, ct, cond]
            rescue
            end
          end
        rescue
        end
        ev_json = evs.map { |a| "{\"id\":#{a[0].to_i},\"x\":#{a[1].to_i},\"y\":#{a[2].to_i},\"name\":\"#{esc(a[3])}\",\"pages\":#{a[4].to_i},\"pageIndex\":#{a[5].to_i},\"trigger\":#{a[6].to_i},\"canTrigger\":#{a[7] ? 'true' : 'false'},\"conditions\":\"#{esc(a[8])}\"}" }.join(",")
        sig = "#{mid}|#{px}|#{py}|#{dir}|#{ev_json}"
        return if sig == @last_sig
        @last_sig = sig
        body = "{\"ok\":true,\"waiting\":false,\"id\":#{mid},\"name\":\"#{esc(@map_name)}\",\"width\":#{@w},\"height\":#{@h},\"tileWidth\":32,\"tileHeight\":32,\"player\":{\"x\":#{px},\"y\":#{py},\"d\":#{dir}},\"events\":[#{ev_json}],\"cells\":\"#{@cells}\"}"
        begin
          File.open(OUT, 'wb') { |f| f.write(body) }
        rescue
        end
      end
      def rebuild(mid)
        @map_id = mid
        @w = (begin; $game_map.width.to_i; rescue; 0; end)
        @h = (begin; $game_map.height.to_i; rescue; 0; end)
        @map_name = ""
        begin
          infos = $data_mapinfos || $data_map_infos
          info = infos[mid] if infos
          @map_name = info.name.to_s if info && info.respond_to?(:name)
        rescue
          @map_name = ""
        end
        s = ""
        y = 0
        while y < @h
          x = 0
          while x < @w
            ok = false
            [2, 4, 6, 8].each do |d|
              begin
                if $game_map.passable?(x, y, d)
                  ok = true
                  break
                end
              rescue
              end
            end
            s << (ok ? "1" : "0")
            x += 1
          end
          y += 1
        end
        @cells = s
        @last_sig = nil
      end
      def consume_command
        return unless File.exist?(CMD)
        raw = File.read(CMD)
        begin
          File.delete(CMD)
        rescue
        end
        parts = raw.strip.split(/\s+/)
        return unless parts[0] == 'teleport' && parts.length >= 3
        x = parts[1].to_i
        y = parts[2].to_i
        mid = $game_map.map_id
        begin
          $game_player.reserve_transfer(mid, x, y, $game_player.direction)
        rescue
          begin
            $game_player.reserve_transfer(mid, x, y)
          rescue
          end
        end
      rescue
      end
      def esc(s)
        s.to_s.gsub('\\') { '\\\\' }.gsub('"') { '\\"' }.gsub("\r", ' ').gsub("\n", ' ').gsub("\t", ' ')
      end
    end
  end
end
""";
}
