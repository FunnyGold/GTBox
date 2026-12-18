using System.Windows.Threading;

namespace GTBox.App;

public partial class MainViewModel
{
    private DispatcherTimer? _glossarySearchDebounce;
    private DispatcherTimer? _saveFieldSearchDebounce;

    /// <summary>WPF 下把逐键全量重填 DataGrid 合并为约180ms一次；无 Application 的 selftest 仍同步执行。</summary>
    private void ScheduleGlossarySearchFilter()
    {
        if (System.Windows.Application.Current is null) { ApplyGlossaryFilter(); return; }
        if (_glossarySearchDebounce is null)
        {
            _glossarySearchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            _glossarySearchDebounce.Tick += (_, _) => { _glossarySearchDebounce!.Stop(); ApplyGlossaryFilter(); };
        }
        _glossarySearchDebounce.Stop();
        _glossarySearchDebounce.Start();
    }

    private void ScheduleSaveFieldSearchFilter()
    {
        if (System.Windows.Application.Current is null) { ApplySaveFieldFilter(); return; }
        if (_saveFieldSearchDebounce is null)
        {
            _saveFieldSearchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            _saveFieldSearchDebounce.Tick += (_, _) => { _saveFieldSearchDebounce!.Stop(); ApplySaveFieldFilter(); };
        }
        _saveFieldSearchDebounce.Stop();
        _saveFieldSearchDebounce.Start();
    }
}
