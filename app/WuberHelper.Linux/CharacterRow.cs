using System.ComponentModel;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using WuberHelper.Core;

namespace WuberHelper.Linux;

internal sealed class CharacterRow : INotifyPropertyChanged
{
    public const string PickOne = "Pick one";

    private bool _ticked;
    private bool _canTick;
    private string _realm = PickOne;
    private string _side = PickOne;
    private string _role = "Rider";
    private string _status = string.Empty;
    private bool _updating;

    public CharacterRow(string name) => Name = name;

    public string Name { get; }
    public string DisplayName => CharacterName.Display(Name);
    public CharacterChoice? Choice { get; set; }
    public CharacterRecord? Record { get; set; }
    public bool IsNew { get; set; }
    public IReadOnlyList<string> RealmChoices { get; set; } = [PickOne, .. ListRules.RealmTypes];
    public IReadOnlyList<string> SideChoices { get; } = [PickOne, "Horde", "Alliance"];
    public IReadOnlyList<string> RoleChoices { get; } = ["Driver", "Rider", "Clicker"];

    public bool Ticked
    {
        get => _ticked;
        set => Set(ref _ticked, value);
    }

    public bool CanTick
    {
        get => _canTick;
        set => Set(ref _canTick, value);
    }

    public string Realm
    {
        get => _realm;
        set => Set(ref _realm, value);
    }

    public string Side
    {
        get => _side;
        set => Set(ref _side, value);
    }

    public string Role
    {
        get => _role;
        set => Set(ref _role, value);
    }

    public string Status
    {
        get => _status;
        set
        {
            if (_status == value) return;
            _status = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Status)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBackground)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusForeground)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StatusBorder)));
        }
    }

    public IBrush StatusBackground => Brush.Parse(Status == "On the list" ? "#2D2610" : Status is "Not on the list" or "" ? "#13131F" : "#1B1B2A");
    public IBrush StatusForeground => Brush.Parse(Status == "On the list" ? "#F9C53E" : "#A7A4BA");
    public IBrush StatusBorder => Brush.Parse(Status == "On the list" ? "#4D4020" : "#2A2A3A");

    public bool Updating
    {
        get => _updating;
        set => _updating = value;
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

internal static class CharacterName
{
    internal static string Display(string name) =>
        string.Join(' ', name.Split(' ').Select(part => part.Length == 0 ? part : char.ToUpperInvariant(part[0]) + part[1..]));
}
