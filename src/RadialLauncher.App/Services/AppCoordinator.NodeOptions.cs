using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using RadialLauncher.App.ViewModels;
using RadialLauncher.App.Views;
using RadialLauncher.Core.Models;
using RadialLauncher.Core.Services;
using RadialLauncher.Infrastructure.GameArt;

namespace RadialLauncher.App.Services;

// Start on an item: Open file location, Change name, Cover art.
public sealed partial class AppCoordinator
{
    private bool _nodeOptionsOpen;

    private static MenuNode? FindNode(MenuNode parent, Guid id)
    {
        foreach (var child in parent.Children)
        {
            if (child.Id == id)
                return child;
            if (FindNode(child, id) is { } deeper)
                return deeper;
        }

        return null;
    }

    private async Task ShowNodeOptionsAsync(MenuNode node)
    {
        if (_nodeOptionsOpen)
            return;
        _nodeOptionsOpen = true;
        try
        {
            var settings = _currentConfig.Settings;
            var choice = await NodeOptionsMenu.ShowAsync(node, settings);
            switch (choice)
            {
                case "location": OpenFileLocation(node); break;
                case "name": await ChangeNameAsync(node, settings); break;
                case "art": await ChangeCoverArtAsync(node, settings); break;
                case "refresh": await RefreshGameInformationAsync(node); break;
            }
        }
        catch (Exception ex)
        {
            ShowToast("Item options", ex.Message);
        }
        finally
        {
            _nodeOptionsOpen = false;
        }
    }

    // ── Open file location ──
    private void OpenFileLocation(MenuNode node)
    {
        var command = node.AppDetails?.Command?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(command))
        {
            ShowToast("Open file location", "This item has no file.");
            return;
        }

        var path = command;
        if (!File.Exists(path) && !Directory.Exists(path))
            path = FindOnPath(command) ?? string.Empty;

        if (string.IsNullOrEmpty(path))
        {
            ShowToast("Open file location", RadialLauncher.Core.Services.ProtonDbCache.SteamAppIdOf(node) is not null
                ? "Steam games have no single file. In Steam: right-click the game → Manage → Browse local files."
                : "No file was found for this item.");
            return;
        }

        try
        {
            if (OperatingSystem.IsWindows())
                Process.Start(new ProcessStartInfo("explorer.exe", File.Exists(path) ? $"/select,\"{path}\"" : $"\"{path}\"") { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS())
                Process.Start(new ProcessStartInfo("open", File.Exists(path) ? $"-R \"{path}\"" : $"\"{path}\"") { UseShellExecute = false });
            else
                Process.Start(new ProcessStartInfo("xdg-open", $"\"{(File.Exists(path) ? Path.GetDirectoryName(path) : path)}\"") { UseShellExecute = false });
        }
        catch (Exception ex)
        {
            ShowToast("Open file location", "Could not open the folder: " + ex.Message);
        }
    }

    public static string? FindOnPath(string name)
    {
        try
        {
            var first = name.Split(' ', 2)[0];
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                foreach (var candidate in new[] { first, first + ".exe" })
                {
                    var full = Path.Combine(dir, candidate);
                    if (File.Exists(full))
                        return full;
                }
        }
        catch { }
        return null;
    }

