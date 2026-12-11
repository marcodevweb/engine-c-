using System.Diagnostics;
using System.Numerics;
using Engine.Graphics;

namespace Engine.Terrain;

public sealed class TerrainChunk
{
    public int ChunkX { get; }
    public int ChunkZ { get; }
    public int StartX { get; }
    public int StartZ { get; }
    public int EndX { get; }
    public int EndZ { get; }
    public string MeshId { get; }

    public Vector3 BoundsMin { get; private set; }
    public Vector3 BoundsMax { get; private set; }
    public int CurrentLod { get; set; }
    public bool IsDirty { get; set; } = true;
    public long Revision { get; private set; }
    public int TriangleCount { get; private set; }

    public TerrainChunk(string terrainEntityId, int cx, int cz, int startX, int startZ, int endX, int endZ)
    {
        ChunkX = cx;
        ChunkZ = cz;
        StartX = startX;
        StartZ = startZ;
        EndX = endX;
        EndZ = endZ;
        MeshId = $"{terrainEntityId}__chunk_{cx}_{cz}";
    }

    public void UpdateBounds(TerrainHeightmap hm)
    {
        float minY = float.MaxValue;
        float maxY = float.MinValue;
        int res = hm.Resolution;

        for (int z = StartZ; z <= EndZ; z++)
        {
            int row = z * res;
            for (int x = StartX; x <= EndX; x++)
            {
                float h = hm.Heights[row + x];
                if (h < minY) minY = h;
                if (h > maxY) maxY = h;
            }
        }

        hm.GridToWorld(StartX, StartZ, out float minWx, out float minWz);
        hm.GridToWorld(EndX, EndZ, out float maxWx, out float maxWz);
        BoundsMin = new Vector3(minWx, minY + hm.WorldOffset.Y, minWz);
        BoundsMax = new Vector3(maxWx, maxY + hm.WorldOffset.Y, maxWz);
    }

    public int SelectLod(Vector3 cameraPos, float sseScale = 1.0f)
    {
        var center = (BoundsMin + BoundsMax) * 0.5f;
        var half = (BoundsMax - BoundsMin) * 0.5f;
        float dx = MathF.Max(MathF.Abs(cameraPos.X - center.X) - half.X, 0f);
        float dy = MathF.Max(MathF.Abs(cameraPos.Y - center.Y) - half.Y, 0f);
        float dz = MathF.Max(MathF.Abs(cameraPos.Z - center.Z) - half.Z, 0f);
        float dist = MathF.Sqrt(dx * dx + dy * dy + dz * dz);

        int span = Math.Max(EndX - StartX, EndZ - StartZ);
        if (span < 16) return 0;

        float d1 = 220f * sseScale;
        float d2 = 580f * sseScale;
        float d3 = 1250f * sseScale;

        if (dist < d1) return 0;
        if (dist < d2) return 1;
        if (dist < d3) return 2;
        return 3;
    }

    public bool IntersectsFrustum(ReadOnlySpan<Vector4> planes)
    {
        for (int i = 0; i < planes.Length; i++)
        {
            var p = planes[i];
            float px = p.X >= 0f ? BoundsMax.X : BoundsMin.X;
            float py = p.Y >= 0f ? BoundsMax.Y : BoundsMin.Y;
            float pz = p.Z >= 0f ? BoundsMax.Z : BoundsMin.Z;
            if (p.X * px + p.Y * py + p.Z * pz + p.W < -32.0f)
            {
                return false;
            }
        }
        return true;
    }

