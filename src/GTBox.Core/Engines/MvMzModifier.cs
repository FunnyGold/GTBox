using System.Globalization;
using System.Text.Json;

namespace GTBox.Core.Engines;

public sealed class RuntimeModifierState
{
    public bool Ok { get; set; }
    public bool HasActor { get; set; }
    public string ActorName { get; set; } = "";
    public int Level { get; set; }
    public int Exp { get; set; }
    public int MaxLevel { get; set; }
    public double GameSpeed { get; set; } = 1.0;
    public bool InBattle { get; set; }
    public int ModifiedCount { get; set; }
    public string Error { get; set; } = "";
    // RGSS/VX Ace 悬浮层修改器（经注入桥 RGSSEval 回读；MV/MZ 路径不设置，保持默认）。
    public bool IsRgss { get; set; }
    public bool InGame { get; set; }
    public int Gold { get; set; }
    public bool God { get; set; }
    public bool Wall { get; set; }
    public bool NoEncounter { get; set; }
    public int Speed { get; set; } = 1;
    public int MapId { get; set; }
    public string MapName { get; set; } = "";
    public int PlayerX { get; set; } = -1;
    public int PlayerY { get; set; } = -1;
}

/// <summary>
/// P1-4 MV/MZ 修改器补全（04H）的 JS 桥接：
/// 等级/一键满级、经验 +1000、游戏变速 0.5×/1×/2×/4×（独立于行走移速）、战斗失败；
/// 预设（金币+满血 / 全开 / 我的日常★ / +新建）、高级（切换全部独立开关）、已修改计数、全部关闭 vs 全部恢复默认。
/// 直接调用游戏公开对象/方法（$gameParty/$gameActors/changeLevel/gainExp/BattleManager/$gameSelfSwitches）或点击已注入的作弊面板复选框；
/// 不写文件/内存。
/// </summary>
public static class MvMzModifier
{
    public const string ActionMaxLevel = "max_level";
    public const string ActionExp1000 = "exp_1000";
    public const string ActionBattleDefeat = "battle_defeat";
    public const string ActionPresetGold = "preset_gold_full";
    public const string ActionPresetAllOn = "preset_all_on";
    public const string ActionPresetSaveDaily = "preset_save_daily";
    public const string ActionPresetDaily = "preset_daily";
    public const string ActionToggleSelfSwitches = "toggle_self_switches";
    public const string ActionAllOff = "all_off";
    public const string ActionRestoreDefault = "restore_default";

    private const string CheckBoxIds = "['gtb-god','gtb-noclip','gtb-noencounter','gtb-alwaysdash']";
    private const string SpeedPatch =
        "if(typeof SceneManager!=='undefined'&&typeof SceneManager.updateScene==='function'&&!SceneManager.__gtbOrigUpdateScene){SceneManager.__gtbOrigUpdateScene=SceneManager.updateScene;SceneManager.__gtbSpeedAcc=0;" +
        "SceneManager.updateScene=function(){var m=(typeof window.__gtbGameSpeed==='number'&&window.__gtbGameSpeed>0)?window.__gtbGameSpeed:1;" +
        "SceneManager.__gtbSpeedAcc+=m;var n=Math.floor(SceneManager.__gtbSpeedAcc+0.000001);SceneManager.__gtbSpeedAcc-=n;if(n<=0)return;if(n>4)n=4;" +
        "for(var i=0;i<n;i++){SceneManager.__gtbOrigUpdateScene.call(this);}};}";

