using System.Numerics;
using Engine.Graphics;
using Engine.Mathematics;
using Engine.Scene;
using Engine.Terrain;

namespace Engine.Lighting;

public sealed record BakeProgress(
    string Stage,
    float Progress01,
    double ElapsedSeconds,
    double? EstimatedRemainingSeconds
);

public sealed class BakedLightingResult
{
    public required List<GpuProbeData> Probes { get; init; }
    public required GpuLightmapData Lightmap { get; init; }
    public Dictionary<string, Vector4> EntityLightmapRects { get; } = new();
}

/// <summary>
/// CPU BVH multi-bounce path tracer for Lightmaps (indirect diffuse + optional direct)
/// and L2 Spherical Harmonics Light Probes. Compatible with GTX 1650 (no DXR required).
/// </summary>
public static class LightingBaker
{
    public static List<BvhTriangle> BuildSceneTriangles(
        SceneDocument scene,
        out Dictionary<string, (MeshData Mesh, Matrix4x4 World, Vector3 Albedo, bool IsTerrain)> staticMeshes)
    {
        staticMeshes = new Dictionary<string, (MeshData, Matrix4x4, Vector3, bool)>();
        var tris = new List<BvhTriangle>();

        foreach (var entity in scene.Entities)
        {
            if (!entity.Visible) continue;
            MeshData? mesh = null;
            Vector3 albedo = new(0.6f);
            bool isStatic = true;
            bool isTerrain = false;

            if (entity.Kind == EntityKind.Terrain && entity.Terrain is not null)
            {
                // Use capped resolution (<= 65) for fast BVH raycasting while keeping exact geometry
                var copy = new TerrainComponentData
                {
                    WidthMeters = entity.Terrain.WidthMeters,
                    LengthMeters = entity.Terrain.LengthMeters,
                    Resolution = Math.Min(entity.Terrain.Resolution, 65)
                };
                mesh = TerrainGenerator.GenerateFlatMesh(entity.Id, copy);
                albedo = (entity.Terrain.ToMaterialParams().PrimaryColor + entity.Terrain.ToMaterialParams().SecondaryColor) * 0.5f;
                isTerrain = true;
            }
            else if (entity.Kind == EntityKind.Primitive && entity.Primitive is not null)
            {
                isStatic = entity.Primitive.Material.IsStatic;
                if (!isStatic) continue;
                mesh = PrimitiveMeshGenerator.Generate(entity.Id, entity.Primitive.Shape);
                albedo = entity.Primitive.Material.ToRenderMaterial().BaseColor;
            }

            if (mesh is null) continue;

            var world = CoordinateSystem.CreateTransformMatrix(entity.Transform.Position, entity.Transform.Rotation, entity.Transform.Scale);
            staticMeshes[entity.Id] = (mesh, world, albedo, isTerrain);

            for (int i = 0; i < mesh.Indices.Length; i += 3)
            {
                var v0 = Vector3.Transform(mesh.Vertices[mesh.Indices[i]].Position, world);
                var v1 = Vector3.Transform(mesh.Vertices[mesh.Indices[i + 1]].Position, world);
                var v2 = Vector3.Transform(mesh.Vertices[mesh.Indices[i + 2]].Position, world);
                var n = Vector3.Cross(v1 - v0, v2 - v0);
                float len = n.Length();
                if (len < 1e-6f) continue;
                n /= len;

                tris.Add(new BvhTriangle(
                    v0, v1, v2, n, albedo,
                    mesh.Vertices[mesh.Indices[i]].TexCoord,
                    mesh.Vertices[mesh.Indices[i + 1]].TexCoord,
                    mesh.Vertices[mesh.Indices[i + 2]].TexCoord,
                    new Vector4(1, 1, 0, 0),
                    isTerrain));
            }
        }

        return tris;
    }

