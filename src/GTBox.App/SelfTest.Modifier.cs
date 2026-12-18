using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.App;

/// <summary>P1-4 04H 第一批：MV/MZ 修改器 JS 桥接的脚本与结果解析测试（不启动游戏）。</summary>
public static partial class SelfTest
{
    private static void TestMvMzModifier()
    {
        var st = MvMzModifier.BuildStateScript();
        Check("P1-4 修改器：状态脚本只读队伍首位/等级/经验/游戏变速/战斗态",
            st.Contains("$gameParty") && st.Contains("currentExp") && st.Contains("__gtbGameSpeed")
            && st.Contains("Scene_Battle") && st.Contains("gameSpeed") && st.Contains("modifiedCount")
            && st.Contains("gtb-god") && st.Contains("__gtbModOriginal"), "ok");
        Check("P1-4 修改器：一键满级走 changeLevel(maxLevel)，经验+1000 走 gainExp(1000)",
            MvMzModifier.BuildActionScript(MvMzModifier.ActionMaxLevel).Contains("changeLevel(mx)")
            && MvMzModifier.BuildActionScript(MvMzModifier.ActionExp1000).Contains("gainExp(1000)"), "ok");
        var speedScript = MvMzModifier.BuildActionScript("speed:4");
        Check("P1-4 修改器：游戏变速包 SceneManager.updateScene（不再重复调用 updateMain 导致 RAF 指数增长卡死）",
            speedScript.Contains("__gtbOrigUpdateScene")
            && speedScript.Contains("SceneManager.updateScene=function")
            && !speedScript.Contains("__gtbOrigUpdateMain")
            && !speedScript.Contains("SceneManager.updateMain=function")
            && speedScript.Contains("window.__gtbGameSpeed=4")
            && MvMzModifier.BuildActionScript("speed:0.5").Contains("window.__gtbGameSpeed=0.5"), "ok");
        Check("P1-4 修改器：战斗失败走 BattleManager.processDefeat 并先判断 Scene_Battle",
            MvMzModifier.BuildActionScript(MvMzModifier.ActionBattleDefeat).Contains("processDefeat")
            && MvMzModifier.BuildActionScript(MvMzModifier.ActionBattleDefeat).Contains("Scene_Battle"), "ok");
        Check("P1-4 修改器：未知动作返回错误不抛异常",
            MvMzModifier.ParseActionResult(MvMzModifier.BuildActionScript("nope")).ok == false, "ok");
        Check("P1-4 预设：金币+满血走 gainGold(10000)+recoverAll；全开点击 god/noclip/noencounter/alwaysdash",
            MvMzModifier.BuildActionScript(MvMzModifier.ActionPresetGold).Contains("gainGold(10000)")
            && MvMzModifier.BuildActionScript(MvMzModifier.ActionPresetGold).Contains("recoverAll")
            && MvMzModifier.BuildActionScript(MvMzModifier.ActionPresetAllOn).Contains("gtb-god")
            && MvMzModifier.BuildActionScript(MvMzModifier.ActionPresetAllOn).Contains("gtb-alwaysdash"), "ok");
        Check("P1-4 预设：我的日常★ 用 localStorage 'gtbox-daily-preset' 保存/套用（+新建与我的日常成对）",
            MvMzModifier.BuildActionScript(MvMzModifier.ActionPresetSaveDaily).Contains("gtbox-daily-preset")
            && MvMzModifier.BuildActionScript(MvMzModifier.ActionPresetDaily).Contains("gtbox-daily-preset")
            && MvMzModifier.BuildActionScript(MvMzModifier.ActionPresetDaily).Contains("localStorage.getItem"), "ok");
        Check("P1-4 高级：切换全部独立开关读 $gameSelfSwitches._data 并 setValue 翻转",
            MvMzModifier.BuildActionScript(MvMzModifier.ActionToggleSelfSwitches).Contains("$gameSelfSwitches")
            && MvMzModifier.BuildActionScript(MvMzModifier.ActionToggleSelfSwitches).Contains("setValue"), "ok");
        var off = MvMzModifier.BuildActionScript(MvMzModifier.ActionAllOff);
        var restore = MvMzModifier.BuildActionScript(MvMzModifier.ActionRestoreDefault);
        Check("P1-4 全部关闭 vs 全部恢复默认：都关 cheat+速度×1，但恢复默认额外还原原始等级/经验",
            off.Contains("已全部关闭") && !off.Contains("changeExp(o.exp")
            && restore.Contains("已恢复默认") && restore.Contains("__gtbModOriginal") && restore.Contains("changeExp(o.exp"), "ok");
        Check("P1-4 恢复默认：无原始等级记录时有可读 OK 后备返回（防止恢复默认解析失败回归）",
            restore.Contains("已恢复默认") && restore.Contains("无原始等级/经验记录")
            && restore.Contains("经验）'});}return JSON.stringify({ok:true,message:'已全部关闭"), "fallback ok");

        var payload = JsonSerializer.Serialize("{\"ok\":true,\"hasActor\":true,\"actorName\":\"主角\",\"level\":12,\"exp\":3456,\"maxLevel\":99,\"gameSpeed\":2,\"inBattle\":true,\"modifiedCount\":3}");
        var s = MvMzModifier.ParseState(payload);
        Check("P1-4 修改器：解析真实 WebView2 风格（带引号）状态",
            s.Ok && s.HasActor && s.ActorName == "主角" && s.Level == 12 && s.Exp == 3456 && s.MaxLevel == 99
            && Math.Abs(s.GameSpeed - 2) < 0.001 && s.InBattle && s.ModifiedCount == 3, $"Lv.{s.Level} speed={s.GameSpeed}");
        var ok = MvMzModifier.ParseActionResult(JsonSerializer.Serialize("{\"ok\":true,\"message\":\"已一键满级：Lv.99\"}"));
        var bad = MvMzModifier.ParseActionResult(JsonSerializer.Serialize("{\"ok\":false,\"error\":\"当前不在战斗中\"}"));
        Check("P1-4 修改器：解析动作成功消息/失败原因", ok.ok && ok.message.Contains("Lv.99") && !bad.ok && bad.message.Contains("不在战斗"), bad.message);

        var prefs = new HostOverlayPrefs { LastTab = "cheat", MapZoom = 1.5, MapFollow = false, MapShowImpassable = false, MapShowHidden = false };
        var prefsJson = JsonSerializer.Serialize(prefs);
        var prefs2 = JsonSerializer.Deserialize<HostOverlayPrefs>(prefsJson);
        Check("P1-4 每游戏 UI 偏好：HostOverlayPrefs 可序列化往返（tab/缩放/跟随/不可通行/隐藏路径）",
            prefs2 is not null && prefs2.LastTab == "cheat" && Math.Abs(prefs2.MapZoom - 1.5) < 0.001
            && !prefs2.MapFollow && !prefs2.MapShowImpassable && !prefs2.MapShowHidden, prefsJson);
        var defaults = new HostOverlayPrefs();
        Check("P1-4 每游戏 UI 偏好：默认值 run / 100% / 跟随/不可通行/隐藏路径开",
            defaults.LastTab == "run" && Math.Abs(defaults.MapZoom - 1) < 0.001 && defaults.MapFollow
            && defaults.MapShowImpassable && defaults.MapShowHidden && new AppSettings().HostOverlayPrefsByGame is not null
            && !new AppSettings().HostOverlayGuideNeverShow, "ok");
    }
}
