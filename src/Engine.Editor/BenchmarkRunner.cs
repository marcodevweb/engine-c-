using System.Diagnostics;
using System.Numerics;
using System.Text.Json;
using Engine.Core;
using Engine.Editor.Bridge;
using Engine.Graphics;
using Engine.Graphics.D3D12;
using Engine.Lighting;
using Engine.Mathematics;
using Engine.Scene;
using Engine.Serialization;
using Engine.Terrain;

namespace Engine.Editor;

public static class BenchmarkRunner
{
    public sealed record BenchmarkCaseResult(
        string Name,
        string Resolution,
        int TriangleCount,
        int DrawCalls,
        int FramesRendered,
        double AverageFps,
        double OnePercentLowFps,
        double AverageFrameTimeMs,
        double GpuFrameTimeMs,
        double CpuFrameTimeMs,
        long ProcessRamMb,
        ulong VramUsedMb,
        IReadOnlyList<RenderPassTiming> PassTimings
    );

    public static int Run()
    {
        try
        {
            EnginePaths.EnsureBaseDirectories();
            var benchDir = Path.Combine(EnginePaths.RootDirectory, "Benchmarks", "VolumetricLighting");
            Directory.CreateDirectory(benchDir);

            using var renderer = new D3D12Renderer();
            renderer.InitializeForComposition(1280, 720);

            var valScene = ValidationSceneBuilder.CreateValidationScene();
            var renderables = new List<SceneRenderable>();
            foreach (var ent in valScene.Entities)
            {
                if (ent.Kind == EntityKind.Terrain && ent.Terrain is not null)
                {
                    var mesh = TerrainGenerator.GenerateFlatMesh(ent.Id, ent.Terrain, 1);
                    renderer.UploadOrUpdateMesh(ent.Id, mesh);
                    renderables.Add(new SceneRenderable
                    {
                        EntityId = ent.Id,
                        MeshId = ent.Id,
                        Visible = true,
                        WorldMatrix = Matrix4x4.Identity,
                        Material = ent.Terrain.ToMaterialParams()
                    });
                }
                else if (ent.Kind == EntityKind.Primitive && ent.Primitive is not null)
                {
                    var mesh = PrimitiveMeshGenerator.Generate(ent.Id, ent.Primitive.Shape, 1);
                    renderer.UploadOrUpdateMesh(ent.Id, mesh);
                    renderables.Add(new SceneRenderable
                    {
                        EntityId = ent.Id,
                        MeshId = ent.Id,
                        Visible = true,
                        WorldMatrix = CoordinateSystem.CreateTransformMatrix(ent.Transform.Position, ent.Transform.Rotation, ent.Transform.Scale),
                        Material = ent.Primitive.Material.ToRenderMaterial()
                    });
                }
            }
            renderer.SetSceneRenderables(renderables);

            var results = new List<BenchmarkCaseResult>();
            foreach (var (w, h) in new[] { (702, 494), (1280, 720), (1920, 1080) })
            {
                renderer.Resize(w, h);
                var camPos = valScene.Camera.Position;
                // Slightly upward pitch so both terrain shadows and volumetric clouds are in frustum
                var view = CoordinateSystem.CreateLookAtRH(camPos, camPos + new Vector3(0f, 0.04f, -1f), Vector3.UnitY);
                var proj = CoordinateSystem.CreatePerspectiveFieldOfViewRH(
                    CoordinateSystem.DegreesToRadians(60f),
                    (float)w / h,
                    0.25f,
                    15000f);
                renderer.SetCamera(view, proj, camPos);

                // Phase 4 mandatory volumetric lighting & god rays benchmark matrix
                results.Add(RunCase(renderer, "Antes da Atualização (Sem Iluminação Volumétrica)", w, h, MakeVolCase(volEnabled: false, godRays: false, cloudOcc: false, objOcc: false, temporal: false, quality: VolumetricQualityPreset.Gtx1650Optimized)));
                results.Add(RunCase(renderer, "God Rays Desativados (Height Fog apenas)", w, h, MakeVolCase(volEnabled: true, godRays: false, cloudOcc: false, objOcc: false, temporal: true, quality: VolumetricQualityPreset.Gtx1650Optimized)));
                results.Add(RunCase(renderer, "God Rays Ativados", w, h, MakeVolCase(volEnabled: true, godRays: true, cloudOcc: false, objOcc: false, temporal: false, quality: VolumetricQualityPreset.Gtx1650Optimized)));
                results.Add(RunCase(renderer, "Oclusão por Nuvens Ativada", w, h, MakeVolCase(volEnabled: true, godRays: true, cloudOcc: true, objOcc: false, temporal: false, quality: VolumetricQualityPreset.Gtx1650Optimized)));
                results.Add(RunCase(renderer, "Oclusão por Objetos (CSM) Ativada", w, h, MakeVolCase(volEnabled: true, godRays: true, cloudOcc: true, objOcc: true, temporal: false, quality: VolumetricQualityPreset.Gtx1650Optimized)));
                results.Add(RunCase(renderer, "Reprojeção Temporal Ativada", w, h, MakeVolCase(volEnabled: true, godRays: true, cloudOcc: true, objOcc: true, temporal: true, quality: VolumetricQualityPreset.Gtx1650Optimized)));

                foreach (var preset in new[]
                {
                    (VolumetricQualityPreset.Low, "Predefinição: Baixo (Low)"),
                    (VolumetricQualityPreset.Medium, "Predefinição: Médio (Medium)"),
                    (VolumetricQualityPreset.High, "Predefinição: Alto (High)"),
                    (VolumetricQualityPreset.Ultra, "Predefinição: Ultra"),
                    (VolumetricQualityPreset.Gtx1650Optimized, "Predefinição: GTX 1650 Otimizado")
                })
                {
                    results.Add(RunCase(renderer, preset.Item2, w, h, MakeVolCase(volEnabled: true, godRays: true, cloudOcc: true, objOcc: true, temporal: true, quality: preset.Item1)));
                }
            }

            var report = new
            {
                timestampUtc = DateTime.UtcNow,
                gpuName = renderer.GpuName,
                dedicatedVramMb = renderer.DedicatedVramMb,
                graphicsApi = "DirectX 12",
                vsync = false,
                cases = results
            };

            var outPath = Path.Combine(benchDir, "god_rays_refinement_benchmark.json");
            var legacyPath = Path.Combine(benchDir, "phase4_benchmark.json");
            var jsonOut = JsonSerializer.Serialize(report, EngineJsonOptions.Default);
            AtomicFileWriter.WriteAllTextAtomic(outPath, jsonOut, createBackup: false);
            AtomicFileWriter.WriteAllTextAtomic(legacyPath, jsonOut, createBackup: false);
            EngineLogger.Info("Benchmark", $"Completed God Rays Refinement D3D12 benchmark -> {outPath}");

            // Phase 5 — Benchmark completo de Névoa Volumétrica Global e Local
            var fogResults = RunPhase5FogBenchmarks(renderer, valScene);
            var fogBenchDir = Path.Combine(EnginePaths.RootDirectory, "Benchmarks", "VolumetricFog");
            Directory.CreateDirectory(fogBenchDir);
            var fogReport = new
            {
                timestampUtc = DateTime.UtcNow,
                gpuName = renderer.GpuName,
                dedicatedVramMb = renderer.DedicatedVramMb,
                graphicsApi = "DirectX 12",
                vsync = false,
                cases = fogResults
            };
            var phase5Path = Path.Combine(fogBenchDir, "phase5_benchmark.json");
            AtomicFileWriter.WriteAllTextAtomic(
                phase5Path,
                JsonSerializer.Serialize(fogReport, EngineJsonOptions.Default),
                createBackup: false);
            EngineLogger.Info("Benchmark", $"Completed Phase 5 Volumetric Fog benchmark -> {phase5Path}");

            // Correção de Artefatos Quadriculados — Matriz Comparativa de Froxels & Temporal na GTX 1650
            var animResults = RunFogAnimationMatrix(renderer, valScene);
            var animReport = new
            {
                timestampUtc = DateTime.UtcNow,
                gpuName = renderer.GpuName,
                dedicatedVramMb = renderer.DedicatedVramMb,
                graphicsApi = "DirectX 12",
                vsync = false,
                cases = animResults
            };
            var animPath = Path.Combine(fogBenchDir, "fog_animation_benchmark.json");
            AtomicFileWriter.WriteAllTextAtomic(
                animPath,
                JsonSerializer.Serialize(animReport, EngineJsonOptions.Default),
                createBackup: false);
            EngineLogger.Info("Benchmark", $"Completed Fog Animation Artifacts benchmark -> {animPath}");
            return 0;
        }
        catch (Exception ex)
        {
            EngineLogger.Error("Benchmark", "Phase 2 benchmark failed", ex);
            return 1;
        }
    }

