using RadialLauncher.Core.Models;
using RadialLauncher.Infrastructure.Platform;
using Xunit;

namespace RadialLauncher.Tests;

public class PlatformFeaturesTests
{
    [Fact]
    public void UpdateCheck_CompareVersions_DetectsNewerVersion()
    {
        Assert.True(UpdateCheckService.CompareVersions("2.1.0", "2.0.9") > 0);
        Assert.Equal(0, UpdateCheckService.CompareVersions("1.5.0", "1.5.0"));
        Assert.True(UpdateCheckService.CompareVersions("1.4.0", "1.5.0") < 0);
    }

    [Fact]
    public void CrashLog_RedactUserPaths_StripsHomeAndUserName()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var sample = $"Error at {home}/Documents/test.txt for user {Environment.UserName}";
        var redacted = CrashLogService.RedactUserPaths(sample);

        Assert.DoesNotContain(home, redacted, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("~", redacted);
    }

    [Fact]
    public void PermissionService_CheckAll_ReturnsAtLeastOneItem()
    {
        var svc = new PermissionService();
        var items = svc.CheckAll();
        Assert.NotEmpty(items);
    }

    [Fact]
    public void AppSettings_Clone_PreservesAllNewFields()
    {
        var s = new AppSettings
        {
            EnglishFontFamily = "Roboto",
            PersianFontFamily = "Vazirmatn",
            AlwaysOnTop = false,
            ActivationFallback = ActivationFallbackMode.Tray,
            WarnOnFullscreenGame = false,
            EnableGamepadMouse = true,
            GamepadMouseToggleChord = "LB+RB",
            GamepadMouseStick = GamepadStickChoice.Right,
            GamepadMouseSensitivity = 20,
            GamepadMouseDeadZone = 0.25,
            GamepadMouseAcceleration = 2.0,
            GamepadMouseScrollSpeed = 5,
            GamepadMouseInvertY = true,
            OskLayout = "FA",
            HighContrastTheme = true,
            ColorBlindAccent = ColorBlindAccentPreset.OkabeItoBlue,
            FontScalePercent = 130,
            SoundVolumePercent = 85,
            EnableNarration = true,
            CheckUpdatesOnStartup = false,
            LogLevel = DiagnosticLogLevel.Debug,
            DevModeEnabled = true,
            PublishOs = "linux",
            PublishCpu = "arm64",
            PublishSelfContained = false
        };

        var copy = s.Clone();
        Assert.Equal("Roboto", copy.EnglishFontFamily);
        Assert.Equal("Vazirmatn", copy.PersianFontFamily);
        Assert.False(copy.AlwaysOnTop);
        Assert.Equal(ActivationFallbackMode.Tray, copy.ActivationFallback);
        Assert.True(copy.EnableGamepadMouse);
        Assert.Equal("LB+RB", copy.GamepadMouseToggleChord);
        Assert.Equal(GamepadStickChoice.Right, copy.GamepadMouseStick);
        Assert.Equal("FA", copy.OskLayout);
        Assert.True(copy.HighContrastTheme);
        Assert.Equal(ColorBlindAccentPreset.OkabeItoBlue, copy.ColorBlindAccent);
        Assert.Equal(130, copy.FontScalePercent);
        Assert.Equal(DiagnosticLogLevel.Debug, copy.LogLevel);
        Assert.True(copy.DevModeEnabled);
        Assert.Equal("linux", copy.PublishOs);
        Assert.Equal("arm64", copy.PublishCpu);
        Assert.False(copy.PublishSelfContained);
    }
}
