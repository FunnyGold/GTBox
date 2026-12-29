using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// RGSS3（VX Ace）作弊：不改原脚本，生成 Data\Scripts.gtbox.rvdata2 并让 Game.ini 指向它。
/// 面板按 F8 呼出，全部用 Ruby 游戏 API，不注入、不改内存。
/// </summary>
public static class RgssCheats
{
    public const string ScriptName = "GTBoxCheats";

    public static bool Supports(GameEntry g) => g.EngineId is "vxace" or "xp" or "vx";

    private static bool Legacy(GameEntry g) => g.EngineId is "xp" or "vx";

    private static string ScriptsFileName(GameEntry g) => g.EngineId switch
    {
        "xp" => "Scripts.rxdata",
        "vx" => "Scripts.rvdata",
        _ => "Scripts.rvdata2"
    };

    private static string ScriptsOutNameFor(GameEntry g) => g.EngineId switch
    {
        "xp" => "Scripts.gtbox.rxdata",
        "vx" => "Scripts.gtbox.rvdata",
        _ => "Scripts.gtbox.rvdata2"
    };

    private static string ArchiveNameFor(GameEntry g) => g.EngineId switch
    {
        "xp" => "Game.rgssad",
        "vx" => "Game.rgss2a",
        _ => "Game.rgss3a"
    };

    private static string DataDir(GameEntry g) => Path.Combine(g.RootDir, "Data");
    private static string IniPath(GameEntry g) => Path.Combine(g.RootDir, "Game.ini");

    private static string MarkerDir(GameEntry g) => Path.Combine(AppPaths.DataDir, "cheats", g.Id);
    private static string MarkerPath(GameEntry g) => Path.Combine(MarkerDir(g), "install.json");
    private static string IniBackupPath(GameEntry g) => Path.Combine(MarkerDir(g), "Game.ini.bak");

    public static string ScriptsOut(GameEntry g) => Path.Combine(DataDir(g), ScriptsOutNameFor(g));

    public static bool IsInstalled(GameEntry g)
    {
        try
        {
            if (!File.Exists(MarkerPath(g))) return false;
            var currentScripts = RgssIni.ReadScriptsValue(File.ReadAllBytes(IniPath(g)));
            if (currentScripts is null || !currentScripts.Contains(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase)) return false;

            var marker = System.Text.Json.JsonSerializer.Deserialize<RgssCheatMarker>(File.ReadAllText(MarkerPath(g)));
            if (marker is null) return false;
            if (!string.IsNullOrEmpty(marker.ArchiveEntry))
                return File.Exists(marker.ArchivePath) &&
                       RgssArchive.Read(marker.ArchivePath).Find(marker.ArchiveEntry) is not null;
            return File.Exists(ScriptsOut(g));
        }
        catch { return false; }
    }

