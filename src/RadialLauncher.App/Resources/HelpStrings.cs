using System.Globalization;
using System.Resources;

namespace RadialLauncher.App.Resources;

public static class HelpStrings
{
    private static readonly ResourceManager ResourceManager =
        new("RadialLauncher.App.Resources.HelpResources", typeof(HelpStrings).Assembly);

    private static string Get(string key) =>
        ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ?? key;

    public static string WindowTitle => Get(nameof(WindowTitle));
    public static string SectionATitle => Get(nameof(SectionATitle));
    public static string SectionA_OverviewTitle => Get(nameof(SectionA_OverviewTitle));
    public static string SectionA_OverviewBody => Get(nameof(SectionA_OverviewBody));
    public static string SectionA_OpenMenuTitle => Get(nameof(SectionA_OpenMenuTitle));
    public static string SectionA_OpenMenuBody => Get(nameof(SectionA_OpenMenuBody));
    public static string SectionA_ManageTitle => Get(nameof(SectionA_ManageTitle));
    public static string SectionA_ManageBody => Get(nameof(SectionA_ManageBody));
    public static string SectionA_ConfigTitle => Get(nameof(SectionA_ConfigTitle));
    public static string SectionA_ConfigWindows => Get(nameof(SectionA_ConfigWindows));
    public static string SectionA_ConfigLinux => Get(nameof(SectionA_ConfigLinux));
    public static string SectionA_ConfigMac => Get(nameof(SectionA_ConfigMac));
    public static string SectionA_TroubleshootingTitle => Get(nameof(SectionA_TroubleshootingTitle));
    public static string SectionA_TroubleshootingBody => Get(nameof(SectionA_TroubleshootingBody));

    public static string SectionBTitle => Get(nameof(SectionBTitle));
    public static string SectionB_ImportantNotesTitle => Get(nameof(SectionB_ImportantNotesTitle));
    public static string SectionB_ImportantNotesBody => Get(nameof(SectionB_ImportantNotesBody));

    public static string Windows_Title => Get(nameof(Windows_Title));
    public static string Windows_TestChecklistTitle => Get(nameof(Windows_TestChecklistTitle));
    public static string Windows_TestChecklist => Get(nameof(Windows_TestChecklist));
    public static string Windows_RemapSteps => Get(nameof(Windows_RemapSteps));
    public static string Linux_Title => Get(nameof(Linux_Title));
    public static string Linux_TestChecklistTitle => Get(nameof(Linux_TestChecklistTitle));
    public static string Linux_TestChecklist => Get(nameof(Linux_TestChecklist));
    public static string Linux_RemapSteps => Get(nameof(Linux_RemapSteps));
    public static string Mac_Title => Get(nameof(Mac_Title));
    public static string Mac_TestChecklistTitle => Get(nameof(Mac_TestChecklistTitle));
    public static string Mac_TestChecklist => Get(nameof(Mac_TestChecklist));
    public static string Mac_RemapSteps => Get(nameof(Mac_RemapSteps));
}
