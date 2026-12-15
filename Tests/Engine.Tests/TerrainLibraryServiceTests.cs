using Engine.Assets;
using Xunit;

namespace Engine.Tests;

public sealed class TerrainLibraryServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "TerrainLibraryTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Catalog_ContainsOnlyTheElevenOfficialHeightmapsAndOfficialLinks()
    {
        var service = new TerrainLibraryService(_root);
        var entries = service.List();

        Assert.Equal(11, entries.Count);
        Assert.All(entries, item =>
        {
            Assert.StartsWith("https://www.motionforgepictures.com/", item.SourceUrl);
            Assert.StartsWith("https://www.motionforgepictures.com/", item.DownloadUrl);
            Assert.StartsWith("https://www.motionforgepictures.com/wp-content/uploads/", item.ThumbnailUrl);
            Assert.Null(item.DownloadBytes);
            Assert.Equal("CC0 1.0 Universal (as stated by source)", item.License);
            Assert.False(string.IsNullOrWhiteSpace(item.DriveFileId), $"Google Drive file ID missing for {item.Id}.");
        });
        Assert.Equal(entries.Count, entries.Select(item => item.DriveFileId).Distinct(StringComparer.Ordinal).Count());
        Assert.Contains(entries, item => item.Id == "grand-mountain-4k" && item.Resolution == 4096);
        Assert.Contains(entries, item => item.Id == "canyon-river-4k" && item.ComplementaryMaps.Any(m => m.Contains("River masks")));
    }

    [Fact]
    public async Task DownloadAsync_ReturnsInstalledHeightmapWithoutStartingAnotherDownload()
    {
        var service = new TerrainLibraryService(_root);
        string installDirectory = Path.Combine(_root, "Installed", "landscape-16k");
        Directory.CreateDirectory(installDirectory);
        string heightmapPath = Path.Combine(installDirectory, "Height Map.exr");
        await File.WriteAllBytesAsync(heightmapPath, [1, 2, 3, 4]);
        await File.WriteAllTextAsync(Path.Combine(installDirectory, "terrain.json"),
            "{\"heightmap\":\"Height Map.exr\"}");

        var result = await service.DownloadAsync("landscape-16k", null, CancellationToken.None);

        Assert.True(result.Installed);
        Assert.Equal(heightmapPath, result.HeightmapPath);
        Assert.Null(result.Error);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }
}
