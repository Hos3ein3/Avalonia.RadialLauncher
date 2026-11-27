using Avalonia.Controls;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views.Help;
using RadialLauncher.Core.Interfaces;
using RadialLauncher.Core.Models;

namespace RadialLauncher.App.Services;

public sealed class HelpPageProvider : IHelpPageProvider
{
    private readonly IPlatformService _platform;
    private readonly HelpViewModel _helpViewModel;

    public HelpPageProvider(IPlatformService platform, HelpViewModel helpViewModel)
    {
        _platform = platform;
        _helpViewModel = helpViewModel;
    }

    public HelpOsKind GetTargetOs()
    {
        if (_platform.IsWindows)
            return HelpOsKind.Windows;

        if (_platform.IsMacOS)
            return HelpOsKind.MacOS;

        return HelpOsKind.Linux;
    }

    public Type GetHelpViewType() => GetTargetOs() switch
    {
        HelpOsKind.Windows => typeof(WindowsHelpView),
        HelpOsKind.MacOS => typeof(MacHelpView),
        _ => typeof(LinuxHelpView)
    };

    public object CreateHelpView()
    {
        UserControl view = GetTargetOs() switch
        {
            HelpOsKind.Windows => new WindowsHelpView(),
            HelpOsKind.MacOS => new MacHelpView(),
            _ => new LinuxHelpView()
        };

        view.DataContext = _helpViewModel;
        return view;
    }
}
