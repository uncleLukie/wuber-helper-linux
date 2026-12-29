using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using WuberHelper.Core;

namespace WuberHelper.Linux;

public partial class MainWindow : Window
{
    private readonly LinuxEngine _engine = null!;
    private readonly ObservableCollection<CharacterRow> _rows = [];
    private HelperRelease? _update;
    private Action? _dismissUpdate;
    private CharacterChoice? _removalAsked;
    private bool _joinedView;
    private bool _refreshing;

    public MainWindow() : this(null!) { }

    internal MainWindow(LinuxEngine engine)
    {
        _engine = engine;
        InitializeComponent();
        CharacterList.ItemsSource = _rows;
        TitleText.Text = $"Wuber Helper {Program.GetDisplayVersion()}";
        if (_engine is not null)
        {
            AutostartBox.IsChecked = Autostart.IsEnabled();
            MinimizedBox.IsChecked = _engine.Settings.StartMinimized;
            RefreshView();
        }
        Closing += (_, e) =>
        {
            e.Cancel = true;
            Hide();
        };
    }

    internal void ShowUpdate(HelperRelease? release, Action? dismiss)
    {
        _update = release;
        _dismissUpdate = dismiss;
        UpdateText.Text = release is null ? string.Empty : $"Wuber Helper {release.Latest} is out:";
        UpdateRow.IsVisible = release is not null;
    }

    internal void RefreshView()
    {
        if (_engine is null || _refreshing) return;
        _refreshing = true;
        try
        {
            bool firstRun = _engine.Settings.Characters.Count == 0;
            _joinedView = !firstRun;
            JoinButton.IsVisible = firstRun;
            PauseButton.IsVisible = !firstRun;
            PauseButton.Content = _engine.Settings.Paused ? "Resume" : "Pause";

            IReadOnlyList<AccountSnapshot> snapshots = _engine.ReadSnapshots();
            IReadOnlyList<CharacterRecord> fileChars = CharacterMerge.Merge(snapshots);
            GameInstallInfo game = _engine.GameInfo;
            GameText.Text = game.Found
                ? $"Game folder found. Wuber {game.WuberVersion ?? ""} found.".Replace("  ", " ")
                : "Game folder not found.";
            BrowseButton.IsVisible = !game.Found;
            bool paused = _engine.Settings.Paused;
            LampText.Text = paused ? "PAUSED" : "CONNECTED";
            LampBadge.Background = Avalonia.Media.Brush.Parse(paused ? "#3B3B4F" : "#F9C53E");
            LampText.Foreground = Avalonia.Media.Brush.Parse(paused ? "#ECEBF3" : "#17120A");

            if (!firstRun && _engine.Settings.FillFromFiles(fileChars)) _engine.SaveSettings();

            var listMeMap = new Dictionary<(string Name, string Realm), bool>();
            foreach (CharacterRecord rec in fileChars)
            {
                var key = (rec.Name.ToLowerInvariant(), rec.RealmType);
                listMeMap[key] = listMeMap.TryGetValue(key, out bool prev) ? prev && rec.ListMe : rec.ListMe;
            }

            var wanted = new List<CharacterRow>();
            if (firstRun)
            {
                foreach (CharacterRecord rec in fileChars)
                    wanted.Add(MakeFirstRunRow(rec));
            }
            else
            {
                List<CharacterChoice> shown = CharacterMerge.DistinctChoices(_engine.Settings.Characters);
                _removalAsked = shown.FirstOrDefault(c => c.RemovalAsked);
                RemovalRow.IsVisible = _removalAsked is not null;
                RemovalText.Text = _removalAsked is null ? string.Empty : $"Someone asked to remove {CharacterName.Display(_removalAsked.Name)} from the list";

                var savedNames = new HashSet<string>(_engine.Settings.Characters.Select(c => c.Name), StringComparer.OrdinalIgnoreCase);
                foreach (CharacterRecord rec in fileChars)
                {
                    bool known = ListRules.IsValidRealmType(rec.RealmType);
                    if (!known && rec.RealmType != AccountSnapshot.UnknownRealmType) continue;
                    if (!savedNames.Add(rec.Name)) continue;
                    shown.Add(new CharacterChoice
                    {
                        Name = rec.Name,
                        Realm = known ? rec.RealmType : string.Empty,
                        Faction = rec.Faction ?? string.Empty,
                        Role = rec.WasDriver && !rec.IsCrew ? "d" : "r",
                        LastKnownListMe = rec.ListMe
                    });
                }

                foreach (CharacterChoice choice in shown)
                    wanted.Add(MakeMainRow(choice, listMeMap, fileChars));
            }

            SyncRows(wanted);
            JoinButton.IsEnabled = firstRun && _rows.Count > 0;
            UpdateListSummary();
            SentText.Text = FormatLastSent(_engine.ReadLastSent());
        }
        finally { _refreshing = false; }
    }

