using System.Windows;
using GTBox.Core.Runtime;
using H2ServerOptions = GTBox.Core.Server.H2RealtimeOptions;

namespace GTBox.App;

/// <summary>
/// 宿主侧实时补译（H2）接入句柄：运行时宿主窗口只通过它申请/释放会话，不直接接触 token。
/// 设置关闭或本机翻译服务未运行时 TryBegin 返回 null（宿主因此不生成、不注入 H2 脚本）。
/// </summary>
public sealed class RealtimeFallbackHostAccess
{
    private readonly MainViewModel _vm;
    internal RealtimeFallbackHostAccess(MainViewModel vm) => _vm = vm;

    /// <summary>当前全局设置是否开启（默认 false）。</summary>
    public bool IsEnabled => _vm.Settings.RealtimeFallbackEnabled;

    /// <summary>申请开启一次宿主会话：轮换 token 并激活同一 LocalTranslationServer 的 H2Options。未开启设置或后端未运行时返回 null。</summary>
    public H2RealtimeHostSession? TryBegin(object owner) => _vm.TryBeginRealtimeFallbackSession(owner);

    /// <summary>释放本宿主持有的会话：仅当它仍是当前会话时才禁用 H2Options 并清 token；已被新宿主接管的旧会话只解绑，不误关新会话。</summary>
    public bool Release(object owner, H2RealtimeHostSession? session) => _vm.ReleaseRealtimeFallbackSession(owner, session);

    /// <summary>会话是否仍绑定在当前运行中的 LocalTranslationServer 上（服务重启/被接管后为 false，宿主据此重装）。</summary>
    public bool IsSessionCurrent(object owner, H2RealtimeHostSession session) => _vm.IsCurrentRealtimeFallbackSession(session);

    /// <summary>宿主 H2 安装/释放后通知 VM 刷新状态文本（不携带 token 或页面数据）。</summary>
    public void NotifyStateChanged() => _vm.NotifyRealtimeFallbackStateChanged();
}

public sealed partial class MainViewModel
{
    private readonly object _realtimeFallbackGate = new();
    private H2RealtimeHostSession? _realtimeFallbackSession;
    private object? _realtimeFallbackOwner;

    /// <summary>
    /// H2 实时补译总开关（主代理接设置页 UI）。默认 false：不生成/不注入 H2 脚本，行为与旧版完全一致。
    /// 开启后也只在「MV/MZ 引擎补丁宿主 + 现有翻译注入已成功 + 本机翻译服务运行中 + 翻译开关为开」时生效。
    /// 切换后同步已打开的运行时宿主；token 只在内存里轮换，不写日志/状态/设置文件。
    /// </summary>
    public bool RealtimeFallbackEnabled
    {
        get => Settings.RealtimeFallbackEnabled;
        set
        {
            if (Settings.RealtimeFallbackEnabled == value) return;
            Settings.RealtimeFallbackEnabled = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
            OnPropertyChanged(nameof(RealtimeFallbackStatusText));
            NotifyRealtimeFallbackHosts();
        }
    }

    /// <summary>当前源语言对应的客户端匹配正则（日→假名/汉字/拉丁；中→汉字；其它→拉丁字母）。</summary>
    public string RealtimeFallbackSourcePattern => H2RealtimeHostBridge.BuildSourcePattern(Settings.SourceLang);

    /// <summary>
    /// H2 服务端配置接入点（只读）：仅当本机翻译服务正在运行时返回其 LocalTranslationServer 的 H2Options；
    /// 未运行返回 null——绝不新建服务或默认开启。宿主用 RotateToken + Enabled 激活它。
    /// </summary>
    public H2ServerOptions? RealtimeFallbackServerOptions => _server is { Running: true } s ? s.H2Options : null;

    /// <summary>
    /// 设置页可读的 H2 状态（不含 token）。主代理可在设置页绑定本属性；
    /// 启动/停止本机翻译服务后可调用 <see cref="NotifyRealtimeFallbackServerStateChanged"/> 刷新（不改 Server.cs 的前提下首版由宿主安装/开关/宿主关闭时刷新）。
    /// </summary>
    public string RealtimeFallbackStatusText
    {
        get
        {
            if (!Settings.RealtimeFallbackEnabled) return "实时补译：关（默认；未命中的原文保持原样）";
            var server = _server;
            if (server is null || !server.Running)
                return "实时补译：已开启，但本机翻译服务未运行，暂不生效（请先启动本机翻译服务，并打开 MV/MZ 游戏宿主）";
            H2RealtimeHostSession? session;
            lock (_realtimeFallbackGate) session = _realtimeFallbackSession;
            if (session is { IsActive: true })
                return $"实时补译：已接入当前 MV/MZ 宿主（{server.Url}/h2/translate）";
            return $"实时补译：已开启，等待 MV/MZ 宿主注入后生效（{server.Url}）";
        }
    }

