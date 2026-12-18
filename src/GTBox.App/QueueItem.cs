using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace GTBox.App;

/// <summary>队列里的一项：某游戏的一组地图，翻译或回写。</summary>
public sealed class QueueItem : INotifyPropertyChanged
{
    private string _status = "待处理";
    private bool _enabled = true;
    private int _done;
    private int _total;

    public string GameId { get; init; } = "";
    public string GameName { get; init; } = "";
    private string _label = "";
    private bool _isEditing;

    public string Label
    {
        get => _label;
        set { if (_label == value) return; _label = value; OnPropertyChanged(); OnPropertyChanged(nameof(Display)); }
    }

    public bool IsEditing
    {
        get => _isEditing;
        set { if (_isEditing == value) return; _isEditing = value; OnPropertyChanged(); }
    }
    /// <summary>translate / apply</summary>
    public string Mode { get; init; } = "translate";
    public List<int> MapIds { get; init; } = new();

    public bool Enabled
    {
        get => _enabled;
        set { if (_enabled == value) return; _enabled = value; OnPropertyChanged(); }
    }

    public string Status
    {
        get => _status;
        set { if (_status == value) return; _status = value; OnPropertyChanged(); }
    }

    public int Done
    {
        get => _done;
        set { if (_done == value) return; _done = value; OnPropertyChanged(); }
    }

    public int Total
    {
        get => _total;
        set { if (_total == value) return; _total = value; OnPropertyChanged(); }
    }

    public string GameLabel => string.IsNullOrWhiteSpace(GameName) ? "未分类" : GameName;

    public string Display =>
        (string.IsNullOrWhiteSpace(GameName) ? "" : GameName + " · ") + Label +
        (Mode == "apply" ? " · 回写" : " · 翻译") + $"（{MapIds.Count} 张）";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>术语表候选行（可在界面里改译文后加入）。</summary>
public sealed class GlossarySuggestionRow : INotifyPropertyChanged
{
    private string _target = "";
    private bool _added;

    public string Term { get; init; } = "";
    public int Count { get; init; }
    /// <summary>人名 / 地名 / 专有名词</summary>
    public string Kind { get; init; } = "";
    public string Reason { get; init; } = "";
    public string Example { get; init; } = "";

    public string Target
    {
        get => _target;
        set { if (_target == value) return; _target = value; OnPropertyChanged(); }
    }

    public bool Added
    {
        get => _added;
        set { if (_added == value) return; _added = value; OnPropertyChanged(); OnPropertyChanged(nameof(AddText)); }
    }

    public string AddText => Added ? "已加入" : "加入";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