    public MeshData BuildMesh(TerrainHeightmap hm, int lod, long revision)
    {
        UpdateBounds(hm);

        int quadSpanX = EndX - StartX;
        int quadSpanZ = EndZ - StartZ;
        int step = 1 << Math.Clamp(lod, 0, 3);
        while (step > 1 && (quadSpanX % step != 0 || quadSpanZ % step != 0))
        {
            step >>= 1;
        }
        CurrentLod = step switch { 1 => 0, 2 => 1, 4 => 2, _ => 3 };

        int cellsX = Math.Max(1, quadSpanX / step);
        int cellsZ = Math.Max(1, quadSpanZ / step);
        int vxCount = cellsX + 1;
        int vzCount = cellsZ + 1;

        int coreVertCount = vxCount * vzCount;
        // Edge skirts prevent cracks/T-junction gaps between adjacent chunks at different LODs
        int skirtPerSide = (vxCount + vzCount) * 2;
        var vertices = new VertexPositionNormalUv[coreVertCount + skirtPerSide];

        int res = hm.Resolution;
        float invResMinus1 = 1f / Math.Max(res - 1, 1);

        int v = 0;
        for (int cz = 0; cz < vzCount; cz++)
        {
            int gz = Math.Min(StartZ + cz * step, EndZ);
            float vCoord = gz * invResMinus1;
            for (int cx = 0; cx < vxCount; cx++)
            {
                int gx = Math.Min(StartX + cx * step, EndX);
                float uCoord = gx * invResMinus1;

                // Local coords relative to terrain entity center (WorldOffset is applied by entity Transform or kept zero if centered)
                float lx = -hm.HalfWidth + gx * hm.StepX;
                float lz = -hm.HalfLength + gz * hm.StepZ;
                float ly = hm.Heights[gz * res + gx];
                var n = hm.ComputeGridNormal(gx, gz);
                var tRaw = Vector3.UnitX - n * Vector3.Dot(n, Vector3.UnitX);
                var tDir = tRaw.LengthSquared() > 1e-8f ? Vector3.Normalize(tRaw) : Vector3.UnitZ;
                vertices[v++] = new VertexPositionNormalUv(new Vector3(lx, ly, lz), n, new Vector2(uCoord, vCoord), null, new Vector4(tDir, -1f));
            }
        }

        int coreQuadCount = cellsX * cellsZ;
        int skirtQuadCount = cellsX * 2 + cellsZ * 2;
        var indices = new uint[(coreQuadCount + skirtQuadCount) * 6];
        int idx = 0;

        for (int cz = 0; cz < cellsZ; cz++)
        {
            for (int cx = 0; cx < cellsX; cx++)
            {
                uint i0 = (uint)(cz * vxCount + cx);
                uint i1 = i0 + 1;
                uint i2 = i0 + (uint)vxCount;
                uint i3 = i2 + 1;

                // Counter-clockwise +Y up winding matching TerrainGenerator
                indices[idx++] = i0;
                indices[idx++] = i2;
                indices[idx++] = i1;

                indices[idx++] = i1;
                indices[idx++] = i2;
                indices[idx++] = i3;
            }
        }

        float skirtDrop = Math.Max(hm.StepX * step * 2.5f, 3.0f);
        int sVert = coreVertCount;

        void AddSkirtEdge(Func<int, uint> topIdxFn, int count, bool flipWinding, bool clampStart, bool clampEnd)
        {
            int baseSv = sVert;
            for (int k = 0; k < count; k++)
            {
                var tv = vertices[topIdxFn(k)];
                float drop = ((k == 0 && clampStart) || (k == count - 1 && clampEnd)) ? 0.05f : skirtDrop;
                vertices[sVert++] = new VertexPositionNormalUv(
                    new Vector3(tv.Position.X, tv.Position.Y - drop, tv.Position.Z),
                    tv.Normal,
                    tv.TexCoord,
                    tv.LightmapUv,
                    tv.Tangent);
            }
            for (int k = 0; k < count - 1; k++)
            {
                uint t0 = topIdxFn(k);
                uint t1 = topIdxFn(k + 1);
                uint b0 = (uint)(baseSv + k);
                uint b1 = (uint)(baseSv + k + 1);
                if (!flipWinding)
                {
                    indices[idx++] = t0; indices[idx++] = b0; indices[idx++] = t1;
                    indices[idx++] = t1; indices[idx++] = b0; indices[idx++] = b1;
                }
                else
                {
                    indices[idx++] = t0; indices[idx++] = t1; indices[idx++] = b0;
                    indices[idx++] = t1; indices[idx++] = b1; indices[idx++] = b0;
                }
            }
        }

        // Skirts are a crack-hiding device for internal chunk boundaries. Extending
        // them below the outer terrain boundary creates visible triangular teeth in
        // silhouette captures and makes a finite terrain look torn. Keep skirts only
        // where a neighbouring chunk can expose a T-junction, and taper drop to 0 at
        // outer world edges so no vertical needle extends below the perimeter.
        // Flip winding so every skirt quad's CCW outward normal points away from the chunk interior
        // (+Z for bottom, -Z for top, -X for left, +X for right), preventing Back-face culling from
        // hiding the skirts at differing-LOD seams.
        bool onWestWorldEdge = StartX == 0;
        bool onEastWorldEdge = EndX == hm.Resolution - 1;
        bool onNorthWorldEdge = StartZ == 0;
        bool onSouthWorldEdge = EndZ == hm.Resolution - 1;

        if (StartZ > 0)
            AddSkirtEdge(k => (uint)k, vxCount, flipWinding: true, onWestWorldEdge, onEastWorldEdge);                               // Top edge (-Z)
        if (EndZ < hm.Resolution - 1)
            AddSkirtEdge(k => (uint)(cellsZ * vxCount + k), vxCount, flipWinding: false, onWestWorldEdge, onEastWorldEdge);         // Bottom edge (+Z)
        if (StartX > 0)
            AddSkirtEdge(k => (uint)(k * vxCount), vzCount, flipWinding: false, onNorthWorldEdge, onSouthWorldEdge);                 // Left edge (-X)
        if (EndX < hm.Resolution - 1)
            AddSkirtEdge(k => (uint)(k * vxCount + cellsX), vzCount, flipWinding: true, onNorthWorldEdge, onSouthWorldEdge);          // Right edge (+X)

        // Only interior edges emitted skirt indices. Trim the reserved capacity so
        // uninitialized slots cannot be interpreted as extra triangles.
        if (idx != indices.Length)
            Array.Resize(ref indices, idx);
        if (sVert != vertices.Length)
            Array.Resize(ref vertices, sVert);

        IsDirty = false;
        Revision = revision;
        TriangleCount = indices.Length / 3;

        return new MeshData
        {
            Id = MeshId,
            Vertices = vertices,
            Indices = indices,
            BoundsMin = BoundsMin,
            BoundsMax = BoundsMax,
            Revision = revision
        };
    }
}

