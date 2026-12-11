using Engine.ProjectSystem;
using Xunit;

namespace Engine.Tests;

public sealed class ProjectSystemTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "EngineCSharpTests_" + Guid.NewGuid().ToString("N"));
    private readonly ProjectCatalog _catalog;
    private readonly ProjectManager _manager;

    public ProjectSystemTests()
    {
        Directory.CreateDirectory(_tempRoot);
        _catalog = new ProjectCatalog(Path.Combine(_tempRoot, "catalog.json"));
        _manager = new ProjectManager(_catalog);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("CON")]
    [InlineData("Game<Test>")]
    [InlineData("Game|Test")]
    public void ValidateNewProject_RejectsInvalidNames(string invalidName)
    {
        var result = _manager.ValidateNewProject(invalidName, _tempRoot);
        Assert.False(result.IsValid);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public void ValidateNewProject_RejectsNonExistentParentDirectory()
    {
        var missing = Path.Combine(_tempRoot, "DoesNotExist_XYZ");
        var result = _manager.ValidateNewProject("Teste Engine", missing);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void CreateProject_CreatesCompleteFolderStructureAndPreventsDuplicates()
    {
        var loaded = _manager.CreateProject("Teste Engine", _tempRoot);

        Assert.True(File.Exists(loaded.ProjectFilePath));
        Assert.True(File.Exists(loaded.SceneFilePath));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Assets", "Models")));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Assets", "Materials")));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Assets", "Textures")));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Assets", "Audio")));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Assets", "Shaders")));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Settings")));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Cache")));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Autosaves")));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Thumbnails")));
        Assert.True(Directory.Exists(Path.Combine(loaded.ProjectDirectory, "Logs")));

        // Duplicate name in same parent must be rejected
        var dup = _manager.ValidateNewProject("Teste Engine", _tempRoot);
        Assert.False(dup.IsValid);
    }

    [Fact]
    public void RemoveFromRecent_KeepsProjectFilesOnDisk()
    {
        var loaded = _manager.CreateProject("KeepFilesGame", _tempRoot);
        Assert.Single(_manager.ListRecentProjects());

        _manager.RemoveFromRecent(loaded.Metadata.Id);
        Assert.Empty(_manager.ListRecentProjects());
        Assert.True(File.Exists(loaded.ProjectFilePath));
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }
}
