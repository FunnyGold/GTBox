using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestCheat(string root)
    {
        var g = Path.Combine(root, "CheatGame");
        Directory.CreateDirectory(Path.Combine(g, "www", "js", "plugins"));
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");
        File.WriteAllText(Path.Combine(g, "www", "js", "plugins.js"), "var $plugins = [" + Environment.NewLine + "];");

        var game = new GameEntry
        {
            Id = "test-cheat", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "mv", EngineName = "RPG Maker MV", Title = "CheatTest"
        };

        var options = new CheatOptions { GodMode = true, NoEncounter = true, AlwaysDash = true, SpeedMultiplier = 2, InGamePanel = true, Hotkey = "Ctrl+F9" };
        var install = MvMzCheats.Install(game, options);
        var plugin = MvMzCheats.PluginPath(game);
        var index = File.ReadAllText(MvMzCheats.PluginsIndexPath(game));
        Check("作弊插件：安装", install.ok && File.Exists(plugin) && index.Contains("GTBoxCheats"), install.message);

        var js = File.Exists(plugin) ? File.ReadAllText(plugin) : "";
        Check("作弊插件：配置写入", js.Contains("god: true") && js.Contains("noEncounter: true") &&
                                   js.Contains("alwaysDash: true") && js.Contains("speed: 2"), "cfg");
        Check("作弊插件：注入点完整", js.Contains("gainHp") && js.Contains("isCollided") &&
                                     js.Contains("updateEncounterCount") && js.Contains("isDashButtonPressed") &&
                                     js.Contains("distancePerFrame"), "hook");
        Check("作弊插件：游戏内面板", js.Contains("panel: true") && js.Contains("hotkey: 'Ctrl+F9'") &&
                                     js.Contains("gtb-panel") && js.Contains("reserveTransfer") &&
                                     js.Contains("gainGold"), "panel");
        Check("作弊插件：运行时开关", js.Contains("var live =") && js.Contains("live.god") &&
                                     js.Contains("live.noclip") && js.Contains("live.speed"), "live");
        Check("作弊插件：道具/技能添加", js.Contains("gtb-itemadd") && js.Contains("gainItem") &&
                                     js.Contains("gtb-skilladd") && js.Contains("learnSkill") &&
                                     js.Contains("numItems"), "items");
        Check("作弊插件：函数提升正确", js.IndexOf("function itemData") >= 0 &&
                                     js.IndexOf("function fillMaps") >= 0 &&
                                     js.IndexOf("function itemData") < js.IndexOf("function build(") &&
                                     js.IndexOf("function fillMaps") < js.IndexOf("function build("),
            "itemData/fillMaps 必须在 build 之外");
        Check("作弊插件：面板增强", js.Contains("localStorage") && js.Contains("gtb-coord") &&
                                     js.Contains("fillItemOptions") && js.Contains("fillSkillOptions") &&
                                     js.Contains("$dataSkills"), "item/skill/coord/persist");
        Check("作弊插件：战斗与地图传送", js.Contains("gtb-battlewin") && js.Contains("processVictory") &&
                                     js.Contains("gtb-battleescape") && js.Contains("processEscape") &&
                                     js.Contains("$dataMapInfos") && js.Contains("fillMaps"), "battle/map");
        var speedAt = js.IndexOf("gtb-speed').onchange", StringComparison.Ordinal);
        var speedBlock = speedAt >= 0 ? js.Substring(speedAt, Math.Min(420, js.Length - speedAt)) : "";
        var speedWrite = speedBlock.IndexOf("live.speed =", StringComparison.Ordinal);
        var speedPersist = speedBlock.IndexOf("persist();", StringComparison.Ordinal);
        Check("作弊插件：移速先更新live再持久化（切回×1不回滚成旧值）",
            speedWrite >= 0 && speedPersist > speedWrite, $"write={speedWrite} persist={speedPersist}");

        // 更新配置：重新安装应覆盖，且不重复注册
        var options2 = new CheatOptions { Noclip = true };
        var update = MvMzCheats.Install(game, options2);
        var index2 = File.ReadAllText(MvMzCheats.PluginsIndexPath(game));
        Check("作弊插件：更新配置", update.ok && File.ReadAllText(plugin).Contains("noclip: true") &&
                                   index2.Split("GTBoxCheats").Length - 1 == 1, "只应注册一次");

        var uninstall = MvMzCheats.Uninstall(game);
        Check("作弊插件：卸载", uninstall.ok && !File.Exists(plugin) &&
                               !File.ReadAllText(MvMzCheats.PluginsIndexPath(game)).Contains("GTBox"), uninstall.message);

        // 空配置应拒绝
        var empty = MvMzCheats.Install(game, new CheatOptions());
        Check("作弊插件：空配置拒绝", !empty.ok, empty.message);
    }
}
