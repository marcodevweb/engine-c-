using System.Numerics;

namespace Engine.Graphics;

public sealed record MeshSubmesh(
    int StartIndex,
    int IndexCount,
    int MaterialSlotIndex,
    string Name,
    TerrainMaterialParams? DefaultMaterial = null);

public sealed class MeshData
{
    public required string Id { get; init; }
    public required VertexPositionNormalUv[] Vertices { get; init; }
    public required uint[] Indices { get; init; }
    public IReadOnlyList<MeshSubmesh>? Submeshes { get; init; }
    public Vector3 BoundsMin { get; init; }
    public Vector3 BoundsMax { get; init; }
    public long Revision { get; set; } = 1;
}