    private CharacterRow MakeFirstRunRow(CharacterRecord rec)
    {
        CharacterRow row = Existing(rec.Name) ?? new CharacterRow(rec.Name);
        bool unsupported = rec.RealmType != AccountSnapshot.UnknownRealmType && !ListRules.IsValidRealmType(rec.RealmType);
        row.Updating = true;
        row.Record = rec;
        row.Choice = null;
        row.CanTick = rec.ListMe && !unsupported;
        if (row.Choice is null && row.Record is not null && !row.IsNew)
        {
            // Keep the player's first-run picks across redraws.
        }
        if (!row.IsNew && Existing(rec.Name) is null)
        {
            row.Ticked = rec.ListMe && !unsupported && rec.WasDriver && !rec.IsCrew;
            row.Realm = ListRules.IsValidRealmType(rec.RealmType) ? rec.RealmType : CharacterRow.PickOne;
            row.Side = rec.Faction switch { "H" => "Horde", "A" => "Alliance", _ => CharacterRow.PickOne };
            row.Role = rec.WasDriver ? "Driver" : "Rider";
        }
        row.IsNew = true;
        row.Status = unsupported ? "Not listed yet on this realm type" : string.Empty;
        row.Updating = false;
        Hook(row);
        return row;
    }

    private CharacterRow MakeMainRow(CharacterChoice choice, Dictionary<(string Name, string Realm), bool> listMeMap, IReadOnlyList<CharacterRecord> fileChars)
    {
        CharacterRow row = Existing(choice.Name) ?? new CharacterRow(choice.Name);
        bool listMe = CharacterMerge.TryListMe(listMeMap, choice, out bool lm) ? lm : choice.LastKnownListMe;
        bool realmPicked = ListRules.IsValidRealmType(choice.Realm)
            && (choice.RealmPicked || CharacterMerge.FileNamesRealm(listMeMap, choice) || !CharacterMerge.FileHasName(listMeMap, choice.Name));
        bool picked = realmPicked && ListRules.IsValidFaction(choice.Faction);
        row.Updating = true;
        row.Choice = choice;
        row.Record = fileChars.FirstOrDefault(r => r.Name.Equals(choice.Name, StringComparison.OrdinalIgnoreCase));
        row.IsNew = !_engine.Settings.Characters.Contains(choice);
        row.CanTick = listMe && (picked || choice.Ticked);
        row.Ticked = listMe && choice.Ticked;
        row.Realm = realmPicked ? choice.Realm : CharacterRow.PickOne;
        row.Side = choice.Faction switch { "H" => "Horde", "A" => "Alliance", _ => CharacterRow.PickOne };
        row.Role = choice.Role switch { "d" => "Driver", "c" => "Clicker", _ => "Rider" };
        row.Status = StatusFor(choice, listMe, picked);
        row.Updating = false;
        Hook(row);
        return row;
    }

    private readonly HashSet<CharacterRow> _hooked = [];

    private void Hook(CharacterRow row)
    {
        if (!_hooked.Add(row)) return;
        row.PropertyChanged += async (_, e) =>
        {
            if (row.Updating || _refreshing) return;
            if (e.PropertyName is nameof(CharacterRow.Ticked) or nameof(CharacterRow.Realm) or nameof(CharacterRow.Side) or nameof(CharacterRow.Role))
                await OnRowChanged(row, e.PropertyName);
        };
    }

