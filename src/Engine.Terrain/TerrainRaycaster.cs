using System.Numerics;

namespace Engine.Terrain;

/// <summary>
/// Real ray-heightfield intersection using chunk AABB bounding hierarchy + adaptive traversal + binary refinement.
/// </summary>
public static class TerrainRaycaster
{
    public static bool RaycastTerrain(
        TerrainData terrain,
        Vector3 rayOrigin,
        Vector3 rayDir,
        float maxDistance,
        out Vector3 hitWorld,
        out Vector3 hitNormal)
    {
        var hit = RaycastTerrainHit(terrain, rayOrigin, rayDir, maxDistance);
        hitWorld = hit.WorldPosition;
        hitNormal = hit.Normal;
        return hit.IsValid;
    }

    public static TerrainBrushHit RaycastTerrainHit(
        TerrainData terrain,
        Vector3 rayOrigin,
        Vector3 rayDir,
        float maxDistance)
    {
        var miss = new TerrainBrushHit { IsValid = false, TerrainId = terrain.EntityId };
        var hm = terrain.Heightmap;
        var chunkHits = new List<(TerrainChunk chunk, float tEnter, float tExit)>();
        foreach (var ch in terrain.EnumerateChunks())
        {
            var bMin = ch.BoundsMin - new Vector3(0.5f, 4f, 0.5f);
            var bMax = ch.BoundsMax + new Vector3(0.5f, 4f, 0.5f);
            if (IntersectRayAabb(rayOrigin, rayDir, bMin, bMax, 0.05f, maxDistance, out float t0, out float t1))
            {
                chunkHits.Add((ch, t0, t1));
            }
        }

        if (chunkHits.Count == 0)
        {
            var broadMin = new Vector3(hm.WorldOffset.X - hm.HalfWidth, hm.WorldOffset.Y + hm.MinHeightMeters, hm.WorldOffset.Z - hm.HalfLength);
            var broadMax = new Vector3(hm.WorldOffset.X + hm.HalfWidth, hm.WorldOffset.Y + hm.MaxHeightMeters, hm.WorldOffset.Z + hm.HalfLength);
            if (!IntersectRayAabb(rayOrigin, rayDir, broadMin, broadMax, 0.05f, maxDistance, out float t0, out float t1))
                return miss;
            chunkHits.Add((terrain.Chunks[0, 0], t0, t1));
        }

        chunkHits.Sort((a, b) => a.tEnter.CompareTo(b.tEnter));

        float cellStep = Math.Clamp(MathF.Min(hm.StepX, hm.StepZ) * 0.35f, 0.25f, 2.5f);
        float bestT = float.MaxValue;
        Vector3 bestPos = Vector3.Zero;
        TerrainChunk? bestChunk = null;

        foreach (var (ch, tEnter, tExit) in chunkHits)
        {
            if (tEnter > bestT) break;

            float prevT = Math.Max(0.05f, tEnter);
            Vector3 pPrev = rayOrigin + rayDir * prevT;
            float prevDiff = pPrev.Y - hm.SampleHeight(pPrev.X, pPrev.Z);

            if (prevDiff <= 0f)
            {
                bestT = prevT;
                bestPos = new Vector3(pPrev.X, hm.SampleHeight(pPrev.X, pPrev.Z), pPrev.Z);
                bestChunk = ch;
                break;
            }

            float chTopY = ch.BoundsMax.Y + 4f;
            float t = prevT + cellStep;
            while (t <= tExit + cellStep * 0.5f)
            {
                float clampedT = Math.Min(t, tExit);
                Vector3 p = rayOrigin + rayDir * clampedT;
                float diff = p.Y - hm.SampleHeight(p.X, p.Z);

                if (diff <= 0f)
                {
                    // 12-step binary refinement for sub-millimeter precision without overshooting crests
                    float lo = prevT;
                    float hi = clampedT;
                    for (int iter = 0; iter < 12; iter++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        Vector3 pm = rayOrigin + rayDir * mid;
                        float md = pm.Y - hm.SampleHeight(pm.X, pm.Z);
                        if (md > 0f) lo = mid;
                        else hi = mid;
                    }
                    float finalT = (lo + hi) * 0.5f;
                    var candidate = rayOrigin + rayDir * finalT;
                    candidate.Y = hm.SampleHeight(candidate.X, candidate.Z);
                    if (finalT < bestT)
                    {
                        bestT = finalT;
                        bestPos = candidate;
                        bestChunk = ch;
                    }
                    break;
                }

                prevT = clampedT;
                // Conservative adaptive acceleration only when well above chunk bounds
                float adaptive = p.Y > chTopY
                    ? Math.Clamp(diff * 0.25f, cellStep, cellStep * 2.5f)
                    : cellStep;
                t += adaptive;
            }
        }

        if (bestChunk is null || bestT >= float.MaxValue)
            return miss;

        hm.WorldToGridFloat(bestPos.X, bestPos.Z, out float gx, out float gz);
        int cx = Math.Clamp((int)MathF.Floor(gx / Math.Max(terrain.ChunkSizeQuads, 1)), 0, terrain.ChunkCountX - 1);
        int cz = Math.Clamp((int)MathF.Floor(gz / Math.Max(terrain.ChunkSizeQuads, 1)), 0, terrain.ChunkCountZ - 1);
        var normal = hm.SampleNormal(bestPos.X, bestPos.Z);
        float slope = MathF.Acos(Math.Clamp(normal.Y, -1f, 1f)) * (180f / MathF.PI);

        return new TerrainBrushHit
        {
            IsValid = true,
            WorldPosition = bestPos,
            LocalPosition = bestPos - hm.WorldOffset,
            GridX = gx,
            GridZ = gz,
            Normal = normal,
            SlopeDegrees = slope,
            TerrainId = terrain.EntityId,
            ChunkX = cx,
            ChunkZ = cz,
            Distance = bestT
        };
    }