/// <summary>
/// Manages chunked terrain hierarchy, partial dirty-region updates, LOD transitions, and frustum culling.
/// </summary>
public sealed class TerrainData
{
    public const int DefaultChunkQuads = 64; // 65x65 vertices per chunk

    public string EntityId { get; }
    public TerrainHeightmap Heightmap { get; private set; }
    public TerrainChunk[,] Chunks { get; private set; } = new TerrainChunk[0, 0];
    public int ChunkCountX { get; private set; }
    public int ChunkCountZ { get; private set; }
    public int ChunkSizeQuads { get; private set; }

    public TerrainDirtyRegion PendingGpuDirtyRegion = TerrainDirtyRegion.Empty;
    public TerrainDirtyRegion LastHighlightedDirtyRegion = TerrainDirtyRegion.Empty;
    public double LastChunkUpdateMs { get; private set; }
    public bool BakedLightingDirty { get; set; }

    private long _revision = 1;

    public TerrainData(string entityId, TerrainHeightmap heightmap, int chunkSizeQuads = DefaultChunkQuads)
    {
        EntityId = entityId;
        Heightmap = heightmap;
        ChunkSizeQuads = Math.Clamp(chunkSizeQuads, 16, 128);
        RebuildChunkGrid();
    }

    public void ReplaceHeightmap(TerrainHeightmap newHeightmap)
    {
        Heightmap = newHeightmap;
        RebuildChunkGrid();
    }

    public void UpdateAllBounds()
    {
        for (int cz = 0; cz < ChunkCountZ; cz++)
        {
            for (int cx = 0; cx < ChunkCountX; cx++)
            {
                Chunks[cz, cx].UpdateBounds(Heightmap);
            }
        }
    }

    public void RebuildChunkGrid()
    {
        int quads = Math.Max(Heightmap.Resolution - 1, 1);
        ChunkCountX = Math.Max(1, (quads + ChunkSizeQuads - 1) / ChunkSizeQuads);
        ChunkCountZ = Math.Max(1, (quads + ChunkSizeQuads - 1) / ChunkSizeQuads);
        Chunks = new TerrainChunk[ChunkCountZ, ChunkCountX];

        for (int cz = 0; cz < ChunkCountZ; cz++)
        {
            int sz = cz * ChunkSizeQuads;
            int ez = Math.Min(sz + ChunkSizeQuads, Heightmap.Resolution - 1);
            for (int cx = 0; cx < ChunkCountX; cx++)
            {
                int sx = cx * ChunkSizeQuads;
                int ex = Math.Min(sx + ChunkSizeQuads, Heightmap.Resolution - 1);
                var ch = new TerrainChunk(EntityId, cx, cz, sx, sz, ex, ez);
                ch.UpdateBounds(Heightmap);
                Chunks[cz, cx] = ch;
            }
        }
        PendingGpuDirtyRegion = new TerrainDirtyRegion { MinX = 0, MinZ = 0, MaxX = Heightmap.Resolution - 1, MaxZ = Heightmap.Resolution - 1, IsDirty = true };
        BakedLightingDirty = true;
    }

