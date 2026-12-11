using System.Text.Json;
using Engine.Core;
using Engine.Scene;

namespace Engine.Serialization;

public static class SceneSerializer
{
    public static void SaveScene(string scenePath, SceneDocument scene, string? autosaveDirectory = null)
    {
        scene.FormatVersion = EngineVersion.SceneFormatVersion;
        var json = JsonSerializer.Serialize(scene, EngineJsonOptions.Default);
        AtomicFileWriter.WriteAllTextAtomic(scenePath, json, createBackup: true);

        if (!string.IsNullOrWhiteSpace(autosaveDirectory))
        {
            try
            {
                Directory.CreateDirectory(autosaveDirectory);
                var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
                var recoveryPath = Path.Combine(autosaveDirectory, $"Main.scene.{stamp}.autosave.json");
                AtomicFileWriter.WriteAllTextAtomic(recoveryPath, json, createBackup: false);

                // Keep only the 8 most recent autosaves
                var oldFiles = new DirectoryInfo(autosaveDirectory)
                    .GetFiles("*.autosave.json")
                    .OrderByDescending(f => f.CreationTimeUtc)
                    .Skip(8);
                foreach (var old in oldFiles)
                {
                    old.Delete();
                }
            }
            catch (Exception ex)
            {
                EngineLogger.Warn("Serialization", $"Autosave snapshot write warning: {ex.Message}");
            }
        }
    }

    public static (SceneDocument Scene, bool RecoveredFromBackup) LoadSceneWithRecovery(string scenePath, string? autosaveDirectory = null)
    {
        var primary = TryDeserialize(scenePath);
        if (primary is not null) return (primary, false);

        var backup = TryDeserialize(scenePath + ".bak");
        if (backup is not null)
        {
            EngineLogger.Warn("Serialization", $"Primary scene '{scenePath}' was missing or corrupted; recovered from .bak.");
            return (backup, true);
        }

        if (!string.IsNullOrWhiteSpace(autosaveDirectory) && Directory.Exists(autosaveDirectory))
        {
            var latestAutosave = new DirectoryInfo(autosaveDirectory)
                .GetFiles("*.autosave.json")
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latestAutosave is not null)
            {
                var recovered = TryDeserialize(latestAutosave.FullName);
                if (recovered is not null)
                {
                    EngineLogger.Warn("Serialization", $"Recovered scene from autosave '{latestAutosave.Name}'.");
                    return (recovered, true);
                }
            }
        }

        EngineLogger.Warn("Serialization", $"No valid scene found at '{scenePath}'; creating fresh Main Scene.");
        return (new SceneDocument { Name = "Main Scene" }, false);
    }

    private static SceneDocument? TryDeserialize(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var json = File.ReadAllText(path);
            var doc = JsonSerializer.Deserialize<SceneDocument>(json, EngineJsonOptions.Default);
            if (doc is null || doc.Entities is null || doc.Camera is null) return null;
            return doc;
        }
        catch (Exception ex)
        {
            EngineLogger.Warn("Serialization", $"Could not load scene '{path}': {ex.Message}");
            return null;
        }
    }
}