    private static RenderSettings MakeVolCase(
        bool volEnabled,
        bool godRays,
        bool cloudOcc,
        bool objOcc,
        bool temporal,
        VolumetricQualityPreset quality)
    {
        var clouds = new VolumetricCloudSettings();
        VolumetricCloudSettings.ApplyQualityPreset(clouds, CloudQualityPreset.Gtx1650Optimized);

        var vol = new VolumetricLightingSettings();
        VolumetricLightingSettings.ApplyAtmosphericPreset(vol, VolumetricLightingPreset.RealisticCloudGodRays);
        VolumetricLightingSettings.ApplyQualityPreset(vol, quality);
        vol.Enabled = volEnabled;
        vol.GodRaysEnabled = godRays;
        vol.CloudShadowsEnabled = cloudOcc;
        vol.ObjectShadowsEnabled = objOcc;
        vol.TemporalReprojection = temporal;

        var s = new RenderSettings
        {
            VSync = false,
            TargetFps = 1000,
            ShowGrid = true,
            DebugView = DebugViewMode.Lit,
            Atmosphere = AtmosphereSettings.CreateEarthDefaults(),
            Sun = new SunSettings
            {
                Enabled = true,
                ElevationDegrees = 24f,
                AzimuthDegrees = 148f,
                CastShadows = true,
                CascadeCount = 4,
                ShadowResolution = 2048,
                ShadowFilter = ShadowFilterMode.Pcf
            },
            AmbientOcclusion = new AmbientOcclusionSettings
            {
                Mode = AmbientOcclusionMode.Gtao,
                HalfResolution = true
            },
            GlobalIllumination = new GlobalIlluminationSettings
            {
                Mode = GlobalIlluminationMode.Hybrid
            },
            VolumetricClouds = clouds,
            VolumetricLighting = vol
        };
        return s;
    }

    private static BenchmarkCaseResult RunCase(D3D12Renderer renderer, string name, int w, int h, RenderSettings settings)
    {
        renderer.UpdateRenderSettings(settings);

        for (int i = 0; i < 20; i++) renderer.RenderFrame();

        const int frames = 120;
        var frameTimes = new double[frames];
        RenderTelemetry last = new();

        var totalSw = Stopwatch.StartNew();
        for (int i = 0; i < frames; i++)
        {
            var fSw = Stopwatch.StartNew();
            last = renderer.RenderFrame();
            fSw.Stop();
            frameTimes[i] = fSw.Elapsed.TotalMilliseconds;
        }
        totalSw.Stop();

        Array.Sort(frameTimes);
        double p99 = frameTimes[(int)(frames * 0.99)];
        double onePercentLow = p99 > 0.01 ? 1000.0 / p99 : last.Fps;
        double avgFps = frames / Math.Max(totalSw.Elapsed.TotalSeconds, 0.0001);
        double avgMs = (totalSw.Elapsed.TotalMilliseconds) / frames;

        return new BenchmarkCaseResult(
            name,
            $"{w}x{h}",
            last.TriangleCount,
            last.DrawCalls,
            frames,
            Math.Round(avgFps, 1),
            Math.Round(onePercentLow, 1),
            Math.Round(avgMs, 3),
            last.GpuFrameTimeMs,
            last.CpuFrameTimeMs,
            last.ProcessRamMb,
            last.VramUsedMb,
            last.PassTimings);
    }

