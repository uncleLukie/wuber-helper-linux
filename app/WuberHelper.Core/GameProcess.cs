using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WuberHelper.Core;

public static class GameProcess
{
    // Exact names only: other programs, such as addon managers, also start with "Wow".
    private static readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        "Wow", "Wow-64", "WowB", "WowT", "WowClassic", "WowClassicB", "WowClassicT"
    };

    public static bool IsGameName(string processName) => Names.Contains(NormalizeName(processName));

    /// <summary>True when a World of Warcraft process exists. Only process names are looked at.</summary>
    public static bool IsRunning() => RunningProcessNames().Any(IsGameName);

    /// <summary>
    /// Each running World of Warcraft under Wine or Proton: the path Wine put in the command line, and the
    /// prefix from that process's WINEPREFIX (null when it uses the default prefix). Other environment
    /// variables are ignored. Used to find a game whose prefix is not in a known launcher folder.
    /// </summary>
    public static List<(string? Prefix, string ExePath)> RunningUnderWine(string proc = "/proc")
    {
        List<(string? Prefix, string ExePath)> games = [];
        if (!Directory.Exists(proc)) return games;
        string[] dirs;
        try { dirs = Directory.GetDirectories(proc); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return games; }

        foreach (string dir in dirs)
        {
            string pid = Path.GetFileName(dir);
            if (pid.Length == 0 || !pid.All(char.IsAsciiDigit)) continue;
            try
            {
                string comm = File.ReadAllText(Path.Combine(dir, "comm")).Trim();
                string exe = FirstCmdlineArg(Path.Combine(dir, "cmdline"));
                if (!IsGameName(comm) && !IsGameName(exe)) continue;
                string path = IsGameName(exe) ? exe : comm;
                games.Add((WinePrefixOf(Path.Combine(dir, "environ")), path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not a process, gone already, or another user's.
            }
        }
        return games;
    }

    private static string FirstCmdlineArg(string cmdlinePath)
    {
        if (!File.Exists(cmdlinePath)) return string.Empty;
        string raw = File.ReadAllText(cmdlinePath);
        int end = raw.IndexOf('\0');
        return (end >= 0 ? raw[..end] : raw).Trim();
    }

    /// <summary>Reads only WINEPREFIX from a process environment. Null when it is missing or empty.</summary>
    private static string? WinePrefixOf(string environPath)
    {
        if (!File.Exists(environPath)) return null;
        foreach (string entry in File.ReadAllText(environPath).Split('\0'))
        {
            if (!entry.StartsWith("WINEPREFIX=", StringComparison.Ordinal)) continue;
            string prefix = entry["WINEPREFIX=".Length..];
            return string.IsNullOrWhiteSpace(prefix) ? null : prefix;
        }
        return null;
    }

    /// <summary>
    /// The names of the running programs, without ".exe". Asked every few seconds for days, so it takes one light
    /// snapshot of the process names instead of building a Process object, with all its threads, for every process.
    /// </summary>
    public static IReadOnlyList<string> RunningProcessNames()
    {
        if (OperatingSystem.IsWindows())
        {
            try { return WindowsSnapshot(); }
            catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        }
        if (OperatingSystem.IsLinux()) return NamesFromProc();
        return NamesTheSlowWay();
    }

    internal static string NormalizeName(string processName)
    {
        if (string.IsNullOrEmpty(processName)) return string.Empty;
        string name = processName;
        int slash = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
        if (slash >= 0 && slash < name.Length - 1) name = name[(slash + 1)..];
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    private static IReadOnlyList<string> WindowsSnapshot()
    {
        IntPtr snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
        if (snapshot == InvalidHandle || snapshot == IntPtr.Zero) return NamesTheSlowWay();
        try
        {
            var names = new List<string>(256);
            var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            if (!Process32FirstW(snapshot, ref entry)) return NamesTheSlowWay();
            do
            {
                names.Add(NormalizeName(entry.ExeFile ?? string.Empty));
            }
            while (Process32NextW(snapshot, ref entry));
            return names;
        }
        finally { CloseHandle(snapshot); }
    }

    /// <summary>
    /// Linux process names from /proc. Wine and Proton keep the Windows ".exe" suffix, so it is stripped here too.
    /// comm is at most 15 characters, which is enough for every WoW executable name.
    /// </summary>
    private static List<string> NamesFromProc()
    {
        var names = new List<string>(256);
        string[] dirs;
        try { dirs = Directory.GetDirectories("/proc"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return NamesTheSlowWay(); }

        foreach (string dir in dirs)
        {
            string pid = Path.GetFileName(dir);
            if (pid.Length == 0 || !pid.All(char.IsAsciiDigit)) continue;
            try
            {
                string comm = File.ReadAllText(Path.Combine(dir, "comm")).Trim();
                if (comm.Length > 0) names.Add(NormalizeName(comm));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return names.Count > 0 ? names : NamesTheSlowWay();
    }

    private static List<string> NamesTheSlowWay()
    {
        var names = new List<string>();
        foreach (Process p in Process.GetProcesses())
        {
            using (p)
            {
                try { names.Add(NormalizeName(p.ProcessName)); }
                catch (InvalidOperationException) { }
            }
        }
        return names;
    }

    private const uint SnapProcess = 0x00000002;
    private static readonly IntPtr InvalidHandle = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size;
        public uint Usage;
        public uint ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId;
        public uint Threads;
        public uint ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string? ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(IntPtr snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(IntPtr snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
