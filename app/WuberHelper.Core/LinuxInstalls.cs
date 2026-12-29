using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace WuberHelper.Core;

/// <summary>
/// World of Warcraft folders inside Wine, Proton, Steam, Lutris, Bottles and Heroic prefixes.
/// Linux players do not have the Windows registry or Program Files path the Windows Helper uses.
/// </summary>
public static partial class LinuxInstalls
{
    private static readonly string[] WowRelative =
    [
        Path.Combine("drive_c", "Program Files (x86)", "World of Warcraft"),
        Path.Combine("drive_c", "Program Files", "World of Warcraft"),
        "World of Warcraft",
    ];

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex LibraryPathRegex();

    /// <summary>Existing WoW install roots on this Linux PC, first match wins later in <see cref="GameFolders.Find"/>.</summary>
    public static IReadOnlyList<string> InstallRoots(
        string? home = null,
        Func<string, string?>? env = null,
        IEnumerable<string>? extraSteamLibraries = null)
    {
        env ??= Environment.GetEnvironmentVariable;
        home ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var roots = new List<string>();

        void AddWow(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !LooksLikeWowRoot(path)) return;
            string full;
            try { full = RealPath(path); }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
            {
                return;
            }
            if (!Directory.Exists(full) || !seen.Add(full)) return;
            roots.Add(full);
        }