    public static bool RaycastHeightmap(
        TerrainHeightmap hm,
        Vector3 rayOrigin,
        Vector3 rayDir,
        float maxDistance,
        out Vector3 hitWorld,
        out Vector3 hitNormal)
    {
        hitWorld = Vector3.Zero;
        hitNormal = Vector3.UnitY;

        var broadMin = new Vector3(hm.WorldOffset.X - hm.HalfWidth, hm.WorldOffset.Y + hm.MinHeightMeters, hm.WorldOffset.Z - hm.HalfLength);
        var broadMax = new Vector3(hm.WorldOffset.X + hm.HalfWidth, hm.WorldOffset.Y + hm.MaxHeightMeters, hm.WorldOffset.Z + hm.HalfLength);
        if (!IntersectRayAabb(rayOrigin, rayDir, broadMin, broadMax, 0.05f, maxDistance, out float tEnter, out float tExit))
            return false;

        float step = Math.Clamp(MathF.Min(hm.StepX, hm.StepZ) * 0.45f, 0.35f, 6.0f);
        float prevT = Math.Max(0.05f, tEnter);
        float t = prevT + step;

        while (t <= tExit + step)
        {
            float clampedT = Math.Min(t, tExit);
            Vector3 p = rayOrigin + rayDir * clampedT;
            float diff = p.Y - hm.SampleHeight(p.X, p.Z);
            if (diff <= 0f)
            {
                float lo = prevT;
                float hi = clampedT;
                for (int iter = 0; iter < 10; iter++)
                {
                    float mid = (lo + hi) * 0.5f;
                    Vector3 pm = rayOrigin + rayDir * mid;
                    if (pm.Y - hm.SampleHeight(pm.X, pm.Z) > 0f) lo = mid;
                    else hi = mid;
                }
                hitWorld = rayOrigin + rayDir * ((lo + hi) * 0.5f);
                hitWorld.Y = hm.SampleHeight(hitWorld.X, hitWorld.Z);
                hitNormal = hm.SampleNormal(hitWorld.X, hitWorld.Z);
                return true;
            }
            prevT = clampedT;
            t += Math.Clamp(diff * 0.35f, step, step * 12f);
        }
        return false;
    }

    public static bool IntersectRayAabb(
        Vector3 ro,
        Vector3 rd,
        Vector3 bMin,
        Vector3 bMax,
        float tMinLimit,
        float tMaxLimit,
        out float tEnter,
        out float tExit)
    {
        tEnter = tMinLimit;
        tExit = tMaxLimit;

        for (int axis = 0; axis < 3; axis++)
        {
            float o = axis == 0 ? ro.X : (axis == 1 ? ro.Y : ro.Z);
            float d = axis == 0 ? rd.X : (axis == 1 ? rd.Y : rd.Z);
            float mn = axis == 0 ? bMin.X : (axis == 1 ? bMin.Y : bMin.Z);
            float mx = axis == 0 ? bMax.X : (axis == 1 ? bMax.Y : bMax.Z);

            if (MathF.Abs(d) < 1e-7f)
            {
                if (o < mn || o > mx) return false;
            }
            else
            {
                float invD = 1f / d;
                float t0 = (mn - o) * invD;
                float t1 = (mx - o) * invD;
                if (t0 > t1) (t0, t1) = (t1, t0);
                tEnter = MathF.Max(tEnter, t0);
                tExit = MathF.Min(tExit, t1);
                if (tExit < tEnter) return false;
            }
        }
        return true;
    }
}
