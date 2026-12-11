using System.Numerics;
using Engine.Graphics;
using Engine.Scene;

namespace Engine.Terrain;

public sealed record TerrainCreationRequest(
    string Name,
    float WidthMeters,
    float LengthMeters,
    int Resolution,
    float MaxHeightMeters,
    string MaterialName,
    float TileSizeMeters = 8.0f,
    bool AllowChunkedHighResolution = false
);

public sealed record TerrainEstimate(
    long VertexCount,
    long TriangleCount,
    long EstimatedMemoryBytes,
    bool IsValid,
    string? ValidationError,
    long EstimatedRamBytes = 0,
    int ChunkCount = 1
);

public static class TerrainGenerator
{
    public const int MinResolution = 9;
    public const int MaxResolution = 1025;
    public const int MaxChunkedResolution = 4097;
    public const float MinDimensionMeters = 10f;
    public const float MaxDimensionMeters = 16000f;
    public const float MaxAllowedHeightMeters = 4000f;
    public const long MaxSafeVertices = 1_100_000;
    public const long MaxSafeChunkedVertices = 16_800_000;

    public static TerrainEstimate ValidateAndEstimate(TerrainCreationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            return new TerrainEstimate(0, 0, 0, false, "Informe um nome para o terreno.");
        }

        if (request.WidthMeters < MinDimensionMeters || request.WidthMeters > MaxDimensionMeters)
        {
            return new TerrainEstimate(0, 0, 0, false, $"Largura deve estar entre {MinDimensionMeters} m e {MaxDimensionMeters} m.");
        }

        if (request.LengthMeters < MinDimensionMeters || request.LengthMeters > MaxDimensionMeters)
        {
            return new TerrainEstimate(0, 0, 0, false, $"Comprimento deve estar entre {MinDimensionMeters} m e {MaxDimensionMeters} m.");
        }

        int allowedMaxRes = request.AllowChunkedHighResolution ? MaxChunkedResolution : MaxResolution;
        if (request.Resolution < MinResolution || request.Resolution > allowedMaxRes)
        {
            return new TerrainEstimate(0, 0, 0, false, $"Resolução deve estar entre {MinResolution} e {allowedMaxRes}.");
        }

        if (request.MaxHeightMeters < 1f || request.MaxHeightMeters > MaxAllowedHeightMeters)
        {
            return new TerrainEstimate(0, 0, 0, false, $"Altura máxima deve estar entre 1 m e {MaxAllowedHeightMeters} m.");
        }

        long res = request.Resolution;
        long vertices = res * res;
        long triangles = (res - 1) * (res - 1) * 2;
        long vertexBytes = vertices * VertexPositionNormalUv.StrideInBytes;
        long indexBytes = triangles * 3 * sizeof(uint);
        long totalBytes = vertexBytes + indexBytes;
        long ramBytes = vertices * 16L;

        int chunksPerAxis = request.AllowChunkedHighResolution
            ? Math.Max(1, ((int)(res - 1) + 64 - 1) / 64)
            : 1;

        long safeVerts = request.AllowChunkedHighResolution ? MaxSafeChunkedVertices : MaxSafeVertices;
        if (vertices > safeVerts)
        {
            return new TerrainEstimate(vertices, triangles, totalBytes, false, "Resolução excede o limite seguro de memória da GPU.", ramBytes, chunksPerAxis * chunksPerAxis);
        }

        return new TerrainEstimate(vertices, triangles, totalBytes, true, null, ramBytes, chunksPerAxis * chunksPerAxis);
    }

    /// <summary>
    /// Generates a flat terrain mesh centered on (0, 0, 0) on the XZ plane with +Y up.
    /// 1 unit = 1 meter.
    /// </summary>
    public static MeshData GenerateFlatMesh(string meshId, TerrainComponentData data, long revision = 1)
    {
        int res = Math.Clamp(data.Resolution, MinResolution, MaxResolution);
        float width = Math.Clamp(data.WidthMeters, MinDimensionMeters, MaxDimensionMeters);
        float length = Math.Clamp(data.LengthMeters, MinDimensionMeters, MaxDimensionMeters);

        int vertexCount = res * res;
        int quadCount = (res - 1) * (res - 1);
        var vertices = new VertexPositionNormalUv[vertexCount];
        var indices = new uint[quadCount * 6];

        float halfW = width * 0.5f;
        float halfL = length * 0.5f;
        float stepX = width / (res - 1);
        float stepZ = length / (res - 1);
        var up = Vector3.UnitY;

        int v = 0;
        for (int z = 0; z < res; z++)
        {
            float pz = -halfL + z * stepZ;
            float vCoord = (float)z / (res - 1);
            for (int x = 0; x < res; x++)
            {
                float px = -halfW + x * stepX;
                float uCoord = (float)x / (res - 1);
                vertices[v++] = new VertexPositionNormalUv(
                    new Vector3(px, 0f, pz),
                    up,
                    new Vector2(uCoord, vCoord)
                );
            }
        }

        int idx = 0;
        for (int z = 0; z < res - 1; z++)
        {
            for (int x = 0; x < res - 1; x++)
            {
                uint i0 = (uint)(z * res + x);
                uint i1 = i0 + 1;
                uint i2 = (uint)((z + 1) * res + x);
                uint i3 = i2 + 1;

                // Counter-clockwise winding for +Y normal in Right-Handed coordinates
                indices[idx++] = i0;
                indices[idx++] = i2;
                indices[idx++] = i1;

                indices[idx++] = i1;
                indices[idx++] = i2;
                indices[idx++] = i3;
            }
        }

        return new MeshData
        {
            Id = meshId,
            Vertices = vertices,
            Indices = indices,
            BoundsMin = new Vector3(-halfW, 0f, -halfL),
            BoundsMax = new Vector3(halfW, 0f, halfL),
            Revision = revision
        };
    }
}
