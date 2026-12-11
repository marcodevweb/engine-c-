using System.Numerics;
using Engine.Scene;
using Engine.Terrain;
using Xunit;

namespace Engine.Tests;

public sealed class TerrainGeneratorTests
{
    [Fact]
    public void ValidateAndEstimate_2KmBy2Km129_ReturnsExactCounts()
    {
        var req = new TerrainCreationRequest("Terrain", 2000f, 2000f, 129, 120f, "Checkerboard Procedural", 8f);
        var est = TerrainGenerator.ValidateAndEstimate(req);

        Assert.True(est.IsValid);
        Assert.Equal(129L * 129L, est.VertexCount);
        Assert.Equal(128L * 128L * 2L, est.TriangleCount);
        Assert.True(est.EstimatedMemoryBytes > 0);
    }

    [Fact]
    public void ValidateAndEstimate_RejectsExcessiveResolution()
    {
        var req = new TerrainCreationRequest("Huge", 2000f, 2000f, 2049, 120f, "Checkerboard Procedural");
        var est = TerrainGenerator.ValidateAndEstimate(req);
        Assert.False(est.IsValid);
    }

    [Fact]
    public void GenerateFlatMesh_ProducesCenteredMeterScaleMeshWithUpNormals()
    {
        var data = new TerrainComponentData
        {
            WidthMeters = 2000f,
            LengthMeters = 1000f,
            Resolution = 65
        };

        var mesh = TerrainGenerator.GenerateFlatMesh("t1", data);

        Assert.Equal(65 * 65, mesh.Vertices.Length);
        Assert.Equal(64 * 64 * 6, mesh.Indices.Length);
        Assert.Equal(new Vector3(-1000f, 0f, -500f), mesh.BoundsMin);
        Assert.Equal(new Vector3(1000f, 0f, 500f), mesh.BoundsMax);
        Assert.Equal(Vector3.UnitY, mesh.Vertices[0].Normal);
        Assert.Equal(new Vector2(0f, 0f), mesh.Vertices[0].TexCoord);
        Assert.Equal(new Vector2(1f, 1f), mesh.Vertices[^1].TexCoord);
    }
}
