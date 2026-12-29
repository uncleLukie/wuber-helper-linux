using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace WuberHelper.Core;

/// <summary>
/// World of Warcraft folders inside Wine, Proton, Steam, Lutris, Bottles, Heroic and other prefixes.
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

    // Folders that hold one prefix per game or bottle, below the home folder.
    private static readonly string[] PrefixHolders =
    [
        "Games",
        "Faugus",
        ".local/share/wineprefixes",
        ".PlayOnLinux/wineprefix",
        ".cxoffice",
        ".local/share/bottles/bottles",
        ".var/app/com.usebottles.bottles/data/bottles/bottles",
    ];

    private static readonly string[] LutrisGameConfigs =
    [
        ".config/lutris/games",
        ".local/share/lutris/games",
        ".var/app/net.lutris.Lutris/config/lutris/games",
        ".var/app/net.lutris.Lutris/data/lutris/games",
    ];

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"", RegexOptions.CultureInvariant)]
    private static partial Regex LibraryPathRegex();

    /// <summary>Existing WoW install roots on this Linux PC, first match wins later in <see cref="GameFolders.Find"/>.</summary>
    public static IReadOnlyList<string> InstallRoots(
        string? home = null,
        Func<string, string?>? env = null,
        IEnumerable<string>? extraSteamLibraries = null,
        IEnumerable<(string? Prefix, string ExePath)>? runningGames = null)
    {
        env ??= Environment.GetEnvironmentVariable;
        bool live = home is null;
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

        void AddExeFolder(string? prefix, string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath)) return;
            if (!string.IsNullOrWhiteSpace(prefix) && ToUnixPath(prefix, exePath) is string mapped)
            {
                AddWow(mapped);
                AddWow(Path.GetDirectoryName(mapped));
                return;
            }
            if (exePath.StartsWith('/') && (File.Exists(exePath) || Directory.Exists(exePath)))
            {
                AddWow(exePath);
                AddWow(Path.GetDirectoryName(exePath));
            }
        }

        void AddPrefix(string? prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix)) return;
            AddWow(prefix);
            foreach (string relative in WowRelative)
                AddWow(Path.Combine(prefix, relative));
            if (RegistryInstallPath(prefix) is string registered && ToUnixPath(prefix, registered) is string folder)
            {
                AddWow(folder);
                AddWow(Path.GetDirectoryName(folder));
            }
            ScanWineDrive(prefix, AddWow);
            ScanDosDevices(prefix, AddWow);
        }

        void AddContainer(string? dir)
        {
            AddPrefix(dir);
            foreach (string child in ChildDirectories(dir))
            {
                AddPrefix(child);
                foreach (string nested in ChildDirectories(child))
                    AddPrefix(nested);
            }
        }

        runningGames ??= live && OperatingSystem.IsLinux() ? GameProcess.RunningUnderWine() : [];
        foreach ((string? prefix, string exe) in runningGames)
        {
            string resolved = string.IsNullOrWhiteSpace(prefix) ? Path.Combine(home, ".wine") : prefix;
            AddExeFolder(resolved, exe);
            AddPrefix(resolved);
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

            foreach (string holder in PrefixHolders)
                AddContainer(Path.Combine(home, holder));
            AddLutris(home, AddPrefix);
            AddHeroic(home, AddPrefix);
        }

        return roots;
    }

    private static IEnumerable<string> SteamRoots(string home, Func<string, string?> env)
    {
        yield return Path.Combine(home, ".local", "share", "Steam");
        yield return Path.Combine(home, ".steam", "steam");
        yield return Path.Combine(home, ".steam", "root");
        yield return Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam");
        yield return Path.Combine(home, "snap", "steam", "common", ".local", "share", "Steam");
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
        foreach (string app in ChildDirectories(compat))
        {
            addPrefix(Path.Combine(app, "pfx"));
            addPrefix(app);
        }
    }

    private static void AddLutris(string home, Action<string?> addPrefix)
    {
        foreach (string relative in LutrisGameConfigs)
        {
            string dir = Path.Combine(home, relative);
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
                    addPrefix(ExpandHome(hint, home));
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
            if (!Path.IsPathRooted(path) && !path.StartsWith("~/") && !string.IsNullOrWhiteSpace(prefix) && prefix != "$GAMEDIR")
                path = Path.Combine(prefix, path);
            if (!Path.IsPathRooted(path) && !path.StartsWith("~/")) continue;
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

    private static string ExpandHome(string path, string home) =>
        path.StartsWith("~/") ? Path.Combine(home, path[2..]) : path;

    private static string? Unquote(string value)
    {
        if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
            return value[1..^1];
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>Any World of Warcraft folder under a Wine drive_c, including different capital letters.</summary>
    private static void ScanWineDrive(string prefix, Action<string?> addWow)
    {
        ScanDriveFolder(Path.Combine(prefix, "drive_c"), addWow);
    }

    /// <summary>Drive letters other than C:, which Wine maps through dosdevices. Z: is skipped because it is usually /.</summary>
    private static void ScanDosDevices(string prefix, Action<string?> addWow)
    {
        foreach (string drive in ChildDirectories(Path.Combine(prefix, "dosdevices")))
        {
            string name = Path.GetFileName(drive);
            if (name.Length != 2 || name[1] != ':' || name[0] is 'c' or 'C' or 'z' or 'Z') continue;
            ScanDriveFolder(drive, addWow);
        }
    }

    private static void ScanDriveFolder(string drive, Action<string?> addWow)
    {
        if (!Directory.Exists(drive)) return;
        ScanWowChildren(drive, addWow);
        foreach (string dir in ChildDirectories(drive))
        {
            string name = Path.GetFileName(dir);
            if (name.StartsWith("Program Files", StringComparison.OrdinalIgnoreCase))
                ScanWowChildren(dir, addWow);
        }
    }

    private static void ScanWowChildren(string dir, Action<string?> addWow)
    {
        foreach (string child in ChildDirectories(dir))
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
            Path.Combine(home, ".var", "app", "com.heroicgameslauncher.hgl", "config", "heroic", "Prefixes"),
        })
        {
            foreach (string dir in ChildDirectories(prefixes))
            {
                addPrefix(dir);
                foreach (string bottle in ChildDirectories(dir))
                    addPrefix(bottle);
            }
        }
    }

    /// <summary>
    /// The InstallPath Battle.net wrote into the prefix registry. Null when there is none.
    /// </summary>
    internal static string? RegistryInstallPath(string prefix)
    {
        foreach (string file in new[] { "system.reg", "user.reg" })
        {
            bool inKey = false;
            foreach (string line in Lines(Path.Combine(prefix, file)))
            {
                if (line.StartsWith('['))
                {
                    inKey = line.Contains(@"\\Blizzard Entertainment\\World of Warcraft]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                if (inKey && line.StartsWith("\"InstallPath\"=\"", StringComparison.OrdinalIgnoreCase))
                    return line["\"InstallPath\"=\"".Length..].TrimEnd().TrimEnd('"').Replace(@"\\", @"\");
            }
        }
        return null;
    }

    /// <summary>A Windows path such as C:\Games\Wow.exe, as the prefix maps its drive letters. Null when it has no drive letter.</summary>
    internal static string? ToUnixPath(string prefix, string windowsPath)
    {
        if (windowsPath.Length < 3 || windowsPath[1] != ':' || !char.IsAsciiLetter(windowsPath[0]) || windowsPath[2] is not ('\\' or '/'))
            return null;
        string drive = char.ToLowerInvariant(windowsPath[0]) + ":";
        string rest = windowsPath[3..].Replace('\\', '/').TrimEnd('/');
        string driveFolder = JoinUnix(JoinUnix(prefix, "dosdevices"), drive);
        // A prefix that was copied without its dosdevices links still has drive_c.
        if (drive == "c:" && !Directory.Exists(driveFolder)) driveFolder = JoinUnix(prefix, "drive_c");
        return rest.Length == 0 ? driveFolder : JoinUnix(driveFolder, rest);
    }

    // Wine paths stay Unix paths even when the Core tests run on Windows, where Path.Combine treats "e:" as a drive.
    private static string JoinUnix(string left, string right) =>
        left.TrimEnd('/', '\\') + "/" + right.TrimStart('/', '\\').Replace('\\', '/');

    private static string[] ChildDirectories(string? folder)
    {
        try { return !string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder) ? Directory.GetDirectories(folder) : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    private static IEnumerable<string> Lines(string file)
    {
        try { return File.Exists(file) ? File.ReadAllLines(file) : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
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