    public static string BuildStateScript() =>
        "(function(){try{var a=null;try{a=$gameParty&&$gameParty.members&&$gameParty.members()[0];}catch(e){}" +
        "var lv=0,ex=0,mx=0,nm='';if(a){lv=a.level||0;try{ex=typeof a.currentExp==='function'?a.currentExp():(a._exp&&a._exp[a._classId]||0);}catch(e1){ex=0;}" +
        "try{mx=typeof a.maxLevel==='function'?a.maxLevel():99;}catch(e2){mx=99;}try{nm=a.name?a.name():'';}catch(e3){}} " +
        "var sp=(typeof window.__gtbGameSpeed==='number'&&window.__gtbGameSpeed>0)?window.__gtbGameSpeed:1;" +
        "var ib=false;try{ib=!!(typeof SceneManager!=='undefined'&&SceneManager._scene&&typeof Scene_Battle!=='undefined'&&SceneManager._scene instanceof Scene_Battle);}catch(e4){}" +
        "var mc=0;try{" + CheckBoxIds + ".forEach(function(id){var el=document.getElementById(id);if(el&&el.checked)mc++;});}catch(e5){}" +
        "if(Math.abs(sp-1)>0.0001)mc++;if(window.__gtbModOriginal)mc++;" +
        "return JSON.stringify({ok:true,hasActor:!!a,actorName:nm,level:lv,exp:ex,maxLevel:mx,gameSpeed:sp,inBattle:ib,modifiedCount:mc});" +
        "}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()";

    public static string BuildActionScript(string action, string? arg = null)
    {
        if (action == ActionMaxLevel) return BuildMaxLevelScript();
        if (action == ActionExp1000) return BuildExpScript();
        if (action == ActionBattleDefeat) return BuildBattleDefeatScript();
        if (action == ActionPresetGold) return BuildGoldFullScript();
        if (action == ActionPresetAllOn) return BuildAllOnScript();
        if (action == ActionPresetSaveDaily) return BuildSaveDailyScript();
        if (action == ActionPresetDaily) return BuildApplyDailyScript();
        if (action == ActionToggleSelfSwitches) return BuildToggleSelfSwitchesScript();
        if (action == ActionAllOff) return BuildAllOffScript(false);
        if (action == ActionRestoreDefault) return BuildAllOffScript(true);
        if (action.StartsWith("speed:", StringComparison.OrdinalIgnoreCase) &&
            double.TryParse(action[6..], NumberStyles.Float, CultureInfo.InvariantCulture, out var mult))
        {
            if (mult <= 0) mult = 1;
            var m = mult.ToString("0.###", CultureInfo.InvariantCulture);
            return "(function(){try{" + SpeedPatch + "window.__gtbGameSpeed=" + m +
                   ";return JSON.stringify({ok:true,message:'游戏变速 ×" + m + "'});}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()";
        }
        return "JSON.stringify({ok:false,error:'未知修改器动作'})";
    }

    private static string BuildMaxLevelScript() =>
        "(function(){try{var a=$gameParty&&$gameParty.members&&$gameParty.members()[0];if(!a)return JSON.stringify({ok:false,error:'当前没有可修改的角色（先进入游戏/队伍）'});" +
        "if(!window.__gtbModOriginal){window.__gtbModOriginal={level:a.level||1,exp:(typeof a.currentExp==='function'?a.currentExp():((a._exp&&a._exp[a._classId])||0))};}" +
        "var mx=typeof a.maxLevel==='function'?a.maxLevel():99;if(typeof a.changeLevel==='function'){a.changeLevel(mx);}else{a._level=mx;if(a.refresh)a.refresh();}" +
        "return JSON.stringify({ok:true,message:'已一键满级：Lv.'+a.level});}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()";

    private static string BuildExpScript() =>
        "(function(){try{var a=$gameParty&&$gameParty.members&&$gameParty.members()[0];if(!a)return JSON.stringify({ok:false,error:'当前没有可修改的角色（先进入游戏/队伍）'});" +
        "if(!window.__gtbModOriginal){window.__gtbModOriginal={level:a.level||1,exp:(typeof a.currentExp==='function'?a.currentExp():((a._exp&&a._exp[a._classId])||0))};}" +
        "if(typeof a.gainExp==='function'){a.gainExp(1000);}else{var cid=a._classId||1;if(!a._exp)a._exp=[];a._exp[cid]=(a._exp[cid]||0)+1000;if(a.refresh)a.refresh();}" +
        "return JSON.stringify({ok:true,message:'经验 +1000：'+(a.name?a.name():'角色')+' Lv.'+a.level});}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()";