    public void MarkDirty(TerrainDirtyRegion region)
    {
        if (!region.IsDirty) return;
        region.Clamp(Heightmap.Resolution);

        // Expand +/-1 sample so cross-chunk boundary normals recalculate cleanly without seams
        int minX = Math.Max(0, region.MinX - 1);
        int minZ = Math.Max(0, region.MinZ - 1);
        int maxX = Math.Min(Heightmap.Resolution - 1, region.MaxX + 1);
        int maxZ = Math.Min(Heightmap.Resolution - 1, region.MaxZ + 1);

        PendingGpuDirtyRegion.ExpandRect(minX, minZ, maxX, maxZ);
        LastHighlightedDirtyRegion = PendingGpuDirtyRegion;
        BakedLightingDirty = true;

        int cMinX = Math.Clamp(minX / ChunkSizeQuads, 0, ChunkCountX - 1);
        int cMaxX = Math.Clamp(maxX / ChunkSizeQuads, 0, ChunkCountX - 1);
        int cMinZ = Math.Clamp(minZ / ChunkSizeQuads, 0, ChunkCountZ - 1);
        int cMaxZ = Math.Clamp(maxZ / ChunkSizeQuads, 0, ChunkCountZ - 1);

        for (int cz = cMinZ; cz <= cMaxZ; cz++)
        {
            for (int cx = cMinX; cx <= cMaxX; cx++)
            {
                Chunks[cz, cx].IsDirty = true;
                Chunks[cz, cx].UpdateBounds(Heightmap);
            }
        }
    }

    public void MarkAllDirty()
    {
        MarkDirty(new TerrainDirtyRegion
        {
            MinX = 0,
            MinZ = 0,
            MaxX = Heightmap.Resolution - 1,
            MaxZ = Heightmap.Resolution - 1,
            IsDirty = true
        });
    }

    /// <summary>
    /// Rebuilds only dirty chunks or chunks whose LOD changed based on camera distance, returning updated MeshData list.
    /// </summary>
    public List<MeshData> CollectChunkUpdates(Vector3 cameraPos, bool forceAll, float lodScale = 1.0f)
    {
        var sw = Stopwatch.StartNew();
        var updated = new List<MeshData>();
        var desiredLods = new int[ChunkCountZ, ChunkCountX];

        for (int cz = 0; cz < ChunkCountZ; cz++)
        {
            for (int cx = 0; cx < ChunkCountX; cx++)
            {
                var ch = Chunks[cz, cx];
                int desiredLod = ch.SelectLod(cameraPos, lodScale);
                // Keep the terrain's outer silhouette sampled from the source heightmap.
                // Coarse perimeter LODs turn the finite-world edge into long triangular
                // teeth; interior chunks retain the normal distance-based LOD policy.
                if (cx == 0 || cz == 0 || cx == ChunkCountX - 1 || cz == ChunkCountZ - 1)
                    desiredLod = 0;

                desiredLods[cz, cx] = desiredLod;
            }
        }

        // Keep adjacent chunks within one LOD level. Large independent jumps create
        // broad density boundaries and increase the height mismatch that skirts must
        // conceal. Relax coarse levels toward finer neighbours until the grid is balanced.
        bool changed;
        do
        {
            changed = false;
            for (int cz = 0; cz < ChunkCountZ; cz++)
            {
                for (int cx = 0; cx < ChunkCountX; cx++)
                {
                    if (cx + 1 < ChunkCountX)
                    {
                        int a = desiredLods[cz, cx];
                        int b = desiredLods[cz, cx + 1];
                        if (a > b + 1) { desiredLods[cz, cx] = b + 1; changed = true; }
                        else if (b > a + 1) { desiredLods[cz, cx + 1] = a + 1; changed = true; }
                    }
                    if (cz + 1 < ChunkCountZ)
                    {
                        int a = desiredLods[cz, cx];
                        int b = desiredLods[cz + 1, cx];
                        if (a > b + 1) { desiredLods[cz, cx] = b + 1; changed = true; }
                        else if (b > a + 1) { desiredLods[cz + 1, cx] = a + 1; changed = true; }
                    }
                }
            }
        } while (changed);

        for (int cz = 0; cz < ChunkCountZ; cz++)
        {
            for (int cx = 0; cx < ChunkCountX; cx++)
            {
                var ch = Chunks[cz, cx];
                int desiredLod = desiredLods[cz, cx];
                if (forceAll || ch.IsDirty || ch.CurrentLod != desiredLod)
                {
                    updated.Add(ch.BuildMesh(Heightmap, desiredLod, ++_revision));
                }
            }
        }

        PendingGpuDirtyRegion = TerrainDirtyRegion.Empty;
        sw.Stop();
        if (updated.Count > 0)
        {
            LastChunkUpdateMs = Math.Round(sw.Elapsed.TotalMilliseconds, 3);
        }
        return updated;
    }

