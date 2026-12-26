using RadialLauncher.Core.Models;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform;
using RadialLauncher.App.Helpers;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Views;

public partial class HelpWindow : Window
{
    private sealed record GuideEntry(string DisplayName, string AssetPath);

    private static readonly GuideEntry[] Guides =
    [
        new("Windows Guide", "avares://RadialLauncher.App/Assets/Guide/Windows_Guide.md"),
        new("Bazzite / Linux Guide", "avares://RadialLauncher.App/Assets/Guide/Bazzite_Guide.md"),
        new("macOS Guide", "avares://RadialLauncher.App/Assets/Guide/macOS_Guide.md")
    ];

    public HelpWindow()
    {
        InitializeComponent();
        RadialLauncher.App.Services.DialogOverlay.Register(this, always: true);
        GuideSelectorCombo.ItemsSource = Guides.Select(g => g.DisplayName).ToArray();
        GuideSelectorCombo.SelectedIndex = OperatingSystem.IsWindows() ? 0 : (OperatingSystem.IsMacOS() ? 2 : 1);
        LoadSelectedGuide();
        DualBootMarkdownHost.Content = MarkdownRenderer.Render(DualBootGuideMarkdown);
    }

    public HelpWindow(IHelpPageProvider helpPageProvider) : this()
    {
        HelpContentHost.Content = helpPageProvider.CreateHelpView();
    }

    private void OnGuideSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        LoadSelectedGuide();
    }

    private void LoadSelectedGuide()
    {
        var idx = GuideSelectorCombo.SelectedIndex;
        if (idx < 0 || idx >= Guides.Length)
            idx = 0;

        try
        {
            using var stream = AssetLoader.Open(new Uri(Guides[idx].AssetPath));
            using var reader = new StreamReader(stream);
            GuideMarkdownHost.Content = MarkdownRenderer.Render(reader.ReadToEnd());
        }
        catch (Exception ex)
        {
            GuideMarkdownHost.Content = new TextBlock { Text = $"Could not load guide: {ex.Message}" };
        }
    }

    public AppSettings? Settings { get; private set; }

    public void ApplyAppearance(AppSettings settings)
    {
        Settings = settings;
        RadialLauncher.App.Services.UiScale.Apply(this, settings, baseWidth: 860, baseHeight: 700);
    }

    private async void OnOpenTriggerWizardClicked(object? sender, RoutedEventArgs e)
    {
        var wizard = new TriggerWizardWindow();
        if (Settings is not null)
            RadialLauncher.App.Services.UiScale.Apply(wizard, Settings, baseWidth: 740, baseHeight: 640);
        await wizard.ShowDialog(this);
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private const string DualBootGuideMarkdown = """
# Dual-Boot Reboot Scripts

## Script: Bazzite -> Windows (.sh)
Bazzite already has a similar script. `/usr/bin/boot-windows` uses `efibootmgr` to set the one-time `BootNext` entry, and `ujust setup-boot-windows-steam` adds it to Steam. Here is your own version:

```bash
#!/usr/bin/env bash
# reboot-to-windows.sh
set -euo pipefail

ENTRY=$(efibootmgr | sed -n 's/^Boot\([0-9A-Fa-f]\{4\}\)\*\? Windows Boot Manager.*/\1/p' | head -n1)
if [ -z "$ENTRY" ]; then
  echo "Windows Boot Manager entry not found" >&2
  exit 1
fi

sudo efibootmgr -n "$ENTRY"  # one-time BootNext
systemctl reboot
```

- Run `chmod +x reboot-to-windows.sh`. `efibootmgr -n` sets one-time boot only, so the normal boot order stays the same.
- **Warning**: switching between GRUB and the `efibootmgr` method can trigger a BitLocker recovery prompt. Bazzite's guide recommends disabling BitLocker and Fast Boot in Windows before dual-booting.

---

## Script: Windows -> Bazzite (PowerShell)
Windows sets a one-time boot with `bcdedit /set {fwbootmgr} bootsequence <guid>`. First check the entry name with `bcdedit /enum firmware` in an admin terminal. Bazzite may show up as `"Fedora"`, `"Bazzite"`, or similar. Save as `reboot-to-bazzite.ps1`:

```powershell
#Requires -RunAsAdministrator
param([string]$Guid = "", [string]$Pattern = "Bazzite|Fedora|grub|shim")

if (-not $Guid) {
    $blocks = (bcdedit /enum firmware | Out-String) -split "(?:\r?\n){2,}"
    foreach ($b in $blocks) {
        if ($b -match "(?m)^description\s+(.+)$" -and $Matches[1] -match $Pattern) {
            if ($b -match "(?m)^identifier\s+(\{[0-9a-fA-F-]+\})") { $Guid = $Matches[1]; break }
        }
    }
}
if (-not $Guid) { Write-Error "Bazzite entry not found. Pass -Guid {xxxxxxxx-...}"; exit 1 }

bcdedit /set "{fwbootmgr}" bootsequence $Guid
shutdown /r /t 0
```

- `bcdedit` output is translated on non-English Windows. If the name search fails, copy the GUID by hand and run `.\reboot-to-bazzite.ps1 -Guid "{...}"`.
- Run it from an admin shortcut. RadialLauncher can launch it after a confirmation prompt.
- If the GUID is wrong, nothing is changed permanently, because it is a one-time sequence.
""";
}