    private async Task OnRowChanged(CharacterRow row, string? property)
    {
        if (!_joinedView)
        {
            if (property == nameof(CharacterRow.Ticked) && row.Ticked && row.Role == "Clicker" && !await ConfirmClicker(row.DisplayName))
            {
                row.Updating = true;
                row.Ticked = false;
                row.Updating = false;
            }
            if (property == nameof(CharacterRow.Role) && row.Ticked && row.Role == "Clicker" && !await ConfirmClicker(row.DisplayName))
            {
                row.Updating = true;
                row.Role = "Rider";
                row.Updating = false;
            }
            PickNote.IsVisible = false;
            return;
        }

        CharacterChoice? choice = row.Choice;
        if (choice is null) return;
        if (row.IsNew)
        {
            row.IsNew = false;
            _engine.Settings.Characters.Add(choice);
        }

        if (property == nameof(CharacterRow.Ticked))
        {
            if (row.Ticked && row.Role == "Clicker" && !await ConfirmClicker(row.DisplayName))
            {
                row.Updating = true;
                row.Ticked = false;
                row.Updating = false;
                return;
            }
            choice.Ticked = row.Ticked;
            if (row.Ticked)
            {
                _engine.Settings.PendingForget = false;
                choice.PendingOwnerOff = false;
            }
            else
            {
                choice.RemovalAsked = false;
                choice.PendingRelist = false;
            }
            choice.PendingOff = !row.Ticked && (choice.WasListed || choice.SentUnconfirmed || choice.PendingOff);
            _engine.SaveSettings();
            if (!_engine.Settings.Paused) await _engine.SyncAsync();
            RefreshView();
            return;
        }

        _engine.Settings.KeepEachCharacterOnce();
        if (property == nameof(CharacterRow.Realm) && ListRules.IsValidRealmType(row.Realm))
            choice.ChangeRealm(row.Realm);
        else if (property == nameof(CharacterRow.Side) && row.Side is "Horde" or "Alliance")
            choice.ChangeSide(row.Side == "Horde" ? "H" : "A");
        else if (property == nameof(CharacterRow.Role))
        {
            if (row.Role == "Clicker" && row.Ticked && !await ConfirmClicker(row.DisplayName))
            {
                RefreshView();
                return;
            }
            choice.ChangeRole(row.Role switch { "Driver" => "d", "Clicker" => "c", _ => "r" });
        }
        _engine.SaveSettings();
        RefreshView();
    }

