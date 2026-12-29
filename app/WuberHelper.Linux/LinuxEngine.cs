using WuberHelper.Core;

namespace WuberHelper.Linux;

internal sealed class LinuxEngine : IDisposable
{
    private readonly SendLog _sendLog;
    private readonly string? _settingsPath;
    private readonly ListClient _client;
    private readonly Engine _engine;
    private readonly SavedFileCache _savedFiles = new();
    private readonly object _lookGate = new();
    private SavedFileWatcher? _watcher;

    public HelperSettings Settings { get; }
    public GameInstallInfo GameInfo { get; private set; }
    public IReadOnlyDictionary<(string Realm, string Faction), RealmList> HeldLists => _engine.HeldLists;
    public DateTimeOffset? LastFetchedAt => _engine.LastFetchedAt;
    public bool IsListNotOpen(string realm, string faction) => _engine.IsListNotOpen(realm, faction);

    public LinuxEngine(HelperSettings settings, ServiceEndpoints endpoints, string? settingsPath)
    {
        Settings = settings;
        _settingsPath = settingsPath;
        _sendLog = new SendLog(settingsPath is null ? null : Path.Combine(Path.GetDirectoryName(settingsPath)!, "sent.log"));
        _client = new ListClient(HelperSettings.CreateHttpHandler(), endpoints, Program.GetDisplayVersion());
        _engine = new Engine(Settings, _client, _sendLog, settingsPath ?? HelperSettings.DefaultPath);
        GameInfo = GameFolders.Find(Settings.GameFolder);
        if (GameInfo.Found && GameInfo.ClientFolder is not null) _engine.LoadCachedLists(GameInfo.ClientFolder);
        if (Settings.Characters.Count > 0) AttachWatcher();
    }

    public LinuxReleaseNotice CreateUpdateNotice() =>
        new(new HttpClient { Timeout = TimeSpan.FromSeconds(15) }, Settings, SaveSettings, Program.GetLinuxReleaseTag());

    public void AttachWatcher()
    {
        _watcher?.Dispose();
        _watcher = GameInfo.Found && GameInfo.SavedFiles.Count > 0 ? new SavedFileWatcher(GameInfo.SavedFiles) : null;
        if (_watcher is not null && GameInfo.ClientFolder is not null)
            _engine.AttachWatcher(_watcher, ReadSnapshots, GameInfo.ClientFolder, GameInfo.InterfaceVersion);
    }

    public IReadOnlyList<string> ReadSendLog() => _sendLog.ReadLines();
    public string? ReadLastSent() => _sendLog.ReadLastLine();
    public void SaveSettings() => Settings.Save(_settingsPath);

    public void SetPaused(bool paused)
    {
        Settings.Paused = paused;
        Settings.Save(_settingsPath);
    }

    public void UpdateGameFolder(string? folder)
    {
        Settings.GameFolder = folder;
        GameInfo = GameFolders.Find(folder);
        Settings.Save(_settingsPath);
        if (GameInfo.Found && GameInfo.ClientFolder is not null) _engine.LoadCachedLists(GameInfo.ClientFolder);
        if (Settings.Characters.Count > 0) AttachWatcher();
    }

    public IReadOnlyList<AccountSnapshot> ReadSnapshots()
    {
        LookAtGameFolderAgain();
        IReadOnlyList<string> files = GameInfo.SavedFiles;
        _savedFiles.KeepOnly(files);
        return files.Select(_savedFiles.Read).Where(r => r.Success && r.Snapshot is not null).Select(r => r.Snapshot!).ToList();
    }

    private void LookAtGameFolderAgain()
    {
        lock (_lookGate)
        {
            if (!GameInfo.Found || GameInfo.ClientFolder is null)
            {
                GameInstallInfo found = GameFolders.Find(Settings.GameFolder);
                if (!found.Found || found.ClientFolder is null) return;
                GameInfo = found;
                _engine.LoadCachedLists(found.ClientFolder);
            }
            else
            {
                IReadOnlyList<string> files = GameFolders.SavedFilesIn(GameInfo.ClientFolder);
                if (files.SequenceEqual(GameInfo.SavedFiles, StringComparer.Ordinal)) return;
                GameInfo = GameInfo with { SavedFiles = files };
            }
            if (_watcher is not null || Settings.Characters.Count > 0) AttachWatcher();
        }
    }

    public async Task<bool> SyncAsync(CancellationToken ct = default)
    {
        if (!GameInfo.Found || GameInfo.ClientFolder is null)
        {
            if (Settings.HasPendingRemovals)
                return await _engine.SyncAsync([], null, null, ct);
            return false;
        }
        return await _engine.SyncAsync(ReadSnapshots(), GameInfo.ClientFolder, GameInfo.InterfaceVersion, ct);
    }

    public async Task<bool> RefreshAsync(CancellationToken ct = default)
    {
        if (!GameInfo.Found) LookAtGameFolderAgain();
        if (!GameInfo.Found || GameInfo.ClientFolder is null) return false;
        return await _engine.RefreshAsync(GameInfo.ClientFolder, GameInfo.InterfaceVersion, ct);
    }

    public Task<ApiResponse> ForgetAsync(CancellationToken ct = default) => _engine.ForgetAsync(ct);

    public void Dispose()
    {
        _watcher?.Dispose();
        _client.Dispose();
    }
}
