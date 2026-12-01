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

    private static readonly ResourceManager UiTextManager =
        new("RadialLauncher.App.Resources.UiText", typeof(AppStrings).Assembly);

    /// <summary>
    /// Translates a UI text written in English (the resource key is the English text itself).
    /// Returns the input unchanged when no translation exists, so untranslated text never disappears.
    /// </summary>
    public static string Translate(string english)
    {
        if (string.IsNullOrEmpty(english))
            return english;
        try
        {
            return UiTextManager.GetString(english, CultureInfo.CurrentUICulture) ?? english;
        }
        catch (MissingManifestResourceException)
        {
            return english;
        }
    }

    public static bool IsEnglishUi => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("en", StringComparison.OrdinalIgnoreCase);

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
    public static string PermissionsTab => Get(nameof(PermissionsTab));
    public static string PermissionGranted => Get(nameof(PermissionGranted));
    public static string PermissionMissing => Get(nameof(PermissionMissing));
    public static string PermissionUnknown => Get(nameof(PermissionUnknown));
    public static string RecheckPermissions => Get(nameof(RecheckPermissions));
    public static string OpenSystemSettings => Get(nameof(OpenSystemSettings));
    public static string CopyRule => Get(nameof(CopyRule));
    public static string FontsSection => Get(nameof(FontsSection));
    public static string EnglishFontLabel => Get(nameof(EnglishFontLabel));
    public static string PersianFontLabel => Get(nameof(PersianFontLabel));
    public static string AccessibilityTab => Get(nameof(AccessibilityTab));
    public static string GamepadMouseTab => Get(nameof(GamepadMouseTab));
    public static string MenuDisplayTab => Get(nameof(MenuDisplayTab));
    public static string UpdatesDiagnosticsTab => Get(nameof(UpdatesDiagnosticsTab));
    public static string DeveloperPublishTab => Get(nameof(DeveloperPublishTab));
    public static string OverlaySectionTitle => Get(nameof(OverlaySectionTitle));
    public static string OverlayAddButton => Get(nameof(OverlayAddButton));
    public static string OverlayRemoveButton => Get(nameof(OverlayRemoveButton));
    public static string OverlayViewScriptButton => Get(nameof(OverlayViewScriptButton));
    public static string OverlayViewLogButton => Get(nameof(OverlayViewLogButton));
    public static string OverlaySelfTestButton => Get(nameof(OverlaySelfTestButton));
    public static string OverlayCheckGameExeButton => Get(nameof(OverlayCheckGameExeButton));
    public static string OverlayApplyButton => Get(nameof(OverlayApplyButton));
    public static string OverlayConsentTitle => Get(nameof(OverlayConsentTitle));
    public static string OverlayWorking => Get(nameof(OverlayWorking));
}
