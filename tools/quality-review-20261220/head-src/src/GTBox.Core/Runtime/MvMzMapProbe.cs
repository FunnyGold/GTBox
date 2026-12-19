using System.Text.Json;

namespace GTBox.Core.Runtime;

/// <summary>MV/MZ 地图里的一个事件（只读快照）。</summary>
public sealed class RuntimeMapEvent
{
    public int Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string Name { get; set; } = "";
    /// <summary>事件页总数（MV/MZ/RGSS 可采集；未采集时为 0）。</summary>
    public int Pages { get; set; }
    /// <summary>当前事件页下标（0 起；未知/无当前页为 -1）。</summary>
    public int PageIndex { get; set; } = -1;
    /// <summary>触发方式：0 确定键/调查，1 玩家接触，2 事件接触，3 自动执行，4 并行处理；-1 未知。</summary>
    public int Trigger { get; set; } = -1;
    public bool CanTrigger { get; set; }
    /// <summary>当前页出现条件的中文摘要（MV/MZ）；空 = 未采集。</summary>
    public string Conditions { get; set; } = "";

    public string TriggerLabel => Trigger switch
    {
        0 => "确定键 / 调查",
        1 => "玩家接触",
        2 => "事件接触",
        3 => "自动执行",
        4 => "并行处理",
        _ => "未知"
    };
}

