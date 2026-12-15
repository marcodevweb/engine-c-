using System.Diagnostics;
using System.Net;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Engine.Assets;
using Engine.Core;
using Engine.Graphics;
using Engine.Graphics.D3D12;
using Engine.Lighting;
using Engine.Mathematics;
using Engine.Scene;
using Engine.Serialization;
using Engine.Terrain;

namespace Engine.Editor;

/// <summary>
/// Headless D3D12 1920x1080 visual validation suite, HTML Before/After comparison gallery,
/// and 1000-frame x 3-repetition GTX 1650 benchmark runner (Scenarios A/B/C/D + VSync pacing) for Universal PBR V3.4.
/// </summary>
public static class PbrV34ValidationRunner
{
    public static int RunTerrainLibraryCaptures(string libraryRoot, string outputRoot, int width = 1920, int height = 1080)
    {
        try
        {
            EnginePaths.EnsureBaseDirectories();
            Directory.CreateDirectory(outputRoot);
            string validationProj = Path.Combine(EnginePaths.RootDirectory, "Cache", "ValidationProject");
            Directory.CreateDirectory(validationProj);
            var (terraDir, terraDoc, layerSets, layerDescs) = EnsureV34TerrainMaterials(validationProj);
            using var renderer = new D3D12Renderer();
            renderer.InitializeForComposition(width, height);
            UploadBaseTerra4K(renderer, terraDir, terraDoc);
            for (int i = 0; i < 4; i++) renderer.UploadTerrainSecondaryLayerTextures(i + 1, layerSets[i]);
            const int weightSize = 512;
            var weights = new byte[weightSize * weightSize * 4];
            // Untouched terrain resolves to the primary material; no secondary
            // material is painted in this validation map.
            for (int i = 0; i < weightSize * weightSize; i++) weights[i * 4 + 1] = 255;
            renderer.UploadTerrainWeightMap(weights, weightSize);

            var presets = new Dictionary<string, (float Width, float Height)>(StringComparer.OrdinalIgnoreCase)
            {
                ["mountain-range-8k"] = (8000, 1400), ["rocky-peaks-4k"] = (4000, 900), ["rugged-rivers-4k"] = (4000, 650),
                ["grand-mountain-4k"] = (4000, 800), ["canyon-river-4k"] = (4000, 500), ["rocky-land-rivers-2k"] = (3000, 400),
                ["dark-alien-2k"] = (3000, 600), ["great-lakes-2k"] = (4000, 200), ["ridge-1025"] = (2000, 250), ["rolling-hills-1025"] = (2000, 150)
            };
            var entries = new TerrainLibraryService(libraryRoot).List().Where(x => x.IsInstalled && presets.ContainsKey(x.Id)).ToArray();
            var report = new List<object>();
            var environment = ValidationSceneBuilder.CreateValidationScene().Environment;
            var projectionFov = CoordinateSystem.DegreesToRadians(55f);

            foreach (var entry in entries)
            {
                try
                {
                    string installedRoot = Path.Combine(libraryRoot, "Installed", entry.Id);
                    string manifestPath = Path.Combine(installedRoot, "terrain.json");
                    using var manifest = JsonDocument.Parse(File.ReadAllText(manifestPath));
                    var root = manifest.RootElement;
                    string relative = root.GetProperty("heightmap").GetString() ?? throw new InvalidDataException("Manifest sem heightmap.");
                    string source = Path.GetFullPath(Path.Combine(installedRoot, relative));
                    var raster = root.GetProperty("raster");
                    int sourceWidth = raster.GetProperty("width").GetInt32(), sourceHeight = raster.GetProperty("height").GetInt32();
                    if ((long)sourceWidth * sourceHeight > 70_000_000) throw new NotSupportedException($"{sourceWidth}×{sourceHeight} excede o limite de importação validado.");
                    var (terrainWidth, maxHeight) = presets[entry.Id];
                    int targetResolution = entry.Resolution >= 8192 ? 1025 : entry.Resolution >= 4096 ? 1025 : 1025;
                    var hm = new TerrainHeightmap(targetResolution, terrainWidth, terrainWidth, 0f, maxHeight);
                    switch (Path.GetExtension(source).ToLowerInvariant())
                    {
                        case ".png": hm.ImportPng(source, 0f, maxHeight, normalize: true); break;
                        case ".exr": hm.ImportExr(source, 0f, maxHeight, "R", normalize: true); break;
                        case ".tif": case ".tiff": hm.ImportTiff(source, 0f, maxHeight, normalize: true); break;
                        default: throw new NotSupportedException("Extensão de heightmap sem importador.");
                    }
                    var terrain = new TerrainData("terrain-library-" + entry.Id, hm, 64);
                    renderer.ClearMeshes();
                    foreach (var mesh in terrain.CollectChunkUpdates(Vector3.Zero, forceAll: true)) renderer.UploadOrUpdateMesh(mesh.Id, mesh);
                    renderer.UploadTerrainCurvatureMap(TerrainMaterialDistribution.BuildGpuCurvatureTexture(hm, 256), 256);

                    var dims = presets[entry.Id];
                    var settings = new RenderSettings
                    {
                        Preset = GraphicsPreset.Gtx1650Optimized,
                        ShowGrid = false,
                        ShowEditorOverlays = false,
                        DebugView = DebugViewMode.Lit,
                        Atmosphere = environment.Atmosphere,
                        Sun = new SunSettings { Enabled = true, ElevationDegrees = 44f, AzimuthDegrees = 132f, IntensityLux = 90000f, TemperatureKelvin = 5600f, CastShadows = true, ShadowResolution = 2048, ShadowDistance = Math.Max(450f, dims.Width), CascadeCount = 4 },
                        GlobalIllumination = environment.GlobalIllumination,
                        AmbientOcclusion = environment.AmbientOcclusion,
                        PostProcessing = environment.PostProcessing,
                        TerrainWorldRectXZ = new Vector4(-dims.Width * 0.5f, -dims.Width * 0.5f, dims.Width * 0.5f, dims.Width * 0.5f),
                        TerrainHeightRange = new Vector2(0f, maxHeight),
                        HasPaintedPbrLayer = true,
                        Layer1PhysicalSizeMeters = 4f,
                        Layer1AnisotropicLevel = 8,
                        Layer1AntiTilingEnabled = true,
                        Layer1AntiTilingQuality = 2,
                        TerrainMultiLayerIndependentEnabled = true,
                        TerrainHeightBlendWidth = 0.18f,
                        TerrainHeightInfluence = 0.72f,
                        TerrainManualPaintPriority = 0.85f,
                        TerrainDistanceCullingMeters = dims.Width * 2f,
                        TerrainMinLayerContribution = 0.005f,
                        TerrainCurvatureMapEnabled = true,
                        TerrainLayers = layerDescs
                    };
                    renderer.UpdateRenderSettings(settings);
                    var extent = dims.Width * 0.5f;
                    var overviewPosition = new Vector3(0f, maxHeight * 1.15f + extent * 0.42f, extent * 0.92f);
                    var overviewTarget = new Vector3(0f, maxHeight * 0.24f, 0f);
                    var shots = new[]
                    {
                        ("Aerial", overviewPosition, overviewTarget, 0.1f, dims.Width * 4f),
                        ("Near", new Vector3(0f, maxHeight + extent * 0.25f, extent * 0.6f), new Vector3(0f, hm.SampleHeight(0f, 0f), 0f), 0.1f, dims.Width * 2f)
                    };
                    foreach (var shot in shots)
                    {
                        var view = CoordinateSystem.CreateLookAtRH(shot.Item2, shot.Item3, Vector3.UnitY);
                        var projection = CoordinateSystem.CreatePerspectiveFieldOfViewRH(projectionFov, width / (float)height, shot.Item4, shot.Item5);
                        renderer.SetCamera(view, projection, shot.Item2);
                        var planes = TerrainData.ExtractFrustumPlanes(view * projection);
                        var renderables = terrain.EnumerateChunks().Where(ch => ch.IntersectsFrustum(planes)).Select(ch => new SceneRenderable
                        {
                            EntityId = terrain.EntityId, MeshId = ch.MeshId, Visible = true, WorldMatrix = Matrix4x4.Identity,
                            Material = new TerrainMaterialParams { IsCheckerboard = false, IsTerrainChunk = true, TerrainChunkX = ch.ChunkX, TerrainChunkZ = ch.ChunkZ, TerrainChunkLod = ch.CurrentLod }
                        }).ToArray();
                        renderer.SetSceneRenderables(renderables);
                        for (int i = 0; i < 3; i++) renderer.RenderFrame();
                        string output = Path.Combine(outputRoot, $"{entry.Id}-{shot.Item1}-{width}x{height}.png");
                        bool captured = false;
                        renderer.RequestNativeCapture(output, width, height, (success, _) => captured = success);
                        renderer.RenderFrame();
                        renderer.WaitForGpu();
                        if (!captured || !File.Exists(output)) throw new IOException("A captura nativa do DirectX 12 não foi concluída.");
                    }
                    report.Add(new { id = entry.Id, success = true, source, sourceWidth, sourceHeight, targetResolution, maxHeight, gpu = renderer.GpuName });
                }
                catch (Exception ex) { report.Add(new { id = entry.Id, success = false, error = ex.GetType().Name + ": " + ex.Message }); }
            }
            File.WriteAllText(Path.Combine(outputRoot, "TerrainLibraryCaptureResults.json"), JsonSerializer.Serialize(new { generatedUtc = DateTime.UtcNow, gpu = renderer.GpuName, width, height, results = report }, EngineJsonOptions.Default));
            WriteTerrainLibraryGallery(outputRoot, entries, width, height);
            return report.All(x => (bool)x.GetType().GetProperty("success")!.GetValue(x)!) ? 0 : 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static void WriteTerrainLibraryGallery(string outputRoot, IReadOnlyList<TerrainLibraryEntry> entries, int width, int height)
    {
        var html = new StringBuilder();
        html.AppendLine("<!doctype html><html lang=\"pt-BR\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Terrain Creator — capturas DX12</title>");
        html.AppendLine("<style>body{margin:24px;background:#101419;color:#e6ecef;font:14px system-ui}h1{font-size:22px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(360px,1fr));gap:18px}.card{padding:14px;background:#1b2228;border:1px solid #303a42;border-radius:10px}.shots{display:grid;grid-template-columns:1fr 1fr;gap:8px}img{width:100%;border-radius:6px}.label{color:#a8c6b7;font-size:12px;margin:8px 0}</style>");
        html.AppendLine($"<h1>Terrain Creator V1 — viewport DirectX 12 · {width}×{height} · GTX 1650</h1><div class=\"grid\">");
        foreach (var entry in entries)
        {
            string id = WebUtility.HtmlEncode(entry.Id), title = WebUtility.HtmlEncode(entry.Name);
            html.AppendLine($"<article class=\"card\"><h2>{title}</h2><div class=\"shots\"><div><div class=\"label\">Vista aérea</div><img loading=\"lazy\" src=\"{id}-Aerial-{width}x{height}.png\"></div><div><div class=\"label\">Vista próxima</div><img loading=\"lazy\" src=\"{id}-Near-{width}x{height}.png\"></div></div></article>");
        }
        html.AppendLine("</div><p>Capturas nativas sem overlays feitas pelo renderer D3D12 da engine. Landscape 16K não foi renderizado por exceder o limite validado de importação.</p></html>");
        File.WriteAllText(Path.Combine(outputRoot, "index.html"), html.ToString());
    }

    public static int RunCaptureSuite(string outputRoot, int width = 1920, int height = 1080)
    {
        try
        {
            EnginePaths.EnsureBaseDirectories();
            string beforeDir = Path.Combine(outputRoot, "Before");
            string afterDir = Path.Combine(outputRoot, "After");
            string debugDir = Path.Combine(outputRoot, "Debug");
            string compDir = Path.Combine(outputRoot, "Comparisons");
            Directory.CreateDirectory(beforeDir);
            Directory.CreateDirectory(afterDir);
            Directory.CreateDirectory(debugDir);
            Directory.CreateDirectory(compDir);

            string validationProj = Path.Combine(EnginePaths.RootDirectory, "Cache", "ValidationProject");
            Directory.CreateDirectory(validationProj);

            var (terraDir, terraDoc, layerSets, layerDescs) = EnsureV34TerrainMaterials(validationProj);

            using var renderer = new D3D12Renderer();
            renderer.InitializeForComposition(width, height);

            UploadBaseTerra4K(renderer, terraDir, terraDoc);
            for (int i = 0; i < 4; i++)
                renderer.UploadTerrainSecondaryLayerTextures(i + 1, layerSets[i]);

            const int wSz = 512;
            var weights = new byte[wSz * wSz * 4];
            for (int i = 0; i < wSz * wSz; i++) weights[i * 4 + 1] = 255;
            renderer.UploadTerrainWeightMap(weights, wSz);

            // Build 2x2 km mountainous terrain + flat anti-tiling terrain
            var hmHills = new TerrainHeightmap(1025, 2000f, 2000f, -300f, 600f);
            var terrainHills = new TerrainData("v34-hills", hmHills, 64);
            new TerrainSculptSystem().GenerateProceduralRelief(terrainHills, TerrainProceduralPreset.Mountains, 110f, 0.0022f, 404, 4, false, true, null);

            var hmFlat = new TerrainHeightmap(257, 2000f, 2000f, -300f, 600f);
            var terrainFlat = new TerrainData("v34-flat", hmFlat, 64);

            var cubeMesh = PrimitiveMeshGenerator.Generate("v34-cube", PrimitiveKind.Cube);
            var sphereMesh = PrimitiveMeshGenerator.Generate("v34-sphere", PrimitiveKind.Sphere);

            void LoadTerrainGeometry(TerrainData td)
            {
                renderer.ClearMeshes();
                foreach (var m in td.CollectChunkUpdates(Vector3.Zero, forceAll: true))
                    renderer.UploadOrUpdateMesh(m.Id, m);
                renderer.UploadOrUpdateMesh(cubeMesh.Id, cubeMesh);
                renderer.UploadOrUpdateMesh(sphereMesh.Id, sphereMesh);
                var curv = TerrainMaterialDistribution.BuildGpuCurvatureTexture(td.Heightmap, 256);
                renderer.UploadTerrainCurvatureMap(curv, 256);
            }

            LoadTerrainGeometry(terrainHills);

            var valScene = ValidationSceneBuilder.CreateValidationScene();
            RenderSettings MakeSettings(bool multiLayerIndependent, DebugViewMode debugView, float sunElevDeg = 48f, float sunAzimDeg = 135f, bool fullAtmo = false)
            {
                var sun = new SunSettings
                {
                    Enabled = true,
                    ElevationDegrees = sunElevDeg,
                    AzimuthDegrees = sunAzimDeg,
                    IntensityLux = sunElevDeg < 15f ? 32000f : 95000f,
                    TemperatureKelvin = sunElevDeg < 15f ? 3600f : 5800f,
                    CastShadows = true,
                    ShadowResolution = 2048,
                    ShadowDistance = 450f,
                    CascadeCount = 4
                };
                var rs = new RenderSettings
                {
                    Preset = GraphicsPreset.Gtx1650Optimized,
                    ShowGrid = false,
                    ShowEditorOverlays = false,
                    DebugView = debugView,
                    Atmosphere = valScene.Environment.Atmosphere,
                    Sun = sun,
                    GlobalIllumination = valScene.Environment.GlobalIllumination,
                    AmbientOcclusion = valScene.Environment.AmbientOcclusion,
                    PostProcessing = valScene.Environment.PostProcessing,
                    VolumetricClouds = new VolumetricCloudSettings { Enabled = fullAtmo },
                    VolumetricLighting = new VolumetricLightingSettings { Enabled = fullAtmo },
                    TerrainWorldRectXZ = new Vector4(-1000f, -1000f, 1000f, 1000f),
                    TerrainHeightRange = new Vector2(-100f, 250f),
                    HasPaintedPbrLayer = true,
                    Layer1PhysicalSizeMeters = 4.0f,
                    Layer1AnisotropicLevel = 8,
                    Layer1AntiTilingEnabled = true,
                    Layer1AntiTilingQuality = 2,
                    Layer1StochasticBlend = 0.78f,
                    Layer1RandomRotation = true,
                    Layer1RandomOffset = true,
                    Layer1MacroEnabled = true,
                    Layer1MacroStrength = 0.36f,
                    Layer1MacroMaterialStrength = 0.68f,
                    Layer1MacroNormalStrength = 0.48f,
                    Layer1MediumDetailStrength = 0.72f,
                    Layer1MesoAlbedoAmplitude = 0.16f,
                    Layer1RegionalAlbedoAmplitude = 0.14f,
                    Layer1MicroStrength = 0.18f,
                    Layer1DetailNormalStrength = 0.55f,
                    Layer1TriplanarEnabled = true,
                    Layer1PomQuality = 2,
                    Layer1PomSamples = 24,
                    Layer1ParallaxStrength = 0.024f,
                    Layer1MultiLayerStrength = 0.58f,
                    Layer1HeightBlendStrength = 0.65f,
                    Layer1SlopeDistributionStrength = 0.52f,
                    Layer1AltitudeDistributionStrength = 0.38f,
                    Layer1MaterialTextureResolution = new Vector2(terraDoc.Statistics.BaseColorWidth, terraDoc.Statistics.BaseColorHeight),
                    TerrainMultiLayerIndependentEnabled = multiLayerIndependent,
                    TerrainHeightBlendWidth = 0.18f,
                    TerrainHeightInfluence = 0.72f,
                    TerrainManualPaintPriority = 0.85f,
                    TerrainDistanceCullingMeters = 420f,
                    TerrainMinLayerContribution = 0.005f,
                    TerrainCurvatureMapEnabled = true,
                    TerrainLayers = layerDescs
                };
                if (terraDoc.Statistics.MeanBaseColorLinear.Length >= 3)
                    rs.Layer1MaterialMeanBaseColor = new Vector3(terraDoc.Statistics.MeanBaseColorLinear[0], terraDoc.Statistics.MeanBaseColorLinear[1], terraDoc.Statistics.MeanBaseColorLinear[2]);
                if (terraDoc.Statistics.BaseColorStdDevLinear.Length >= 3)
                    rs.Layer1MaterialBaseColorStdDev = new Vector3(terraDoc.Statistics.BaseColorStdDevLinear[0], terraDoc.Statistics.BaseColorStdDevLinear[1], terraDoc.Statistics.BaseColorStdDevLinear[2]);
                return rs;
            }

            var proj = CoordinateSystem.CreatePerspectiveFieldOfViewRH(CoordinateSystem.DegreesToRadians(58f), width / (float)height, 0.1f, 15000f);

            List<SceneRenderable> BuildRenderables(TerrainData td, Matrix4x4 vp, bool showObjects)
            {
                var list = new List<SceneRenderable>();
                var planes = TerrainData.ExtractFrustumPlanes(vp);
                foreach (var ch in td.EnumerateChunks())
                {
                    if (!ch.IntersectsFrustum(planes)) continue;
                    list.Add(new SceneRenderable
                    {
                        EntityId = td.EntityId,
                        MeshId = ch.MeshId,
                        Visible = true,
                        WorldMatrix = Matrix4x4.Identity,
                        Material = new TerrainMaterialParams { IsCheckerboard = false, IsTerrainChunk = true, TerrainChunkX = ch.ChunkX, TerrainChunkZ = ch.ChunkZ, TerrainChunkLod = ch.CurrentLod }
                    });
                }

                if (showObjects)
                {
                    float baseY = MathF.Max(td.Heightmap.SampleHeight(0f, 0f), 115f) + 2.5f;
                    for (int i = 0; i < 4; i++)
                    {
                        float x = (i - 1.5f) * 3.8f;
                        list.Add(new SceneRenderable
                        {
                            EntityId = $"v34-obj-sphere-{i}",
                            MeshId = sphereMesh.Id,
                            Visible = true,
                            WorldMatrix = Matrix4x4.CreateScale(2.0f) * Matrix4x4.CreateTranslation(x, baseY + 1.1f, 0f),
                            Material = new TerrainMaterialParams { IsCheckerboard = false, BaseColor = Vector3.One, Roughness = 1.0f, MaterialId = layerSets[i].MaterialId, ObjectTextures = layerSets[i], NormalStrength = 1.1f }
                        });
                    }
                }
                return list;
            }

            bool Capture(string dir, string filename, TerrainData td, Vector3 camPos, Vector3 target, bool multiLayer, DebugViewMode mode, bool showObjs = false, float elev = 48f, float azim = 135f, bool fullAtmo = false)
            {
                string outPath = Path.Combine(dir, filename);
                renderer.UpdateRenderSettings(MakeSettings(multiLayer, mode, elev, azim, fullAtmo));
                var view = CoordinateSystem.CreateLookAtRH(camPos, target, Vector3.UnitY);
                renderer.SetCamera(view, proj, camPos);
                renderer.SetSceneRenderables(BuildRenderables(td, view * proj, showObjs));
                for (int i = 0; i < 3; i++) renderer.RenderFrame();
                bool ok = false;
                renderer.RequestNativeCapture(outPath, width, height, (success, _) => ok = success);
                renderer.RenderFrame();
                renderer.WaitForGpu();
                return ok && File.Exists(outPath);
            }

            float H(float x, float z) => hmHills.SampleHeight(x, z);
            var shots = new (string Name, bool Flat, Vector3 Pos, Vector3 Target, bool Objs, float Elev, float Azim, bool Atmo)[]
            {
                ("01_Dist_0.25m",       false, new Vector3(0f, H(0f, 0f) + 0.30f, 0.45f), new Vector3(0f, H(0f, -0.3f), -0.3f), false, 48f, 135f, false),
                ("02_Dist_0.50m",       false, new Vector3(0f, H(0f, 0f) + 0.55f, 1.0f),  new Vector3(0f, H(0f, -0.5f), -0.5f), false, 48f, 135f, false),
                ("03_Dist_1m",          false, new Vector3(0f, H(0f, 1f) + 1.1f, 1.5f),   new Vector3(0f, H(0f, -1.5f), -1.5f), false, 48f, 135f, false),
                ("04_Dist_2m",          false, new Vector3(0f, H(0f, 2f) + 1.5f, 2.5f),   new Vector3(0f, H(0f, -3f), -3f),     false, 48f, 135f, false),
                ("05_Dist_5m",          false, new Vector3(0f, H(0f, 5f) + 2.2f, 5f),     new Vector3(0f, H(0f, -6f), -6f),     false, 48f, 135f, false),
                ("06_Dist_10m",         false, new Vector3(0f, H(0f, 10f) + 4.2f, 10f),   new Vector3(0f, H(0f, -10f), -10f),   false, 48f, 135f, false),
                ("07_Dist_25m",         false, new Vector3(0f, H(0f, 25f) + 8.5f, 25f),   new Vector3(0f, H(0f, -15f), -15f),   false, 48f, 135f, false),
                ("08_Dist_50m",         false, new Vector3(0f, H(0f, 50f) + 16f, 50f),    new Vector3(0f, H(0f, -25f), -25f),   false, 48f, 135f, false),
                ("09_Dist_100m",        false, new Vector3(0f, H(0f, 100f) + 28f, 100f),  new Vector3(0f, H(0f, -40f), -40f),   false, 48f, 135f, false),
                ("10_Dist_250m",        false, new Vector3(0f, H(0f, 250f) + 75f, 250f),  new Vector3(0f, H(0f, -80f), -80f),   false, 48f, 135f, false),
                ("11_Dist_500m",        false, new Vector3(0f, H(0f, 450f) + 140f, 450f), new Vector3(0f, H(0f, -120f), -120f), false, 48f, 135f, false),
                ("12_Dist_1km",         false, new Vector3(0f, 320f, 700f),               new Vector3(0f, 25f, -300f),            false, 48f, 135f, false),
                ("13_Dist_2km",         false, new Vector3(0f, 460f, 950f),               new Vector3(0f, 20f, -450f),            false, 48f, 135f, false),
                ("14_Flat_AntiTiling",  true,  new Vector3(0f, 42f, 80f),                 new Vector3(0f, 0f, -160f),             false, 48f, 135f, false),
                ("15_Hills",            false, new Vector3(-90f, H(-90f, 80f) + 35f, 80f),new Vector3(40f, H(40f, -60f), -60f), false, 48f, 135f, false),
                ("16_Steep_Slopes",     false, new Vector3(65f, H(65f, 45f) + 18f, 45f),  new Vector3(110f, H(110f, -35f), -35f), false, 42f, 110f, false),
                ("17_Aerial",           false, new Vector3(0f, 380f, 40f),                new Vector3(0f, 20f, 0f),               false, 48f, 135f, false),
                ("18_Grazing",          false, new Vector3(0f, H(0f, 35f) + 2.0f, 35f),   new Vector3(0f, H(0f, -80f), -80f),   false, 22f, 135f, false),
                ("19_Side_Light",       false, new Vector3(0f, H(0f, 50f) + 18f, 50f),    new Vector3(0f, H(0f, -25f), -25f),   false, 24f, 45f,  false),
                ("20_Noon",             false, new Vector3(0f, H(0f, 50f) + 18f, 50f),    new Vector3(0f, H(0f, -25f), -25f),   false, 78f, 160f, false),
                ("21_Sunset",           false, new Vector3(0f, H(0f, 50f) + 18f, 50f),    new Vector3(0f, H(0f, -25f), -25f),   false, 8f,  255f, false),
                ("22_Full_Atmosphere",  false, new Vector3(0f, H(0f, 80f) + 24f, 80f),    new Vector3(0f, H(0f, -45f), -45f),   false, 28f, 135f, true),
                ("23_Objects_3D_PBR",   false, new Vector3(4.5f, MathF.Max(H(0f, 0f), 115f) + 7.5f, -14.5f), new Vector3(0f, MathF.Max(H(0f, 0f), 115f) + 3.0f, 0f), true, 48f, 135f, false),
            };

            var pairedNames = new List<string>();
            bool loadedFlat = false;
            foreach (var s in shots)
            {
                if (s.Flat != loadedFlat)
                {
                    LoadTerrainGeometry(s.Flat ? terrainFlat : terrainHills);
                    loadedFlat = s.Flat;
                }
                var td = s.Flat ? terrainFlat : terrainHills;
                string fn = $"{s.Name}_{width}x{height}.png";
                Capture(beforeDir, fn, td, s.Pos, s.Target, multiLayer: false, DebugViewMode.Lit, s.Objs, s.Elev, s.Azim, s.Atmo);
                Capture(afterDir, fn, td, s.Pos, s.Target, multiLayer: true, DebugViewMode.Lit, s.Objs, s.Elev, s.Azim, s.Atmo);
                pairedNames.Add(fn);
            }

            // Debug Views on Hills (25m overview) + 3D Objects (Tangents/Bitangents/TBN)
            LoadTerrainGeometry(terrainHills);
            var dbgCam = new Vector3(0f, H(0f, 25f) + 12f, 25f);
            var dbgTgt = new Vector3(0f, H(0f, -25f), -25f);
            var debugViews = new (string File, DebugViewMode Mode, bool Objs)[]
            {
                ($"Debug_BaseColor_{width}x{height}.png", DebugViewMode.MaterialBaseColor, false),
                ($"Debug_Normal_{width}x{height}.png", DebugViewMode.MaterialNormalMap, false),
                ($"Debug_Roughness_{width}x{height}.png", DebugViewMode.MaterialRoughness, false),
                ($"Debug_Metallic_{width}x{height}.png", DebugViewMode.MaterialMetallic, false),
                ($"Debug_AO_{width}x{height}.png", DebugViewMode.MaterialAo, false),
                ($"Debug_Height_{width}x{height}.png", DebugViewMode.MaterialHeight, false),
                ($"Debug_HeightBlend_{width}x{height}.png", DebugViewMode.MaterialHeightBlend, false),
                ($"Debug_SlopeMask_{width}x{height}.png", DebugViewMode.MaterialSlopeMask, false),
                ($"Debug_AltitudeMask_{width}x{height}.png", DebugViewMode.MaterialAltitudeMask, false),
                ($"Debug_CurvatureMask_{width}x{height}.png", DebugViewMode.MaterialCurvatureMask, false),
                ($"Debug_Layer0Weight_{width}x{height}.png", DebugViewMode.MaterialLayer0Weight, false),
                ($"Debug_Layer1Weight_{width}x{height}.png", DebugViewMode.MaterialLayer1Weight, false),
                ($"Debug_Layer2Weight_{width}x{height}.png", DebugViewMode.MaterialLayer2Weight, false),
                ($"Debug_Layer3Weight_{width}x{height}.png", DebugViewMode.MaterialLayer3Weight, false),
                ($"Debug_Layer4Weight_{width}x{height}.png", DebugViewMode.MaterialLayer4Weight, false),
                ($"Debug_Meso_{width}x{height}.png", DebugViewMode.MaterialMesoStructure, false),
                ($"Debug_Macro_{width}x{height}.png", DebugViewMode.MaterialMacroStructure, false),
                ($"Debug_TextureLod_{width}x{height}.png", DebugViewMode.MaterialTextureLod, false),
                ($"Debug_Coverage_{width}x{height}.png", DebugViewMode.Coverage, false),
                ($"Debug_Tangents_{width}x{height}.png", DebugViewMode.MeshTangents, true),
                ($"Debug_Bitangents_{width}x{height}.png", DebugViewMode.MeshBitangents, true),
                ($"Debug_TbnOrientation_{width}x{height}.png", DebugViewMode.MeshTbnOrientation, true),
            };
            foreach (var dv in debugViews)
            {
                var cPos = dv.Objs ? new Vector3(4.5f, MathF.Max(H(0f, 0f), 115f) + 7.5f, -14.5f) : dbgCam;
                var cTgt = dv.Objs ? new Vector3(0f, MathF.Max(H(0f, 0f), 115f) + 3.0f, 0f) : dbgTgt;
                Capture(debugDir, dv.File, terrainHills, cPos, cTgt, multiLayer: true, dv.Mode, dv.Objs);
            }

            WriteComparisonGalleryHtml(Path.Combine(compDir, "index.html"), pairedNames);
            var vram = renderer.GetTerrainVramDiagnostics();
            File.WriteAllText(Path.Combine(outputRoot, "v34_validation_summary.json"),
                JsonSerializer.Serialize(new { generatedUtc = DateTime.UtcNow, resolution = $"{width}x{height}", pairedCount = pairedNames.Count, debugCount = debugViews.Length, vram }, EngineJsonOptions.Default));
            EngineLogger.Info("V3.4Validation", $"Completed V3.4 suite: {pairedNames.Count} Before/After pairs + {debugViews.Length} debug views.");
            return 0;
        }
        catch (Exception ex)
        {
            EngineLogger.Error("V3.4Validation", "V3.4 capture suite failed", ex);
            return 1;
        }
    }

    public static int RunBenchmarks(int width = 1920, int height = 1080, int measuredFrames = 1000, int repetitions = 3)
    {
        try
        {
            EnginePaths.EnsureBaseDirectories();
            string outDir = Path.Combine(EnginePaths.ScreenshotsDirectory, "UniversalPBR", "V3_4", "Benchmarks");
            Directory.CreateDirectory(outDir);
            string validationProj = Path.Combine(EnginePaths.RootDirectory, "Cache", "ValidationProject");
            var (terraDir, terraDoc, layerSets, layerDescs) = EnsureV34TerrainMaterials(validationProj);

            using var renderer = new D3D12Renderer();
            renderer.InitializeForComposition(width, height);
            UploadBaseTerra4K(renderer, terraDir, terraDoc);
            for (int i = 0; i < 4; i++)
                renderer.UploadTerrainSecondaryLayerTextures(i + 1, layerSets[i]);

            const int wSz = 512;
            var weights = new byte[wSz * wSz * 4];
                    for (int i = 0; i < wSz * wSz; i++) weights[i * 4 + 1] = 255;
            renderer.UploadTerrainWeightMap(weights, wSz);

            var valScene = ValidationSceneBuilder.CreateValidationScene();
            var proj = CoordinateSystem.CreatePerspectiveFieldOfViewRH(CoordinateSystem.DegreesToRadians(58f), width / (float)height, 0.1f, 15000f);
            var camPos = new Vector3(0f, 130f, 60f);
            var camTarget = new Vector3(0f, 25f, -45f);
            var view = CoordinateSystem.CreateLookAtRH(camPos, camTarget, Vector3.UnitY);

            var results = new List<object>();
            foreach (var (tLabel, sizeM, res) in new (string, float, int)[] { ("2 x 2 km", 2000f, 1025), ("4 x 4 km", 4000f, 2049) })
            {
                renderer.ClearMeshes();
                var hm = new TerrainHeightmap(res, sizeM, sizeM, -300f, 600f);
                var td = new TerrainData("v34-bench", hm, 64);
                new TerrainSculptSystem().GenerateProceduralRelief(td, TerrainProceduralPreset.Mountains, 110f, 0.0022f, 404, 4, false, true, null);
                foreach (var m in td.CollectChunkUpdates(camPos, forceAll: true))
                    renderer.UploadOrUpdateMesh(m.Id, m);
                renderer.UploadTerrainCurvatureMap(TerrainMaterialDistribution.BuildGpuCurvatureTexture(hm, 256), 256);

                var planes = TerrainData.ExtractFrustumPlanes(view * proj);
                var renderables = td.EnumerateChunks()
                    .Where(c => c.IntersectsFrustum(planes))
                    .Select(c => new SceneRenderable
                    {
                        EntityId = td.EntityId, MeshId = c.MeshId, Visible = true, WorldMatrix = Matrix4x4.Identity,
                        Material = new TerrainMaterialParams { IsCheckerboard = false, IsTerrainChunk = true, TerrainChunkX = c.ChunkX, TerrainChunkZ = c.ChunkZ, TerrainChunkLod = c.CurrentLod }
                    }).ToList();

                var scenarios = new (string Id, bool MultiLayer, bool FullLighting, bool FullScene, bool VSync)[]
                {
                    ("A_Ground079S_Original", false, false, false, false),
                    ("B_V34_MultiLayer", true, false, false, false),
                    ("C_V34_MultiLayer_FullLighting", true, true, false, false),
                    ("D_FullScene_Atmo_Clouds_Fog", true, true, true, false),
                    ("VSync_FramePacing_MultiLayer", true, true, false, true),
                };

                foreach (var sc in scenarios)
                {
                    var rs = new RenderSettings
                    {
                        Preset = GraphicsPreset.Gtx1650Optimized,
                        VSync = sc.VSync,
                        ShowGrid = false,
                        ShowEditorOverlays = false,
                        Atmosphere = valScene.Environment.Atmosphere,
                        Sun = valScene.Environment.Sun,
                        GlobalIllumination = sc.FullLighting ? valScene.Environment.GlobalIllumination : new GlobalIlluminationSettings { Mode = GlobalIlluminationMode.SkyIrradiance },
                        AmbientOcclusion = sc.FullLighting ? valScene.Environment.AmbientOcclusion : new AmbientOcclusionSettings { Mode = AmbientOcclusionMode.Off },
                        PostProcessing = valScene.Environment.PostProcessing,
                        VolumetricClouds = new VolumetricCloudSettings { Enabled = sc.FullScene },
                        VolumetricLighting = new VolumetricLightingSettings { Enabled = sc.FullScene },
                        TerrainWorldRectXZ = new Vector4(-sizeM * 0.5f, -sizeM * 0.5f, sizeM * 0.5f, sizeM * 0.5f),
                        TerrainHeightRange = new Vector2(-100f, 250f),
                        HasPaintedPbrLayer = true,
                        Layer1PhysicalSizeMeters = 4.0f,
                        Layer1AnisotropicLevel = 8,
                        Layer1AntiTilingEnabled = true,
                        Layer1AntiTilingQuality = 2,
                        Layer1StochasticBlend = 0.78f,
                        Layer1TriplanarEnabled = true,
                        Layer1PomQuality = 1,
                        Layer1PomSamples = 16,
                        TerrainMultiLayerIndependentEnabled = sc.MultiLayer,
                        TerrainLayers = layerDescs
                    };
                    renderer.UpdateRenderSettings(rs);
                    renderer.SetCamera(view, proj, camPos);
                    renderer.SetSceneRenderables(renderables);

                    var repStats = new List<(double avgFps, double oneLow, double minFps, double meanMs, double p95Ms, double p99Ms, double cpuMs, double gpuMs)>();
                    for (int rep = 0; rep < repetitions; rep++)
                    {
                        for (int w = 0; w < 60; w++) renderer.RenderFrame();
                        var fList = new List<double>(measuredFrames);
                        var cList = new List<double>(measuredFrames);
                        var gList = new List<(long idx, double ms)>(measuredFrames);
                        for (int f = 0; f < measuredFrames; f++)
                        {
                            var tel = renderer.RenderFrame();
                            fList.Add(tel.RawFrameTimeMs);
                            cList.Add(tel.RawCpuFrameTimeMs);
                            gList.Add((tel.GpuSampleFrameIndex, tel.RawGpuFrameTimeMs));
                        }
                        var fStat = BenchmarkMetricsCalculator.ComputeDistributionStats(fList);
                        var cStat = BenchmarkMetricsCalculator.ComputeDistributionStats(cList);
                        var validG = BenchmarkMetricsCalculator.FilterValidGpuSamples(gList, 0, long.MaxValue, out _);
                        var gStat = BenchmarkMetricsCalculator.ComputeDistributionStats(validG);
                        double avgFps = fStat.Mean > 0 ? 1000.0 / fStat.Mean : 0;
                        double minFps = fStat.Max > 0 ? 1000.0 / fStat.Max : 0;
                        double oneLow = BenchmarkMetricsCalculator.ComputeOnePercentLowFps(fList);
                        repStats.Add((avgFps, oneLow, minFps, fStat.Mean, fStat.P95, fStat.P99, cStat.Mean, gStat.Mean));
                    }

                    double Med(Func<(double avgFps, double oneLow, double minFps, double meanMs, double p95Ms, double p99Ms, double cpuMs, double gpuMs), double> sel)
                        => BenchmarkMetricsCalculator.ComputeMedian(repStats.Select(sel).ToList());

                    results.Add(new
                    {
                        terrain = tLabel,
                        scenario = sc.Id,
                        resolution = $"{width}x{height}",
                        vSync = sc.VSync,
                        frames = measuredFrames,
                        repetitions,
                        medianAvgFps = Math.Round(Med(x => x.avgFps), 2),
                        medianOnePercentLowFps = Math.Round(Med(x => x.oneLow), 2),
                        medianMinFps = Math.Round(Med(x => x.minFps), 2),
                        medianFrameTimeMs = Math.Round(Med(x => x.meanMs), 3),
                        medianP95Ms = Math.Round(Med(x => x.p95Ms), 3),
                        medianP99Ms = Math.Round(Med(x => x.p99Ms), 3),
                        medianCpuMs = Math.Round(Med(x => x.cpuMs), 3),
                        medianGpuMs = Math.Round(Med(x => x.gpuMs), 3)
                    });
                }
            }

            string jsonPath = Path.Combine(outDir, $"pbr_v34_benchmark_{width}x{height}.json");
            File.WriteAllText(jsonPath, JsonSerializer.Serialize(new { benchmarkVersion = "V3.4", generatedUtc = DateTime.UtcNow, gpuName = renderer.GpuName, vram = renderer.GetTerrainVramDiagnostics(), cases = results }, EngineJsonOptions.Default));
            EngineLogger.Info("V3.4Benchmark", $"Completed V3.4 benchmark {width}x{height} -> {jsonPath}");
            return 0;
        }
        catch (Exception ex)
        {
            EngineLogger.Error("V3.4Benchmark", "V3.4 benchmark failed", ex);
            return 1;
        }
    }

    private static (string terraDir, PbrMaterialAssetDocument terraDoc, ObjectPbrTextureSet[] layerSets, TerrainLayerGpuDescriptor[] layerDescs) EnsureV34TerrainMaterials(string validationProj)
    {
        var store = new AssetStoreService();
        string terraDir = Path.Combine(validationProj, "Assets", "Materials", "Ground", "Terra");
        if (!File.Exists(Path.Combine(terraDir, "Textures", "BaseColor.png")))
        {
            var prog = store.InstallToProjectAsync(AssetStoreService.Ground079sId, validationProj, "4K", _ => { }, CancellationToken.None).GetAwaiter().GetResult();
            if (!string.IsNullOrWhiteSpace(prog.InstalledDirectory)) terraDir = prog.InstalledDirectory;
        }
        var terraDoc = PbrMaterialProcessing.EnsureInstalledMaterialProcessed(terraDir)
            ?? throw new InvalidOperationException("Terra 4K não encontrado.");

        var specs = new[]
        {
            ("TerraFina",    "material.ground037", "ground037", "Materiais PBR / Superfícies / Solo",     "fine_soil", Path.Combine(EnginePaths.RootDirectory, "AssetStore", "ExternalCC0", "Ground037_2K-JPG.zip"), "CC0 1.0 Universal (AmbientCG Ground037)"),
            ("Cascalho",     "material.gravel043", "gravel043", "Materiais PBR / Superfícies / Cascalho", "gravel",    @"C:\Users\Cliente Xpert\Downloads\Gravel043_4K-JPG.zip", "CC0 1.0 Universal (AmbientCG Gravel043)"),
            ("RochaExposta", "material.rock060",   "rock060",   "Materiais PBR / Superfícies / Rocha",    "rock",      @"C:\Users\Cliente Xpert\Downloads\Rock060_4K-JPG.zip",   "CC0 1.0 Universal (AmbientCG Rock060)"),
            ("Sedimentos",   "material.ground080", "ground080", "Materiais PBR / Superfícies / Solo",     "mud",       @"C:\Users\Cliente Xpert\Downloads\Ground080_4K-JPG.zip", "CC0 1.0 Universal (AmbientCG Ground080)"),
        };

        var sets = new List<ObjectPbrTextureSet>(4);
        var descs = new List<TerrainLayerGpuDescriptor>(4);
        int seed = 101;
        foreach (var (name, id, slug, catPath, catKey, zipPath, license) in specs)
        {
            if (!store.GetCatalog(validationProj).Any(a => a.Id == id))
                store.ImportPackageFromZip(id, slug, name, catPath, catKey, $"Material CC0 ({name}).", license, zipPath, true, false, [name, catKey, "CC0"]);

            var profile = PbrMaterialClassifier.GetProfile(PbrMaterialClassifier.Classify(name, name, catKey));
            string dir = Path.Combine(validationProj, "Assets", "Materials", profile.AssetFolder, name);
            if (!File.Exists(Path.Combine(dir, "Textures", "BaseColor.png")))
            {
                var prog = store.InstallToProjectAsync(id, validationProj, "2K", _ => { }, CancellationToken.None).GetAwaiter().GetResult();
                if (!string.IsNullOrWhiteSpace(prog.InstalledDirectory)) dir = prog.InstalledDirectory;
            }
            var texSet = PbrMaterialProcessing.ResolveObjectTextureSet(dir, id)
                ?? throw new InvalidOperationException($"Falha ao resolver texturas para '{name}'.");
            sets.Add(texSet);

            var layer = new TerrainMaterialLayer { Id = slug, Name = name, AssetId = id, CategoryKey = catKey, DistributionSeed = seed += 23 };
            layer.ApplyRecommendedDefaults(catKey);
            layer.AutoDistribution = true;
            descs.Add(new TerrainLayerGpuDescriptor
            {
                Enabled = true,
                PhysicalScaleMeters = layer.PhysicalScaleMeters,
                NormalStrength = layer.NormalStrength,
                RoughnessScale = layer.RoughnessScale,
                HeightInfluence = layer.HeightInfluence,
                HeightBlendContrast = layer.HeightBlendContrast,
                AutoDistribution = true,
                SlopeMinDeg = layer.SlopeMinDegrees,
                SlopeMaxDeg = layer.SlopeMaxDegrees,
                AltitudeMinM = layer.AltitudeMinMeters,
                AltitudeMaxM = layer.AltitudeMaxMeters,
                CurvatureInfluence = layer.CurvatureInfluence,
                RegionalVariationStrength = layer.RegionalVariationStrength,
                AntiTilingEnabled = layer.AntiTilingEnabled,
                AntiTilingQuality = layer.AntiTilingQuality,
                TriplanarEnabled = layer.TriplanarEnabled,
                PreserveUvDirection = layer.PreserveUvDirection,
                BlendPriority = layer.BlendPriority,
                DistributionSeed = layer.DistributionSeed,
                ManualPaintPriority = layer.ManualPaintPriority,
                Intensity = layer.Intensity,
                NormalIsOpenGL = texSet.NormalIsOpenGL
            });
        }

        return (terraDir, terraDoc, sets.ToArray(), descs.ToArray());
    }

    private static void UploadBaseTerra4K(D3D12Renderer renderer, string terraDir, PbrMaterialAssetDocument terraDoc)
    {
        string texDir = Path.Combine(terraDir, "Textures");
        string derDir = Path.Combine(texDir, "Derived");
        string? Map(string key, params string[] names)
        {
            if (terraDoc.Textures.TryGetValue(key, out var rel) && !string.IsNullOrWhiteSpace(rel))
            {
                var abs = Path.GetFullPath(Path.Combine(terraDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                if (File.Exists(abs)) return abs;
            }
            foreach (var n in names) { var p = Path.Combine(texDir, n); if (File.Exists(p)) return p; }
            return null;
        }
        string? Der(string n) { var p = Path.Combine(derDir, n); return File.Exists(p) ? p : null; }
        renderer.UploadTerrainLayerPbrTextures(
            Map("BaseColor", "BaseColor.png"), Map("NormalDX", "Normal.png", "NormalDX.png") ?? Map("NormalGL", "NormalGL.png"),
            Map("Roughness", "Roughness.png"), Map("AmbientOcclusion", "AmbientOcclusion.png"), Map("Height", "Height.png"),
            Map("Metallic", "Metallic.png"), Map("Emissive", "Emissive.png"), Map("ClearCoat", "ClearCoat.png"), Map("ClearCoatRoughness", "ClearCoatRoughness.png"),
            Der("MesoModulation.png"), Der("RegionalModulation.png"), Der("MacroModulation.png"), Der("MesoNormal.png"));
    }

    private static void WriteComparisonGalleryHtml(string path, IReadOnlyList<string> fileNames)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang='pt-BR'><head><meta charset='utf-8'><title>Universal PBR V3.3 vs V3.4 — Galeria</title>");
        sb.AppendLine("<style>body{background:#0b0e14;color:#e5e7eb;font-family:system-ui,sans-serif;margin:24px;} h1{font-size:22px;} .grid{display:grid;grid-template-columns:1fr 1fr;gap:12px;margin-bottom:28px;} img{width:100%;border-radius:6px;border:1px solid #262b36;} .card{background:#121620;padding:14px;border-radius:8px;margin-bottom:20px;} .lbl{font-size:12px;color:#94a3b8;margin-bottom:4px;}</style></head><body>");
        sb.AppendLine("<h1>Universal PBR V3.3 (Antes) vs V3.4 (Depois — 5 Camadas CC0 Independentes)</h1>");
        foreach (var fn in fileNames)
        {
            sb.AppendLine($"<div class='card'><div><strong>{fn}</strong></div><div class='grid'><div><div class='lbl'>V3.3 (Before)</div><img src='../Before/{fn}' loading='lazy'/></div><div><div class='lbl'>V3.4 (After)</div><img src='../After/{fn}' loading='lazy'/></div></div></div>");
        }
        sb.AppendLine("</body></html>");
        File.WriteAllText(path, sb.ToString());
    }
}
