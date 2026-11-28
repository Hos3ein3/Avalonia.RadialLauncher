using System.Globalization;
using RadialLauncher.App.Resources;
using Xunit;

namespace RadialLauncher.Tests;

public class LocalizationTests
{
    [Theory]
    [InlineData("nl", "Instellingen")]
    [InlineData("it", "Impostazioni")]
    [InlineData("fa", "تنظیمات")]
    public void UiText_TranslatesXamlLabels(string code, string expected)
    {
        try
        {
            AppStrings.SetLanguage(code);
            Assert.Equal(expected, AppStrings.Translate("Settings"));
        }
        finally
        {
            AppStrings.SetLanguage("en");
        }
    }

    [Fact]
    public void UiText_UnknownTextStaysEnglish()
    {
        try
        {
            AppStrings.SetLanguage("fa");
            Assert.Equal("Some untranslated label", AppStrings.Translate("Some untranslated label"));
        }
        finally
        {
            AppStrings.SetLanguage("en");
        }
    }

    [Fact]
    public void UiText_ConfirmationMessageKeepsItsPlaceholder()
    {
        try
        {
            foreach (var code in new[] { "nl", "it", "fa" })
            {
                AppStrings.SetLanguage(code);
                var text = AppStrings.Translate("Are you sure you want to run \"{0}\"?");
                Assert.Contains("{0}", text);
                Assert.NotEqual("Are you sure you want to run \"{0}\"?", text);
            }
        }
        finally
        {
            AppStrings.SetLanguage("en");
        }
    }

    [Fact]
    public void AppResources_AllLanguagesDefineTheSameKeys()
    {
        var neutral = Keys("AppResources.resx");
        foreach (var code in new[] { "nl", "it", "fa" })
            Assert.Equal(neutral, Keys($"AppResources.{code}.resx"));

        var ui = Keys("UiText.resx");
        foreach (var code in new[] { "nl", "it", "fa" })
            Assert.Equal(ui, Keys($"UiText.{code}.resx"));
    }

    private static string[] Keys(string file)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !Directory.Exists(Path.Combine(dir, "src")))
            dir = Path.GetDirectoryName(dir);
        var path = Path.Combine(dir!, "src", "RadialLauncher.App", "Resources", file);
        return System.Xml.Linq.XDocument.Load(path).Root!
            .Elements("data").Select(e => (string)e.Attribute("name")!).OrderBy(k => k, StringComparer.Ordinal).ToArray();
    }
}
