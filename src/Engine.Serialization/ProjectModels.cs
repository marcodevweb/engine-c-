using System.Text.Json;
using Engine.Core;

namespace Engine.Serialization;

public sealed class EngineProjectFile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public int FormatVersion { get; set; } = EngineVersion.ProjectFormatVersion;
    public string EngineVersionCreated { get; set; } = EngineVersion.Version;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastModifiedUtc { get; set; } = DateTime.UtcNow;
    public string MainSceneRelativePath { get; set; } = "Scenes/Main.scene.json";
    public string ThumbnailRelativePath { get; set; } = "Thumbnails/ProjectPreview.png";
    public ProjectSettingsData Settings { get; set; } = new();
}

public sealed class ProjectSettingsData
{
    public int FormatVersion { get; set; } = 1;
    public bool VSync { get; set; } = true;
    public int TargetFps { get; set; } = 120;
    public string ActiveSceneRelativePath { get; set; } = "Scenes/Main.scene.json";
}

public sealed class EditorLayoutSettings
{
    public int FormatVersion { get; set; } = 1;
    public int LeftPanelWidth { get; set; } = 260;
    public int RightPanelWidth { get; set; } = 310;
    public int BottomPanelHeight { get; set; } = 210;
    public bool ShowGrid { get; set; } = true;
    public bool VSync { get; set; } = true;
    public int TargetFps { get; set; } = 120;
    public int AutosaveIntervalSeconds { get; set; } = 45;
}

public static class ProjectFileSerializer
{
    public static void Save<T>(string filePath, T model)
    {
        var json = JsonSerializer.Serialize(model, EngineJsonOptions.Default);
        AtomicFileWriter.WriteAllTextAtomic(filePath, json);
    }

    public static T? TryLoad<T>(string filePath) where T : class
    {
        foreach (var candidate in new[] { filePath, filePath + ".bak" })
        {
            if (!File.Exists(candidate)) continue;
            try
            {
                var json = File.ReadAllText(candidate);
                var result = JsonSerializer.Deserialize<T>(json, EngineJsonOptions.Default);
                if (result is not null)
                {
                    if (candidate.EndsWith(".bak", StringComparison.OrdinalIgnoreCase))
                    {
                        EngineLogger.Warn("Serialization", $"Recovered '{filePath}' from backup '{candidate}'.");
                    }
                    return result;
                }
            }
            catch (Exception ex)
            {
                EngineLogger.Warn("Serialization", $"Failed to parse '{candidate}': {ex.Message}");
            }
        }
        return null;
    }
}
