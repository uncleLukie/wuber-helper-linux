namespace WuberHelper.Linux;

internal static class Autostart
{
    private static string DesktopPath
    {
        get
        {
            string? config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrWhiteSpace(config))
                config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");
            return Path.Combine(config, "autostart", "wuber-helper.desktop");
        }
    }

    public static bool IsEnabled() => File.Exists(DesktopPath);

    public static void SetEnabled(bool enabled)
    {
        string path = DesktopPath;
        if (!enabled)
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }

        string? exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path,
            "[Desktop Entry]\n" +
            "Type=Application\n" +
            "Name=Wuber Helper\n" +
            "Comment=Keeps the Wuber list up to date\n" +
            $"Exec=\"{exe}\"\n" +
            "Icon=wuber-helper\n" +
            "Terminal=false\n" +
            "Categories=Game;\n" +
            "X-GNOME-Autostart-enabled=true\n");
    }
}
