using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>新构成主义前端的只读展示统计（业务数据仍来自主 ViewModel/ProjectStore，不改任何既有逻辑）。</summary>
public partial class MainViewModel
{
    public int DesignTotalGames => Games.Count;

    public int DesignRunnableGames => Games.Count(g => g.Exists);

    public int DesignCompletedProjects
    {
        get
        {
            var n = 0;
            foreach (var g in Games)
            {
                try
                {
                    var p = ProjectStore.Load(g.Id);
                    if (p.Total > 0 && p.DoneCount >= p.Total) n++;
                }
                catch { }
            }
            return n;
        }
    }

    public int DesignTranslatedSegments
    {
        get
        {
            var n = 0;
            foreach (var g in Games)
            {
                try { n += ProjectStore.Load(g.Id).DoneCount; } catch { }
            }
            return n;
        }
    }

    public string DesignTotalGamesText => DesignTotalGames.ToString("N0");
    public string DesignRunnableGamesText => DesignRunnableGames.ToString("N0");
    public string DesignCompletedProjectsText => DesignCompletedProjects.ToString("N0");
    public string DesignTranslatedSegmentsText => DesignTranslatedSegments.ToString("N0");
    public string DesignLibrarySummary => $"{DesignTotalGames} 个游戏 · {DesignRunnableGames} 个可运行 · 拖入游戏文件夹或 Game.exe 即添加";
}