    private CharacterRow? Existing(string name) => _rows.FirstOrDefault(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private void SyncRows(List<CharacterRow> wanted)
    {
        for (int i = _rows.Count - 1; i >= 0; i--)
        {
            if (wanted.All(w => !ReferenceEquals(w, _rows[i]) && !_rows[i].Name.Equals(w.Name, StringComparison.OrdinalIgnoreCase)))
                _rows.RemoveAt(i);
        }
        for (int i = 0; i < wanted.Count; i++)
        {
            int at = -1;
            for (int j = 0; j < _rows.Count; j++)
                if (_rows[j].Name.Equals(wanted[i].Name, StringComparison.OrdinalIgnoreCase)) { at = j; break; }
            if (at < 0) _rows.Insert(Math.Min(i, _rows.Count), wanted[i]);
            else if (at != i) _rows.Move(at, i);
        }
    }

    private string StatusFor(CharacterChoice c, bool listMe, bool picked)
    {
        if (c.Ticked && listMe && c.SentUnconfirmed && !_engine.Settings.PendingForget && c.PreviousFaction is null && _engine.IsListNotOpen(c.Realm, c.Faction))
            return "This list opens soon. Nothing to do.";
        bool waiting = _engine.Settings.PendingForget || c.PendingOff || c.PendingOwnerOff || c.PreviousFaction is not null
            || (!c.Ticked && (c.WasListed || c.SentUnconfirmed)) || (c.Ticked && listMe && !c.WasListed);
        if (waiting)
        {
            string? last = _engine.ReadLastSent();
            if (last is not null && last.Contains("\t429\t", StringComparison.Ordinal))
                return "Send refused for today";
            return "Waiting to send";
        }
        if (!listMe) return "\"List me\" is off in Wuber";
        if (!picked || !ListRules.IsValidRealmType(c.Realm) || !ListRules.IsValidFaction(c.Faction)) return "Pick realm type and side";
        if (c.WasListed) return "On the list";
        if (c.TakenOffOnSite && !c.Ticked) return "Taken off on wuber.io. Tick to list again.";
        return "Not on the list";
    }

    private void UpdateListSummary()
    {
        int totalNames = 0;
        if (_engine.HeldLists.Count == 0 && _engine.LastFetchedAt is null)
        {
            ListSummary.Text = "List not fetched yet.";
            NameCountText.Text = "0";
            return;
        }
        var lines = _engine.HeldLists.Keys
            .Concat(_engine.Settings.Characters.Where(c => ListRules.IsValidRealmType(c.Realm) && ListRules.IsValidFaction(c.Faction)).Select(c => (c.Realm, c.Faction)))
            .Distinct()
            .OrderBy(p => p.Item1, StringComparer.Ordinal)
            .ThenBy(p => p.Item2, StringComparer.Ordinal)
            .Select(pair =>
            {
                if (_engine.HeldLists.TryGetValue(pair, out RealmList? list))
                {
                    totalNames += list.Names.Count;
                    int d = list.Names.Count(n => n.Role == "d"), r = list.Names.Count(n => n.Role == "r"), c = list.Names.Count(n => n.Role == "c");
                    return $"{list.Realm} {(list.Faction == "A" ? "Alliance" : "Horde")}: {d} {(d == 1 ? "driver" : "drivers")}, {r} {(r == 1 ? "rider" : "riders")}, {c} {(c == 1 ? "clicker" : "clickers")}";
                }
                return $"{pair.Item1} {(pair.Item2 == "A" ? "Alliance" : "Horde")}: 0 drivers, 0 riders, 0 clickers";
            })
            .ToList();
        if (_engine.LastFetchedAt is DateTimeOffset ft) lines.Add($"Fetched {ft.LocalDateTime:HH:mm}. The game loads it at your next login or /reload.");
        ListSummary.Text = string.Join(Environment.NewLine, lines);
        NameCountText.Text = totalNames.ToString();
    }

    private static string FormatLastSent(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return "Nothing sent yet.";
        string[] parts = line.Split('\t', 3);
        if (parts.Length < 3 || !DateTimeOffset.TryParse(parts[0], out DateTimeOffset dt)) return "Nothing sent yet.";
        if (parts[1] == "429")
        {
            DateTime reset = DateTime.UtcNow.Date.AddDays(1).ToLocalTime();
            return $"Last send at {dt.LocalDateTime:HH:mm} was refused: the list service has used today's write budget. New names can go on after {reset:HH:mm}.";
        }
        if (parts[1] != "200")
            return $"Last send at {dt.LocalDateTime:HH:mm} failed ({parts[1]}).";
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(parts[2]);
            if (doc.RootElement.TryGetProperty("text", out _)) return $"Last sent at {dt.LocalDateTime:HH:mm}: your feedback";
            int chars = doc.RootElement.TryGetProperty("chars", out var ce) && ce.ValueKind == System.Text.Json.JsonValueKind.Array ? ce.GetArrayLength() : 0;
            int seen = doc.RootElement.TryGetProperty("seen", out var se) && se.ValueKind == System.Text.Json.JsonValueKind.Array ? se.GetArrayLength() : 0;
            string seenLabel = seen == 1 ? "driver you heard who is on the list" : "drivers you heard who are on the list";
            return $"Last sent at {dt.LocalDateTime:HH:mm}: {chars} of your names, {seen} {seenLabel}";
        }
        catch (System.Text.Json.JsonException)
        {
            return $"Last sent at {dt.LocalDateTime:HH:mm}";
        }
    }

