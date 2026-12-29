using System.Reflection;
using Avalonia;
using WuberHelper.Core;

namespace WuberHelper.Linux;

internal static class Program
{
    internal static string? SettingsPath { get; private set; }

    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--version")
        {
            Console.WriteLine(GetDisplayVersion());
            return 0;
        }

        if (args.Length > 0 && args[0] == "--find")
        {
            GameInstallInfo info = GameFolders.Find();
            if (!info.Found || string.IsNullOrWhiteSpace(info.ClientFolder))
            {
                Console.Error.WriteLine(info.Error ?? "Game folder not found.");
                return 1;
            }
            Console.WriteLine(info.ClientFolder);
            return 0;
        }

        for (int i = 0; i < args.Length - 1; i++)
        {
            if (args[i] == "--settings") SettingsPath = args[i + 1];
        }

        if (!SingleInstance.TryAcquire())
        {
            SingleInstance.RequestShow();
            return 0;
        }

        SingleInstance.ClearShowRequest();
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            LogCrash(e.ExceptionObject as Exception ?? new Exception(e.ExceptionObject?.ToString() ?? "Unknown error"));
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
            return 0;
        }
        catch (Exception ex)
        {
            LogCrash(ex);
            return 1;
        }
    }

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();

    private static void LogCrash(Exception ex)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WuberHelper");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "error.log"), $"[{DateTimeOffset.UtcNow:O}] {ex}{Environment.NewLine}");
        }
        catch { }
        Console.Error.WriteLine(ex);
    }

    internal static string? GetLinuxReleaseTag()
    {
        foreach (AssemblyMetadataAttribute meta in typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (meta.Key == "LinuxReleaseTag" && !string.IsNullOrWhiteSpace(meta.Value))
                return meta.Value;
        }
        return null;
    }

    internal static string GetDisplayVersion()
    {
        var asm = typeof(Program).Assembly;
        string? info = asm.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            int plus = info.IndexOf('+');
            return plus >= 0 ? info[..plus] : info;
        }
        return asm.GetName().Version?.ToString(3) ?? string.Empty;
    }
}

internal static class SingleInstance
{
    private static FileStream? _lock;

    internal static string DataFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WuberHelper");

    internal static string ShowRequest => Path.Combine(DataFolder, "show-window");

    public static bool TryAcquire()
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            _lock = new FileStream(Path.Combine(DataFolder, "helper.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>A second start, used when there is no tray icon, asks the running Helper to show its window.</summary>
    public static void RequestShow()
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.WriteAllText(ShowRequest, string.Empty);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public static void ClearShowRequest()
    {
        try { File.Delete(ShowRequest); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public static bool TakeShowRequest()
    {
        if (!File.Exists(ShowRequest)) return false;
        ClearShowRequest();
        return true;
    }
}
