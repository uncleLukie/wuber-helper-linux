using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using WuberHelper.Core;

namespace WuberHelper.Linux;

public partial class App : Application
{
    private LinuxEngine? _engine;
    private MainWindow? _window;
    private DispatcherTimer? _timer;
    private PollSchedule? _schedule;
    private LinuxReleaseNotice? _updates;
    private bool _polling;
    private DateTimeOffset _viewRefreshedAt;
    private NativeMenuItem? _pauseItem;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            HelperSettings settings = HelperSettings.Load(Program.SettingsPath);
            ServiceEndpoints endpoints = Task.Run(() => HelperSettings.FetchEndpointsAsync()).GetAwaiter().GetResult();
            _engine = new LinuxEngine(settings, endpoints, Program.SettingsPath);
            _updates = _engine.CreateUpdateNotice();
            _schedule = new PollSchedule(DateTimeOffset.UtcNow);
            _window = new MainWindow(_engine);
            desktop.MainWindow = _window;

            if (TrayIcon.GetIcons(this) is { Count: > 0 } icons && icons[0].Menu is NativeMenu menu && menu.Items.Count > 1)
                _pauseItem = menu.Items[1] as NativeMenuItem;
            UpdatePauseLabel();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += async (_, _) =>
            {
                if (SingleInstance.TakeShowRequest()) ShowMainWindow();
                _ = CheckForUpdateAsync();
                await PollAsync();
            };
            _timer.Start();

            if (!settings.StartMinimized) _window.Show();
            if (!settings.Paused && (settings.Characters.Count > 0 || settings.HasPendingRemovals))
                _ = RefreshAndUpdateAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private async Task PollAsync()
    {
        if (_polling || _engine is null || _schedule is null) return;
        _polling = true;
        try
        {
            PollAction action = _schedule.Next(DateTimeOffset.UtcNow, _engine.Settings, GameProcess.IsRunning);
            if (action == PollAction.None) return;
            if (action == PollAction.SyncRemovals) await _engine.SyncAsync();
            else _schedule.Report(DateTimeOffset.UtcNow, await _engine.RefreshAsync());
            if (action == PollAction.SyncRemovals || DateTimeOffset.UtcNow - _viewRefreshedAt >= TimeSpan.FromMinutes(1))
            {
                _viewRefreshedAt = DateTimeOffset.UtcNow;
                _window?.RefreshView();
            }
        }
        finally { _polling = false; }
    }

    private async Task CheckForUpdateAsync()
    {
        if (_updates is null) return;
        if (!await _updates.CheckIfDueAsync(DateTimeOffset.UtcNow)) return;
        _window?.ShowUpdate(_updates.Visible, _updates.Dismiss);
    }

    private async Task RefreshAndUpdateAsync()
    {
        if (_engine is null) return;
        if (!_engine.Settings.Paused && _engine.Settings.HasPendingRemovals)
            await _engine.SyncAsync();
        else
            await _engine.RefreshAsync();
        _window?.RefreshView();
    }

    private void OnTrayOpen(object? sender, EventArgs e) => ShowMainWindow();

    private async void OnTrayPause(object? sender, EventArgs e)
    {
        if (_engine is null) return;
        _engine.SetPaused(!_engine.Settings.Paused);
        UpdatePauseLabel();
        _window?.RefreshView();
        if (!_engine.Settings.Paused && _engine.Settings.HasPendingRemovals)
        {
            await _engine.SyncAsync();
            _window?.RefreshView();
        }
    }

    private void OnTrayQuit(object? sender, EventArgs e)
    {
        _timer?.Stop();
        _engine?.Dispose();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
    }

    internal void ShowMainWindow()
    {
        if (_window is null) return;
        _window.RefreshView();
        _window.Show();
        _window.Activate();
    }

    internal void UpdatePauseLabel()
    {
        if (_pauseItem is not null && _engine is not null)
            _pauseItem.Header = _engine.Settings.Paused ? "Resume" : "Pause";
    }
}