    private static List<BenchmarkCaseResult> RunPhase5FogBenchmarks(D3D12Renderer renderer, SceneDocument baseScene)
    {
        var results = new List<BenchmarkCaseResult>();
        var shapes = new[]
        {
            FogVolumeShape.Box,
            FogVolumeShape.Sphere,
            FogVolumeShape.Ellipsoid,
            FogVolumeShape.Cylinder,
            FogVolumeShape.Capsule
        };

        List<SceneEntity> MakeFogList(int count, bool includeGlobal, bool overlapColors, FogQualityPreset quality)
        {
            var list = new List<SceneEntity>();
            if (includeGlobal)
            {
                var gf = FogVolumeComponentData.CreateForType(FogVolumeKind.Global, FogVolumeShape.Box);
                gf.QualityPreset = quality;
                gf.TemporalReprojection = true;
                list.Add(new SceneEntity
                {
                    Id = "bench-global",
                    Name = "Global",
                    Kind = EntityKind.FogVolume,
                    Visible = true,
                    Transform = new TransformData { Position = Vector3.Zero },
                    FogVolume = gf
                });
            }

            for (int i = 0; i < count; i++)
            {
                var lf = FogVolumeComponentData.CreateForType(FogVolumeKind.Local, shapes[i % shapes.Length]);
                lf.QualityPreset = quality;
                lf.WidthMeters = 18f;
                lf.LengthMeters = 18f;
                lf.HeightMeters = 8f;
                if (overlapColors)
                {
                    lf.ColorHex = (i % 3) switch { 0 => "#93C5FD", 1 => "#FDBA74", _ => "#A7F3D0" };
                    lf.BlendMode = FogBlendMode.Additive;
                }
                float angle = i * 0.55f;
                float radius = overlapColors ? 3.5f * (i % 3) : 12f + (i / 6) * 20f;
                list.Add(new SceneEntity
                {
                    Id = $"bench-local-{i}",
                    Name = $"Local-{i}",
                    Kind = EntityKind.FogVolume,
                    Visible = true,
                    Transform = new TransformData
                    {
                        Position = new Vector3(MathF.Cos(angle) * radius, 0f, MathF.Sin(angle) * radius - 8f)
                    },
                    FogVolume = lf
                });
            }
            return list;
        }

        foreach (var (w, h) in new[] { (702, 494), (1280, 720), (1920, 1080) })
        {
            renderer.Resize(w, h);
            var camPos = baseScene.Camera.Position;
            var view = CoordinateSystem.CreateLookAtRH(camPos, camPos + new Vector3(0f, 0.04f, -1f), Vector3.UnitY);
            var proj = CoordinateSystem.CreatePerspectiveFieldOfViewRH(
                CoordinateSystem.DegreesToRadians(60f), (float)w / h, 0.25f, 15000f);
            renderer.SetCamera(view, proj, camPos);

            void BenchFog(
                string label,
                List<SceneEntity> fogEntities,
                bool godRays,
                bool objShadows,
                bool cloudShadows,
                VolumetricQualityPreset volQuality = VolumetricQualityPreset.Gtx1650Optimized)
            {
                var doc = new SceneDocument { Entities = fogEntities };
                var gpuVols = ViewportGizmoController.BuildGpuFogVolumes(doc, 0f);
                renderer.SetFogVolumes(gpuVols);
                var rs = MakeVolCase(
                    volEnabled: fogEntities.Count > 0 || godRays,
                    godRays: godRays,
                    cloudOcc: cloudShadows,
                    objOcc: objShadows,
                    temporal: true,
                    quality: volQuality);
                results.Add(RunCase(renderer, label, w, h, rs));
            }

            BenchFog("Base sem Névoa (0 volumes)", new List<SceneEntity>(), godRays: false, objShadows: false, cloudShadows: false);
            BenchFog("Névoa Global", MakeFogList(0, includeGlobal: true, overlapColors: false, FogQualityPreset.Gtx1650Optimized), godRays: false, objShadows: true, cloudShadows: true);
            BenchFog("1 Volume Local", MakeFogList(1, includeGlobal: false, overlapColors: false, FogQualityPreset.Gtx1650Optimized), godRays: false, objShadows: true, cloudShadows: true);
            BenchFog("5 Volumes Locais Mistos", MakeFogList(5, includeGlobal: false, overlapColors: false, FogQualityPreset.Gtx1650Optimized), godRays: false, objShadows: true, cloudShadows: true);
            BenchFog("20 Volumes Locais", MakeFogList(20, includeGlobal: false, overlapColors: false, FogQualityPreset.Gtx1650Optimized), godRays: false, objShadows: true, cloudShadows: true);
            BenchFog("50 Volumes Locais", MakeFogList(50, includeGlobal: false, overlapColors: false, FogQualityPreset.Gtx1650Optimized), godRays: false, objShadows: true, cloudShadows: true);
            BenchFog("Volumes Sobrepostos Coloridos", MakeFogList(4, includeGlobal: false, overlapColors: true, FogQualityPreset.Gtx1650Optimized), godRays: false, objShadows: true, cloudShadows: true);
            BenchFog("Névoa + God Rays", MakeFogList(3, includeGlobal: true, overlapColors: false, FogQualityPreset.Gtx1650Optimized), godRays: true, objShadows: true, cloudShadows: true);
            BenchFog("Névoa + Sombras Sol/Nuvens", MakeFogList(4, includeGlobal: true, overlapColors: false, FogQualityPreset.Gtx1650Optimized), godRays: true, objShadows: true, cloudShadows: true);
            BenchFog("Qualidade: Low", MakeFogList(5, includeGlobal: true, overlapColors: false, FogQualityPreset.Low), godRays: true, objShadows: true, cloudShadows: true, VolumetricQualityPreset.Low);
            BenchFog("Qualidade: Medium", MakeFogList(5, includeGlobal: true, overlapColors: false, FogQualityPreset.Medium), godRays: true, objShadows: true, cloudShadows: true, VolumetricQualityPreset.Medium);
            BenchFog("Qualidade: High", MakeFogList(5, includeGlobal: true, overlapColors: false, FogQualityPreset.High), godRays: true, objShadows: true, cloudShadows: true, VolumetricQualityPreset.High);
            BenchFog("Qualidade: Ultra", MakeFogList(5, includeGlobal: true, overlapColors: false, FogQualityPreset.Ultra), godRays: true, objShadows: true, cloudShadows: true, VolumetricQualityPreset.Ultra);
            BenchFog("Qualidade: GTX 1650 Otimizado", MakeFogList(5, includeGlobal: true, overlapColors: false, FogQualityPreset.Gtx1650Optimized), godRays: true, objShadows: true, cloudShadows: true, VolumetricQualityPreset.Gtx1650Optimized);
        }

        renderer.SetFogVolumes(Array.Empty<GpuFogVolumeData>());
        return results;
    }

