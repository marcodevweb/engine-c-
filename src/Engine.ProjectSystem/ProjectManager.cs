using System.Diagnostics;
using Engine.Core;
using Engine.Scene;
using Engine.Serialization;

namespace Engine.ProjectSystem;

public sealed record ProjectSummary(
    string Id,
    string Name,
    string ProjectDirectory,
    string ProjectFilePath,
    DateTime LastModifiedUtc,
    bool HasThumbnail,
    string? ThumbnailDataUrl,
    bool IsValid
);

public sealed record ProjectValidationResult(
    bool IsValid,
    string? ErrorMessage,
    string FinalDirectory
);

public sealed record LoadedProject(
    EngineProjectFile Metadata,
    string ProjectDirectory,
    string ProjectFilePath,
    string SceneFilePath,
    string ThumbnailFilePath,
    string AutosaveDirectory,
    ProjectSettingsData Settings,
    EditorLayoutSettings EditorLayout,
    SceneDocument Scene,
    bool RecoveredFromBackup
);

public sealed class ProjectManager
{
    private static readonly HashSet<string> ReservedWindowsNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
    };

    private readonly ProjectCatalog _catalog;

    public ProjectManager(ProjectCatalog? catalog = null)
    {
        _catalog = catalog ?? new ProjectCatalog();
    }

    public ProjectValidationResult ValidateNewProject(string name, string parentLocation)
    {
        var trimmedName = (name ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmedName))
        {
            return new ProjectValidationResult(false, "O nome do game não pode estar vazio.", string.Empty);
        }

        if (trimmedName.Length > 64)
        {
            return new ProjectValidationResult(false, "O nome do game deve ter no máximo 64 caracteres.", string.Empty);
        }

        var invalidFileChars = Path.GetInvalidFileNameChars();
        if (trimmedName.IndexOfAny(invalidFileChars) >= 0 || trimmedName.Contains('.') && trimmedName.Trim('.').Length == 0)
        {
            return new ProjectValidationResult(false, "O nome contém caracteres inválidos para pastas do Windows.", string.Empty);
        }

        if (ReservedWindowsNames.Contains(trimmedName))
        {
            return new ProjectValidationResult(false, "Esse nome é reservado pelo sistema operacional.", string.Empty);
        }

        if (string.IsNullOrWhiteSpace(parentLocation))
        {
            return new ProjectValidationResult(false, "Selecione uma localização válida para o projeto.", string.Empty);
        }

        string fullParent;
        try
        {
            fullParent = Path.GetFullPath(parentLocation.Trim());
        }
        catch
        {
            return new ProjectValidationResult(false, "O caminho de localização informado é inválido.", string.Empty);
        }

        if (!Directory.Exists(fullParent))
        {
            return new ProjectValidationResult(false, "A pasta de localização selecionada não existe.", fullParent);
        }

        if (!HasWritePermission(fullParent))
        {
            return new ProjectValidationResult(false, "Sem permissão de escrita na pasta selecionada.", fullParent);
        }

        var finalDir = Path.Combine(fullParent, trimmedName);

        if (_catalog.ContainsProjectNameOrPath(trimmedName, finalDir))
        {
            return new ProjectValidationResult(false, "Já existe um projeto cadastrado com esse nome ou caminho.", finalDir);
        }

        if (Directory.Exists(finalDir))
        {
            bool hasProjectFile = Directory.EnumerateFiles(finalDir, "*.engineproject", SearchOption.TopDirectoryOnly).Any();
            bool hasEntries = Directory.EnumerateFileSystemEntries(finalDir).Any();
            if (hasProjectFile || hasEntries)
            {
                return new ProjectValidationResult(false, "A pasta de destino já existe e está ocupada por outros arquivos.", finalDir);
            }
        }

        return new ProjectValidationResult(true, null, finalDir);
    }

    public LoadedProject CreateProject(string name, string parentLocation)
    {
        var validation = ValidateNewProject(name, parentLocation);
        if (!validation.IsValid)
        {
            throw new InvalidOperationException(validation.ErrorMessage ?? "Parâmetros de projeto inválidos.");
        }

        var trimmedName = name.Trim();
        var projectDir = validation.FinalDirectory;

        Directory.CreateDirectory(projectDir);
        Directory.CreateDirectory(Path.Combine(projectDir, "Assets", "Models"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Assets", "Materials"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Assets", "Textures"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Assets", "Audio"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Assets", "Shaders"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Scenes"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Settings"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Cache"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Autosaves"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Thumbnails"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Logs"));

        var now = DateTime.UtcNow;
        var projectFile = new EngineProjectFile
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = trimmedName,
            FormatVersion = EngineVersion.ProjectFormatVersion,
            EngineVersionCreated = EngineVersion.Version,
            CreatedUtc = now,
            LastModifiedUtc = now,
            MainSceneRelativePath = "Scenes/Main.scene.json",
            ThumbnailRelativePath = "Thumbnails/ProjectPreview.png",
            Settings = new ProjectSettingsData()
        };

        var projectFilePath = Path.Combine(projectDir, $"{trimmedName}.engineproject");
        var scenePath = Path.Combine(projectDir, "Scenes", "Main.scene.json");
        var projectSettingsPath = Path.Combine(projectDir, "Settings", "ProjectSettings.json");
        var editorSettingsPath = Path.Combine(projectDir, "Settings", "EditorSettings.json");
        var thumbnailPath = Path.Combine(projectDir, "Thumbnails", "ProjectPreview.png");
        var autosaveDir = Path.Combine(projectDir, "Autosaves");

        var initialScene = new SceneDocument
        {
            FormatVersion = EngineVersion.SceneFormatVersion,
            Name = "Cena Principal",
            Camera = new SceneCameraState()
        };
        SceneEnvironmentHelper.EnsureEnvironmentEntities(initialScene);

        var editorLayout = new EditorLayoutSettings();

        ProjectFileSerializer.Save(projectFilePath, projectFile);
        ProjectFileSerializer.Save(projectSettingsPath, projectFile.Settings);
        ProjectFileSerializer.Save(editorSettingsPath, editorLayout);
        SceneSerializer.SaveScene(scenePath, initialScene, autosaveDir);

        _catalog.AddOrUpdate(projectFile, projectFilePath);
        EngineLogger.Info("ProjectSystem", $"Created new project '{trimmedName}' at '{projectDir}'.");

        return new LoadedProject(
            projectFile,
            projectDir,
            projectFilePath,
            scenePath,
            thumbnailPath,
            autosaveDir,
            projectFile.Settings,
            editorLayout,
            initialScene,
            false);
    }

    public LoadedProject OpenProject(string projectFilePath)
    {
        var fullFile = Path.GetFullPath(projectFilePath);
        if (!File.Exists(fullFile))
        {
            throw new FileNotFoundException($"Arquivo de projeto não encontrado: {fullFile}");
        }

        var metadata = ProjectFileSerializer.TryLoad<EngineProjectFile>(fullFile)
            ?? throw new InvalidDataException($"O arquivo '{fullFile}' está corrompido ou em formato inválido.");

        var projectDir = Path.GetDirectoryName(fullFile)!;
        var scenePath = Path.GetFullPath(Path.Combine(projectDir, metadata.MainSceneRelativePath.Replace('/', Path.DirectorySeparatorChar)));
        var thumbPath = Path.GetFullPath(Path.Combine(projectDir, metadata.ThumbnailRelativePath.Replace('/', Path.DirectorySeparatorChar)));
        var autosaveDir = Path.Combine(projectDir, "Autosaves");
        var projectSettingsPath = Path.Combine(projectDir, "Settings", "ProjectSettings.json");
        var editorSettingsPath = Path.Combine(projectDir, "Settings", "EditorSettings.json");

        Directory.CreateDirectory(Path.Combine(projectDir, "Assets"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Scenes"));
        Directory.CreateDirectory(Path.Combine(projectDir, "Settings"));
        Directory.CreateDirectory(autosaveDir);
        Directory.CreateDirectory(Path.Combine(projectDir, "Thumbnails"));

        var settings = ProjectFileSerializer.TryLoad<ProjectSettingsData>(projectSettingsPath) ?? metadata.Settings ?? new ProjectSettingsData();
        var editorLayout = ProjectFileSerializer.TryLoad<EditorLayoutSettings>(editorSettingsPath) ?? new EditorLayoutSettings();
        var (scene, recovered) = SceneSerializer.LoadSceneWithRecovery(scenePath, autosaveDir);
        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);

        metadata.LastModifiedUtc = DateTime.UtcNow;
        ProjectFileSerializer.Save(fullFile, metadata);
        _catalog.AddOrUpdate(metadata, fullFile);

        EngineLogger.Info("ProjectSystem", $"Opened project '{metadata.Name}' ({projectDir}), recovered={recovered}.");

        return new LoadedProject(
            metadata,
            projectDir,
            fullFile,
            scenePath,
            thumbPath,
            autosaveDir,
            settings,
            editorLayout,
            scene,
            recovered);
    }

    public void SaveProject(LoadedProject project)
    {
        project.Metadata.LastModifiedUtc = DateTime.UtcNow;
        project.Metadata.Settings = project.Settings;

        ProjectFileSerializer.Save(project.ProjectFilePath, project.Metadata);
        ProjectFileSerializer.Save(Path.Combine(project.ProjectDirectory, "Settings", "ProjectSettings.json"), project.Settings);
        ProjectFileSerializer.Save(Path.Combine(project.ProjectDirectory, "Settings", "EditorSettings.json"), project.EditorLayout);
        SceneSerializer.SaveScene(project.SceneFilePath, project.Scene, project.AutosaveDirectory);

        _catalog.AddOrUpdate(project.Metadata, project.ProjectFilePath);
    }

    public IReadOnlyList<ProjectSummary> ListRecentProjects()
    {
        var entries = _catalog.LoadEntries();
        var result = new List<ProjectSummary>();

        foreach (var entry in entries)
        {
            if (!File.Exists(entry.ProjectFilePath))
            {
                continue;
            }

            var meta = ProjectFileSerializer.TryLoad<EngineProjectFile>(entry.ProjectFilePath);
            var name = meta?.Name ?? entry.Name;
            var lastMod = meta?.LastModifiedUtc ?? entry.LastModifiedUtc;
            var thumbRel = meta?.ThumbnailRelativePath ?? "Thumbnails/ProjectPreview.png";
            var thumbFull = Path.Combine(entry.ProjectDirectory, thumbRel.Replace('/', Path.DirectorySeparatorChar));

            string? thumbDataUrl = null;
            bool hasThumb = false;
            if (File.Exists(thumbFull))
            {
                try
                {
                    var bytes = File.ReadAllBytes(thumbFull);
                    if (bytes.Length > 0)
                    {
                        thumbDataUrl = "data:image/png;base64," + Convert.ToBase64String(bytes);
                        hasThumb = true;
                    }
                }
                catch
                {
                    hasThumb = false;
                }
            }

            result.Add(new ProjectSummary(
                entry.Id,
                name,
                entry.ProjectDirectory,
                entry.ProjectFilePath,
                lastMod,
                hasThumb,
                thumbDataUrl,
                meta is not null));
        }

        return result;
    }

    public void RemoveFromRecent(string projectIdOrPath)
    {
        _catalog.Remove(projectIdOrPath);
        EngineLogger.Info("ProjectSystem", $"Removed '{projectIdOrPath}' from recent catalog (files preserved).");
    }

    public void OpenInExplorer(string directoryPath)
    {
        if (Directory.Exists(directoryPath))
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{directoryPath}\"",
                UseShellExecute = true
            });
        }
    }

    private static bool HasWritePermission(string directoryPath)
    {
        try
        {
            var probe = Path.Combine(directoryPath, $".write_probe_{Guid.NewGuid():N}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