    public static Vector3 EvaluateSkyRadiance(Vector3 dir, SunSettings sun, AtmosphereSettings atmo)
    {
        if (!atmo.Enabled) return new Vector3(0.03f, 0.04f, 0.06f);
        float y = Math.Clamp(dir.Y, -0.2f, 1.0f);
        float sunEl = Math.Clamp(sun.ElevationDegrees / 90f, 0.02f, 1.0f);
        var zenith = new Vector3(0.14f, 0.36f, 0.85f) * atmo.SkyIntensity * sunEl;
        var horizon = new Vector3(0.55f, 0.72f, 0.92f) * atmo.SkyIntensity * sunEl;
        var ground = atmo.GroundAlbedo * 0.25f;

        if (y < 0f) return Vector3.Lerp(horizon * 0.5f, ground, Math.Clamp(-y * 4f, 0f, 1f));
        float t = MathF.Pow(1f - y, 2.6f);
        return Vector3.Lerp(zenith, horizon, t) * 2.2f;
    }

    public static async Task<BakedLightingResult> BakeAsync(
        SceneDocument scene,
        IProgress<BakeProgress>? progress,
        CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var meta = scene.Environment.BakedLighting;
        var sun = scene.Environment.Sun;
        var atmo = scene.Environment.Atmosphere;
        var gi = scene.Environment.GlobalIllumination;

        progress?.Report(new BakeProgress("Construindo estrutura BVH da cena...", 0.05f, sw.Elapsed.TotalSeconds, null));
        var tris = BuildSceneTriangles(scene, out var staticMeshes);
        var bvh = new BvhAccelerator(tris);

        Vector3 dirToSun = sun.GetDirectionToSun();
        // Normalized physical irradiance scale matching shader sun light
        Vector3 sunColor = SunSettings.KelvinToLinearRgb(sun.TemperatureKelvin) * (sun.IntensityLux / 35000f);

        // 1. Bake Light Probes (SH L2 grid covering scene objects)
        progress?.Report(new BakeProgress("Calculando Light Probes (Spherical Harmonics L2)...", 0.15f, sw.Elapsed.TotalSeconds, null));
        var probes = await Task.Run(() => BakeProbes(scene, bvh, dirToSun, sunColor, sun, atmo, gi, ct), ct);

        // 2. Pack UV2 atlas tiles for static primitives (non-terrain) and bake lightmap texels
        int res = Math.Clamp(meta.LightmapResolution, 64, 1024);
        int samples = Math.Clamp(meta.SamplesPerTexel, 8, 128);
        int bounces = Math.Clamp(meta.BounceCount, 1, 4);
        float maxDist = Math.Clamp(meta.MaxRayDistance, 10f, 500f);

        var pixels = new Vector3[res * res];
        var rects = new Dictionary<string, Vector4>();

        var bakeEntities = scene.Entities
            .Where(e => e.Visible && e.Kind == EntityKind.Primitive && e.Primitive is not null && e.Primitive.Material.IsStatic)
            .ToList();

        if (bakeEntities.Count > 0)
        {
            int cols = (int)MathF.Ceiling(MathF.Sqrt(bakeEntities.Count));
            int rows = (int)MathF.Ceiling((float)bakeEntities.Count / cols);
            int pad = 2;
            int tileW = Math.Max(8, res / cols);
            int tileH = Math.Max(8, res / rows);

            await Task.Run(() =>
            {
                int doneTiles = 0;
                for (int idx = 0; idx < bakeEntities.Count; idx++)
                {
                    ct.ThrowIfCancellationRequested();
                    var ent = bakeEntities[idx];
                    int gx = idx % cols;
                    int gy = idx / cols;
                    int x0 = gx * tileW + pad;
                    int y0 = gy * tileH + pad;
                    int w = Math.Max(4, tileW - pad * 2);
                    int h = Math.Max(4, tileH - pad * 2);

                    rects[ent.Id] = new Vector4(
                        (float)w / res,
                        (float)h / res,
                        (float)x0 / res,
                        (float)y0 / res);

                    if (staticMeshes.TryGetValue(ent.Id, out var meshInfo))
                    {
                        BakeEntityTile(meshInfo.Mesh, meshInfo.World, bvh, dirToSun, sunColor, sun, atmo, samples, bounces, maxDist, pixels, res, x0, y0, w, h, ct);
                    }

                    doneTiles++;
                    float p = 0.25f + 0.65f * ((float)doneTiles / bakeEntities.Count);
                    double? eta = doneTiles > 0 ? (sw.Elapsed.TotalSeconds / doneTiles) * (bakeEntities.Count - doneTiles) : null;
                    progress?.Report(new BakeProgress($"Baking lightmap ({doneTiles}/{bakeEntities.Count})...", p, sw.Elapsed.TotalSeconds, eta));
                }
            }, ct);

            if (meta.Denoising)
            {
                progress?.Report(new BakeProgress("Aplicando denoising espacial nos lightmaps...", 0.94f, sw.Elapsed.TotalSeconds, 0.2));
                pixels = DenoiseLightmap(pixels, res);
            }
        }
        else
        {
            // Fill neutral sky ambient fallback
            Array.Fill(pixels, EvaluateSkyRadiance(Vector3.UnitY, sun, atmo) * 0.25f);
        }

        progress?.Report(new BakeProgress("Concluído", 1.0f, sw.Elapsed.TotalSeconds, 0));

        var result = new BakedLightingResult
        {
            Probes = probes,
            Lightmap = new GpuLightmapData { Width = res, Height = res, Pixels = pixels }
        };
        foreach (var kv in rects) result.EntityLightmapRects[kv.Key] = kv.Value;
        return result;
    }