    private static List<BenchmarkCaseResult> RunFogAnimationMatrix(D3D12Renderer renderer, SceneDocument baseScene)
    {
        var results = new List<BenchmarkCaseResult>();

        var gf = FogVolumeComponentData.CreateForType(FogVolumeKind.Ground, FogVolumeShape.Box);
        gf.Density = 0.045f;
        gf.AnimationEnabled = true;
        gf.WindSpeedMps = 4.2f;
        var entities = new List<SceneEntity>
        {
            new SceneEntity
            {
                Id = "anim-ground",
                Name = "AnimGroundFog",
                Kind = EntityKind.FogVolume,
                Visible = true,
                Transform = new TransformData { Position = Vector3.Zero },
                FogVolume = gf
            }
        };
        for (int i = 0; i < 3; i++)
        {
            var lf = FogVolumeComponentData.CreateForType(FogVolumeKind.Local, (FogVolumeShape)i);
            lf.Density = 0.06f;
            lf.AnimationEnabled = true;
            lf.WindSpeedMps = 3.5f;
            entities.Add(new SceneEntity
            {
                Id = $"anim-local-{i}",
                Name = $"AnimLocal-{i}",
                Kind = EntityKind.FogVolume,
                Visible = true,
                Transform = new TransformData { Position = new Vector3((i - 1) * 14f, 0f, -16f) },
                FogVolume = lf
            });
        }

        var doc = new SceneDocument { Entities = entities };
        renderer.SetFogVolumes(ViewportGizmoController.BuildGpuFogVolumes(doc, 0f));

        foreach (var (w, h) in new[] { (1200, 632), (1280, 720), (1920, 1080) })
        {
            renderer.Resize(w, h);
            var camPos = baseScene.Camera.Position;
            var view = CoordinateSystem.CreateLookAtRH(camPos, camPos + new Vector3(0f, 0.04f, -1f), Vector3.UnitY);
            var proj = CoordinateSystem.CreatePerspectiveFieldOfViewRH(
                CoordinateSystem.DegreesToRadians(60f), (float)w / h, 0.25f, 15000f);
            renderer.SetCamera(view, proj, camPos);

            void BenchAnim(string label, Action<VolumetricLightingSettings> configure)
            {
                var rs = MakeVolCase(volEnabled: true, godRays: true, cloudOcc: true, objOcc: true, temporal: true, quality: VolumetricQualityPreset.Gtx1650Optimized);
                configure(rs.VolumetricLighting);
                results.Add(RunCase(renderer, label, w, h, rs));
            }

            BenchAnim("Froxels 120x64x64 (Sem Filtro/Antigo)", v => { v.FroxelWidth = 120; v.FroxelHeight = 64; v.DepthSlices = 64; v.IntegrationQuality = 0; v.InterpolationQuality = 1; v.SpatialSmoothing = 0f; });
            BenchAnim("Froxels 120x64x64 (Com Correções)", v => { v.FroxelWidth = 120; v.FroxelHeight = 64; v.DepthSlices = 64; });
            BenchAnim("Froxels 160x90x64 (GTX 1650 Otimizado)", v => { VolumetricLightingSettings.ApplyQualityPreset(v, VolumetricQualityPreset.Gtx1650Optimized); });
            BenchAnim("Froxels 160x90x64 (Temporal OFF)", v => { v.FroxelWidth = 160; v.FroxelHeight = 90; v.DepthSlices = 64; v.TemporalReprojection = false; });
            BenchAnim("Froxels 160x90x64 (Ruído 64^3)", v => { v.FroxelWidth = 160; v.FroxelHeight = 90; v.DepthSlices = 64; v.Noise3DResolution = 64; });
            BenchAnim("Froxels 160x90x96 (High)", v => { VolumetricLightingSettings.ApplyQualityPreset(v, VolumetricQualityPreset.High); });
            BenchAnim("Froxels 240x135x96 (Ultra)", v => { VolumetricLightingSettings.ApplyQualityPreset(v, VolumetricQualityPreset.Ultra); });
            if (w >= 1200)
            {
                BenchAnim("Froxels 320x180x128 (Máximo)", v => { v.FroxelWidth = 320; v.FroxelHeight = 180; v.DepthSlices = 128; });
            }
        }

        renderer.SetFogVolumes(Array.Empty<GpuFogVolumeData>());
        return results;
    }

    public sealed record TerrainBenchmarkCase(
        string SizeLabel,
        float WidthMeters,
        int Resolution,
        int TotalChunks,
        double InitialBuildMs,
        double SculptUpdateMs,
        double SmoothUpdateMs,
        double RaycastAvgMs,
        double SaveBinaryMs,
        double LoadBinaryMs,
        double IdleFps,
        double SculptingFps,
        double SmoothingFps,
        double CameraMoveFps,
        double FrameTimeMs,
        double GpuFrameMs,
        double CpuFrameMs,
        double IdleOnePercentLowFps,
        long ProcessRamMb,
        ulong VramUsedMb,
        long HeightmapRamMb
    );

