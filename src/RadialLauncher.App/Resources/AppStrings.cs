using System.Globalization;
using System.Resources;

namespace RadialLauncher.App.Resources;

public static class AppStrings
{
    private static readonly CultureInfo SystemDefaultCulture = CultureInfo.CurrentUICulture;

    private static readonly ResourceManager ResourceManager =
        new("RadialLauncher.App.Resources.AppResources", typeof(AppStrings).Assembly);

    public static void SetLanguage(string? languageCode)
    {
        CultureInfo target;
        if (string.IsNullOrWhiteSpace(languageCode) ||
            string.Equals(languageCode, "auto", StringComparison.OrdinalIgnoreCase))
        {
            target = SystemDefaultCulture;
        }
        else
        {
            try
            {
                target = CultureInfo.GetCultureInfo(languageCode);
            }
            catch (CultureNotFoundException)
            {
                target = SystemDefaultCulture;
            }
        }

        CultureInfo.CurrentUICulture = target;
        CultureInfo.DefaultThreadCurrentUICulture = target;
    }

    public static string Get(string key) =>
        ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ?? key;

    public static string HomeTitle => Get(nameof(HomeTitle));
    public static string Back => Get(nameof(Back));
    public static string Hide => Get(nameof(Hide));
    public static string EmptyLayer => Get(nameof(EmptyLayer));
    public static string MenuEditorTab => Get(nameof(MenuEditorTab));
    public static string SettingsTab => Get(nameof(SettingsTab));
    public static string SaveChanges => Get(nameof(SaveChanges));
    public static string Cancel => Get(nameof(Cancel));
    public static string Help => Get(nameof(Help));
    public static string LanguageLabel => Get(nameof(LanguageLabel));
    public static string SmartProfilesTitle => Get(nameof(SmartProfilesTitle));
    public static string LivePreviewTitle => Get(nameof(LivePreviewTitle));
    public static string AskBeforeLaunching => Get(nameof(AskBeforeLaunching));
    public static string ControllerLabel => Get(nameof(ControllerLabel));
    public static string ThemeLabel => Get(nameof(ThemeLabel));
    public static string ClickButtonPrompt => Get(nameof(ClickButtonPrompt));
    public static string HelpGeneralTab => Get(nameof(HelpGeneralTab));
    public static string HelpGuideTab => Get(nameof(HelpGuideTab));
    public static string Close => Get(nameof(Close));
}