    private static List<GpuProbeData> BakeProbes(
        SceneDocument scene,
        BvhAccelerator bvh,
        Vector3 dirToSun,
        Vector3 sunColor,
        SunSettings sun,
        AtmosphereSettings atmo,
        GlobalIlluminationSettings gi,
        CancellationToken ct)
    {
        var probePositions = new List<Vector3>();

        // Determine bounding box of non-terrain objects (or center region around camera/origin)
        var nonTerrain = scene.Entities.Where(e => e.Visible && e.Kind == EntityKind.Primitive).ToList();
        Vector3 min = new(-18f, 1.5f, -18f);
        Vector3 max = new(18f, 9.5f, 18f);

        if (nonTerrain.Count > 0)
        {
            min = new Vector3(float.MaxValue);
            max = new Vector3(float.MinValue);
            foreach (var e in nonTerrain)
            {
                min = Vector3.Min(min, e.Transform.Position - e.Transform.Scale * 2f);
                max = Vector3.Max(max, e.Transform.Position + e.Transform.Scale * 2f);
            }
            min.Y = MathF.Max(1.2f, min.Y);
            max.Y = MathF.Max(min.Y + 4f, max.Y + 2f);
        }

        float spacing = Math.Clamp(gi.ProbeSpacingMeters, 4f, 40f);
        int nx = Math.Clamp((int)MathF.Ceiling((max.X - min.X) / spacing) + 1, 2, 5);
        int ny = Math.Clamp((int)MathF.Ceiling((max.Y - min.Y) / spacing) + 1, 2, 3);
        int nz = Math.Clamp((int)MathF.Ceiling((max.Z - min.Z) / spacing) + 1, 2, 5);

        for (int iy = 0; iy < ny; iy++)
            for (int iz = 0; iz < nz; iz++)
                for (int ix = 0; ix < nx; ix++)
                {
                    float fx = nx == 1 ? 0.5f : (float)ix / (nx - 1);
                    float fy = ny == 1 ? 0.5f : (float)iy / (ny - 1);
                    float fz = nz == 1 ? 0.5f : (float)iz / (nz - 1);
                    probePositions.Add(new Vector3(
                        min.X + fx * (max.X - min.X),
                        min.Y + fy * (max.Y - min.Y),
                        min.Z + fz * (max.Z - min.Z)));
                }

        var probes = new GpuProbeData[probePositions.Count];
        Parallel.For(0, probePositions.Count, i =>
        {
            ct.ThrowIfCancellationRequested();
            var pos = probePositions[i];
            var sh = new Vector3[9];
            var rng = new Random(1337 + i * 97);
            const int sampleCount = 48;

            for (int s = 0; s < sampleCount; s++)
            {
                var dir = SampleUniformSphere(rng);
                var hit = bvh.TraceNearest(pos, dir, 90f);
                Vector3 rad;
                if (!hit.Hit)
                {
                    rad = EvaluateSkyRadiance(dir, sun, atmo);
                }
                else
                {
                    float ndl = MathF.Max(0f, Vector3.Dot(hit.Normal, dirToSun));
                    bool occluded = ndl > 0f && bvh.IsOccluded(hit.Position + hit.Normal * 0.04f, dirToSun, 200f);
                    Vector3 direct = occluded ? Vector3.Zero : sunColor * ndl;
                    Vector3 skyBounce = EvaluateSkyRadiance(hit.Normal, sun, atmo) * 0.25f;
                    rad = hit.Albedo * (direct + skyBounce) * (1f / MathF.PI) * 3.14f;
                }
                ProjectToShL2(dir, rad * (4f * MathF.PI / sampleCount), sh);
            }

            probes[i] = new GpuProbeData { Position = pos, Sh = sh };
        });

        return probes.ToList();
    }