    // ── Change name ──
    private static Task<string?> AskNameAsync(string current, AppSettings settings)
    {
        var tcs = new TaskCompletionSource<string?>();
        Window dialog = null!;
        var box = new TextBox { Text = current, MinHeight = 48, MinWidth = 380, Watermark = "Name (A opens the keyboard)" };
        var ok = new Button { Content = "Save", MinHeight = 48, MinWidth = 120, Tag = "default-focus", FontWeight = FontWeight.SemiBold };
        var cancel = new Button { Content = "Cancel", MinHeight = 48, MinWidth = 110 };
        ok.Click += (_, _) => { tcs.TrySetResult(string.IsNullOrWhiteSpace(box.Text) ? null : box.Text.Trim()); dialog.Close(); };
        cancel.Click += (_, _) => dialog.Close();
        var card = new Border
        {
            Width = 460, Padding = new Thickness(26), CornerRadius = new CornerRadius(20),
            Background = DialogOverlay.CardSurfaceBrush(settings), BorderThickness = new Thickness(1.5),
            Child = new StackPanel
            {
                Spacing = 14,
                Children =
                {
                    new TextBlock { Text = "Change name", FontSize = 22, FontWeight = FontWeight.SemiBold },
                    box,
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { ok, cancel } }
                }
            }
        };
        card.Bind(Border.BorderBrushProperty, card.GetResourceObservable("ThemeBorderBrush"));
        dialog = DialogOverlay.Create("Change name", card, settings, null);
        dialog.Closed += (_, _) => tcs.TrySetResult(null);
        dialog.Show();
        return tcs.Task;
    }

    private GameLibraryEntry? GameEntryFor(MenuNode node) =>
        _currentConfig.GameLibrary.FirstOrDefault(g => RadialMenuViewModel.GameNodeId(g.Id) == node.Id);

    private async Task ChangeNameAsync(MenuNode node, AppSettings settings)
    {
        var configNode = FindNode(_currentConfig.Root, node.Id);
        var game = configNode is null ? GameEntryFor(node) : null;
        if (configNode is null && game is null)
        {
            ShowToast("Change name", "This item is made by the launcher itself, so its name cannot be changed here.");
            return;
        }

        var name = await AskNameAsync(node.Name, settings);
        if (name is null || name == node.Name)
            return;
        if (configNode is not null)
            configNode.Name = name;
        else if (game is not null)
        {
            game.Name = name;
            game.UserEdited = true;
        }

        await PersistAndRefreshAsync();
    }

    // ── Cover art ──
    private async Task ChangeCoverArtAsync(MenuNode node, AppSettings settings)
    {
        var configNode = FindNode(_currentConfig.Root, node.Id);
        var game = configNode is null ? GameEntryFor(node) : null;
        if (configNode is null && game is null)
        {
            ShowToast("Cover art", "This item is made by the launcher itself, so it has no picture of its own.");
            return;
        }

        var client = new SteamGridDbClient();
        var picked = await ArtworkPickerWindow.ShowAsync(null, settings, node, SteamGridDbKey.Resolve(settings.SteamGridDbApiKey, _platform.GetAppDataDirectory()), client);
        if (picked is null)
            return;

        var folder = Path.Combine(_platform.GetAppDataDirectory(), "artwork", node.Id.ToString("N"));
        try
        {
            string? cover = null, logo = null, icon = null;
            if (picked.Cover is not null) cover = await client.SaveAsync(picked.Cover.Url, folder, "cover");
            if (picked.Logo is not null) logo = await client.SaveAsync(picked.Logo.Url, folder, "logo");
            if (picked.Icon is not null) icon = await client.SaveAsync(picked.Icon.Url, folder, "icon");

            if (configNode is not null)
            {
                if (cover is not null) configNode.CoverArtPath = cover;
                if (icon is not null) configNode.IconPath = icon;
                if (logo is not null) configNode.LogoPath = logo;
                else if (picked.UseDefaultLogo) configNode.LogoPath = null;
            }
            else if (game is not null)
            {
                if (cover is not null) game.ArtworkPath = cover;
                if (icon is not null) game.IconPath = icon;
                if (logo is not null) game.LogoPath = logo;
                else if (picked.UseDefaultLogo) game.LogoPath = null;
                game.UserEdited = true;
            }

            await PersistAndRefreshAsync();
        }
        catch (Exception ex)
        {
            ShowToast("Cover art", "The pictures could not be saved: " + ex.Message);
        }
    }

    private async Task PersistAndRefreshAsync()
    {
        await _configStore.SaveAsync(_currentConfig);
        _radialMenuViewModel.LoadConfig(_currentConfig, resetNavigation: false);
    }
}