    public IEnumerable<TerrainChunk> EnumerateChunks()
    {
        for (int cz = 0; cz < ChunkCountZ; cz++)
        {
            for (int cx = 0; cx < ChunkCountX; cx++)
            {
                yield return Chunks[cz, cx];
            }
        }
    }

    public TerrainStats ComputeStats(Vector3 cameraPos, ReadOnlySpan<Vector4> frustumPlanes, bool hasFrustum)
    {
        int total = ChunkCountX * ChunkCountZ;
        int visible = 0;
        long tris = 0;
        int l0 = 0, l1 = 0, l2 = 0, l3 = 0;

        foreach (var ch in EnumerateChunks())
        {
            if (hasFrustum && !ch.IntersectsFrustum(frustumPlanes)) continue;
            visible++;
            tris += ch.TriangleCount;
            switch (ch.CurrentLod)
            {
                case 0: l0++; break;
                case 1: l1++; break;
                case 2: l2++; break;
                default: l3++; break;
            }
        }

        long res = Heightmap.Resolution;
        long heightBytes = res * res * sizeof(float) * 4; // Heights + Original + Selection + Erosion
        long ramBytes = heightBytes + visible * (ChunkSizeQuads + 1L) * (ChunkSizeQuads + 1L) * 32L;
        long vramBytes = tris * 3L * sizeof(uint) + visible * (ChunkSizeQuads + 1L) * (ChunkSizeQuads + 1L) * 32L;

        int selCount = 0;
        float minY = float.MaxValue, maxY = float.MinValue;
        double sumY = 0;
        for (int i = 0; i < Heightmap.SelectionMask.Length; i++)
        {
            if (Heightmap.SelectionMask[i] > 0.05f)
            {
                selCount++;
                float h = Heightmap.Heights[i];
                if (h < minY) minY = h;
                if (h > maxY) maxY = h;
                sumY += h;
            }
        }
        if (selCount == 0) { minY = 0f; maxY = 0f; }
        float cellArea = Heightmap.StepX * Heightmap.StepZ;

        return new TerrainStats(
            total,
            visible,
            tris,
            l0, l1, l2, l3,
            LastChunkUpdateMs,
            ramBytes,
            vramBytes,
            selCount,
            selCount * cellArea,
            minY,
            maxY,
            selCount > 0 ? (float)(sumY / selCount) : 0f);
    }

    public static Vector4[] ExtractFrustumPlanes(Matrix4x4 viewProj)
    {
        var planes = new Vector4[6];
        // Left, Right, Bottom, Top, Near, Far (row-vector convention: clip = p * viewProj)
        planes[0] = NormalizePlane(new Vector4(viewProj.M14 + viewProj.M11, viewProj.M24 + viewProj.M21, viewProj.M34 + viewProj.M31, viewProj.M44 + viewProj.M41));
        planes[1] = NormalizePlane(new Vector4(viewProj.M14 - viewProj.M11, viewProj.M24 - viewProj.M21, viewProj.M34 - viewProj.M31, viewProj.M44 - viewProj.M41));
        planes[2] = NormalizePlane(new Vector4(viewProj.M14 + viewProj.M12, viewProj.M24 + viewProj.M22, viewProj.M34 + viewProj.M32, viewProj.M44 + viewProj.M42));
        planes[3] = NormalizePlane(new Vector4(viewProj.M14 - viewProj.M12, viewProj.M24 - viewProj.M22, viewProj.M34 - viewProj.M32, viewProj.M44 - viewProj.M42));
        planes[4] = NormalizePlane(new Vector4(viewProj.M13, viewProj.M23, viewProj.M33, viewProj.M43));
        planes[5] = NormalizePlane(new Vector4(viewProj.M14 - viewProj.M13, viewProj.M24 - viewProj.M23, viewProj.M34 - viewProj.M33, viewProj.M44 - viewProj.M43));
        return planes;
    }

    private static Vector4 NormalizePlane(Vector4 p)
    {
        float len = MathF.Sqrt(p.X * p.X + p.Y * p.Y + p.Z * p.Z);
        return len > 1e-6f ? p / len : p;
    }
}
