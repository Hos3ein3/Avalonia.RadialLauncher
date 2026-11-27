using Avalonia.Controls;
using Avalonia.Interactivity;
using RadialLauncher.Core.Interfaces;

namespace RadialLauncher.App.Views;

public partial class HelpWindow : Window
{
    public HelpWindow()
    {
        InitializeComponent();
    }

    public HelpWindow(IHelpPageProvider helpPageProvider) : this()
    {
        HelpContentHost.Content = helpPageProvider.CreateHelpView();
    }

    private void OnCloseClicked(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
