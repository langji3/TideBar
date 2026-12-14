namespace TideBar;

// Match executable names, never display names, window titles or arbitrary shortcuts.
// All three entry points (menu, middle click and Shift+click) use this same policy.
internal sealed record BrowserLaunch(string Executable, string Arguments)
{
    internal static BrowserLaunch? For(Group group)
    {
        // Pinned Store launchers can use shell:AppsFolder, so prefer the actual
        // binary of a running browser when it is available.
        var path = group.Windows.FirstOrDefault()?.Path ?? group.Path;
        if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || group.Key.StartsWith("folder:")) return null;
        string? args = Path.GetFileName(path).ToLowerInvariant() switch
        {
            "chrome.exe" or "chromium.exe" or "brave.exe" or "vivaldi.exe" => "--new-window chrome://newtab/",
            "msedge.exe" => "--new-window edge://newtab/",
            "firefox.exe" => "-new-window about:newtab",
            _ => null
        };
        return args == null ? null : new(path, args);
    }
}
