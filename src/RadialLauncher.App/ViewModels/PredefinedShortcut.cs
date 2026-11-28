namespace RadialLauncher.App.ViewModels;

public sealed record PredefinedShortcut(string Name, string Keys, string Description);

public sealed record PredefinedShortcutGroup(string Title, IReadOnlyList<PredefinedShortcut> Items);

/// <summary>Common system shortcuts per OS, in the format the Shortcut launcher understands.</summary>
public static class PredefinedShortcutCatalog
{
    public static string Title =>
        OperatingSystem.IsMacOS() ? "macOS shortcuts"
        : OperatingSystem.IsWindows() ? "Windows shortcuts"
        : "Linux shortcuts (Bazzite / KDE Plasma)";

    /// <summary>Current OS only, or every OS (current first) when <paramref name="all"/> is set (--dev).</summary>
    public static IReadOnlyList<PredefinedShortcutGroup> Groups(bool all)
    {
        var current = new PredefinedShortcutGroup(Title, ForCurrentOs());
        if (!all)
            return [current];

        var groups = new List<PredefinedShortcutGroup>
        {
            new("macOS shortcuts", Mac),
            new("Windows shortcuts", Windows),
            new("Linux shortcuts (Bazzite / KDE Plasma)", Linux)
        };
        groups.RemoveAll(g => ReferenceEquals(g.Items, current.Items));
        groups.Insert(0, current);
        return groups;
    }

    public static IReadOnlyList<PredefinedShortcut> ForCurrentOs() =>
        OperatingSystem.IsMacOS() ? Mac
        : OperatingSystem.IsWindows() ? Windows
        : Linux;

    private static readonly PredefinedShortcut[] Mac =
    [
        new("Screenshot (full screen to file)", "Cmd+Shift+3", "Capture the whole screen"),
        new("Screenshot (selection to file)", "Cmd+Shift+4", "Drag to capture an area"),
        new("Screenshot (full screen to clipboard)", "Cmd+Ctrl+Shift+3", "Full screen copied to clipboard"),
        new("Screenshot (selection to clipboard)", "Cmd+Ctrl+Shift+4", "Selected area copied to clipboard"),
        new("Screenshot & recording toolbar", "Cmd+Shift+5", "Screenshot and screen-recording options"),
        new("Spotlight search", "Cmd+Space", "Open Spotlight"),
        new("App switcher", "Cmd+Tab", "Switch between open apps"),
        new("Mission Control", "Ctrl+Up", "Show all windows and spaces"),
        new("App Exposé", "Ctrl+Down", "Show windows of the current app"),
        new("Force Quit", "Cmd+Alt+Escape", "Open the Force Quit dialog"),
        new("Lock screen", "Cmd+Ctrl+Q", "Lock the Mac"),
        new("Hide app", "Cmd+H", "Hide the frontmost app"),
        new("Minimize window", "Cmd+M", "Minimize the front window"),
        new("Close window", "Cmd+W", "Close the front window"),
        new("Quit app", "Cmd+Q", "Quit the frontmost app"),
        new("Full screen", "Cmd+Ctrl+F", "Toggle full screen for the front window"),
        new("Show/hide Dock", "Cmd+Alt+D", "Toggle the Dock"),
        new("New window", "Cmd+N", "New window or document"),
        new("Settings", "Cmd+Comma", "Open the app's preferences")
    ];

    private static readonly PredefinedShortcut[] Windows =
    [
        new("Show desktop", "Win+D", "Minimize all windows"),
        new("File Explorer", "Win+E", "Open File Explorer"),
        new("Lock PC", "Win+L", "Lock the workstation"),
        new("Task View", "Win+Tab", "Open Task View / virtual desktops"),
        new("Switch app", "Alt+Tab", "Switch between open windows"),
        new("Snipping tool", "Win+Shift+S", "Capture a screen region"),
        new("Screenshot (clipboard)", "PrintScreen", "Copy the whole screen"),
        new("Screenshot (file)", "Win+PrintScreen", "Save the whole screen to Pictures"),
        new("Task Manager", "Ctrl+Shift+Escape", "Open Task Manager"),
        new("Close window", "Alt+F4", "Close the active window"),
        new("Clipboard history", "Win+V", "Open clipboard history"),
        new("Settings", "Win+I", "Open Windows Settings"),
        new("Game Bar", "Win+G", "Open the Xbox Game Bar"),
        new("Search", "Win+S", "Open Windows Search"),
        new("Run", "Win+R", "Open the Run dialog"),
        new("New virtual desktop", "Win+Ctrl+D", "Create a virtual desktop"),
        new("Next virtual desktop", "Win+Ctrl+Right", "Switch to the next desktop"),
        new("Previous virtual desktop", "Win+Ctrl+Left", "Switch to the previous desktop"),
        new("Maximize window", "Win+Up", "Maximize the active window"),
        new("Minimize window", "Win+Down", "Restore or minimize the active window")
    ];

    private static readonly PredefinedShortcut[] Linux =
    [
        new("Show desktop", "Super+D", "Minimize all windows"),
        new("Overview", "Super+W", "KDE Overview of windows and desktops"),
        new("Switch app", "Alt+Tab", "Switch between open windows"),
        new("Activity switcher", "Super+Tab", "KDE activity switcher"),
        new("Lock screen", "Super+L", "Lock the session"),
        new("Screenshot (Spectacle)", "PrintScreen", "Open Spectacle / capture the screen"),
        new("Screenshot region", "Super+Shift+PrintScreen", "Capture a rectangular region (KDE)"),
        new("Close window", "Alt+F4", "Close the active window"),
        new("Kill window", "Ctrl+Alt+Escape", "Click a window to force close it"),
        new("System Monitor", "Ctrl+Escape", "Open the KDE System Monitor"),
        new("Log out dialog", "Ctrl+Alt+Delete", "Show the log out / shut down dialog"),
        new("Clipboard history", "Super+V", "Open the KDE clipboard popup"),
        new("Maximize window", "Super+Up", "Maximize the active window"),
        new("Steam overlay", "Shift+Tab", "Open the Steam overlay (Gaming Mode / in-game)"),
        new("Next virtual desktop", "Ctrl+Alt+Right", "Switch to the next desktop"),
        new("Previous virtual desktop", "Ctrl+Alt+Left", "Switch to the previous desktop"),
        new("Run command (KRunner)", "Alt+Space", "Open KRunner")
    ];
}
