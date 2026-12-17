namespace GTBox.App;

/// <summary>新构成主义前端的只读展示统计（业务数据仍来自主 ViewModel/ProjectStore，不改任何既有逻辑）。</summary>
public partial class MainViewModel
{
    public int DesignTotalGames => Games.Count;

    public int DesignRunnableGames => Games.Count(g => g.Exists);

    public string DesignTotalGamesText => DesignTotalGames.ToString("N0");
    public string DesignRunnableGamesText => DesignRunnableGames.ToString("N0");
    public string DesignLibrarySummary => $"{DesignTotalGames} 个游戏 · {DesignRunnableGames} 个可运行 · 拖入游戏文件夹或 Game.exe 即添加";
}