/// <summary>
/// P1-1 的第一步：MV/MZ 实时地图的只读数据探针。
/// 在 WebView2 里读 $gameMap / $dataMap / $gamePlayer，不写游戏文件、不做内存扫描。
/// 地图 id 变化时重建；玩家/事件按调用频率增量读取。
/// </summary>
public sealed class RuntimeMapSnapshot
{
    public bool Ok { get; set; }
    public bool Waiting { get; set; }
    public string Error { get; set; } = "";
    public int MapId { get; set; }
    public string Name { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public int TileWidth { get; set; }
    public int TileHeight { get; set; }
    public int PlayerX { get; set; }
    public int PlayerY { get; set; }
    public int PlayerDirection { get; set; }
    public List<RuntimeMapEvent> Events { get; set; } = new();
    /// <summary>逐格通行性：'1'=checkPassage(x,y,1|2|4|8) 任一方向可通行，'0'=不可通行；长度 = Width*Height。</summary>
    public string Cells { get; set; } = "";

    public bool HasMap => Ok && Width > 0 && Height > 0 && Cells.Length == Width * Height;
    public bool IsPassable(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height && Cells[y * Width + x] == '1';
}

public static class MvMzMapProbe
{
    /// <summary>ES5 兼容（老 MV 的旧 Chromium/CEF 也能执行）。返回值是 JSON 字符串，外层再由 WebView2 编码一次。</summary>
    public const string ProbeScript =
        "(function(){" +
        "try{" +
        "var gm=window.$gameMap,dm=window.$dataMap,pl=window.$gamePlayer;" +
        "if(!gm||!dm||!dm.data||!pl)return JSON.stringify({ok:false,waiting:true});" +
        "var w=dm.width|0,h=dm.height|0;if(w<=0||h<=0)return JSON.stringify({ok:false,waiting:true});" +
        "var cells=new Array(w*h);" +
        "for(var y=0;y<h;y++){for(var x=0;x<w;x++){var pass=false;try{pass=!!(gm.checkPassage(x,y,1)||gm.checkPassage(x,y,2)||gm.checkPassage(x,y,4)||gm.checkPassage(x,y,8));}catch(pe){}cells[y*w+x]=pass?'1':'0';}}" +
        "var evs=[];try{var list=gm.events();for(var i=0;i<list.length;i++){var ev=list[i];if(!ev)continue;var en='';try{en=ev.event().name||'';}catch(ne){}" +
        "var pc=0,pi=-1,tr=-1,ct=false,co=null;try{var raw=ev.event();var pgs=raw&&raw.pages;if(pgs&&pgs.length){pc=pgs.length;pi=(typeof ev._pageIndex==='number')?ev._pageIndex:-1;var pg=null;try{pg=pgs[pi];}catch(pe2){}if(pg){tr=(typeof pg.trigger==='number')?pg.trigger:-1;co=pg.conditions||null;try{ct=typeof ev.meetsConditions==='function'?!!ev.meetsConditions(pg):true;}catch(ce){ct=true;}}}}catch(ee2){}" +
        "evs.push({id:ev.eventId(),x:ev.x,y:ev.y,name:en,pages:pc,pageIndex:pi,trigger:tr,canTrigger:ct,conditions:co});}}catch(ee){}" +
        "var nm='';try{var inf=window.$dataMapInfos&&window.$dataMapInfos[gm.mapId()];if(inf)nm=inf.name||'';}catch(ie){}" +
        "var tw=0,th=0;try{tw=gm.tileWidth()|0;th=gm.tileHeight()|0;}catch(te){}" +
        "return JSON.stringify({ok:true,waiting:false,id:gm.mapId()|0,name:nm,width:w,height:h,tileWidth:tw,tileHeight:th,player:{x:pl.x|0,y:pl.y|0,d:pl.direction|0},events:evs,cells:cells.join('')});" +
        "}catch(err){return JSON.stringify({ok:false,waiting:false,error:String(err)});}" +
        "})()";

    /// <summary>WebView2 ExecuteScriptAsync 的结果可能带外层 JSON 引号；先解引号再解析内部 JSON 字符串。</summary>
    public static RuntimeMapSnapshot Parse(string? executeScriptResult)
    {
        var snap = new RuntimeMapSnapshot();
        if (string.IsNullOrWhiteSpace(executeScriptResult))
        {
            snap.Error = "空响应";
            return snap;
        }
        string inner;
        try
        {
            inner = JsonSerializer.Deserialize<string>(executeScriptResult) ?? executeScriptResult;
        }
        catch
        {
            inner = executeScriptResult;
        }
        try
        {
            using var doc = JsonDocument.Parse(inner);
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object)
            {
                snap.Error = "响应不是对象";
                return snap;
            }
            snap.Ok = r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;
            snap.Waiting = r.TryGetProperty("waiting", out var waiting) && waiting.ValueKind == JsonValueKind.True;
            if (r.TryGetProperty("error", out var err)) snap.Error = err.GetString() ?? "";
            if (!snap.Ok) return snap;
            snap.MapId = Int(r, "id");
            snap.Name = Str(r, "name");
            snap.Width = Int(r, "width");
            snap.Height = Int(r, "height");
            snap.TileWidth = Int(r, "tileWidth");
            snap.TileHeight = Int(r, "tileHeight");
            if (r.TryGetProperty("player", out var pl) && pl.ValueKind == JsonValueKind.Object)
            {
                snap.PlayerX = Int(pl, "x");
                snap.PlayerY = Int(pl, "y");
                snap.PlayerDirection = Int(pl, "d");
            }
            if (r.TryGetProperty("events", out var evs) && evs.ValueKind == JsonValueKind.Array)
            {
                foreach (var ev in evs.EnumerateArray())
                {
                    if (ev.ValueKind != JsonValueKind.Object) continue;
                    var pageIndex = ev.TryGetProperty("pageIndex", out var piv) && piv.TryGetInt32(out var pin) ? pin : -1;
                    var trigger = ev.TryGetProperty("trigger", out var trv) && trv.TryGetInt32(out var trn) ? trn : -1;
                    var conditions = "";
                    if (ev.TryGetProperty("conditions", out var cv) && cv.ValueKind == JsonValueKind.Object)
                        conditions = FormatConditions(cv);
                    else if (ev.TryGetProperty("conditions", out var csv) && csv.ValueKind == JsonValueKind.String)
                        conditions = csv.GetString() ?? "";
                    snap.Events.Add(new RuntimeMapEvent
                    {
                        Id = Int(ev, "id"), X = Int(ev, "x"), Y = Int(ev, "y"), Name = Str(ev, "name"),
                        Pages = Int(ev, "pages"), PageIndex = pageIndex, Trigger = trigger,
                        CanTrigger = ev.TryGetProperty("canTrigger", out var ctv) && ctv.ValueKind == JsonValueKind.True,
                        Conditions = conditions
                    });
                }
            }
            snap.Cells = Str(r, "cells");
            if (snap.Cells.Length > 0 && snap.Cells.Length != snap.Width * snap.Height)
                snap.Error = "cells 长度与地图宽高不一致";
            else if (snap.Width <= 0 || snap.Height <= 0)
                snap.Error = "地图宽高无效";
        }
        catch (Exception ex)
        {
            snap.Ok = false;
            snap.Error = "解析失败：" + ex.Message;
        }
        return snap;
    }

    private static int Int(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.TryGetInt32(out var n) ? n : 0;

    private static string Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "") : "";

    private static bool Flag(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>把 RPG Maker 事件页 conditions 对象转成人能读的中文摘要。</summary>
    private static string FormatConditions(JsonElement c)
    {
        var parts = new List<string>();
        if (Flag(c, "switch1Valid")) parts.Add("开关 " + Int(c, "switch1Id") + " = ON");
        if (Flag(c, "switch2Valid")) parts.Add("开关 " + Int(c, "switch2Id") + " = ON");
        if (Flag(c, "variableValid")) parts.Add("变量 " + Int(c, "variableId") + " ≥ " + Int(c, "variableValue"));
        if (Flag(c, "selfSwitchValid")) parts.Add("独立开关 " + Str(c, "selfSwitchCh") + " = ON");
        if (Flag(c, "itemValid")) parts.Add("持有道具 " + Int(c, "itemId"));
        if (Flag(c, "actorValid")) parts.Add("角色 " + Int(c, "actorId") + " 在队");
        return parts.Count == 0 ? "无条件" : string.Join(" · ", parts);
    }
}