    private async Task<bool> ConfirmClicker(string name)
    {
        var dlg = new Window
        {
            Title = "Clicker",
            Width = 420,
            Height = 180,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = $"List {name} as a clicker? Only pick Clicker if you want to help other players' Warlocks summon.", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        Spacing = 8,
                        Children =
                        {
                            new Button { Content = "Yes", Name = "yes" },
                            new Button { Content = "No", Name = "no" }
                        }
                    }
                }
            }
        };
        bool yes = false;
        if (dlg.Content is StackPanel panel && panel.Children[1] is StackPanel buttons)
        {
            ((Button)buttons.Children[0]).Click += (_, _) => { yes = true; dlg.Close(); };
            ((Button)buttons.Children[1]).Click += (_, _) => dlg.Close();
        }
        await dlg.ShowDialog(this);
        return yes;
    }

    private async void OnBrowse(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Show me your World of Warcraft folder",
            AllowMultiple = false
        });
        if (folders.Count == 0) return;
        string? path = folders[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path)) return;
        _engine.UpdateGameFolder(path);
        RefreshView();
    }

    private async void OnJoin(object? sender, RoutedEventArgs e)
    {
        List<string> missing = _rows
            .Where(r => r.Record?.ListMe == true && r.Ticked && (!ListRules.IsValidRealmType(r.Realm) || r.Side is not ("Horde" or "Alliance")))
            .Select(r => r.DisplayName)
            .ToList();
        if (missing.Count > 0)
        {
            PickNote.Text = $"Pick the realm type and Horde or Alliance for {string.Join(", ", missing)}, then press Join again.";
            PickNote.IsVisible = true;
            return;
        }

        _engine.Settings.Characters.Clear();
        foreach (CharacterRow row in _rows)
        {
            if (row.Record is null) continue;
            if (row.Record.RealmType != AccountSnapshot.UnknownRealmType && !ListRules.IsValidRealmType(row.Record.RealmType)) continue;
            _engine.Settings.Characters.Add(new CharacterChoice
            {
                Name = row.Record.Name,
                Realm = ListRules.IsValidRealmType(row.Realm) ? row.Realm : string.Empty,
                RealmPicked = ListRules.IsValidRealmType(row.Realm),
                Faction = row.Side switch { "Horde" => "H", "Alliance" => "A", _ => string.Empty },
                Role = row.Role switch { "Driver" => "d", "Clicker" => "c", _ => "r" },
                Ticked = row.Record.ListMe && row.Ticked
            });
        }
        _engine.SaveSettings();
        await _engine.SyncAsync();
        _engine.AttachWatcher();
        RefreshView();
    }

    private async void OnPause(object? sender, RoutedEventArgs e)
    {
        _engine.SetPaused(!_engine.Settings.Paused);
        if (Avalonia.Application.Current is App app) app.UpdatePauseLabel();
        RefreshView();
        if (!_engine.Settings.Paused && _engine.Settings.HasPendingRemovals)
        {
            await _engine.SyncAsync();
            RefreshView();
        }
    }

    private async void OnForget(object? sender, RoutedEventArgs e)
    {
        var dlg = new Window
        {
            Title = "Wuber Helper",
            Width = 380,
            Height = 150,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(16),
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Take all your names off the Wuber list?" },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        Spacing = 8,
                        Children = { new Button { Content = "Yes" }, new Button { Content = "No" } }
                    }
                }
            }
        };
        bool yes = false;
        if (dlg.Content is StackPanel panel && panel.Children[1] is StackPanel buttons)
        {
            ((Button)buttons.Children[0]).Click += (_, _) => { yes = true; dlg.Close(); };
            ((Button)buttons.Children[1]).Click += (_, _) => dlg.Close();
        }
        await dlg.ShowDialog(this);
        if (!yes) return;
        await _engine.ForgetAsync();
        RefreshView();
    }

    private void OnWebsite(object? sender, RoutedEventArgs e) => OpenUrl("https://wuber.io/helper/");

    private void OnGetUpdate(object? sender, RoutedEventArgs e)
    {
        if (_update is not null) OpenUrl(_update.Url);
    }

    private void OnDismissUpdate(object? sender, RoutedEventArgs e)
    {
        _dismissUpdate?.Invoke();
        ShowUpdate(null, null);
    }

    private async void OnKeepListed(object? sender, RoutedEventArgs e)
    {
        if (_removalAsked is null) return;
        _removalAsked.KeepListed();
        _engine.Settings.PendingForget = false;
        _engine.SaveSettings();
        if (!_engine.Settings.Paused) await _engine.SyncAsync();
        RefreshView();
    }

    private async void OnRemoveListed(object? sender, RoutedEventArgs e)
    {
        if (_removalAsked is null) return;
        _removalAsked.RemoveFromList();
        _engine.SaveSettings();
        if (!_engine.Settings.Paused) await _engine.SyncAsync();
        RefreshView();
    }

    private void OnSeeSent(object? sender, RoutedEventArgs e)
    {
        IReadOnlyList<string> lines = _engine.ReadSendLog();
        var box = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            Text = lines.Count == 0 ? "Nothing sent yet." : string.Join(Environment.NewLine, lines.Select(SendLog.MaskInstallId))
        };
        new Window
        {
            Title = "See exactly what was sent",
            Width = 640,
            Height = 360,
            Content = box
        }.Show(this);
    }

    private void OnAutostart(object? sender, RoutedEventArgs e)
    {
        bool on = AutostartBox.IsChecked == true;
        Autostart.SetEnabled(on);
        _engine.Settings.StartWithWindows = on;
        _engine.SaveSettings();
    }

    private void OnMinimized(object? sender, RoutedEventArgs e)
    {
        _engine.Settings.StartMinimized = MinimizedBox.IsChecked == true;
        _engine.SaveSettings();
    }

    private static void OpenUrl(string url)
    {
        if (!HelperSettings.IsAllowedWuberUrl(url) && !LinuxReleaseNotice.IsAllowedReleaseUrl(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo("xdg-open", url) { UseShellExecute = false });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception) { }
    }
}