        void AddPrefix(string? prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix)) return;
            AddWow(prefix);
            foreach (string relative in WowRelative)
                AddWow(Path.Combine(prefix, relative));
            ScanWineDrive(prefix, AddWow);
        }

        void AddContainer(string? dir)
        {
            AddPrefix(dir);
            string[] children;
            try
            {
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return;
                children = Directory.GetDirectories(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
            foreach (string child in children) AddPrefix(child);
        }

        AddPrefix(env("WUBER_WOW_ROOT"));
        AddPrefix(env("WINEPREFIX"));
        string? compat = env("STEAM_COMPAT_DATA_PATH");
        if (!string.IsNullOrWhiteSpace(compat))
        {
            AddPrefix(compat);
            AddPrefix(Path.Combine(compat, "pfx"));
        }

        if (!string.IsNullOrWhiteSpace(home))
        {
            AddPrefix(Path.Combine(home, ".wine"));
            var steamSeen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string steam in SteamRoots(home, env))
            {
                string steamReal;
                try { steamReal = RealPath(steam); }
                catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
                {
                    continue;
                }
                if (!Directory.Exists(steamReal) || !steamSeen.Add(steamReal)) continue;
                foreach (string library in SteamLibraries(steamReal, extraSteamLibraries))
                    AddCompatData(library, AddPrefix);
            }

            AddBottles(Path.Combine(home, ".local", "share", "bottles", "bottles"), AddPrefix);
            AddBottles(Path.Combine(home, ".var", "app", "com.usebottles.bottles", "data", "bottles", "bottles"), AddPrefix);
            AddContainer(Path.Combine(home, "Games"));
            AddLutris(home, AddPrefix);
            AddHeroic(home, AddPrefix);
            string flatpakSteam = Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam");
            if (Directory.Exists(flatpakSteam))
            {
                foreach (string library in SteamLibraries(RealPath(flatpakSteam), extraSteamLibraries))
                    AddCompatData(library, AddPrefix);
            }
        }

        return roots;
    }

    private static IEnumerable<string> SteamRoots(string home, Func<string, string?> env)
    {
        yield return Path.Combine(home, ".local", "share", "Steam");
        yield return Path.Combine(home, ".steam", "steam");
        yield return Path.Combine(home, ".steam", "root");
        string? steamDir = env("STEAM_DIR") ?? env("STEAM_COMPAT_CLIENT_INSTALL_PATH");
        if (!string.IsNullOrWhiteSpace(steamDir)) yield return steamDir;
    }

    private static IEnumerable<string> SteamLibraries(string steamRoot, IEnumerable<string>? extra)
    {
        var libraries = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string full = RealPath(path);
                if (Directory.Exists(full) && seen.Add(full)) libraries.Add(full);
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException) { }
        }

        Add(steamRoot);
        if (extra is not null)
        {
            foreach (string library in extra) Add(library);
        }
        string vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(vdf))
            {
                foreach (Match m in LibraryPathRegex().Matches(File.ReadAllText(vdf)))
                    Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return libraries;
    }

    private static void AddCompatData(string library, Action<string?> addPrefix)
    {
        string compat = Path.Combine(library, "steamapps", "compatdata");
        string[] apps;
        try
        {
            if (!Directory.Exists(compat)) return;
            apps = Directory.GetDirectories(compat);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }

        foreach (string app in apps)
        {
            addPrefix(Path.Combine(app, "pfx"));
            addPrefix(app);
        }
    }

    private static void AddBottles(string bottlesRoot, Action<string?> addPrefix)
    {
        string[] bottles;
        try
        {
            if (!Directory.Exists(bottlesRoot)) return;
            bottles = Directory.GetDirectories(bottlesRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        foreach (string bottle in bottles) addPrefix(bottle);
    }

    private static void AddLutris(string home, Action<string?> addPrefix)
    {
        foreach (string dir in new[]
        {
            Path.Combine(home, ".local", "share", "lutris", "games"),
            Path.Combine(home, ".config", "lutris", "games"),
        })
        {
            string[] files;
            try
            {
                if (!Directory.Exists(dir)) continue;
                files = Directory.GetFiles(dir, "*.yml");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

            foreach (string file in files)
            {
                foreach (string hint in ReadLutrisHints(file))
                    addPrefix(hint);
            }
        }
    }

    /// <summary>Prefix and exe paths from a Lutris game file. Relative paths are resolved against the prefix when there is one.</summary>
    internal static IReadOnlyList<string> ReadLutrisHints(string yamlPath)
    {
        var hints = new List<string>();
        string? prefix = null;
        var exes = new List<string>();
        try
        {
            foreach (string raw in File.ReadLines(yamlPath))
            {
                string line = raw.Trim();
                if (line.StartsWith("prefix:", StringComparison.OrdinalIgnoreCase))
                    prefix = Unquote(line["prefix:".Length..].Trim()) ?? prefix;
                else if (line.StartsWith("exe:", StringComparison.OrdinalIgnoreCase) || line.StartsWith("- exe:", StringComparison.OrdinalIgnoreCase))
                {
                    int colon = line.IndexOf(':');
                    string? exe = colon >= 0 ? Unquote(line[(colon + 1)..].Trim()) : null;
                    if (!string.IsNullOrWhiteSpace(exe)) exes.Add(exe);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return hints; }

        if (!string.IsNullOrWhiteSpace(prefix) && prefix != "$GAMEDIR") hints.Add(prefix);
        foreach (string exe in exes)
        {
            string path = exe;
            if (!Path.IsPathRooted(path) && !string.IsNullOrWhiteSpace(prefix) && prefix != "$GAMEDIR")
                path = Path.Combine(prefix, path);
            if (!Path.IsPathRooted(path)) continue;
            hints.Add(path);
            string? dir = Path.GetDirectoryName(path);
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                hints.Add(dir);
                dir = Path.GetDirectoryName(dir);
            }
        }
        return hints;
    }

    private static string? Unquote(string value)
    {
        if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            return value[1..^1];
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>Any World of Warcraft folder under a Wine drive_c, including different capital letters.</summary>
    private static void ScanWineDrive(string prefix, Action<string?> addWow)
    {
        string driveC = Path.Combine(prefix, "drive_c");
        if (!Directory.Exists(driveC)) return;
        ScanWowChildren(driveC, addWow);
        string[] programDirs;
        try { programDirs = Directory.GetDirectories(driveC); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        foreach (string dir in programDirs)
        {
            string name = Path.GetFileName(dir);
            if (name.StartsWith("Program Files", StringComparison.OrdinalIgnoreCase))
                ScanWowChildren(dir, addWow);
        }
    }

    private static void ScanWowChildren(string dir, Action<string?> addWow)
    {
        string[] children;
        try { children = Directory.GetDirectories(dir); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        foreach (string child in children)
        {
            string name = Path.GetFileName(child);
            if (name.Equals("World of Warcraft", StringComparison.OrdinalIgnoreCase) || LooksLikeWowRoot(child))
                addWow(child);
        }
    }

    private static void AddHeroic(string home, Action<string?> addPrefix)
    {
        foreach (string prefixes in new[]
        {
            Path.Combine(home, "Games", "Heroic", "Prefixes"),
            Path.Combine(home, ".config", "heroic", "Prefixes"),
        })
        {
            string[] dirs;
            try
            {
                if (!Directory.Exists(prefixes)) continue;
                dirs = Directory.GetDirectories(prefixes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
            foreach (string dir in dirs) addPrefix(dir);
        }
    }

    internal static bool LooksLikeWowRoot(string path)
    {
        try
        {
            if (!Directory.Exists(path)) return false;
            if (File.Exists(Path.Combine(path, ".build.info"))) return true;
            if (File.Exists(Path.Combine(path, "Wow.exe"))) return true;
            if (Directory.Exists(Path.Combine(path, "_forever_"))) return true;
            if (Directory.Exists(Path.Combine(path, "Interface", "AddOns"))) return true;
            foreach (string dir in Directory.GetDirectories(path))
            {
                string name = Path.GetFileName(dir);
                if (name.Length >= 3 && name.StartsWith('_') && name.EndsWith('_')) return true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return false;
    }

    internal static string RealPath(string path)
    {
        string full = Path.GetFullPath(path);
        if (OperatingSystem.IsLinux())
        {
            try
            {
                byte[] name = Encoding.UTF8.GetBytes(full + "\0");
                IntPtr resolved = realpath(name, IntPtr.Zero);
                if (resolved != IntPtr.Zero)
                {
                    try { return Marshal.PtrToStringUTF8(resolved) ?? full; }
                    finally { free(resolved); }
                }
            }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        }
        try
        {
            FileSystemInfo info = Directory.Exists(full) ? new DirectoryInfo(full) : new FileInfo(full);
            FileSystemInfo? target = info.ResolveLinkTarget(returnFinalTarget: true);
            return target?.FullName ?? full;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return full;
        }
    }

    /// <summary>
    /// Device and inode of a file, so a symlink or hard link to one Wuber.lua is read once.
    /// Null when the identity cannot be read.
    /// </summary>
    public static string? ReadFileIdentity(string path)
    {
        if (!OperatingSystem.IsLinux()) return null;
        if (RuntimeInformation.ProcessArchitecture is not (Architecture.X64 or Architecture.Arm64)) return null;
        try
        {
            byte[] buf = new byte[256];
            byte[] name = Encoding.UTF8.GetBytes(path + "\0");
            if (stat(name, buf) != 0) return null;
            ulong dev = BitConverter.ToUInt64(buf, 0);
            ulong ino = BitConverter.ToUInt64(buf, 8);
            if (dev == 0 && ino == 0) return null;
            return $"{dev:x}-{ino:x}";
        }
        catch (Exception)
        {
            return null;
        }
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int stat(byte[] pathname, byte[] buf);

    [DllImport("libc", SetLastError = true)]
    private static extern IntPtr realpath(byte[] pathname, IntPtr resolved);

    [DllImport("libc")]
    private static extern void free(IntPtr ptr);
}
