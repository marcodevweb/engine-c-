using System.Numerics;
using Engine.Scene;
using Engine.Serialization;
using Xunit;

namespace Engine.Tests;

public sealed class SerializationAndAutosaveTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "EngineSerTests_" + Guid.NewGuid().ToString("N"));

    public SerializationAndAutosaveTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void SceneSerializer_RecoversFromCorruptedPrimaryFileUsingBackup()
    {
        var scenePath = Path.Combine(_tempRoot, "Main.scene.json");
        var autosaveDir = Path.Combine(_tempRoot, "Autosaves");

        var doc1 = new SceneDocument
        {
            Name = "Main Scene",
            Camera = new SceneCameraState { Position = new Vector3(10f, 25f, 40f), YawDegrees = -45f }
        };
        SceneSerializer.SaveScene(scenePath, doc1, autosaveDir);

        // Second save creates .bak from doc1 and writes doc2
        var doc2 = new SceneDocument
        {
            Name = "Main Scene",
            Camera = new SceneCameraState { Position = new Vector3(111f, 222f, 333f), YawDegrees = -90f },
            Entities =
            {
                new SceneEntity
                {
                    Id = "ter-1",
                    Name = "Terreno Principal",
                    Kind = EntityKind.Terrain,
                    Terrain = new TerrainComponentData { WidthMeters = 2000f, LengthMeters = 2000f, Resolution = 257 }
                }
            }
        };
        SceneSerializer.SaveScene(scenePath, doc2, autosaveDir);

        // Corrupt the primary file
        File.WriteAllText(scenePath, "{ CORRUPTED JSON !!!");

        var (recovered, fromBackup) = SceneSerializer.LoadSceneWithRecovery(scenePath, autosaveDir);

        Assert.True(fromBackup);
        Assert.Equal(new Vector3(10f, 25f, 40f), recovered.Camera.Position);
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
