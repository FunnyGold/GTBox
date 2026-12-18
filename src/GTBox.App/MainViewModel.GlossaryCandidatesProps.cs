using GTBox.Core;

namespace GTBox.App;

/// <summary>术语候选扫描阈值（界面开关）。</summary>
public partial class MainViewModel
{
    public bool GlossaryScanOnlyFrequent
    {
        get => Settings.GlossaryScanMinCount >= 2;
        set
        {
            var next = value ? 2 : 1;
            if (Settings.GlossaryScanMinCount == next) return;
            Settings.GlossaryScanMinCount = next;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }
}