    private static void BakeEntityTile(
        MeshData mesh,
        Matrix4x4 world,
        BvhAccelerator bvh,
        Vector3 dirToSun,
        Vector3 sunColor,
        SunSettings sun,
        AtmosphereSettings atmo,
        int samples,
        int bounces,
        float maxDist,
        Vector3[] pixels,
        int atlasRes,
        int x0, int y0, int w, int h,
        CancellationToken ct)
    {
        var triData = new List<(Vector2 Uv0, Vector2 Uv1, Vector2 Uv2, Vector3 P0, Vector3 P1, Vector3 P2, Vector3 N)>();
        for (int i = 0; i < mesh.Indices.Length; i += 3)
        {
            var p0 = Vector3.Transform(mesh.Vertices[mesh.Indices[i]].Position, world);
            var p1 = Vector3.Transform(mesh.Vertices[mesh.Indices[i + 1]].Position, world);
            var p2 = Vector3.Transform(mesh.Vertices[mesh.Indices[i + 2]].Position, world);
            var n = Vector3.Normalize(Vector3.Cross(p1 - p0, p2 - p0));
            triData.Add((
                mesh.Vertices[mesh.Indices[i]].LightmapUv,
                mesh.Vertices[mesh.Indices[i + 1]].LightmapUv,
                mesh.Vertices[mesh.Indices[i + 2]].LightmapUv,
                p0, p1, p2, n));
        }

        Parallel.For(0, h, py =>
        {
            ct.ThrowIfCancellationRequested();
            var rng = new Random(py * 7919 + x0 * 31);
            float v = (py + 0.5f) / h;

            for (int px = 0; px < w; px++)
            {
                float u = (px + 0.5f) / w;
                Vector3 worldPos = Vector3.Zero;
                Vector3 worldNormal = Vector3.UnitY;
                bool found = false;

                foreach (var t in triData)
                {
                    if (TryBarycentric(new Vector2(u, v), t.Uv0, t.Uv1, t.Uv2, out float b0, out float b1, out float b2))
                    {
                        worldPos = t.P0 * b0 + t.P1 * b1 + t.P2 * b2;
                        worldNormal = t.N;
                        found = true;
                        break;
                    }
                }

                if (!found) continue;

                Vector3 accum = Vector3.Zero;
                for (int s = 0; s < samples; s++)
                {
                    accum += TraceIndirectBounce(worldPos + worldNormal * 0.03f, worldNormal, bvh, dirToSun, sunColor, sun, atmo, bounces, maxDist, rng);
                }

                pixels[(y0 + py) * atlasRes + (x0 + px)] = accum / samples;
            }
        });
    }

    private static Vector3 TraceIndirectBounce(
        Vector3 origin,
        Vector3 normal,
        BvhAccelerator bvh,
        Vector3 dirToSun,
        Vector3 sunColor,
        SunSettings sun,
        AtmosphereSettings atmo,
        int bounces,
        float maxDist,
        Random rng)
    {
        Vector3 throughput = Vector3.One;
        Vector3 radiance = Vector3.Zero;
        Vector3 curOrig = origin;
        Vector3 curNorm = normal;

        for (int b = 0; b < bounces; b++)
        {
            var dir = SampleCosineHemisphere(curNorm, rng);
            var hit = bvh.TraceNearest(curOrig, dir, maxDist);
            if (!hit.Hit)
            {
                radiance += throughput * EvaluateSkyRadiance(dir, sun, atmo) * 0.45f;
                break;
            }

            float ndl = MathF.Max(0f, Vector3.Dot(hit.Normal, dirToSun));
            bool shadow = ndl > 0f && bvh.IsOccluded(hit.Position + hit.Normal * 0.03f, dirToSun, 200f);
            Vector3 directAtHit = shadow ? Vector3.Zero : sunColor * ndl * (1f / MathF.PI);
            radiance += throughput * hit.Albedo * directAtHit * 1.4f;

            throughput *= hit.Albedo;
            curOrig = hit.Position + hit.Normal * 0.03f;
            curNorm = hit.Normal;
        }

        return radiance;
    }