    /// <summary>供主代理在 StartServer/StopServer 后调用：刷新 H2 状态文本（可选，不改 Server.cs 也能工作）。</summary>
    public void NotifyRealtimeFallbackServerStateChanged() => NotifyRealtimeFallbackStateChanged();

    /// <summary>
    /// 供主代理在 StartServer/StopServer 末尾调用（一行）：刷新状态并把开关同步到已打开宿主。
    /// 停止服务→宿主释放旧会话；重新启动服务→已打开的 MV/MZ 宿主重新激活并轮换 token。
    /// </summary>
    public void SyncRealtimeFallbackHostsAfterServerChange()
    {
        NotifyRealtimeFallbackStateChanged();
        NotifyRealtimeFallbackHosts();
    }

    internal bool IsCurrentRealtimeFallbackSession(H2RealtimeHostSession? session)
    {
        var server = _server;
        if (server is null || !server.Running || session is null) return false;
        lock (_realtimeFallbackGate)
            return ReferenceEquals(_realtimeFallbackSession, session) && session.Owns(server.H2Options) && session.IsActive;
    }

    internal RealtimeFallbackHostAccess CreateRealtimeFallbackAccess() => new(this);

    internal H2RealtimeHostSession? TryBeginRealtimeFallbackSession(object owner)
    {
        if (!Settings.RealtimeFallbackEnabled) return null;
        var server = _server;
        if (server is null || !server.Running) return null;
        lock (_realtimeFallbackGate)
        {
            // 同一 LocalTranslationServer 只有一个 H2 token：新宿主接管时先作废旧会话并解绑旧脚本
            // （旧窗口的旧 token 立即 401 停发，原文保留；它之后的 Release 只解绑，不会误关新会话）。
            var previous = _realtimeFallbackSession;
            _realtimeFallbackSession = null;
            _realtimeFallbackOwner = null;
            try { previous?.Dispose(); } catch { }
            var session = H2RealtimeHostBridge.TryBegin(server.H2Options, server.Port, Settings.SourceLang);
            if (session is not null)
            {
                _realtimeFallbackSession = session;
                _realtimeFallbackOwner = owner;
            }
            return session;
        }
    }

    internal bool ReleaseRealtimeFallbackSession(object owner, H2RealtimeHostSession? session)
    {
        if (session is null) return false;
        lock (_realtimeFallbackGate)
        {
            if (ReferenceEquals(_realtimeFallbackSession, session))
            {
                _realtimeFallbackSession = null;
                _realtimeFallbackOwner = null;
                session.Dispose(); // 当前会话：禁用 H2Options + 清空 token
                NotifyRealtimeFallbackStateChanged();
                return true;
            }
            // 已被新宿主接管的旧会话：只丢弃旧脚本与引用，绝不改服务端 H2Options（现在归新会话所有）。
            session.Detach();
            return false;
        }
    }

    internal void NotifyRealtimeFallbackStateChanged()
    {
        var app = Application.Current;
        if (app is null || app.Dispatcher.CheckAccess())
        {
            OnPropertyChanged(nameof(RealtimeFallbackStatusText));
            return;
        }
        try
        {
            app.Dispatcher.BeginInvoke(new Action(() => OnPropertyChanged(nameof(RealtimeFallbackStatusText))));
        }
        catch { }
    }

    /// <summary>把 H2 设置的当前值同步到所有已打开的运行时宿主（启用→重装；关闭→拆包+禁用后端）；异常只记类型名。</summary>
    private void NotifyRealtimeFallbackHosts()
    {
        foreach (var w in RuntimeHostWindow.OpenWindows.ToList())
        {
            try { _ = w.ApplyRealtimeFallbackSettingAsync(); }
            catch (Exception ex) { GTBox.Core.Log.Warn("同步运行时宿主实时补译状态失败：" + ex.GetType().Name); }
        }
    }
}
