using CommunityToolkit.Mvvm.ComponentModel;

namespace RadialLauncher.App.ViewModels;

public partial class ToastNotificationViewModel : ObservableObject
{
    [ObservableProperty]
    private string _title = string.Empty;

    [ObservableProperty]
    private string _message = string.Empty;
}