    public static int RunTerrainBenchmark(int width = 1280, int height = 720)
    {
        try
        {
            EnginePaths.EnsureBaseDirectories();
            var benchDir = Path.Combine(EnginePaths.RootDirectory, "Benchmarks", "LandscapeEditor");
            Directory.CreateDirectory(benchDir);

            using var renderer = new D3D12Renderer();
            renderer.InitializeForComposition(width, height);

            var configs = new (string Label, float SizeM, int Res)[]
            {
                ("500 × 500 m", 500f, 257),
                ("1 × 1 km", 1000f, 513),
                ("2 × 2 km", 2000f, 1025),
                ("4 × 4 km", 4000f, 2049),
            };

            var results = new List<TerrainBenchmarkCase>();
            var tmpBin = Path.Combine(benchDir, "_temp_bench.heightmap");
            var valScene = ValidationSceneBuilder.CreateValidationScene();
            var rs = new RenderSettings
            {
                Preset = GraphicsPreset.Gtx1650Optimized,
                Atmosphere = valScene.Environment.Atmosphere,
                Sun = valScene.Environment.Sun,
                GlobalIllumination = valScene.Environment.GlobalIllumination,
                AmbientOcclusion = valScene.Environment.AmbientOcclusion,
                PostProcessing = valScene.Environment.PostProcessing,
                VolumetricClouds = valScene.Environment.VolumetricClouds,
                VolumetricLighting = valScene.Environment.VolumetricLighting
            };
            renderer.UpdateRenderSettings(rs);

            foreach (var cfg in configs)
            {
                renderer.ClearMeshes();
                var hm = new TerrainHeightmap(cfg.Res, cfg.SizeM, cfg.SizeM, -300f, 600f);
                var data = new TerrainData("bench-ter", hm, 64);
                var sculpt = new TerrainSculptSystem();
                var hist = new TerrainHistory();
                var brush = new TerrainBrushSettings { RadiusMeters = 42f, Strength = 0.8f, RaiseSpeedMps = 20f };

                sculpt.GenerateProceduralRelief(data, TerrainProceduralPreset.Mountains, 140f, 0.0025f, 101, 4, false, true, null);

                var swBuild = Stopwatch.StartNew();
                var initMeshes = data.CollectChunkUpdates(new Vector3(0, 120f, 240f), forceAll: true);
                foreach (var m in initMeshes) renderer.UploadOrUpdateMesh(m.Id, m);
                swBuild.Stop();

                void PushVisibleChunks(Vector3 camPos, Matrix4x4 vp)
                {
                    var planes = TerrainData.ExtractFrustumPlanes(vp);
                    var renderables = new List<SceneRenderable>();
                    foreach (var ch in data.EnumerateChunks())
                    {
                        if (!ch.IntersectsFrustum(planes)) continue;
                        renderables.Add(new SceneRenderable
                        {
                            EntityId = "bench-ter",
                            MeshId = ch.MeshId,
                            Visible = true,
                            WorldMatrix = Matrix4x4.Identity,
                            Material = new TerrainMaterialParams { IsCheckerboard = true, IsTerrainChunk = true, TerrainChunkX = ch.ChunkX, TerrainChunkZ = ch.ChunkZ, TerrainChunkLod = ch.CurrentLod }
                        });
                    }
                    renderer.SetSceneRenderables(renderables);
                }

                var camIdle = new Vector3(0f, 110f, 240f);
                var view = CoordinateSystem.CreateLookAtRH(camIdle, Vector3.Zero, Vector3.UnitY);
                var proj = CoordinateSystem.CreatePerspectiveFieldOfViewRH(CoordinateSystem.DegreesToRadians(60f), width / (float)height, 0.25f, 15000f);
                renderer.SetCamera(view, proj, camIdle);
                PushVisibleChunks(camIdle, view * proj);

                int warmupFrames = Math.Max(8, (data.ChunkCountX * data.ChunkCountZ + 63) / 64 + 4);
                for (int w = 0; w < warmupFrames; w++) renderer.RenderFrame();
                const int steadyStateFrames = 300;
                RenderTelemetry idleTel = new();
                var swIdle = Stopwatch.StartNew();
                for (int f = 0; f < steadyStateFrames; f++) idleTel = renderer.RenderFrame();
                swIdle.Stop();
                double idleFps = steadyStateFrames / Math.Max(swIdle.Elapsed.TotalSeconds, 1e-4);

                // Sculpting frames
                var swSculptCpu = new Stopwatch();
                var swSculptTotal = Stopwatch.StartNew();
                sculpt.BeginStroke(data, TerrainSculptTool.Sculpt, Vector3.Zero, brush, hist);
                for (int f = 0; f < 25; f++)
                {
                    swSculptCpu.Start();
                    sculpt.ContinueStroke(data, TerrainSculptTool.Sculpt, new Vector3(f * 3f, 0f, MathF.Sin(f * 0.3f) * 18f), 0.016f, brush, hist);
                    var updates = data.CollectChunkUpdates(camIdle, false);
                    foreach (var m in updates) renderer.UploadOrUpdateMesh(m.Id, m);
                    PushVisibleChunks(camIdle, view * proj);
                    swSculptCpu.Stop();
                    renderer.RenderFrame();
                }
                sculpt.EndStroke(data, hist);
                swSculptTotal.Stop();
                double sculptFps = 25.0 / Math.Max(swSculptTotal.Elapsed.TotalSeconds, 1e-4);
                double sculptUpdateMs = swSculptCpu.Elapsed.TotalMilliseconds / 25.0;

                // Smoothing frames
                var swSmoothCpu = new Stopwatch();
                var swSmoothTotal = Stopwatch.StartNew();
                sculpt.BeginStroke(data, TerrainSculptTool.Smooth, Vector3.Zero, brush, hist);
                for (int f = 0; f < 20; f++)
                {
                    swSmoothCpu.Start();
                    sculpt.ContinueStroke(data, TerrainSculptTool.Smooth, new Vector3(f * 2.5f, 0f, 0f), 0.016f, brush, hist);
                    var updates = data.CollectChunkUpdates(camIdle, false);
                    foreach (var m in updates) renderer.UploadOrUpdateMesh(m.Id, m);
                    PushVisibleChunks(camIdle, view * proj);
                    swSmoothCpu.Stop();
                    renderer.RenderFrame();
                }
                sculpt.EndStroke(data, hist);
                swSmoothTotal.Stop();
                double smoothFps = 20.0 / Math.Max(swSmoothTotal.Elapsed.TotalSeconds, 1e-4);
                double smoothUpdateMs = swSmoothCpu.Elapsed.TotalMilliseconds / 20.0;

                // Camera movement frames
                var swCam = Stopwatch.StartNew();
                for (int f = 0; f < 25; f++)
                {
                    var cp = new Vector3(f * 12f, 110f + f * 2f, 240f - f * 8f);
                    var cv = CoordinateSystem.CreateLookAtRH(cp, Vector3.Zero, Vector3.UnitY);
                    renderer.SetCamera(cv, proj, cp);
                    var updates = data.CollectChunkUpdates(cp, false);
                    foreach (var m in updates) renderer.UploadOrUpdateMesh(m.Id, m);
                    PushVisibleChunks(cp, cv * proj);
                    renderer.RenderFrame();
                }
                swCam.Stop();
                double camFps = 25.0 / Math.Max(swCam.Elapsed.TotalSeconds, 1e-4);

                // Raycast timing
                var swRay = Stopwatch.StartNew();
                for (int i = 0; i < 200; i++)
                {
                    TerrainRaycaster.RaycastTerrain(data, new Vector3((i % 20) * 15f - 150f, 400f, 180f), Vector3.Normalize(new Vector3(0, -1f, -0.4f)), 4000f, out _, out _);
                }
                swRay.Stop();

                // Persistence timing
                var swSave = Stopwatch.StartNew();
                hm.SaveBinary(tmpBin, true);
                swSave.Stop();
                var swLoad = Stopwatch.StartNew();
                _ = TerrainHeightmap.LoadBinary(tmpBin);
                swLoad.Stop();

                long ramHmMb = (hm.Heights.Length * 16L) / (1024 * 1024);

                results.Add(new TerrainBenchmarkCase(
                    SizeLabel: cfg.Label,
                    WidthMeters: cfg.SizeM,
                    Resolution: cfg.Res,
                    TotalChunks: data.ChunkCountX * data.ChunkCountZ,
                    InitialBuildMs: Math.Round(swBuild.Elapsed.TotalMilliseconds, 2),
                    SculptUpdateMs: Math.Round(sculptUpdateMs, 3),
                    SmoothUpdateMs: Math.Round(smoothUpdateMs, 3),
                    RaycastAvgMs: Math.Round(swRay.Elapsed.TotalMilliseconds / 200.0, 4),
                    SaveBinaryMs: Math.Round(swSave.Elapsed.TotalMilliseconds, 2),
                    LoadBinaryMs: Math.Round(swLoad.Elapsed.TotalMilliseconds, 2),
                    IdleFps: Math.Round(idleFps, 1),
                    SculptingFps: Math.Round(sculptFps, 1),
                    SmoothingFps: Math.Round(smoothFps, 1),
                    CameraMoveFps: Math.Round(camFps, 1),
                    FrameTimeMs: idleTel.FrameTimeMs,
                    GpuFrameMs: idleTel.GpuFrameTimeMs,
                    CpuFrameMs: idleTel.CpuFrameTimeMs,
                    IdleOnePercentLowFps: idleTel.OnePercentLowFps,
                    ProcessRamMb: idleTel.ProcessRamMb,
                    VramUsedMb: idleTel.VramUsedMb,
                    HeightmapRamMb: ramHmMb
                ));
            }

            if (File.Exists(tmpBin)) File.Delete(tmpBin);

            var payload = new
            {
                generatedUtc = DateTime.UtcNow,
                gpuName = renderer.GpuName,
                dedicatedVramMb = renderer.DedicatedVramMb,
                idleMeasurementFramesPerTerrain = 300,
                terrainCases = results
            };
            File.WriteAllText(Path.Combine(benchDir, $"terrain_benchmark_{width}x{height}.json"), JsonSerializer.Serialize(payload, EngineJsonOptions.Default));
            return 0;
        }
        catch (Exception ex)
        {
            EngineLogger.Error("Benchmark", "Terrain benchmark failed", ex);
            return 1;
        }
    }

