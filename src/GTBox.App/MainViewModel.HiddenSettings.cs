using GTBox.Core;

namespace GTBox.App;

/// <summary>Hidden settings 治理：把此前仅存在于 AppSettings、GUI 不可调的设置暴露为可绑定属性。</summary>
public partial class MainViewModel
{
    /// <summary>单批失败后的重试次数（0-10；TranslationService 实际重试读取 Settings.RetryCount）。</summary>
    public int RetryCount
    {
        get => Math.Clamp(Settings.RetryCount, 0, 10);
        set
        {
            var next = Math.Clamp(value, 0, 10);
            if (Settings.RetryCount == next) return;
            Settings.RetryCount = next;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }
}
