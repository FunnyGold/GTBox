namespace GTBox.App;

/// <summary>游戏库删改后的只读展示通知；不改动 MainViewModel 的既有加载与筛选逻辑。</summary>
public partial class MainViewModel
{
    /// <summary>从游戏库移除条目或变更条目数量后，刷新绑定到新前端的统计与总数文案。</summary>
    public void NotifyLibraryChanged()
    {
        OnPropertyChanged(nameof(DesignTotalGames));
        OnPropertyChanged(nameof(DesignRunnableGames));
        OnPropertyChanged(nameof(DesignTotalGamesText));
        OnPropertyChanged(nameof(DesignRunnableGamesText));
        OnPropertyChanged(nameof(DesignLibrarySummary));
        OnPropertyChanged(nameof(GameCountText));
    }
}
