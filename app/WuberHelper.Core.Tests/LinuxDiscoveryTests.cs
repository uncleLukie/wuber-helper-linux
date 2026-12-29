using System.Runtime.InteropServices;
using WuberHelper.Core;
using Xunit;

namespace WuberHelper.Core.Tests;

public sealed class LinuxDiscoveryTests : IDisposable
{
    private readonly string _tempDir;

    public LinuxDiscoveryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "wh-linux-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true); }
        catch (IOException) { }
    }

    private static void CreateToc(string clientFolder, string version = "2.9.0")
    {
        string addonDir = Path.Combine(clientFolder, "Interface", "AddOns", "Wuber");
        Directory.CreateDirectory(addonDir);
        File.WriteAllText(Path.Combine(addonDir, "Wuber.toc"), $"## Interface: 16001\n## Title: Wuber\n## Version: {version}\n");
    }

    private string MakeForeverClient(string wowRoot)
    {
        string forever = Path.Combine(wowRoot, "_forever_");
        CreateToc(forever);
        string sv = Path.Combine(forever, "WTF", "Account", "ACCOUNT1", "SavedVariables");
        Directory.CreateDirectory(sv);
        File.WriteAllText(Path.Combine(sv, "Wuber.lua"), "WuberDB = {}\n");
        return forever;
    }

    [Fact]
    public void ChosenWuberAddonFolder_WalksUpToTheForeverClient()
    {
        string wow = Path.Combine(_tempDir, "drive_c", "Program Files (x86)", "World of Warcraft");
        string forever = MakeForeverClient(wow);
        string addon = Path.Combine(forever, "Interface", "AddOns", "Wuber");

        GameInstallInfo info = GameFolders.Find(
            chosenFolder: addon,
            readRegistryInstallPath: () => null,
            defaultRoot: Path.Combine(_tempDir, "missing"));

        Assert.True(info.Found, info.Error);
        Assert.Equal(Path.GetFullPath(forever), info.ClientFolder);
        Assert.Single(info.SavedFiles);
    }

    [Fact]
    public void SteamProtonPrefix_InAFakeHome_IsDiscovered()
    {
        string home = Path.Combine(_tempDir, "home");
        string wow = Path.Combine(home, ".local", "share", "Steam", "steamapps", "compatdata", "4206469918", "pfx", "drive_c", "Program Files (x86)", "World of Warcraft");
        string forever = MakeForeverClient(wow);

        IReadOnlyList<string> roots = LinuxInstalls.InstallRoots(home, _ => null);
        Assert.Contains(roots, r => string.Equals(r, Path.GetFullPath(wow), StringComparison.Ordinal));

        GameInstallInfo info = GameFolders.Find(
            chosenFolder: null,
            readRegistryInstallPath: () => null,
            defaultRoot: Path.Combine(_tempDir, "missing"),
            extraInstallRoots: () => roots);

        Assert.True(info.Found, info.Error);
        Assert.Equal(Path.GetFullPath(forever), info.ClientFolder);
    }

    [Fact]
    public void ExtraSteamLibrary_LutrisPrefix_AndBottlesAreDiscovered()
    {
        string home = Path.Combine(_tempDir, "home");
        Directory.CreateDirectory(home);

        string extraLib = Path.Combine(_tempDir, "OtherSteamLibrary");
        string steamWow = Path.Combine(extraLib, "steamapps", "compatdata", "999", "pfx", "drive_c", "Program Files (x86)", "World of Warcraft");
        MakeForeverClient(steamWow);
        string steamRoot = Path.Combine(home, ".local", "share", "Steam");
        Directory.CreateDirectory(Path.Combine(steamRoot, "steamapps"));
        File.WriteAllText(Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf"),
            "\"libraryfolders\"\n{\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + extraLib.Replace("\\", "\\\\") + "\"\n\t}\n}\n");

        string lutrisPrefix = Path.Combine(_tempDir, "lutris-wow");
        string lutrisWow = Path.Combine(lutrisPrefix, "drive_c", "Program Files", "world of warcraft");
        MakeForeverClient(lutrisWow);
        string lutrisGames = Path.Combine(home, ".local", "share", "lutris", "games");
        Directory.CreateDirectory(lutrisGames);
        File.WriteAllText(Path.Combine(lutrisGames, "wow.yml"),
            "game:\n  exe: drive_c/Program Files/world of warcraft/_forever_/Wow.exe\n  prefix: " + lutrisPrefix + "\n");

        string bottle = Path.Combine(home, ".local", "share", "bottles", "bottles", "WowBottle");
        string bottleWow = Path.Combine(bottle, "drive_c", "Program Files (x86)", "World of Warcraft");
        MakeForeverClient(bottleWow);

        IReadOnlyList<string> roots = LinuxInstalls.InstallRoots(home, _ => null);
        Assert.Contains(roots, r => r.Equals(Path.GetFullPath(steamWow), StringComparison.OrdinalIgnoreCase)
            || r.Equals(LinuxInstalls.RealPath(steamWow), StringComparison.Ordinal));
        Assert.Contains(roots, r => r.Contains("world of warcraft", StringComparison.OrdinalIgnoreCase)
            || r.Contains("World of Warcraft", StringComparison.Ordinal));
        Assert.Contains(roots, r => r.Equals(LinuxInstalls.RealPath(bottleWow), StringComparison.Ordinal)
            || r.Equals(Path.GetFullPath(bottleWow), StringComparison.Ordinal));
    }

    [Fact]
    public void WinePrefixFromEnvironment_IsDiscovered()
    {
        string prefix = Path.Combine(_tempDir, "wineprefix");
        string wow = Path.Combine(prefix, "drive_c", "Program Files (x86)", "World of Warcraft");
        MakeForeverClient(wow);

        IReadOnlyList<string> roots = LinuxInstalls.InstallRoots(
            home: Path.Combine(_tempDir, "empty-home"),
            env: key => key == "WINEPREFIX" ? prefix : null);

        Assert.Contains(roots, r => string.Equals(r, Path.GetFullPath(wow), StringComparison.Ordinal));
    }

    [Fact]
    public void SteamSnap_FlatpakLutris_HeroicBottle_AndFaugusAreDiscovered()
    {
        string home = Path.Combine(_tempDir, "home");
        Directory.CreateDirectory(home);

        string snapWow = Path.Combine(home, "snap", "steam", "common", ".local", "share", "Steam", "steamapps", "compatdata", "1", "pfx", "drive_c", "Program Files (x86)", "World of Warcraft");
        MakeForeverClient(snapWow);

        string lutrisPrefix = Path.Combine(_tempDir, "flatpak-lutris");
        string lutrisWow = Path.Combine(lutrisPrefix, "drive_c", "Program Files (x86)", "World of Warcraft");
        MakeForeverClient(lutrisWow);
        string lutrisGames = Path.Combine(home, ".var", "app", "net.lutris.Lutris", "config", "lutris", "games");
        Directory.CreateDirectory(lutrisGames);
        File.WriteAllText(Path.Combine(lutrisGames, "wow.yml"), "game:\n  prefix: " + lutrisPrefix + "\n");

        string heroicWow = Path.Combine(home, "Games", "Heroic", "Prefixes", "default", "Battle.net", "drive_c", "Program Files (x86)", "World of Warcraft");
        MakeForeverClient(heroicWow);

        string faugusWow = Path.Combine(home, "Faugus", "wow", "drive_c", "Program Files (x86)", "World of Warcraft");
        MakeForeverClient(faugusWow);

        IReadOnlyList<string> roots = LinuxInstalls.InstallRoots(home, _ => null);
        Assert.Contains(roots, r => r.Equals(LinuxInstalls.RealPath(snapWow), StringComparison.Ordinal) || r.Equals(Path.GetFullPath(snapWow), StringComparison.Ordinal));
        Assert.Contains(roots, r => r.Equals(LinuxInstalls.RealPath(lutrisWow), StringComparison.Ordinal) || r.Equals(Path.GetFullPath(lutrisWow), StringComparison.Ordinal));
        Assert.Contains(roots, r => r.Equals(LinuxInstalls.RealPath(heroicWow), StringComparison.Ordinal) || r.Equals(Path.GetFullPath(heroicWow), StringComparison.Ordinal));
        Assert.Contains(roots, r => r.Equals(LinuxInstalls.RealPath(faugusWow), StringComparison.Ordinal) || r.Equals(Path.GetFullPath(faugusWow), StringComparison.Ordinal));
    }

    [Fact]
    public void LutrisPrefix_WithAHomeShortcut_IsDiscovered()
    {
        string home = Path.Combine(_tempDir, "home");
        string prefix = Path.Combine(home, "lutris-home", "battlenet");
        string wow = Path.Combine(prefix, "drive_c", "Program Files (x86)", "World of Warcraft");
        MakeForeverClient(wow);
        string games = Path.Combine(home, ".config", "lutris", "games");
        Directory.CreateDirectory(games);
        File.WriteAllText(Path.Combine(games, "battlenet.yml"), "game:\n  prefix: ~/lutris-home/battlenet\n");

        IReadOnlyList<string> roots = LinuxInstalls.InstallRoots(home, _ => null);
        Assert.Contains(roots, r => r.Equals(LinuxInstalls.RealPath(wow), StringComparison.Ordinal) || r.Equals(Path.GetFullPath(wow), StringComparison.Ordinal));
    }

    [Fact]
    public void RegistryInstallPath_OnDriveD_IsDiscovered()
    {
        if (!OperatingSystem.IsLinux()) return;

        string home = Path.Combine(_tempDir, "home");
        string prefix = Path.Combine(home, ".wine");
        string driveD = Path.Combine(_tempDir, "disk2");
        Directory.CreateDirectory(Path.Combine(prefix, "dosdevices"));
        Directory.CreateDirectory(driveD);
        File.CreateSymbolicLink(Path.Combine(prefix, "dosdevices", "d:"), driveD);
        File.WriteAllText(Path.Combine(prefix, "system.reg"),
            "WINE REGISTRY Version 2\n\n[Software\\\\Wow6432Node\\\\Blizzard Entertainment\\\\World of Warcraft] 1700000000\n#time=1da0\n\"InstallPath\"=\"D:\\\\Games\\\\World of Warcraft\\\\_forever_\\\\\"\n");
        string wow = Path.Combine(driveD, "Games", "World of Warcraft");
        string forever = MakeForeverClient(wow);

        IReadOnlyList<string> roots = LinuxInstalls.InstallRoots(home, _ => null);
        GameInstallInfo info = GameFolders.Find(
            chosenFolder: null,
            readRegistryInstallPath: () => null,
            defaultRoot: Path.Combine(_tempDir, "missing"),
            extraInstallRoots: () => roots);

        Assert.True(info.Found, info.Error);
        Assert.Equal(LinuxInstalls.RealPath(forever), info.ClientFolder);
    }

    [Fact]
    public void RunningGame_IsFoundWhereverItsPrefixIs()
    {
        string prefix = Path.Combine(_tempDir, "somewhere", "odd", "prefix");
        string wow = Path.Combine(prefix, "drive_c", "WoW");
        string forever = MakeForeverClient(wow);
        string proc = Path.Combine(_tempDir, "proc");
        Directory.CreateDirectory(Path.Combine(proc, "4242"));
        File.WriteAllText(Path.Combine(proc, "4242", "comm"), "Wow.exe\n");
        File.WriteAllText(Path.Combine(proc, "4242", "cmdline"), "C:\\WoW\\_forever_\\Wow.exe\0");
        File.WriteAllText(Path.Combine(proc, "4242", "environ"), "HOME=" + _tempDir + "\0WINEPREFIX=" + prefix + "\0SECRET=nope\0");
        Directory.CreateDirectory(Path.Combine(proc, "4243"));
        File.WriteAllText(Path.Combine(proc, "4243", "comm"), "steam\n");
        File.WriteAllText(Path.Combine(proc, "4243", "cmdline"), "/usr/bin/steam\0-silent\0");

        List<(string? Prefix, string ExePath)> running = GameProcess.RunningUnderWine(proc);
        Assert.Equal([(prefix, "C:\\WoW\\_forever_\\Wow.exe")], running);

        IReadOnlyList<string> roots = LinuxInstalls.InstallRoots(
            home: Path.Combine(_tempDir, "empty-home"),
            env: _ => null,
            runningGames: running);
        GameInstallInfo info = GameFolders.Find(
            chosenFolder: null,
            readRegistryInstallPath: () => null,
            defaultRoot: Path.Combine(_tempDir, "missing"),
            extraInstallRoots: () => roots);

        Assert.True(info.Found, info.Error);
        Assert.Equal(Path.GetFullPath(forever), info.ClientFolder);
    }

    [Fact]
    public void ToUnixPath_NeedsADriveLetter()
    {
        Assert.Null(LinuxInstalls.ToUnixPath("/p", "Wow.exe"));
        Assert.Equal(Path.Combine("/p", "dosdevices", "e:", "WoW", "Wow.exe"), LinuxInstalls.ToUnixPath("/p", @"E:\WoW\Wow.exe"));
    }

    [Fact]
    public void LinuxFileIdentity_MatchesAHardLinkAndASymlink_ButNotAnotherFile()
    {
        if (!OperatingSystem.IsLinux()) return;

        string dir = Path.Combine(_tempDir, "ids");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "Wuber.lua");
        string other = Path.Combine(dir, "Other.lua");
        string hard = Path.Combine(dir, "Hard.lua");
        string symlink = Path.Combine(dir, "Sym.lua");
        File.WriteAllText(file, "WuberDB = {}\n");
        File.WriteAllText(other, "WuberDB = {}\n");
        Assert.Equal(0, link(file, hard));
        File.CreateSymbolicLink(symlink, file);

        string? id = GameFolders.ReadFileIdentity(file);
        Assert.NotNull(id);
        Assert.Equal(id, GameFolders.ReadFileIdentity(hard));
        Assert.Equal(id, GameFolders.ReadFileIdentity(symlink));
        Assert.NotEqual(id, GameFolders.ReadFileIdentity(other));
        Assert.Null(GameFolders.ReadFileIdentity(Path.Combine(dir, "missing.lua")));
    }

    [DllImport("libc", SetLastError = true)]
    private static extern int link(string oldpath, string newpath);
}