    private static Vector3[] DenoiseLightmap(Vector3[] src, int res)
    {
        var dst = new Vector3[src.Length];
        for (int y = 0; y < res; y++)
        {
            for (int x = 0; x < res; x++)
            {
                Vector3 sum = Vector3.Zero;
                int count = 0;
                for (int dy = -1; dy <= 1; dy++)
                {
                    int yy = Math.Clamp(y + dy, 0, res - 1);
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = Math.Clamp(x + dx, 0, res - 1);
                        sum += src[yy * res + xx];
                        count++;
                    }
                }
                dst[y * res + x] = sum / count;
            }
        }
        return dst;
    }

    private static bool TryBarycentric(Vector2 p, Vector2 a, Vector2 b, Vector2 c, out float u, out float v, out float w)
    {
        var v0 = b - a;
        var v1 = c - a;
        var v2 = p - a;
        float d00 = Vector2.Dot(v0, v0);
        float d01 = Vector2.Dot(v0, v1);
        float d11 = Vector2.Dot(v1, v1);
        float d20 = Vector2.Dot(v2, v0);
        float d21 = Vector2.Dot(v2, v1);
        float denom = d00 * d11 - d01 * d01;
        if (MathF.Abs(denom) < 1e-7f) { u = v = w = 0; return false; }
        v = (d11 * d20 - d01 * d21) / denom;
        w = (d00 * d21 - d01 * d20) / denom;
        u = 1f - v - w;
        return u >= -0.05f && v >= -0.05f && w >= -0.05f;
    }

    private static Vector3 SampleUniformSphere(Random rng)
    {
        float z = (float)rng.NextDouble() * 2f - 1f;
        float a = (float)rng.NextDouble() * MathF.PI * 2f;
        float r = MathF.Sqrt(MathF.Max(0f, 1f - z * z));
        return new Vector3(r * MathF.Cos(a), z, r * MathF.Sin(a));
    }

    private static Vector3 SampleCosineHemisphere(Vector3 n, Random rng)
    {
        float r1 = (float)rng.NextDouble();
        float r2 = (float)rng.NextDouble();
        float phi = 2f * MathF.PI * r1;
        float sinTheta = MathF.Sqrt(r2);
        float x = MathF.Cos(phi) * sinTheta;
        float z = MathF.Sin(phi) * sinTheta;
        float y = MathF.Sqrt(MathF.Max(0f, 1f - r2));

        var up = MathF.Abs(n.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX;
        var t = Vector3.Normalize(Vector3.Cross(up, n));
        var b = Vector3.Cross(n, t);
        return Vector3.Normalize(t * x + n * y + b * z);
    }

    private static void ProjectToShL2(Vector3 d, Vector3 rad, Vector3[] sh)
    {
        // Standard real spherical harmonics basis (Ramamoorthi & Hanrahan 2001)
        sh[0] += rad * 0.282095f;
        sh[1] += rad * (0.488603f * d.Y);
        sh[2] += rad * (0.488603f * d.Z);
        sh[3] += rad * (0.488603f * d.X);
        sh[4] += rad * (1.092548f * d.X * d.Y);
        sh[5] += rad * (1.092548f * d.Y * d.Z);
        sh[6] += rad * (0.315392f * (3f * d.Z * d.Z - 1f));
        sh[7] += rad * (1.092548f * d.X * d.Z);
        sh[8] += rad * (0.546274f * (d.X * d.X - d.Y * d.Y));
    }
}
