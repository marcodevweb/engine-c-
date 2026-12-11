using System.Numerics;

namespace Engine.Graphics;

public sealed class MeshData
{
    public required string Id { get; init; }
    public required VertexPositionNormalUv[] Vertices { get; init; }
    public required uint[] Indices { get; init; }
    public Vector3 BoundsMin { get; init; }
    public Vector3 BoundsMax { get; init; }
    public long Revision { get; set; } = 1;
}
