namespace GTBox.Core;

/// <summary>P1-4：按游戏记住的悬浮面板/地图 UI 偏好（按钮位置另存 HostOverlayButtonPositions）。</summary>
public sealed class HostOverlayPrefs
{
    public string LastTab { get; set; } = "run";
    public double MapZoom { get; set; } = 1.0;
    public bool MapFollow { get; set; } = true;
    public bool MapShowImpassable { get; set; } = true;
    public bool MapShowHidden { get; set; } = true;
    /// <summary>该游戏上次选择的游戏时间倍率（0.5/1/2/4，默认 1 表示不修改、不重放）。</summary>
    public double GameSpeed { get; set; } = 1.0;
}
