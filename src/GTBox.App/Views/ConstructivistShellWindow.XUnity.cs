using System.Windows;

namespace GTBox.App.Views;

/// <summary>Unity/XUnity 一键安装 GUI 入口：先只读确认，再由 VM 后端启动真实 CLI 子进程。</summary>
public partial class ConstructivistShellWindow
{
    private async void OnInstallXUnityClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null) return;
            if (!_vm.InstallXUnityCommand.CanExecute(null))
            {
                var reason = _vm.XUnityInstallBlockReason;
                if (!string.IsNullOrWhiteSpace(reason)) _vm.Ui.Info(reason);
                return;
            }
            var confirm = _vm.BuildXUnityInstallConfirmText();
            if (!_vm.Ui.Confirm(confirm, "确认安装 XUnity 汉化包")) return;
            await _vm.InstallXUnityAsync();
        }
        catch (Exception ex)
        {
            try { _vm?.Ui.Error("XUnity 安装入口异常：" + ex.Message); } catch { }
        }
    }

    /// <summary>一键准备（安装/更新 + 导出译文 + 健康检查）：先只读确认，再由 VM 后端启动真实 CLI 子进程（xunity --prepare）。</summary>
    private async void OnPrepareXUnityClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_vm is null) return;
            if (!_vm.PrepareXUnityCommand.CanExecute(null))
            {
                var reason = _vm.XUnityInstallBlockReason;
                if (!string.IsNullOrWhiteSpace(reason)) _vm.Ui.Info(reason);
                return;
            }
            var confirm = _vm.BuildXUnityPrepareConfirmText();
            if (!_vm.Ui.Confirm(confirm, "确认一键准备 XUnity 汉化包")) return;
            await _vm.PrepareXUnityAsync();
        }
        catch (Exception ex)
        {
            try { _vm?.Ui.Error("XUnity 一键准备入口异常：" + ex.Message); } catch { }
        }
    }
}