    private static string BuildBattleDefeatScript() =>
        "(function(){try{var ib=!!(typeof SceneManager!=='undefined'&&SceneManager._scene&&typeof Scene_Battle!=='undefined'&&SceneManager._scene instanceof Scene_Battle);" +
        "if(!ib)return JSON.stringify({ok:false,error:'当前不在战斗中'});if(typeof BattleManager==='undefined'||typeof BattleManager.processDefeat!=='function')return JSON.stringify({ok:false,error:'当前引擎不支持战斗失败'});" +
        "BattleManager.processDefeat();return JSON.stringify({ok:true,message:'已触发战斗失败'});}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()";

    private static string BuildGoldFullScript() =>
        """(function(){try{var p=$gameParty;if(!p)return JSON.stringify({ok:false,error:'队伍尚未建立'});if(typeof p.gainGold==='function')p.gainGold(10000);else p._gold=(p._gold||0)+10000;var ms=p.members?p.members():[];for(var i=0;i<ms.length;i++){if(ms[i].recoverAll)ms[i].recoverAll();}return JSON.stringify({ok:true,message:'金币 +10000 · 全员满血'});}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()""";

    private static string BuildAllOnScript() =>
        """(function(){try{var n=0;['gtb-god','gtb-noclip','gtb-noencounter','gtb-alwaysdash'].forEach(function(id){var el=document.getElementById(id);if(el&&!el.disabled&&!el.checked){el.click();n++;}});if(n===0){var any=false;['gtb-god','gtb-noclip','gtb-noencounter','gtb-alwaysdash'].forEach(function(id){var el=document.getElementById(id);if(el&&el.checked)any=true;});return JSON.stringify({ok:any,message:any?'已经是全开状态':'没有找到可用的作弊开关（先让游戏内 F8 面板完成注入）'});}return JSON.stringify({ok:true,message:'已开启 '+n+' 个作弊开关（全开）'});}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()""";

    private static string BuildSaveDailyScript() =>
        """(function(){try{var a=$gameParty&&$gameParty.members&&$gameParty.members()[0];var st={speed:(typeof window.__gtbGameSpeed==='number'?window.__gtbGameSpeed:1),level:a?a.level:null,checks:{}};['gtb-god','gtb-noclip','gtb-noencounter','gtb-alwaysdash'].forEach(function(id){var el=document.getElementById(id);st.checks[id]=!!(el&&el.checked);});localStorage.setItem('gtbox-daily-preset',JSON.stringify(st));return JSON.stringify({ok:true,message:'已保存「我的日常★」预设'});}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()""";

    private static string BuildApplyDailyScript() =>
        """(function(){try{var raw=localStorage.getItem('gtbox-daily-preset');if(!raw)return JSON.stringify({ok:false,error:'还没有保存过「我的日常★」预设，先点「+ 新建」'});var st=JSON.parse(raw);""" +
        SpeedPatch + """window.__gtbGameSpeed=(typeof st.speed==='number'&&st.speed>0)?st.speed:1;['gtb-god','gtb-noclip','gtb-noencounter','gtb-alwaysdash'].forEach(function(id){var el=document.getElementById(id);if(el){var want=!!(st.checks&&st.checks[id]);if(el.checked!==want){el.click();}}});var a=$gameParty&&$gameParty.members&&$gameParty.members()[0];if(a&&typeof st.level==='number'&&st.level>0&&a.level!==st.level&&typeof a.changeLevel==='function'){a.changeLevel(st.level);}return JSON.stringify({ok:true,message:'已套用「我的日常★」预设'});}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()""";

    private static string BuildToggleSelfSwitchesScript() =>
        """(function(){try{var ss=$gameSelfSwitches;if(!ss||!ss._data)return JSON.stringify({ok:false,error:'当前引擎不支持独立开关'});var keys=Object.keys(ss._data);if(keys.length===0)return JSON.stringify({ok:false,error:'当前地图没有独立开关数据'});var n=0;for(var i=0;i<keys.length;i++){var k=keys[i];var v=!ss._data[k];if(typeof ss.setValue==='function')ss.setValue(k,v);else ss._data[k]=v;n++;}return JSON.stringify({ok:true,message:'已切换全部独立开关（'+n+' 项）'});}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()""";

