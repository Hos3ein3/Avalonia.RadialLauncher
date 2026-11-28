using System.Text.Json.Serialization;

namespace RadialLauncher.App.Models;

public sealed class ControllerMapCatalogData
{
    [JsonPropertyName("controllers")]
    public List<ControllerMapDefinition> Controllers { get; set; } = new();
}

public sealed class ControllerMapDefinition
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("image")]
    public string Image { get; set; } = string.Empty;

    [JsonPropertyName("width")]
    public double Width { get; set; }

    [JsonPropertyName("height")]
    public double Height { get; set; }

    [JsonPropertyName("themes")]
    public List<ControllerMapTheme> Themes { get; set; } = new();

    [JsonPropertyName("buttons")]
    public List<ControllerMapButton> Buttons { get; set; } = new();

    public override string ToString() => DisplayName;
}

public sealed class ControllerMapTheme
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; set; } = string.Empty;

    [JsonPropertyName("image")]
    public string Image { get; set; } = string.Empty;

    public override string ToString() => DisplayName;
}

public sealed class ControllerMapButton
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("svgId")]
    public string SvgId { get; set; } = string.Empty;

    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    [JsonPropertyName("pathData")]
    public string PathData { get; set; } = string.Empty;
}