    public sealed record PbrMaterialBenchmarkCase(
        string TechniqueName,
        string TerrainLabel,
        float WidthMeters,
        int Resolution,
        string CameraMode,
        bool VSync,
        string ViewportResolution,
        double AverageFps,
        double MinFps,
        double OnePercentLowFps,
        double AverageFrameTimeMs,
        double P95FrameTimeMs,
        double P99FrameTimeMs,
        double GpuFrameMs,
        double CpuFrameMs,
        ulong VramUsedMb,
        long ProcessRamMb,
        int DrawCalls,
        int TriangleCount,
        string ActivePreset,
        int AnisotropicLevel,
        int AntiTilingQuality,
        int PomQuality,
        float MultiLayerStrength,
        string MaterialPath
    );

    public static int RunPbrMaterialBenchmark(int width = 1280, int height = 720)
    {
        try
        {
            EnginePaths.EnsureBaseDirectories();
            var outDir = Path.Combine(EnginePaths.RootDirectory, "Screenshots", "UniversalPBR", "V3_2", "Benchmarks");
            Directory.CreateDirectory(outDir);

            using var renderer = new D3D12Renderer();
            renderer.InitializeForComposition(width, height);

            // Locate or install the real Terra 4K PBR material into Cache/ValidationProject
            var validationProj = Path.Combine(EnginePaths.RootDirectory, "Cache", "ValidationProject");
            Directory.CreateDirectory(validationProj);
            var matDir = Path.Combine(validationProj, "Assets", "Materials", "Ground", "Terra");
            if (!File.Exists(Path.Combine(matDir, "Textures", "BaseColor.png")) &&
                !File.Exists(Path.Combine(matDir, "Textures", "BaseColor.jpg")))
            {
                var store = new Engine.Assets.AssetStoreService();
                var prog = store.InstallToProjectAsync(
                    Engine.Assets.AssetStoreService.Ground079sId,
                    validationProj, "4K", _ => { }, CancellationToken.None).GetAwaiter().GetResult();
                if (prog.Completed && !string.IsNullOrWhiteSpace(prog.InstalledDirectory))
                    matDir = prog.InstalledDirectory;
            }
            var doc = Engine.Assets.PbrMaterialProcessing.EnsureInstalledMaterialProcessed(matDir)
                ?? throw new InvalidOperationException($"Material Terra não encontrado em '{matDir}'.");

            string texDir = Path.Combine(matDir, "Textures");
            string derivedDir = Path.Combine(texDir, "Derived");
            string? ResolveMap(string key, params string[] fallbackNames)
            {
                if (doc.Textures.TryGetValue(key, out var rel) && !string.IsNullOrWhiteSpace(rel))
                {
                    var abs = Path.GetFullPath(Path.Combine(matDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (File.Exists(abs)) return abs;
                }
                foreach (var f in fallbackNames)
                {
                    var p = Path.Combine(texDir, f);
                    if (File.Exists(p)) return p;
                }
                return null;
            }
            string? ReqDer(string f) { var p = Path.Combine(derivedDir, f); return File.Exists(p) ? p : null; }

            renderer.UploadTerrainLayerPbrTextures(
                ResolveMap("BaseColor", "BaseColor.png", "BaseColor.jpg"),
                ResolveMap("NormalDX", "NormalDX.png", "Normal.png", "NormalDX.jpg") ?? ResolveMap("NormalGL", "NormalGL.png", "NormalGL.jpg"),
                ResolveMap("Roughness", "Roughness.png", "Roughness.jpg"),
                ResolveMap("AmbientOcclusion", "AmbientOcclusion.png", "AO.png", "AmbientOcclusion.jpg"),
                ResolveMap("Height", "Height.png", "Height.jpg", "Displacement.png"),
                ResolveMap("Metallic", "Metallic.png"),
                ResolveMap("Emissive", "Emissive.png"),
                ResolveMap("ClearCoat", "ClearCoat.png"),
                ResolveMap("ClearCoatRoughness", "ClearCoatRoughness.png"),
                ReqDer("MesoModulation.png"), ReqDer("RegionalModulation.png"), ReqDer("MacroModulation.png"), ReqDer("MesoNormal.png"));

            // Upload full Layer1 painted RGBA weight map (G = 255 across the entire terrain)
            const int wSize = 512;
            var weights = new byte[wSize * wSize * 4];
            for (int i = 0; i < wSize * wSize; i++)
            {
                weights[i * 4 + 0] = 0;
                weights[i * 4 + 1] = 255;
                weights[i * 4 + 2] = 0;
                weights[i * 4 + 3] = 255;
            }
            renderer.UploadTerrainWeightMap(weights, wSize);

            var valScene = ValidationSceneBuilder.CreateValidationScene();
            var terrains = new (string Label, float SizeM, int Res)[]
            {
                ("2 × 2 km", 2000f, 1025),
                ("4 × 4 km", 4000f, 2049),
            };

            var results = new List<PbrMaterialBenchmarkCase>();
            foreach (var cfg in terrains)
            {
                renderer.ClearMeshes();
                var hm = new TerrainHeightmap(cfg.Res, cfg.SizeM, cfg.SizeM, -300f, 600f);
                var data = new TerrainData("pbr-bench-ter", hm, 64);
                var sculpt = new TerrainSculptSystem();
                sculpt.GenerateProceduralRelief(data, TerrainProceduralPreset.Mountains, 110f, 0.0022f, 404, 4, false, true, null);
                var initMeshes = data.CollectChunkUpdates(new Vector3(0f, 12.5f, 21.65f), forceAll: true);
                foreach (var m in initMeshes) renderer.UploadOrUpdateMesh(m.Id, m);

                void PushVisibleChunks(Matrix4x4 vp)
                {
                    var planes = TerrainData.ExtractFrustumPlanes(vp);
                    var renderables = new List<SceneRenderable>();
                    foreach (var ch in data.EnumerateChunks())
                    {
                        if (!ch.IntersectsFrustum(planes)) continue;
                        renderables.Add(new SceneRenderable
                        {
                            EntityId = "pbr-bench-ter",
                            MeshId = ch.MeshId,
                            Visible = true,
                            WorldMatrix = Matrix4x4.Identity,
                            Material = new TerrainMaterialParams
                            {
                                IsCheckerboard = false,
                                IsTerrainChunk = true,
                                TerrainChunkX = ch.ChunkX,
                                TerrainChunkZ = ch.ChunkZ,
                                TerrainChunkLod = ch.CurrentLod
                            }
                        });
                    }
                    renderer.SetSceneRenderables(renderables);
                }

                RenderSettings BuildCaseSettings(
                    bool antiTiling, int antiQuality, bool multiscale, bool triplanar,
                    int pomQuality, int pomSamples, float multiLayerStrength, bool vsync)
                {
                    var rs = new RenderSettings
                    {
                        Preset = GraphicsPreset.Gtx1650Optimized,
                        VSync = vsync,
                        Atmosphere = valScene.Environment.Atmosphere,
                        Sun = valScene.Environment.Sun,
                        GlobalIllumination = valScene.Environment.GlobalIllumination,
                        AmbientOcclusion = valScene.Environment.AmbientOcclusion,
                        PostProcessing = valScene.Environment.PostProcessing,
                        VolumetricClouds = new VolumetricCloudSettings { Enabled = false },
                        VolumetricLighting = new VolumetricLightingSettings { Enabled = false },
                        TerrainWorldRectXZ = new Vector4(-cfg.SizeM * 0.5f, -cfg.SizeM * 0.5f, cfg.SizeM * 0.5f, cfg.SizeM * 0.5f),
                        TerrainHeightRange = new Vector2(-100f, 250f),
                        HasPaintedPbrLayer = true,
                        Layer1PhysicalSizeMeters = 4.0f,
                        Layer1AnisotropicLevel = 8,
                        Layer1AntiTilingEnabled = antiTiling,
                        Layer1AntiTilingQuality = antiQuality,
                        Layer1StochasticBlend = antiTiling ? 0.78f : 0f,
                        Layer1RandomRotation = antiTiling,
                        Layer1RandomOffset = antiTiling,
                        Layer1MacroEnabled = multiscale,
                        Layer1MacroStrength = multiscale ? 0.36f : 0f,
                        Layer1MacroMaterialStrength = multiscale ? 0.68f : 0f,
                        Layer1MacroNormalStrength = multiscale ? 0.48f : 0f,
                        Layer1MediumDetailStrength = multiscale ? 0.72f : 0f,
                        Layer1MesoAlbedoAmplitude = multiscale ? 0.16f : 0f,
                        Layer1RegionalAlbedoAmplitude = multiscale ? 0.14f : 0f,
                        Layer1MicroStrength = multiscale ? 0.18f : 0f,
                        Layer1DetailNormalStrength = multiscale ? 0.55f : 0f,
                        Layer1TriplanarEnabled = triplanar,
                        Layer1PomQuality = pomQuality,
                        Layer1PomSamples = pomSamples,
                        Layer1ParallaxStrength = pomQuality > 0 ? 0.024f : 0f,
                        Layer1MultiLayerStrength = multiLayerStrength,
                        Layer1HeightBlendStrength = multiLayerStrength > 0f ? 0.65f : 0f,
                        Layer1SlopeDistributionStrength = multiLayerStrength > 0f ? 0.52f : 0f,
                        Layer1AltitudeDistributionStrength = multiLayerStrength > 0f ? 0.38f : 0f,
                        Layer1MaterialTextureResolution = new Vector2(Math.Max(1, doc.Statistics.BaseColorWidth), Math.Max(1, doc.Statistics.BaseColorHeight))
                    };
                    if (doc.Statistics.MeanBaseColorLinear.Length >= 3)
                        rs.Layer1MaterialMeanBaseColor = new Vector3(doc.Statistics.MeanBaseColorLinear[0], doc.Statistics.MeanBaseColorLinear[1], doc.Statistics.MeanBaseColorLinear[2]);
                    if (doc.Statistics.BaseColorStdDevLinear.Length >= 3)
                        rs.Layer1MaterialBaseColorStdDev = new Vector3(doc.Statistics.BaseColorStdDevLinear[0], doc.Statistics.BaseColorStdDevLinear[1], doc.Statistics.BaseColorStdDevLinear[2]);
                    return rs;
                }

                var ablationCases = new (string Name, RenderSettings Settings, bool MovingCamera)[]
                {
                    ("PBR Convencional", BuildCaseSettings(false, 0, false, false, 0, 0, 0f, false), false),
                    ("PBR + Anti-Tiling (Hex)", BuildCaseSettings(true, 2, false, false, 0, 0, 0f, false), false),
                    ("PBR + Multiescala", BuildCaseSettings(true, 2, true, false, 0, 0, 0f, false), false),
                    ("PBR + Triplanar", BuildCaseSettings(true, 2, true, true, 0, 0, 0f, false), false),
                    ("PBR + POM", BuildCaseSettings(true, 2, true, true, 1, 16, 0f, false), false),
                    ("PBR + Multi-Camadas", BuildCaseSettings(true, 2, true, true, 1, 16, 0.58f, false), false),
                    ("PBR Completo (Estático, VSync Off)", BuildCaseSettings(true, 2, true, true, 2, 24, 0.58f, false), false),
                    ("PBR Completo (Movimento, VSync Off)", BuildCaseSettings(true, 2, true, true, 2, 24, 0.58f, false), true),
                    ("PBR Completo (Estático, VSync On)", BuildCaseSettings(true, 2, true, true, 2, 24, 0.58f, true), false),
                };

                var staticCam = new Vector3(0f, 18f, 31.17f);
                var proj = CoordinateSystem.CreatePerspectiveFieldOfViewRH(CoordinateSystem.DegreesToRadians(60f), width / (float)height, 0.1f, 15000f);

                foreach (var ab in ablationCases)
                {
                    renderer.UpdateRenderSettings(ab.Settings);
                    var view0 = CoordinateSystem.CreateLookAtRH(staticCam, Vector3.Zero, Vector3.UnitY);
                    renderer.SetCamera(view0, proj, staticCam);
                    PushVisibleChunks(view0 * proj);

                    // Warmup frames
                    for (int w = 0; w < 15; w++) renderer.RenderFrame();

                    const int measureFrames = 90;
                    var frameMsList = new List<double>(measureFrames);
                    RenderTelemetry lastTel = new();
                    var swFrame = new Stopwatch();
                    for (int f = 0; f < measureFrames; f++)
                    {
                        if (ab.MovingCamera)
                        {
                            float t = f / (float)measureFrames;
                            var cp = new Vector3(MathF.Sin(t * 2.5f) * 35f, 16f + t * 24f, 35f - t * 90f);
                            var target = new Vector3(0f, 0f, -60f);
                            var mv = CoordinateSystem.CreateLookAtRH(cp, target, Vector3.UnitY);
                            renderer.SetCamera(mv, proj, cp);
                            PushVisibleChunks(mv * proj);
                        }
                        swFrame.Restart();
                        lastTel = renderer.RenderFrame();
                        swFrame.Stop();
                        frameMsList.Add(swFrame.Elapsed.TotalMilliseconds);
                    }

                    var sortedMs = frameMsList.OrderBy(x => x).ToArray();
                    double avgMs = frameMsList.Average();
                    double p95Ms = sortedMs[Math.Min(sortedMs.Length - 1, (int)(sortedMs.Length * 0.95))];
                    double p99Ms = sortedMs[Math.Min(sortedMs.Length - 1, (int)(sortedMs.Length * 0.99))];
                    double maxMs = sortedMs[^1];
                    double avgFps = 1000.0 / Math.Max(avgMs, 0.01);
                    double minFps = 1000.0 / Math.Max(maxMs, 0.01);
                    double onePctLowFps = 1000.0 / Math.Max(p99Ms, 0.01);

                    results.Add(new PbrMaterialBenchmarkCase(
                        TechniqueName: ab.Name,
                        TerrainLabel: cfg.Label,
                        WidthMeters: cfg.SizeM,
                        Resolution: cfg.Res,
                        CameraMode: ab.MovingCamera ? "Moving" : "Static",
                        VSync: ab.Settings.VSync,
                        ViewportResolution: $"{width}x{height}",
                        AverageFps: Math.Round(avgFps, 1),
                        MinFps: Math.Round(minFps, 1),
                        OnePercentLowFps: Math.Round(onePctLowFps, 1),
                        AverageFrameTimeMs: Math.Round(avgMs, 2),
                        P95FrameTimeMs: Math.Round(p95Ms, 2),
                        P99FrameTimeMs: Math.Round(p99Ms, 2),
                        GpuFrameMs: Math.Round(lastTel.GpuFrameTimeMs, 2),
                        CpuFrameMs: Math.Round(lastTel.CpuFrameTimeMs, 2),
                        VramUsedMb: lastTel.VramUsedMb,
                        ProcessRamMb: lastTel.ProcessRamMb,
                        DrawCalls: lastTel.DrawCalls,
                        TriangleCount: lastTel.TriangleCount,
                        ActivePreset: "GTX 1650 Otimizado",
                        AnisotropicLevel: ab.Settings.Layer1AnisotropicLevel,
                        AntiTilingQuality: ab.Settings.Layer1AntiTilingQuality,
                        PomQuality: ab.Settings.Layer1PomQuality,
                        MultiLayerStrength: ab.Settings.Layer1MultiLayerStrength,
                        MaterialPath: matDir
                    ));
                }
            }

            var gpuMatDiag = renderer.GetTerrainMaterialDiagnostics();
            if (gpuMatDiag.AlbedoWidth <= 0 || gpuMatDiag.NormalWidth <= 0)
                throw new InvalidOperationException($"Texturas PBR reais não carregadas na GPU (Albedo={gpuMatDiag.AlbedoWidth}x{gpuMatDiag.AlbedoHeight}, Normal={gpuMatDiag.NormalWidth}x{gpuMatDiag.NormalHeight}).");

            var report = new
            {
                generatedUtc = DateTime.UtcNow,
                gpuName = renderer.GpuName,
                dedicatedVramMb = renderer.DedicatedVramMb,
                resolution = $"{width}x{height}",
                material = doc.Name,
                materialResolution = $"{gpuMatDiag.AlbedoWidth}x{gpuMatDiag.AlbedoHeight}",
                normalResolution = $"{gpuMatDiag.NormalWidth}x{gpuMatDiag.NormalHeight}",
                packedResolution = $"{gpuMatDiag.PackedWidth}x{gpuMatDiag.PackedHeight}",
                materialGpuVramMb = Math.Round(gpuMatDiag.EstimatedVramBytes / (1024.0 * 1024.0), 1),
                cases = results
            };
            string outPath = Path.Combine(outDir, $"pbr_benchmark_{width}x{height}.json");
            File.WriteAllText(outPath, JsonSerializer.Serialize(report, EngineJsonOptions.Default));
            EngineLogger.Info("Benchmark", $"Completed real PBR Terra 4K benchmark -> {outPath}");
            return 0;
        }
        catch (Exception ex)
        {
            EngineLogger.Error("Benchmark", "PBR material benchmark failed", ex);
            return 1;
        }
    }
}
