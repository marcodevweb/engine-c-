using System.Numerics;
using Engine.Terrain;
using Xunit;

namespace Engine.Tests;

public sealed class TerrainCoverageAuditTests
{
    private static TerrainData CreateSampleTerrain(int resolution = 513, float size = 2000f)
    {
        var hm = new TerrainHeightmap(resolution, size, size, -200f, 400f);
        for (int gz = 0; gz < resolution; gz++)
        {
            for (int gx = 0; gx < resolution; gx++)
            {
                hm.GridToWorld(gx, gz, out float wx, out float wz);
                hm.Heights[gz * resolution + gx] =
                    MathF.Sin(wx * 0.012f) * 18f + MathF.Cos(wz * 0.015f) * 14f;
            }
        }
        return new TerrainData("audit-terrain", hm);
    }

    [Fact]
    public void BuildMesh_HasValidIndices_ZeroDegenerateTriangles_AndUpwardCoreNormals()
    {
        var terrain = CreateSampleTerrain();
        for (int cz = 0; cz < terrain.ChunkCountZ; cz++)
        {
            for (int cx = 0; cx < terrain.ChunkCountX; cx++)
            {
                var chunk = terrain.Chunks[cz, cx];
                for (int lod = 0; lod <= 3; lod++)
                {
                    var mesh = chunk.BuildMesh(terrain.Heightmap, lod, 1);
                    Assert.Equal(0, mesh.Indices.Length % 3);
                    int cellsX = (chunk.EndX - chunk.StartX) / (1 << lod);
                    int cellsZ = (chunk.EndZ - chunk.StartZ) / (1 << lod);
                    int coreTriCount = cellsX * cellsZ * 2;

                    for (int t = 0; t < mesh.Indices.Length / 3; t++)
                    {
                        uint i0 = mesh.Indices[t * 3 + 0];
                        uint i1 = mesh.Indices[t * 3 + 1];
                        uint i2 = mesh.Indices[t * 3 + 2];

                        Assert.True(i0 < mesh.Vertices.Length);
                        Assert.True(i1 < mesh.Vertices.Length);
                        Assert.True(i2 < mesh.Vertices.Length);

                        Vector3 p0 = mesh.Vertices[i0].Position;
                        Vector3 p1 = mesh.Vertices[i1].Position;
                        Vector3 p2 = mesh.Vertices[i2].Position;
                        // CCW winding with FrontCounterClockwise=true in RH: (p1 - p0) x (p2 - p0) points outward.
                        Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
                        Assert.True(cross.LengthSquared() > 1e-8f, $"Degenerate triangle {t} at chunk ({cx},{cz}) LOD {lod}");

                        if (t < coreTriCount)
                        {
                            Assert.True(cross.Y > 0f, $"Core triangle {t} inverted at chunk ({cx},{cz}) LOD {lod}: cross={cross}");
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void AdjacentEqualLodChunks_ShareExactBoundaryCoordinates()
    {
        var terrain = CreateSampleTerrain();
        for (int cz = 0; cz < terrain.ChunkCountZ - 1; cz++)
        {
            for (int cx = 0; cx < terrain.ChunkCountX - 1; cx++)
            {
                var c = terrain.Chunks[cz, cx];
                var right = terrain.Chunks[cz, cx + 1];
                var bottom = terrain.Chunks[cz + 1, cx];

                var mC = c.BuildMesh(terrain.Heightmap, 0, 1);
                var mR = right.BuildMesh(terrain.Heightmap, 0, 1);
                var mB = bottom.BuildMesh(terrain.Heightmap, 0, 1);

                int vx = (c.EndX - c.StartX) + 1;
                int vz = (c.EndZ - c.StartZ) + 1;

                for (int kz = 0; kz < vz; kz++)
                {
                    Vector3 pRightEdge = mC.Vertices[kz * vx + (vx - 1)].Position;
                    Vector3 pNeighborLeft = mR.Vertices[kz * vx].Position;
                    Assert.Equal(pRightEdge, pNeighborLeft);
                }

                for (int kx = 0; kx < vx; kx++)
                {
                    Vector3 pBottomEdge = mC.Vertices[(vz - 1) * vx + kx].Position;
                    Vector3 pNeighborTop = mB.Vertices[kx].Position;
                    Assert.Equal(pBottomEdge, pNeighborTop);
                }
            }
        }
    }

    [Fact]
    public void InteriorSkirts_FaceOutwardFromChunk_InRightHandedFrontCcwConvention()
    {
        var terrain = CreateSampleTerrain(resolution: 257, size: 1000f);
        // Interior chunk (1,1) has all 4 interior skirts
        var ch = terrain.Chunks[1, 1];
        var mesh = ch.BuildMesh(terrain.Heightmap, 0, 1);

        int cellsX = ch.EndX - ch.StartX;
        int cellsZ = ch.EndZ - ch.StartZ;
        int coreTriCount = cellsX * cellsZ * 2;
        int topTris = cellsX * 2;
        int bottomTris = cellsX * 2;
        int leftTris = cellsZ * 2;
        int rightTris = cellsZ * 2;

        Assert.Equal(coreTriCount + topTris + bottomTris + leftTris + rightTris, mesh.Indices.Length / 3);

        void AssertSkirtNormal(int triStart, int triCount, Func<Vector3, bool> check, string edgeName)
        {
            for (int t = triStart; t < triStart + triCount; t++)
            {
                Vector3 p0 = mesh.Vertices[mesh.Indices[t * 3 + 0]].Position;
                Vector3 p1 = mesh.Vertices[mesh.Indices[t * 3 + 1]].Position;
                Vector3 p2 = mesh.Vertices[mesh.Indices[t * 3 + 2]].Position;
                Vector3 n = Vector3.Cross(p1 - p0, p2 - p0);
                Assert.True(check(n), $"{edgeName} skirt tri {t} normal={n} faces inward instead of outward!");
            }
        }

        int offset = coreTriCount;
        AssertSkirtNormal(offset, topTris, n => n.Z < -1e-4f, "Top(-Z)");
        offset += topTris;
        AssertSkirtNormal(offset, bottomTris, n => n.Z > 1e-4f, "Bottom(+Z)");
        offset += bottomTris;
        AssertSkirtNormal(offset, leftTris, n => n.X < -1e-4f, "Left(-X)");
        offset += leftTris;
        AssertSkirtNormal(offset, rightTris, n => n.X > 1e-4f, "Right(+X)");
    }
}
