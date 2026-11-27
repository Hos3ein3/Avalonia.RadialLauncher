using CommunityToolkit.Mvvm.ComponentModel;
using RadialLauncher.App.Resources;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.ViewModels;

public sealed class HelpViewModel : ObservableObject
{
    private readonly IPlatformService _platform;

    public HelpViewModel(IPlatformService platform)
    {
        _platform = platform;
    }

    public string WindowTitle => HelpStrings.WindowTitle;
    public string SectionATitle => HelpStrings.SectionATitle;
    public string OverviewTitle => HelpStrings.SectionA_OverviewTitle;
    public string OverviewBody => HelpStrings.SectionA_OverviewBody;
    public string OpenMenuTitle => HelpStrings.SectionA_OpenMenuTitle;
    public string OpenMenuBody => HelpStrings.SectionA_OpenMenuBody;
    public string ManageTitle => HelpStrings.SectionA_ManageTitle;
    public string ManageBody => HelpStrings.SectionA_ManageBody;
    public string ConfigTitle => HelpStrings.SectionA_ConfigTitle;
    public string ConfigPathText => _platform.GetConfigFilePath();
    public string ConfigWindows => HelpStrings.SectionA_ConfigWindows;
    public string ConfigLinux => HelpStrings.SectionA_ConfigLinux;
    public string ConfigMac => HelpStrings.SectionA_ConfigMac;
    public string TroubleshootingTitle => HelpStrings.SectionA_TroubleshootingTitle;
    public string TroubleshootingBody => HelpStrings.SectionA_TroubleshootingBody;

    public string SectionBTitle => HelpStrings.SectionBTitle;
    public string ImportantNotesTitle => HelpStrings.SectionB_ImportantNotesTitle;
    public string ImportantNotesBody => HelpStrings.SectionB_ImportantNotesBody;

    public string WindowsTitle => HelpStrings.Windows_Title;
    public string WindowsTestChecklistTitle => HelpStrings.Windows_TestChecklistTitle;
    public string WindowsTestChecklist => HelpStrings.Windows_TestChecklist;
    public string WindowsRemapSteps => HelpStrings.Windows_RemapSteps;
    public string LinuxTitle => HelpStrings.Linux_Title;
    public string LinuxTestChecklistTitle => HelpStrings.Linux_TestChecklistTitle;
    public string LinuxTestChecklist => HelpStrings.Linux_TestChecklist;
    public string LinuxRemapSteps => HelpStrings.Linux_RemapSteps;
    public string MacTitle => HelpStrings.Mac_Title;
    public string MacTestChecklistTitle => HelpStrings.Mac_TestChecklistTitle;
    public string MacTestChecklist => HelpStrings.Mac_TestChecklist;
    public string MacRemapSteps => HelpStrings.Mac_RemapSteps;
}
