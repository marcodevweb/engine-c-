using Engine.Core;
using Engine.Serialization;

namespace Engine.ProjectSystem;

public sealed class CatalogEntry
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ProjectFilePath { get; set; } = string.Empty;
    public string ProjectDirectory { get; set; } = string.Empty;
    public DateTime LastModifiedUtc { get; set; }
}

public sealed class ProjectCatalogData
{
    public int FormatVersion { get; set; } = 1;
    public List<CatalogEntry> RecentProjects { get; set; } = new();
}

public sealed class ProjectCatalog
{
    private readonly string _catalogPath;

    public ProjectCatalog(string? catalogPath = null)
    {
        _catalogPath = catalogPath ?? Path.Combine(EnginePaths.RuntimeDirectory, "projects.catalog.json");
    }

    public List<CatalogEntry> LoadEntries()
    {
        var data = ProjectFileSerializer.TryLoad<ProjectCatalogData>(_catalogPath);
        if (data is null) return new List<CatalogEntry>();
        return data.RecentProjects
            .Where(e => !string.IsNullOrWhiteSpace(e.ProjectFilePath))
            .OrderByDescending(e => e.LastModifiedUtc)
            .ToList();
    }

    public void AddOrUpdate(EngineProjectFile project, string projectFilePath)
    {
        var entries = LoadEntries();
        var fullFile = Path.GetFullPath(projectFilePath);
        var fullDir = Path.GetDirectoryName(fullFile) ?? string.Empty;

        entries.RemoveAll(e =>
            string.Equals(e.Id, project.Id, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Path.GetFullPath(e.ProjectFilePath), fullFile, StringComparison.OrdinalIgnoreCase));

        entries.Insert(0, new CatalogEntry
        {
            Id = project.Id,
            Name = project.Name,
            ProjectFilePath = fullFile,
            ProjectDirectory = fullDir,
            LastModifiedUtc = project.LastModifiedUtc
        });

        SaveEntries(entries);
    }

    public void Remove(string idOrPath)
    {
        var entries = LoadEntries();
        entries.RemoveAll(e =>
            string.Equals(e.Id, idOrPath, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(e.ProjectFilePath, idOrPath, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(e.ProjectDirectory, idOrPath, StringComparison.OrdinalIgnoreCase));
        SaveEntries(entries);
    }

    public bool ContainsProjectNameOrPath(string name, string targetDirectory)
    {
        var fullTarget = Path.GetFullPath(targetDirectory);
        var entries = LoadEntries();
        return entries.Any(e =>
            (Directory.Exists(e.ProjectDirectory) &&
             string.Equals(Path.GetFullPath(e.ProjectDirectory), fullTarget, StringComparison.OrdinalIgnoreCase)) ||
            (File.Exists(e.ProjectFilePath) &&
             string.Equals(e.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase) &&
             string.Equals(Path.GetDirectoryName(Path.GetFullPath(e.ProjectDirectory)), Path.GetDirectoryName(fullTarget), StringComparison.OrdinalIgnoreCase)));
    }

    private void SaveEntries(List<CatalogEntry> entries)
    {
        var data = new ProjectCatalogData
        {
            FormatVersion = 1,
            RecentProjects = entries
        };
        ProjectFileSerializer.Save(_catalogPath, data);
    }
}
