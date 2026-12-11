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
        string AblationType,
        string CacheState,
        int ExecutionOrderSeed,
        string TerrainLabel,
        float WidthMeters,
        int Resolution,
        string CameraMode,
        bool VSync,
        string ViewportResolution,
        int WarmupFrames,
        int MeasuredFramesPerRun,
        int Repetitions,
        double MedianRunAverageFps,
        double MedianRunMedianFps,
        double MedianRunMinFps,
        double MedianRunOnePercentLowFps,
        string OnePercentLowDefinition,
        double MedianFrameTimeMeanMs,
        double MedianFrameTimeMedianMs,
        double MedianFrameTimeP95Ms,
        double MedianFrameTimeP99Ms,
        double MedianCpuFrameTimeMeanMs,
        double MedianCpuFrameTimeMedianMs,
        double MedianCpuFrameTimeP95Ms,
        double MedianCpuFrameTimeP99Ms,
        double MedianGpuFrameTimeMeanMs,
        double MedianGpuFrameTimeMedianMs,
        double MedianGpuFrameTimeP95Ms,
        double MedianGpuFrameTimeP99Ms,
        double? DeltaVsBaselineFrameMs,
        double? DeltaVsBaselineGpuMs,
        double? DeltaVsBaselineFpsPercent,
        ulong VramUsedMb,
        long ProcessRamMb,
        int DrawCalls,
        int TriangleCount,
        string ActivePreset,
        int AnisotropicLevel,
        int AntiTilingQuality,
        int PomQuality,
        float MultiLayerStrength,
        bool IsCheckerboard,
        bool MaterialVerified4K,
        string MaterialPath,
        IReadOnlyList<BenchmarkRunMetrics> RepetitionsDetail
    );

    private sealed record PbrAblationScenario(
        string Name,
        string AblationType,
        string CacheState,
        RenderSettings Settings,
        bool MovingCamera,
        int WarmupFrames);

    public static int RunPbrMaterialBenchmark(
        int width = 1280,
        int height = 720,
        int measuredFrames = 1000,
        int repetitions = 3,
        int warmWarmupFrames = 120,
        bool includeSecondaryTerrain = false)
    {
        try
        {
            measuredFrames = Math.Max(1000, measuredFrames);
            repetitions = Math.Max(3, repetitions);
            warmWarmupFrames = Math.Max(0, warmWarmupFrames);

            EnginePaths.EnsureBaseDirectories();
            var outDir = Path.Combine(EnginePaths.RootDirectory, "Screenshots", "UniversalPBR", "V3_3", "Benchmarks");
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

            // Process pending GPU texture upload on first frame before asserting 4K residency
            renderer.RenderFrame();
            var gpuMatDiagPre = renderer.GetTerrainMaterialDiagnostics();
            bool materialVerified4K = gpuMatDiagPre.AlbedoWidth >= 4096 && gpuMatDiagPre.NormalWidth >= 4096;
            if (!materialVerified4K)
                throw new InvalidOperationException($"Material Terra 4K não carregado na GPU ({gpuMatDiagPre.AlbedoWidth}x{gpuMatDiagPre.AlbedoHeight}).");

            var valScene = ValidationSceneBuilder.CreateValidationScene();
            var terrains = includeSecondaryTerrain
                ? new (string Label, float SizeM, int Res)[] { ("2 × 2 km", 2000f, 1025), ("4 × 4 km", 4000f, 2049) }
                : new (string Label, float SizeM, int Res)[] { ("2 × 2 km", 2000f, 1025) };

            var allResults = new List<PbrMaterialBenchmarkCase>();
            var executionOrderLog = new List<object>();

            foreach (var (cfg, terrainIdx) in terrains.Select((c, i) => (c, i)))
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

                var staticCam = new Vector3(0f, 18f, 31.17f);
                var proj = CoordinateSystem.CreatePerspectiveFieldOfViewRH(CoordinateSystem.DegreesToRadians(60f), width / (float)height, 0.1f, 15000f);

                BenchmarkRunMetrics ExecuteSinglePass(PbrAblationScenario sc, int repIndex)
                {
                    renderer.ResetGpuProfiler();
                    renderer.UpdateRenderSettings(sc.Settings);

                    var view0 = CoordinateSystem.CreateLookAtRH(staticCam, Vector3.Zero, Vector3.UnitY);
                    renderer.SetCamera(view0, proj, staticCam);
                    PushVisibleChunks(view0 * proj);

                    // Configurable warmup (0 for cold pass, warmWarmupFrames for warm pass)
                    for (int w = 0; w < sc.WarmupFrames; w++)
                    {
                        renderer.RenderFrame();
                    }
                    if (sc.WarmupFrames > 0)
                    {
                        renderer.WaitForGpu();
                    }

                    long validStartFrameIdx = renderer.CurrentRenderedFrameCounter;
                    long validEndFrameIdx = validStartFrameIdx + measuredFrames - 1;

                    var frameMsList = new List<double>(measuredFrames);
                    var cpuMsList = new List<double>(measuredFrames);
                    var gpuSamplePairs = new List<(long FrameIndex, double GpuMs)>(measuredFrames + D3D12TimestampProfiler.ReadbackLatencyFrames);
                    RenderTelemetry lastTel = new();
                    var swWall = new Stopwatch();

                    for (int f = 0; f < measuredFrames; f++)
                    {
                        if (sc.MovingCamera)
                        {
                            // Deterministic reproducible camera spline along the terrain ridge
                            float t = f / (float)measuredFrames;
                            var cp = new Vector3(MathF.Sin(t * 2.5f) * 35f, 16f + t * 24f, 35f - t * 90f);
                            var target = new Vector3(0f, 0f, -60f);
                            var mv = CoordinateSystem.CreateLookAtRH(cp, target, Vector3.UnitY);
                            renderer.SetCamera(mv, proj, cp);
                            PushVisibleChunks(mv * proj);
                        }

                        swWall.Restart();
                        lastTel = renderer.RenderFrame();
                        swWall.Stop();

                        double wallMs = swWall.Elapsed.TotalMilliseconds;
                        frameMsList.Add(wallMs);
                        cpuMsList.Add(lastTel.RawCpuFrameTimeMs > 0 ? lastTel.RawCpuFrameTimeMs : wallMs);

                        if (lastTel.GpuSampleFrameIndex >= 0)
                        {
                            gpuSamplePairs.Add((lastTel.GpuSampleFrameIndex, lastTel.RawGpuFrameTimeMs));
                        }
                    }

                    // Drain trailing in-flight GPU timestamp ring frames (excluded from frametime/CPU stats)
                    for (int d = 0; d < D3D12TimestampProfiler.ReadbackLatencyFrames; d++)
                    {
                        var drainTel = renderer.RenderFrame();
                        if (drainTel.GpuSampleFrameIndex >= 0)
                        {
                            gpuSamplePairs.Add((drainTel.GpuSampleFrameIndex, drainTel.RawGpuFrameTimeMs));
                        }
                    }

                    double[] validGpuMs = BenchmarkMetricsCalculator.FilterValidGpuSamples(
                        gpuSamplePairs, validStartFrameIdx, validEndFrameIdx, out int discardedLatencySamples);

                    var frameStats = BenchmarkMetricsCalculator.ComputeDistributionStats(frameMsList);
                    var cpuStats = BenchmarkMetricsCalculator.ComputeDistributionStats(cpuMsList);
                    var gpuStats = BenchmarkMetricsCalculator.ComputeDistributionStats(validGpuMs);
                    double onePctLowFps = BenchmarkMetricsCalculator.ComputeOnePercentLowFps(frameMsList);
                    double avgFps = frameStats.Mean > 0.001 ? 1000.0 / frameStats.Mean : 0.0;
                    double medianFps = frameStats.Median > 0.001 ? 1000.0 / frameStats.Median : 0.0;
                    double minFps = frameStats.Max > 0.001 ? 1000.0 / frameStats.Max : 0.0;

                    return new BenchmarkRunMetrics(
                        RepetitionIndex: repIndex,
                        CacheState: sc.CacheState,
                        WarmupFrames: sc.WarmupFrames,
                        MeasuredFrames: measuredFrames,
                        GpuReadbackLatencyFrames: D3D12TimestampProfiler.ReadbackLatencyFrames,
                        GpuValidSampleCount: validGpuMs.Length,
                        GpuDiscardedStaleSamples: discardedLatencySamples,
                        AverageFps: Math.Round(avgFps, 2),
                        MedianFps: Math.Round(medianFps, 2),
                        MinFps: Math.Round(minFps, 2),
                        OnePercentLowFps: onePctLowFps,
                        OnePercentLowDefinition: BenchmarkMetricsCalculator.OnePercentLowFormulaDescription,
                        FrameTimeMs: frameStats,
                        CpuFrameTimeMs: cpuStats,
                        GpuFrameTimeMs: gpuStats,
                        VramUsedMb: lastTel.VramUsedMb,
                        ProcessRamMb: lastTel.ProcessRamMb,
                        DrawCalls: lastTel.DrawCalls,
                        TriangleCount: lastTel.TriangleCount);
                }

                // 1. Cold cache scenarios FIRST (0 warmup frames, before warm runs populate GPU caches)
                var coldScenarios = new[]
                {
                    new PbrAblationScenario("Frio: Baseline (PBR Convencional)", "CacheState", "Cold",
                        BuildCaseSettings(false, 0, false, false, 0, 0, 0f, false), false, 0),
                    new PbrAblationScenario("Frio: PBR Completo V3.3", "CacheState", "Cold",
                        BuildCaseSettings(true, 2, true, true, 2, 24, 0.58f, false), false, 0),
                };

                // 2. Warm scenarios: Baseline + Independent Ablation + Cumulative Ablation
                var warmScenarios = new[]
                {
                    new PbrAblationScenario("Baseline (PBR Convencional)", "Baseline", "Warm",
                        BuildCaseSettings(false, 0, false, false, 0, 0, 0f, false), false, warmWarmupFrames),

                    // Independent (isolated) ablation: each technique tested ALONE against baseline
                    new PbrAblationScenario("Isolado: +Anti-Tiling (Hex)", "Independent", "Warm",
                        BuildCaseSettings(true, 2, false, false, 0, 0, 0f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("Isolado: +Multiescala (RNM + Meso/Macro)", "Independent", "Warm",
                        BuildCaseSettings(false, 0, true, false, 0, 0, 0f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("Isolado: +Triplanar (Encostas)", "Independent", "Warm",
                        BuildCaseSettings(false, 0, false, true, 0, 0, 0f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("Isolado: +POM (16 amostras)", "Independent", "Warm",
                        BuildCaseSettings(false, 0, false, false, 1, 16, 0f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("Isolado: +Multi-Camadas (Cascalho/Rocha)", "Independent", "Warm",
                        BuildCaseSettings(false, 0, false, false, 0, 0, 0.58f, false), false, warmWarmupFrames),

                    // Cumulative progression
                    new PbrAblationScenario("Cumulativo: +Anti-Tiling (Hex)", "Cumulative", "Warm",
                        BuildCaseSettings(true, 2, false, false, 0, 0, 0f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("Cumulativo: +Multiescala", "Cumulative", "Warm",
                        BuildCaseSettings(true, 2, true, false, 0, 0, 0f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("Cumulativo: +Triplanar", "Cumulative", "Warm",
                        BuildCaseSettings(true, 2, true, true, 0, 0, 0f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("Cumulativo: +POM", "Cumulative", "Warm",
                        BuildCaseSettings(true, 2, true, true, 1, 16, 0f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("Cumulativo: +Multi-Camadas", "Cumulative", "Warm",
                        BuildCaseSettings(true, 2, true, true, 1, 16, 0.58f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("PBR Completo V3.3 (Estático, VSync Off)", "Cumulative", "Warm",
                        BuildCaseSettings(true, 2, true, true, 2, 24, 0.58f, false), false, warmWarmupFrames),
                    new PbrAblationScenario("PBR Completo V3.3 (Movimento Reproduzível, VSync Off)", "Cumulative", "Warm",
                        BuildCaseSettings(true, 2, true, true, 2, 24, 0.58f, false), true, warmWarmupFrames),
                    new PbrAblationScenario("PBR Completo V3.3 (Estático, VSync On)", "Cumulative", "Warm",
                        BuildCaseSettings(true, 2, true, true, 2, 24, 0.58f, true), false, warmWarmupFrames),
                };

                var runsByScenario = new Dictionary<string, List<BenchmarkRunMetrics>>(StringComparer.Ordinal);
                foreach (var sc in coldScenarios.Concat(warmScenarios))
                    runsByScenario[sc.Name] = new List<BenchmarkRunMetrics>(repetitions);

                for (int rep = 0; rep < repetitions; rep++)
                {
                    int repSeed = 3301 + terrainIdx * 101 + rep * 37;
                    if (rep == 0)
                    {
                        foreach (var cs in coldScenarios)
                        {
                            runsByScenario[cs.Name].Add(ExecuteSinglePass(cs, rep + 1));
                        }
                    }
                    else
                    {
                        // Repeat cold scenario in deterministic alternating order before warm batch
                        var coldOrder = BenchmarkMetricsCalculator.BuildDeterministicOrder(coldScenarios, repSeed);
                        foreach (var cs in coldOrder)
                        {
                            runsByScenario[cs.Name].Add(ExecuteSinglePass(cs, rep + 1));
                        }
                    }

                    var warmOrder = BenchmarkMetricsCalculator.BuildDeterministicOrder(warmScenarios, repSeed + 7);
                    executionOrderLog.Add(new
                    {
                        terrain = cfg.Label,
                        repetition = rep + 1,
                        seed = repSeed + 7,
                        warmOrder = warmOrder.Select(s => s.Name).ToArray()
                    });

                    foreach (var ws in warmOrder)
                    {
                        runsByScenario[ws.Name].Add(ExecuteSinglePass(ws, rep + 1));
                    }
                }

                // Compute baseline medians for delta comparisons
                var warmBaselineRuns = runsByScenario["Baseline (PBR Convencional)"];
                double baselineFrameMean = BenchmarkMetricsCalculator.ComputeMedian(warmBaselineRuns.Select(r => r.FrameTimeMs.Mean).ToArray());
                double baselineGpuMean = BenchmarkMetricsCalculator.ComputeMedian(warmBaselineRuns.Select(r => r.GpuFrameTimeMs.Mean).ToArray());
                double baselineAvgFps = BenchmarkMetricsCalculator.ComputeMedian(warmBaselineRuns.Select(r => r.AverageFps).ToArray());

                foreach (var sc in coldScenarios.Concat(warmScenarios))
                {
                    var repsList = runsByScenario[sc.Name];
                    double medAvgFps = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.AverageFps).ToArray());
                    double medMedFps = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.MedianFps).ToArray());
                    double medMinFps = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.MinFps).ToArray());
                    double med1PctLow = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.OnePercentLowFps).ToArray());

                    double medFtMean = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.FrameTimeMs.Mean).ToArray());
                    double medFtMed = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.FrameTimeMs.Median).ToArray());
                    double medFtP95 = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.FrameTimeMs.P95).ToArray());
                    double medFtP99 = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.FrameTimeMs.P99).ToArray());

                    double medCpuMean = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.CpuFrameTimeMs.Mean).ToArray());
                    double medCpuMed = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.CpuFrameTimeMs.Median).ToArray());
                    double medCpuP95 = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.CpuFrameTimeMs.P95).ToArray());
                    double medCpuP99 = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.CpuFrameTimeMs.P99).ToArray());

                    double medGpuMean = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.GpuFrameTimeMs.Mean).ToArray());
                    double medGpuMed = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.GpuFrameTimeMs.Median).ToArray());
                    double medGpuP95 = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.GpuFrameTimeMs.P95).ToArray());
                    double medGpuP99 = BenchmarkMetricsCalculator.ComputeMedian(repsList.Select(r => r.GpuFrameTimeMs.P99).ToArray());

                    bool compareToWarmBase = sc.CacheState == "Warm" && !sc.Settings.VSync;
                    double? deltaFrame = compareToWarmBase ? Math.Round(medFtMean - baselineFrameMean, 3) : null;
                    double? deltaGpu = compareToWarmBase ? Math.Round(medGpuMean - baselineGpuMean, 3) : null;
                    double? deltaFpsPct = compareToWarmBase && baselineAvgFps > 0.01
                        ? Math.Round(((medAvgFps - baselineAvgFps) / baselineAvgFps) * 100.0, 2)
                        : null;

                    var midRep = repsList.OrderBy(r => r.FrameTimeMs.Mean).ElementAt(repsList.Count / 2);

                    allResults.Add(new PbrMaterialBenchmarkCase(
                        TechniqueName: sc.Name,
                        AblationType: sc.AblationType,
                        CacheState: sc.CacheState,
                        ExecutionOrderSeed: 3301 + terrainIdx * 101,
                        TerrainLabel: cfg.Label,
                        WidthMeters: cfg.SizeM,
                        Resolution: cfg.Res,
                        CameraMode: sc.MovingCamera ? "Moving" : "Static",
                        VSync: sc.Settings.VSync,
                        ViewportResolution: $"{width}x{height}",
                        WarmupFrames: sc.WarmupFrames,
                        MeasuredFramesPerRun: measuredFrames,
                        Repetitions: repetitions,
                        MedianRunAverageFps: Math.Round(medAvgFps, 2),
                        MedianRunMedianFps: Math.Round(medMedFps, 2),
                        MedianRunMinFps: Math.Round(medMinFps, 2),
                        MedianRunOnePercentLowFps: Math.Round(med1PctLow, 2),
                        OnePercentLowDefinition: BenchmarkMetricsCalculator.OnePercentLowFormulaDescription,
                        MedianFrameTimeMeanMs: Math.Round(medFtMean, 3),
                        MedianFrameTimeMedianMs: Math.Round(medFtMed, 3),
                        MedianFrameTimeP95Ms: Math.Round(medFtP95, 3),
                        MedianFrameTimeP99Ms: Math.Round(medFtP99, 3),
                        MedianCpuFrameTimeMeanMs: Math.Round(medCpuMean, 3),
                        MedianCpuFrameTimeMedianMs: Math.Round(medCpuMed, 3),
                        MedianCpuFrameTimeP95Ms: Math.Round(medCpuP95, 3),
                        MedianCpuFrameTimeP99Ms: Math.Round(medCpuP99, 3),
                        MedianGpuFrameTimeMeanMs: Math.Round(medGpuMean, 3),
                        MedianGpuFrameTimeMedianMs: Math.Round(medGpuMed, 3),
                        MedianGpuFrameTimeP95Ms: Math.Round(medGpuP95, 3),
                        MedianGpuFrameTimeP99Ms: Math.Round(medGpuP99, 3),
                        DeltaVsBaselineFrameMs: deltaFrame,
                        DeltaVsBaselineGpuMs: deltaGpu,
                        DeltaVsBaselineFpsPercent: deltaFpsPct,
                        VramUsedMb: midRep.VramUsedMb,
                        ProcessRamMb: midRep.ProcessRamMb,
                        DrawCalls: midRep.DrawCalls,
                        TriangleCount: midRep.TriangleCount,
                        ActivePreset: "GTX 1650 Otimizado",
                        AnisotropicLevel: sc.Settings.Layer1AnisotropicLevel,
                        AntiTilingQuality: sc.Settings.Layer1AntiTilingQuality,
                        PomQuality: sc.Settings.Layer1PomQuality,
                        MultiLayerStrength: sc.Settings.Layer1MultiLayerStrength,
                        IsCheckerboard: false,
                        MaterialVerified4K: materialVerified4K,
                        MaterialPath: matDir,
                        RepetitionsDetail: repsList
                    ));
                }
            }

            var gpuMatDiag = renderer.GetTerrainMaterialDiagnostics();
            if (gpuMatDiag.AlbedoWidth < 4096 || gpuMatDiag.NormalWidth < 4096)
                throw new InvalidOperationException($"Texturas PBR 4K não permaneceram ativas na GPU (Albedo={gpuMatDiag.AlbedoWidth}x{gpuMatDiag.AlbedoHeight}, Normal={gpuMatDiag.NormalWidth}x{gpuMatDiag.NormalHeight}).");

            var report = new
            {
                benchmarkVersion = "V3.3",
                generatedUtc = DateTime.UtcNow,
                gpuName = renderer.GpuName,
                dedicatedVramMb = renderer.DedicatedVramMb,
                resolution = $"{width}x{height}",
                measuredFramesPerRun = measuredFrames,
                repetitionsPerScenario = repetitions,
                warmWarmupFrames,
                gpuReadbackLatencyFrames = D3D12TimestampProfiler.ReadbackLatencyFrames,
                onePercentLowDefinition = BenchmarkMetricsCalculator.OnePercentLowFormulaDescription,
                material = doc.Name,
                isCheckerboard = false,
                materialResolution = $"{gpuMatDiag.AlbedoWidth}x{gpuMatDiag.AlbedoHeight}",
                normalResolution = $"{gpuMatDiag.NormalWidth}x{gpuMatDiag.NormalHeight}",
                packedResolution = $"{gpuMatDiag.PackedWidth}x{gpuMatDiag.PackedHeight}",
                materialGpuVramMb = Math.Round(gpuMatDiag.EstimatedVramBytes / (1024.0 * 1024.0), 1),
                deterministicOrderLog = executionOrderLog,
                cases = allResults
            };
            string outPath = Path.Combine(outDir, $"pbr_benchmark_{width}x{height}.json");
            File.WriteAllText(outPath, JsonSerializer.Serialize(report, EngineJsonOptions.Default));
            EngineLogger.Info("Benchmark", $"Completed V3.3 PBR Terra 4K benchmark ({measuredFrames} frames x {repetitions} reps) -> {outPath}");
            return 0;
        }
        catch (Exception ex)
        {
            EngineLogger.Error("Benchmark", "PBR material benchmark failed", ex);
            return 1;
        }
    }
}