    private static string BuildAllOffScript(bool restore) =>
        "(function(){try{['gtb-god','gtb-noclip','gtb-noencounter','gtb-alwaysdash'].forEach(function(id){var el=document.getElementById(id);if(el&&el.checked)el.click();});" +
        SpeedPatch + "window.__gtbGameSpeed=1;" +
        (restore
            ? "var a=$gameParty&&$gameParty.members&&$gameParty.members()[0];var o=window.__gtbModOriginal;if(a&&o){try{if(typeof a.changeExp==='function')a.changeExp(o.exp,false);}catch(e1){}try{a.changeLevel(o.level);}catch(e2){a._level=o.level;}try{if(a.refresh)a.refresh();}catch(e3){}window.__gtbModOriginal=null;return JSON.stringify({ok:true,message:'已恢复默认（速度×1、作弊开关关闭、原始等级/经验）'});}return JSON.stringify({ok:true,message:'已全部关闭（速度×1、作弊开关关闭；无原始等级/经验记录）'});"
            : "return JSON.stringify({ok:true,message:'已全部关闭（速度×1、作弊开关关闭；等级经验保留）'});") +
        "}catch(e){return JSON.stringify({ok:false,error:String(e)});}})()";

    public static RuntimeModifierState ParseState(string? executeScriptResult)
    {
        var s = new RuntimeModifierState();
        if (string.IsNullOrWhiteSpace(executeScriptResult)) { s.Error = "空响应"; return s; }
        string inner;
        try { inner = JsonSerializer.Deserialize<string>(executeScriptResult) ?? executeScriptResult; }
        catch { inner = executeScriptResult; }
        try
        {
            using var doc = JsonDocument.Parse(inner);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) { s.Error = "响应不是对象"; return s; }
            s.Ok = r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;
            if (r.TryGetProperty("error", out var er)) s.Error = er.GetString() ?? "";
            if (!s.Ok) return s;
            s.HasActor = r.TryGetProperty("hasActor", out var ha) && ha.ValueKind == JsonValueKind.True;
            s.ActorName = Str(r, "actorName");
            s.Level = Int(r, "level");
            s.Exp = Int(r, "exp");
            s.MaxLevel = Int(r, "maxLevel");
            s.GameSpeed = r.TryGetProperty("gameSpeed", out var sp) && sp.TryGetDouble(out var d) ? d : 1.0;
            s.InBattle = r.TryGetProperty("inBattle", out var ib) && ib.ValueKind == JsonValueKind.True;
            s.ModifiedCount = Int(r, "modifiedCount");
        }
        catch (Exception ex) { s.Ok = false; s.Error = "解析失败：" + ex.Message; }
        return s;
    }

    public static (bool ok, string message) ParseActionResult(string? executeScriptResult)
    {
        if (string.IsNullOrWhiteSpace(executeScriptResult)) return (false, "空响应");
        string inner;
        try { inner = JsonSerializer.Deserialize<string>(executeScriptResult) ?? executeScriptResult; }
        catch { inner = executeScriptResult; }
        try
        {
            using var doc = JsonDocument.Parse(inner);
            var r = doc.RootElement;
            var ok = r.TryGetProperty("ok", out var okv) && okv.ValueKind == JsonValueKind.True;
            if (ok)
                return (true, r.TryGetProperty("message", out var mv) && mv.ValueKind == JsonValueKind.String ? (mv.GetString() ?? "完成") : "完成");
            return (false, r.TryGetProperty("error", out var ev) && ev.ValueKind == JsonValueKind.String ? (ev.GetString() ?? "失败") : "失败");
        }
        catch (Exception ex) { return (false, "解析失败：" + ex.Message); }
    }

    private static int Int(JsonElement o, string n) => o.TryGetProperty(n, out var v) && v.TryGetInt32(out var i) ? i : 0;
    private static string Str(JsonElement o, string n) => o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : "";
}