    /// <summary>Game.ini 仍指向 GTBox 扩展脚本或输出脚本残留（例如数据目录/标记丢失）。</summary>
    public static bool HasResidual(GameEntry g)
    {
        try
        {
            if (File.Exists(ScriptsOut(g))) return true;
            if (!File.Exists(IniPath(g))) return false;
            var current = RgssIni.ReadScriptsValue(File.ReadAllBytes(IniPath(g)));
            return current is not null && current.EndsWith(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static (bool ok, string message) Install(GameEntry g, CheatOptions options)
    {
        try
        {
            if (!Supports(g)) return (false, "只支持 RPG Maker XP/VX/VX Ace。");
            if (!File.Exists(IniPath(g))) return (false, "找不到 Game.ini。");
            if (RgssFontFix.IsInstalled(g))
                return (false, "检测到 RGSS 字体修复已安装：请先卸载字体修复再安装 RGSS 作弊脚本（新版作弊脚本已内置 Font.default_name fallback）。");

            var iniBytes = File.ReadAllBytes(IniPath(g));
            // 重复安装必须幂等：否则会把当前 Scripts.gtbox 当作原始脚本，再追加一个 GTBoxCheats 段。
            if (IsInstalled(g))
                return (true, "RGSS 作弊脚本已安装（未重复写入；如需更改选项请先卸载后重装）。");
            var currentScripts = RgssIni.ReadScriptsValue(iniBytes);
            if (currentScripts is not null && currentScripts.EndsWith(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase))
                return (false, "Game.ini 已指向 " + ScriptsOutNameFor(g) + " 但安装标记缺失/不匹配；请先卸载后再重新安装。");

            var archivePath = Path.Combine(g.RootDir, ArchiveNameFor(g));
            if (File.Exists(archivePath))
                return InstallArchive(g, options, iniBytes, archivePath);

            var original = currentScripts;
            var originalPath = original is null
                ? Path.Combine(DataDir(g), ScriptsFileName(g))
                : Path.Combine(g.RootDir, original.Replace('/', '\\'));
            if (!File.Exists(originalPath))
                return (false, "找不到 " + originalPath + "（Data 可能被加密或改名）。");

            var raw = File.ReadAllBytes(originalPath);
            var sections = RgssScripts.Parse(raw);
            var maxId = sections.Count == 0 ? 0 : sections.Max(s => s.Id);

            Directory.CreateDirectory(RgssMapProbe.OutputDir(g));
            var code = BuildRubyScript(options, g);
            var appended = RgssScripts.InsertBeforeMain(raw, maxId + 1, ScriptName, code, Legacy(g));

            var check = RgssScripts.Parse(appended);
            if (check.Count != sections.Count + 1 || !check.Any(s => s.Name == ScriptName))
                return (false, "生成的脚本文件校验失败，已中止（游戏文件未改动）。");

            Directory.CreateDirectory(MarkerDir(g));
            // 只在第一次安装时备份原始 ini；否则"安装/更新"会拿已改过的 ini 覆盖备份，卸载后就还原不回去
            if (!File.Exists(IniBackupPath(g))) File.Copy(IniPath(g), IniBackupPath(g), true);

            var outPath = ScriptsOut(g);
            EncodingHelper.WriteBytes(outPath, appended);

            var newIni = RgssIni.SetScriptsValue(iniBytes, "Data\\" + ScriptsOutNameFor(g));
            var marker = new RgssCheatMarker
            {
                GameId = g.Id,
                IniPath = IniPath(g),
                IniBackupPath = IniBackupPath(g),
                ScriptsOut = outPath,
                OriginalScripts = originalPath,
                InstalledAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
            };
            var markerJson = System.Text.Json.JsonSerializer.Serialize(marker,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

            // 先落标记再切 ini：任何一步失败都把新增的脚本和标记清掉，
            // 不留「ini 指向不存在的脚本」或「装了却没标记、卸载时还原不回去」的状态
            try
            {
                EncodingHelper.WriteText(MarkerPath(g), markerJson, new UTF8Encoding(false));
                EncodingHelper.WriteBytes(IniPath(g), newIni);
            }
            catch
            {
                try { File.Delete(outPath); } catch { }
                try { File.Delete(MarkerPath(g)); } catch { }
                throw;
            }

            var msg = $"已安装 RGSS 作弊脚本：{ScriptName}（F8 呼出面板）";
            Log.Info(msg + " → " + outPath);
            return (true, msg);
        }
        catch (Exception ex)
        {
            Log.Error("RGSS 作弊安装失败：" + ex);
            return (false, "安装失败：" + ex.Message);
        }
    }

    public static (bool ok, string message) Uninstall(GameEntry g)
    {
        try
        {
            var notes = new List<string>();
            var marker = TryReadMarker(g);

            // 归档：优先用备份还原；备份丢了才从包里摘掉自己加的那一节
            if (marker is not null && !string.IsNullOrEmpty(marker.ArchiveBackupPath) &&
                File.Exists(marker.ArchiveBackupPath) && File.Exists(marker.ArchivePath))
            {
                try
                {
                    EncodingHelper.WriteBytes(marker.ArchivePath, File.ReadAllBytes(marker.ArchiveBackupPath));
                    notes.Add("加密包已从备份还原");
                }
                catch (Exception ex) { notes.Add("加密包还原失败：" + ex.Message); }
            }
            else if (marker is not null && !string.IsNullOrEmpty(marker.ArchiveEntry) &&
                     File.Exists(marker.ArchivePath))
            {
                try
                {
                    var archive = RgssArchive.Read(marker.ArchivePath);
                    archive.Entries.RemoveAll(e => e.Name.Equals(marker.ArchiveEntry, StringComparison.OrdinalIgnoreCase));
                    EncodingHelper.WriteBytes(marker.ArchivePath, archive.Build());
                    notes.Add("已从加密包移除作弊脚本");
                }
                catch (Exception ex) { notes.Add("加密包处理失败：" + ex.Message); }
            }

            if (File.Exists(IniBackupPath(g)))
            {
                try
                {
                    EncodingHelper.WriteBytes(IniPath(g), File.ReadAllBytes(IniBackupPath(g)));
                    notes.Add("Game.ini 已从备份还原");
                }
                catch (Exception ex) { notes.Add("Game.ini 还原失败：" + ex.Message); }
            }

            // 兜底：不管备份是否还原，只要 ini 还指向扩展脚本就改回标准脚本，
            // 否则（比如旧版本重复安装把已改过的 ini 存成了备份）游戏会因找不到脚本而起不来
            if (File.Exists(IniPath(g)))
            {
                var iniBytes = File.ReadAllBytes(IniPath(g));
                var fallbackScripts = RgssIni.ReadScriptsValue(iniBytes);
                if (fallbackScripts is not null && fallbackScripts.Contains(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase))
                {
                    // 字节级只改 Scripts= 值：标记/备份丢失（如数据目录被清）时仍保留 BOM、其它行与换行风格。
                    EncodingHelper.WriteBytes(IniPath(g), RgssIni.SetScriptsValue(iniBytes, "Data\\" + ScriptsFileName(g)));
                    notes.Add("Game.ini 已改回标准脚本");
                }
            }

            // 有任何一步失败就保留备份和标记，让用户能再点一次「卸载」重试
            var failed = notes.Any(n => n.Contains("失败"));
            if (failed)
            {
                notes.Add("备份已保留，可再点一次「卸载」重试");
            }
            else
            {
                if (File.Exists(ScriptsOut(g))) File.Delete(ScriptsOut(g));
                if (Directory.Exists(MarkerDir(g))) Directory.Delete(MarkerDir(g), true);
            }

            return (!failed, notes.Count == 0 ? "未找到备份，没有可还原的文件" : string.Join("；", notes));
        }
        catch (Exception ex)
        {
            return (false, "卸载失败：" + ex.Message);
        }
    }

    private static (bool ok, string message) InstallArchive(GameEntry g, CheatOptions options, byte[] iniBytes, string archivePath)
    {
        var archive = RgssArchive.Read(archivePath);
        var scriptsEntry = archive.Entries.FirstOrDefault(e =>
            e.Name.EndsWith(ScriptsFileName(g), StringComparison.OrdinalIgnoreCase));
        if (scriptsEntry is null) return (false, "加密包里找不到 " + ScriptsFileName(g) + "。");

        var sections = RgssScripts.Parse(scriptsEntry.Data);
        var maxId = sections.Count == 0 ? 0 : sections.Max(s => s.Id);
        Directory.CreateDirectory(RgssMapProbe.OutputDir(g));
        var code = BuildRubyScript(options, g);
        var modified = RgssScripts.InsertBeforeMain(scriptsEntry.Data, maxId + 1, ScriptName, code, Legacy(g));

        var dir = Path.GetDirectoryName(scriptsEntry.Name) ?? "Data";
        var entryName = Path.Combine(dir, ScriptsOutNameFor(g)).Replace('/', '\\');
        var originalScripts = (byte[])scriptsEntry.Data.Clone();

        archive.Entries.RemoveAll(e => e.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase));
        archive.Entries.Add(new RgssArchiveEntry
        {
            Name = entryName,
            Data = modified,
            DataKey = RgssArchive.DefaultDataKey
        });

        var built = archive.Build();
        var check = RgssArchive.ReadBytes(built);
        var recheckScripts = check.Find(scriptsEntry.Name);
        if (check.Find(entryName) is null || recheckScripts is null ||
            !recheckScripts.Data.AsSpan().SequenceEqual(originalScripts))
            return (false, "生成的加密包校验失败，已中止（游戏文件未改动）。");

        Directory.CreateDirectory(MarkerDir(g));
        if (!File.Exists(IniBackupPath(g))) File.Copy(IniPath(g), IniBackupPath(g), true);
        var archiveBackup = Path.Combine(MarkerDir(g), ArchiveNameFor(g) + ".bak");
        // 同理：只有第一次才备份原包，重复安装不能用已改过的包覆盖备份
        if (!File.Exists(archiveBackup)) File.Copy(archivePath, archiveBackup, true);

        var marker = new RgssCheatMarker
        {
            GameId = g.Id,
            IniPath = IniPath(g),
            IniBackupPath = IniBackupPath(g),
            ScriptsOut = "",
            OriginalScripts = scriptsEntry.Name,
            ArchivePath = archivePath,
            ArchiveBackupPath = archiveBackup,
            ArchiveEntry = entryName,
            InstalledAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
        };
        var markerJson = System.Text.Json.JsonSerializer.Serialize(marker,
            new System.Text.Json.JsonSerializerOptions { WriteIndented = true });

        // 先落标记再改游戏文件：标记写不进去就直接中止，别把游戏改成一个卸不回去的状态
        EncodingHelper.WriteText(MarkerPath(g), markerJson, new UTF8Encoding(false));

        // 归档和 ini 要一起改：ini 写失败就用归档备份回滚，不能留下「归档已改、ini 未改」的半装状态
        EncodingHelper.WriteBytes(archivePath, built);
        try
        {
            EncodingHelper.WriteBytes(IniPath(g), RgssIni.SetScriptsValue(iniBytes, entryName));
        }
        catch
        {
            try { File.Copy(archiveBackup, archivePath, true); } catch { }
            throw;
        }

        var msg = $"已安装 RGSS 作弊脚本（加密包 v{archive.Version}）：{entryName}（F8 呼出面板）";
        Log.Info(msg + " → " + archivePath);
        return (true, msg);
    }

    private static RgssCheatMarker? TryReadMarker(GameEntry g)
    {
        try
        {
            return File.Exists(MarkerPath(g))
                ? System.Text.Json.JsonSerializer.Deserialize<RgssCheatMarker>(File.ReadAllText(MarkerPath(g)))
                : null;
        }
        catch { return null; }
    }

    public static string BuildRubyScript(CheatOptions o, GameEntry? g = null)
    {
        var template = g is not null && Legacy(g) ? LegacyRubyTemplate : RubyTemplate;
        var built = template
            .Replace("__GOD__", o.GodMode ? "true" : "false")
            .Replace("__NOCLIP__", o.Noclip ? "true" : "false")
            .Replace("__NOENC__", o.NoEncounter ? "true" : "false")
            .Replace("__SPEED__", Math.Max(1, (int)Math.Round(o.SpeedMultiplier)).ToString());
        // G7：新版作弊脚本自带 Font.default_name fallback，避免装作弊后中文缺字；独立字体修复可不再安装。
        built = RgssFontFix.BuildRubyScript(g is not null ? RgssFontFix.DiagnosticLogPath(g) : null) + "\n" + built;
        if (g is not null)
            built += "\n\n" + RgssMapProbe.BuildRubySnippet(g) + "\n";
        // Ruby 仅识别脚本首行 magic comment；必须在所有前缀（字体 fallback 注释/MapProbe）拼完后统一放在最前，
        // 否则 RGSSEval 按 ASCII-8BIT 解释中文面板文字，与游戏 UTF-8 字符串拼接时报 Encoding::CompatibilityError。
        return "# encoding: UTF-8\n" + built;
    }

    private const string LegacyRubyTemplate = """
# encoding: UTF-8
#==============================================================================
# GTBox 作弊脚本（RGSS1/RGSS2，XP/VX）  F8 呼出面板
# 由 GTBox 安装；只追加脚本，不注入进程、不改内存。卸载会还原 Game.ini。
# 语法保持 Ruby 1.8 兼容。
#==============================================================================
module GTBoxCheats
  VERSION = "1.0.0"
  @god = __GOD__
  @noclip = __NOCLIP__
  @no_encounter = __NOENC__
  @speed = __SPEED__

  class << self
    attr_accessor :god, :noclip, :no_encounter, :speed
  end

  def self.god?; @god; end
  def self.noclip?; @noclip; end
  def self.no_encounter?; @no_encounter; end
end

# ── 被动项（全部用 alias，不覆盖游戏逻辑）──────────────────────────────
class Game_Battler
  if method_defined?(:execute_damage)
    alias gtbox_execute_damage execute_damage
    def execute_damage(user)
      return if GTBoxCheats.god? && self.is_a?(Game_Actor)
      gtbox_execute_damage(user)
    end
  elsif method_defined?(:damage)
    alias gtbox_damage damage
    def damage(value, *args)
      return if GTBoxCheats.god? && self.is_a?(Game_Actor)
      gtbox_damage(value, *args)
    end
  end
end

class Game_Player
  alias gtbox_passable? passable?
  def passable?(x, y, d)
    if GTBoxCheats.noclip?
      begin
        return true unless $game_map.interpreter.running?
      rescue Exception
        return true
      end
    end
    gtbox_passable?(x, y, d)
  end

  if method_defined?(:update_encounter)
    alias gtbox_update_encounter update_encounter
    def update_encounter
      return if GTBoxCheats.no_encounter?
      gtbox_update_encounter
    end
  else
    alias gtbox_player_update update
    def update
      if GTBoxCheats.no_encounter?
        begin
          $game_system.encounter_count = 0
        rescue Exception
        end
      end
      gtbox_player_update
    end
  end
end

if defined?(Game_CharacterBase) && Game_CharacterBase.method_defined?(:real_move_speed)
  class Game_CharacterBase
    alias gtbox_real_move_speed real_move_speed
    def real_move_speed
      s = gtbox_real_move_speed
      m = GTBoxCheats.speed.to_i
      m > 1 ? s * m : s
    end
  end
elsif defined?(Game_Character) && Game_Character.method_defined?(:real_move_speed)
  class Game_Character
    alias gtbox_real_move_speed real_move_speed
    def real_move_speed
      s = gtbox_real_move_speed
      m = GTBoxCheats.speed.to_i
      m > 1 ? s * m : s
    end
  end
end

# ── F8 面板（Scene_Base#main 循环，XP/VX 通用）────────────────────────
class Window_GTBoxCommand < Window_Command
  def initialize
    super(0, 0)
  end

  def window_width
    280
  end

  def make_command_list
    add_command("金钱 +10000", 0)
    add_command("全员恢复", 1)
    add_command("无敌：" + (GTBoxCheats.god? ? "开" : "关"), 2)
    add_command("穿墙：" + (GTBoxCheats.noclip? ? "开" : "关"), 3)
    add_command("不遇敌：" + (GTBoxCheats.no_encounter? ? "开" : "关"), 4)
    add_command("移速：" + GTBoxCheats.speed.to_s + "x", 5)
    add_command("传送到起始点", 6)
    add_command("关闭", 7)
  end
end

class Scene_GTBox < Scene_Base
  def main
    @cmd = Window_GTBoxCommand.new
    @status = Window_Base.new(0, @cmd.height)
    @status.width = 280
    @status.height = 96
    refresh_status
    Graphics.transition
    loop do
      Graphics.update
      Input.update
      update
      break if $scene != self
    end
    Graphics.freeze
    @cmd.dispose
    @status.dispose
  end

  def refresh_status
    @status.contents.clear
    @status.contents.draw_text(0, 0, 260, 24, "金钱：" + $game_party.gold.to_s)
    @status.contents.draw_text(0, 24, 260, 24, "地图：" + $game_map.map_id.to_s +
                               "  X " + $game_player.x.to_s + " Y " + $game_player.y.to_s)
    @status.contents.draw_text(0, 48, 260, 24, "GTBox " + GTBoxCheats::VERSION)
    @cmd.refresh if @cmd.respond_to?(:refresh)
  end

  def update
    @cmd.update
    @status.update
    if Input.trigger?(:B)
      $scene = Scene_Map.new
      return
    end
    if Input.trigger?(:C)
      case @cmd.index
      when 0
        $game_party.gain_gold(10000)
      when 1
        $game_party.members.each { |a| a.recover_all }
      when 2
        GTBoxCheats.god = !GTBoxCheats.god
      when 3
        GTBoxCheats.noclip = !GTBoxCheats.noclip
      when 4
        GTBoxCheats.no_encounter = !GTBoxCheats.no_encounter
      when 5
        GTBoxCheats.speed = GTBoxCheats.speed >= 3 ? 1 : GTBoxCheats.speed + 1
      when 6
        $game_player.reserve_transfer($data_system.start_map_id, $data_system.start_x, $data_system.start_y, 0)
        $scene = Scene_Map.new
        return
      when 7
        $scene = Scene_Map.new
        return
      end
      refresh_status
    end
  end
end

class Scene_Map
  alias gtbox_update update
  def update
    if Input.trigger?(:F8)
      $scene = Scene_GTBox.new
      return
    end
    GTBoxCheats::MapProbe.tick
    gtbox_update
  end
end
""";


    private const string RubyTemplate = """
# encoding: UTF-8
#==============================================================================
# GTBox 作弊脚本（RGSS3 / VX Ace）  F8 呼出面板
# 由 GTBox 安装：只追加脚本，不注入进程、不改内存。卸载会还原 Game.ini。
#==============================================================================
module GTBoxCheats
  VERSION = "1.3.0"
  @god = __GOD__
  @noclip = __NOCLIP__
  @no_encounter = __NOENC__
  @speed = __SPEED__

  class << self
    attr_accessor :god, :noclip, :no_encounter, :speed
  end

  def self.god?; @god; end
  def self.noclip?; @noclip; end
  def self.no_encounter?; @no_encounter; end
end

# ── 被动项（alias 原方法，不覆盖游戏逻辑）─────────────────────────────
class Game_Battler
  alias gtbox_execute_damage execute_damage
  def execute_damage(user)
    return if GTBoxCheats.god? && self.is_a?(Game_Actor)
    gtbox_execute_damage(user)
  end
end

class Game_Player
  alias gtbox_passable? passable?
  def passable?(x, y, d)
    if GTBoxCheats.noclip? && !$game_map.interpreter.running?
      return true
    end
    gtbox_passable?(x, y, d)
  end

  alias gtbox_update_encounter update_encounter
  def update_encounter
    return if GTBoxCheats.no_encounter?
    gtbox_update_encounter
  end
end

class Game_CharacterBase
  alias gtbox_real_move_speed real_move_speed
  def real_move_speed
    s = gtbox_real_move_speed
    m = GTBoxCheats.speed.to_i
    m > 1 ? s * m : s
  end
end

# ── 面板 ────────────────────────────────────────────────────────────
class Window_GTBoxCommand < Window_Selectable
  def initialize
    @items = []
    # 12 项 * 24 + 上下 32 = 320；状态窗 96 → 总高 416，适配 VX Ace 默认 544x416 窗口。
    super(0, 0, 300, 12 * 24 + 32)
    build
    refresh
    select(0)
    self.active = true
  end

  def item_height
    24
  end

  def item_max
    (@items || []).size
  end

  # 防止同一帧/连续两帧的重复方向事件让光标一次跳两格（高速连发按键仍可正常移动）。
  def cursor_down(wrap = false)
    return if gtbox_cursor_locked?
    super
  end

  def cursor_up(wrap = false)
    return if gtbox_cursor_locked?
    super
  end

  def gtbox_cursor_locked?
    now = Time.now.to_f
    if @gtbox_last_cursor && now - @gtbox_last_cursor < 0.18
      true
    else
      @gtbox_last_cursor = now
      false
    end
  end

  def current_symbol
    @items[@index] ? @items[@index][0] : nil
  end

  def build
    @items = [
      [:gold, "金钱 +10000"],
      [:heal, "全员恢复"],
      [:god, "无敌：" + (GTBoxCheats.god? ? "开" : "关")],
      [:noclip, "穿墙：" + (GTBoxCheats.noclip? ? "开" : "关")],
      [:encounter, "不遇敌：" + (GTBoxCheats.no_encounter? ? "开" : "关")],
      [:speed, "移速：" + GTBoxCheats.speed.to_s + "x"],
      [:items, "物品 / 武器 / 防具"],
      [:skills, "技能"],
      [:switches, "开关"],
      [:vars, "变量"],
      [:maps, "传送（地图）"],
      [:close, "关闭"]
    ]
  end

  def draw_item(i)
    rect = item_rect(i)
    contents.clear_rect(rect)
    return unless @items[i]
    contents.draw_text(rect.x, rect.y, rect.width, rect.height, @items[i][1])
  end

  def refresh
    contents.clear
    (0...item_max).each { |i| draw_item(i) }
  end
end

class Window_GTBoxList < Window_Selectable
  attr_reader :data

  def initialize
    super(0, 0, 320, 360)
    @data = []
    @item_max = 0
    self.active = false
    self.visible = false
  end

  def set_data(rows)
    @data = rows
    @item_max = rows.size
    self.top_row = 0
    @index = 0
    refresh
  end

  def item_max
    @item_max || 0
  end

  def draw_item(i)
    if @data[i]
      rect = item_rect(i)
      contents.clear_rect(rect)
      contents.draw_text(rect.x, rect.y, rect.width, rect.height, @data[i][2].to_s)
    end
  end

  def refresh
    contents.clear
    (0...item_max).each { |i| draw_item(i) }
  end
end

class Scene_GTBox < Scene_MenuBase
  def start
    super
    @mode = :main
    @kind = nil
    @cmd = Window_GTBoxCommand.new
    @list = Window_GTBoxList.new
    # 96 高使 3 行状态（金钱/地图/GTBox版本）在 544x416 下完整可见。
    @status = Window_Base.new(0, @cmd.height, 320, 96)
    refresh_status
  end

  def refresh_status
    @status.contents.clear
    @status.contents.draw_text(0, 0, 300, 24, "金钱：" + $game_party.gold.to_s)
    @status.contents.draw_text(0, 24, 300, 24, "地图：" + $game_map.map_id.to_s +
                               "  X " + $game_player.x.to_s + "  Y " + $game_player.y.to_s)
    @status.contents.draw_text(0, 48, 300, 24, "GTBox " + GTBoxCheats::VERSION)
    if @cmd
      @cmd.build
      @cmd.refresh
    end
  end

  def update
    super
    @status.update if @status
    if @mode == :main
      @cmd.update
      if Input.trigger?(:C)
        on_main_ok
      elsif Input.trigger?(:B)
        return_scene
      end
    else
      if @just_opened
        @just_opened = false
        return
      end
      @list.update
      if Input.trigger?(:C)
        apply_row
      elsif Input.trigger?(:B)
        back_to_main
      end
    end
  end

  def on_main_ok
    case @cmd.current_symbol
    when :gold
      $game_party.gain_gold(10000)
    when :heal
      $game_party.members.each { |a| a.recover_all }
    when :god
      GTBoxCheats.god = !GTBoxCheats.god
    when :noclip
      GTBoxCheats.noclip = !GTBoxCheats.noclip
    when :encounter
      GTBoxCheats.no_encounter = !GTBoxCheats.no_encounter
    when :speed
      GTBoxCheats.speed = GTBoxCheats.speed >= 3 ? 1 : GTBoxCheats.speed + 1
    when :items
      open_list(:items)
      return
    when :skills
      open_list(:skills)
      return
    when :switches
      open_list(:switches)
      return
    when :vars
      open_list(:vars)
      return
    when :maps
      open_list(:maps)
      return
    when :close
      return_scene
      return
    end
    refresh_status
  end

  def open_list(kind)
    @mode = :list
    @kind = kind
    @cmd.visible = false
    @cmd.active = false
    @list.set_data(build_rows(kind))
    @just_opened = true
    @list.visible = true
    @list.active = true
    @list.select(0)
  end

  def back_to_main
    @mode = :main
    @kind = nil
    @list.visible = false
    @list.active = false
    @cmd.build
    @cmd.visible = true
    @cmd.active = true
    refresh_status
  end

  def apply_row
    row = @list.data[@list.index]
    return unless row
    kind = row[0]
    id = row[1]
    case kind
    when :item
      $game_party.gain_item($data_items[id], 99)
    when :weapon
      $game_party.gain_item($data_weapons[id], 1)
    when :armor
      $game_party.gain_item($data_armors[id], 1)
    when :skill
      $game_party.members.each { |a| a.learn_skill(id) }
    when :switch
      $game_switches[id] = !$game_switches[id]
    when :variable
      $game_variables[id] = $game_variables[id].to_i + 1
    when :map
      $game_player.reserve_transfer(id, 0, 0, 0)
      return_scene
      return
    end
    if @kind == :vars || @kind == :switches
      keep = @list.index
      @list.set_data(build_rows(@kind))
      @list.select([keep, @list.data.size - 1].min) if @list.data.size > 0
    end
    refresh_status
  end

  def build_rows(kind)
    rows = []
    case kind
    when :items
      (1...$data_items.size).each do |i|
        d = $data_items[i]
        rows << [:item, i, d.name] if d && d.name.to_s != ""
      end
      (1...$data_weapons.size).each do |i|
        d = $data_weapons[i]
        rows << [:weapon, i, "武器 " + d.name.to_s] if d && d.name.to_s != ""
      end
      (1...$data_armors.size).each do |i|
        d = $data_armors[i]
        rows << [:armor, i, "防具 " + d.name.to_s] if d && d.name.to_s != ""
      end
    when :skills
      (1...$data_skills.size).each do |i|
        d = $data_skills[i]
        rows << [:skill, i, d.name] if d && d.name.to_s != ""
      end
    when :switches
      max = ($data_system.switches.size - 1) rescue 100
      (1..max).each do |i|
        name = $data_system.switches[i] rescue ""
        rows << [:switch, i, i.to_s + "  " + name.to_s + "  [" + ($game_switches[i] ? "ON" : "OFF") + "]"]
      end
    when :vars
      max = ($data_system.variables.size - 1) rescue 100
      (1..max).each do |i|
        name = $data_system.variables[i] rescue ""
        rows << [:variable, i, i.to_s + "  " + name.to_s + " = " + $game_variables[i].to_s]
      end
    when :maps
      infos = $data_mapinfos
      if infos.is_a?(Hash)
        infos.keys.sort.each do |id|
          info = infos[id]
          rows << [:map, id, id.to_s + "  " + info.name.to_s] if info && info.name
        end
      elsif infos
        (1...infos.size).each do |id|
          info = infos[id]
          rows << [:map, id, id.to_s + "  " + info.name.to_s] if info && info.name
        end
      end
    end
    rows
  end
end

class Scene_Map
  alias gtbox_update update
  def update
    if Input.trigger?(:F8) && !$game_message.busy?
      SceneManager.call(Scene_GTBox)
      return
    end
    GTBoxCheats::MapProbe.tick
    gtbox_update
  end
end
""";
}

public sealed class RgssCheatMarker
{
    public string GameId { get; set; } = "";
    public string IniPath { get; set; } = "";
    public string IniBackupPath { get; set; } = "";
    public string ArchivePath { get; set; } = "";
    public string ArchiveBackupPath { get; set; } = "";
    public string ArchiveEntry { get; set; } = "";
    public string ScriptsOut { get; set; } = "";
    public string OriginalScripts { get; set; } = "";
    public long InstalledAt { get; set; }
}
