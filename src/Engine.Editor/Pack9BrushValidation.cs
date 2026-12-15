using System.Numerics;
using System.Text.Json;
using Engine.Assets;
using Engine.Core;
using Engine.Graphics;
using Engine.Graphics.D3D12;
using Engine.Mathematics;
using Engine.Terrain;

namespace Engine.Editor;

/// <summary>Captures real brush-painted patches for the nine Pack 9 terrain materials.</summary>
internal static class Pack9BrushValidation
{
    private static readonly JsonSerializerOptions MaterialJson = new() { PropertyNameCaseInsensitive = true };

    public static int Run()
    {
        bool local=Environment.GetCommandLineArgs().Contains("--local-brush");
        string root = EnginePaths.RootDirectory;
        var store = new AssetStoreService(root);
        string project = Path.Combine(root, "Cache", "Pack9", "Test");
        Directory.CreateDirectory(project);

        string InstallIfMissing(string assetId)
        {
            var entry = store.GetAssetDetails(assetId, project)
                ?? throw new InvalidDataException($"Asset ausente no catálogo: {assetId}");
            string? existing = Directory.EnumerateFiles(project, "*.material.json", SearchOption.AllDirectories)
                .FirstOrDefault(p => string.Equals(Path.GetFileName(p), entry.Name + ".material.json", StringComparison.OrdinalIgnoreCase));
            if (existing is not null) return Path.GetDirectoryName(existing)!;

            var installed = store.InstallToProjectAsync(assetId, project, "4K", _ => { }, CancellationToken.None)
                .GetAwaiter().GetResult();
            if (!installed.Completed || installed.InstalledDirectory is null)
                throw new IOException(installed.Error ?? $"Falha ao instalar {entry.Name} para a validação.");
            return installed.InstalledDirectory;
        }

        static PbrMaterialAssetDocument ReadDocument(string directory)
        {
            string path = Directory.EnumerateFiles(directory, "*.material.json", SearchOption.TopDirectoryOnly).Single();
            return JsonSerializer.Deserialize<PbrMaterialAssetDocument>(File.ReadAllText(path), MaterialJson)
                ?? throw new InvalidDataException($"Documento PBR inválido: {path}");
        }

        string baseDirectory = InstallIfMissing(AssetStoreService.Ground079sId);
        var baseEntry = store.GetAssetDetails(AssetStoreService.Ground079sId, project)!;
        var baseDocument = ReadDocument(baseDirectory);
        var baseTextures = PbrMaterialProcessing.ResolveObjectTextureSet(baseDirectory, baseEntry.Id)
            ?? throw new IOException("Mapas do material base não foram carregados.");
        string BaseDerived(string name) => Path.Combine(baseDirectory, "Textures", "Derived", name + ".png");

        using var renderer = new D3D12Renderer();
        renderer.InitializeForComposition(1920, 1080);
        renderer.UploadTerrainLayerPbrTextures(
            baseTextures.BaseColorPath, baseTextures.NormalPath, baseTextures.RoughnessPath,
            baseTextures.AoPath, baseTextures.HeightPath, baseTextures.MetallicPath,
            baseTextures.EmissivePath, baseTextures.ClearCoatPath, baseTextures.ClearCoatRoughnessPath,
            BaseDerived("MesoModulation"), BaseDerived("RegionalModulation"),
            BaseDerived("MacroModulation"), BaseDerived("MesoNormal"));

        var outputRoot = local?Path.Combine(root,"Screenshots","LandscapeBrush"):Path.Combine(root, "Screenshots", "Pack9", "BrushValidation");
        Directory.CreateDirectory(outputRoot);
        var report = new List<object>();
        var entries = store.GetCatalog(project).Where(e => e.Id.StartsWith("material.pack9_", StringComparison.OrdinalIgnoreCase)).ToArray();

        foreach (var entry in entries.Take(local?1:entries.Length))
        {
            string materialDirectory = InstallIfMissing(entry.Id);
            var document = ReadDocument(materialDirectory);
            var textures = PbrMaterialProcessing.ResolveObjectTextureSet(materialDirectory, entry.Id)
                ?? throw new IOException($"Mapas de {entry.Name} não foram carregados.");
            if(!local)renderer.UploadTerrainSecondaryLayerTextures(1, textures);

            var heightmap = new TerrainHeightmap(257, local?64f:3000f, local?64f:3000f, -500f, 500f);
            var terrain = new TerrainData(entry.Id.Replace('.', '_'), heightmap, 64);
            if(!local)new TerrainSculptSystem().GenerateProceduralRelief(
                terrain, TerrainProceduralPreset.Hills, 35f, 0.0015f, 404, 4, false, true, null);

            string slug = entry.Id.Split('.')[1];
            var materialLayer = new TerrainMaterialLayer
            {
                Id = slug,
                Name = entry.Name,
                AssetId = entry.Id,
                CategoryKey = entry.CategoryKey,
                MaterialPath = materialDirectory,
                ResolutionLabel = document.Resolution,
                PhysicalScaleMeters = document.Tuning.PhysicalSizeMeters,
                NormalStrength = document.Tuning.NormalStrength,
                HeightInfluence = document.Tuning.HeightStrength,
                HeightBlendContrast = 0.65f,
                AntiTilingEnabled = document.Tuning.AntiTilingEnabled,
                AntiTilingQuality = document.Tuning.AntiTilingQuality,
                TriplanarEnabled = document.Tuning.TriplanarEnabled,
                PreserveUvDirection = document.PreserveUvOrientation,
                ManualPaintPriority = 1f,
                RegionalVariationStrength = 0.25f
            };

            var mask = new TerrainPaintMask(heightmap.Resolution);
            mask.AddLayer(new TerrainMaterialLayer
            {
                Id = "base-ground079s",
                Name = baseDocument.Name,
                AssetId = baseEntry.Id,
                MaterialPath = baseDirectory,
                PhysicalScaleMeters = baseDocument.Tuning.PhysicalSizeMeters
            });
            if(!local)mask.AddLayer(materialLayer);else slug="base-ground079s";

            // Use the same world-space brush stroke API used by the editor. Three
            // overlapping passes create a visible patch with a soft transition edge.
            float brushRadius = local?3f:132f;
            float strokeRadius = local?1.25f:82f;
            var brush = new TerrainBrushSettings
            {
                RadiusMeters = brushRadius,
                Strength = 1f,
                Falloff = 0.78f,
                Spacing = 0.18f,
                Shape = TerrainBrushShape.Circle,
                FalloffProfile = TerrainBrushFalloffProfile.Smooth
            };
            var paint = new TerrainPaintSettings { ActiveLayerId = slug, Opacity = 1f };
            var history = new TerrainPaintHistory();
            var paintSystem = new TerrainPaintSystem();
            Vector3 BrushPoint(int i)
            {
                float angle = MathF.Tau * i / 48f;
                float x = MathF.Cos(angle) * strokeRadius;
                float z = MathF.Sin(angle) * strokeRadius;
                return new Vector3(x, heightmap.SampleHeight(x, z), z);
            }

            paintSystem.BeginStroke(terrain, mask, TerrainPaintTool.Paint, BrushPoint(0), brush, paint, history);
            for (int pass = 0; pass < 3; pass++)
                for (int i = 1; i <= 48; i++)
                    paintSystem.ContinueStroke(terrain, mask, TerrainPaintTool.Paint, BrushPoint(i), 0.1f, brush, paint, history);
            paintSystem.EndStroke(mask, history);

            int targetLayerIndex = mask.IndexOfLayer(slug);
            float maxPaintWeight = mask.Weights[targetLayerIndex].Max();
            int paintedSamples = mask.Weights[targetLayerIndex].Count(w => w > 0.05f);
            if (maxPaintWeight < 0.5f || paintedSamples < 10)
                throw new InvalidOperationException($"A pincelada não criou pesos para {entry.Name}.");

            var settings = new RenderSettings
            {
                ShowGrid = false,
                ShowEditorOverlays = false,
                HasPaintedPbrLayer = true,
                VSync = false,
                Layer1PhysicalSizeMeters = baseDocument.Tuning.PhysicalSizeMeters,
                Layer1MultiLayerStrength = 0f,
                Layer1Contrast = 1f,
                Layer1AnisotropicLevel = 16,
                Layer1StochasticBlend = baseDocument.Tuning.StochasticBlend,
                Layer1MaterialMeanBaseColor = new Vector3(
                    baseDocument.Statistics.MeanBaseColorLinear[0],
                    baseDocument.Statistics.MeanBaseColorLinear[1],
                    baseDocument.Statistics.MeanBaseColorLinear[2]),
                Layer1MaterialBaseColorStdDev = new Vector3(
                    baseDocument.Statistics.BaseColorStdDevLinear[0],
                    baseDocument.Statistics.BaseColorStdDevLinear[1],
                    baseDocument.Statistics.BaseColorStdDevLinear[2]),
                TerrainLayers =
                [
                    new TerrainLayerGpuDescriptor
                    {
                        Enabled = true,
                        PhysicalScaleMeters = document.Tuning.PhysicalSizeMeters,
                        NormalStrength = document.Tuning.NormalStrength,
                        RoughnessScale = 1f,
                        HeightInfluence = document.Tuning.HeightStrength,
                        HeightBlendContrast = materialLayer.HeightBlendContrast,
                        AntiTilingEnabled = document.Tuning.AntiTilingEnabled,
                        AntiTilingQuality = document.Tuning.AntiTilingQuality,
                        TriplanarEnabled = document.Tuning.TriplanarEnabled,
                        PreserveUvDirection = document.PreserveUvOrientation,
                        ManualPaintPriority = 1f,
                        RegionalVariationStrength = 0.25f,
                        Intensity = 1f
                    }
                ],
                VolumetricClouds = new() { Enabled = false },
                VolumetricLighting = new() { Enabled = false },
                TerrainWorldRectXZ = local?new Vector4(-32,-32,32,32):new Vector4(-1500f, -1500f, 1500f, 1500f),
                Sun = new() { Enabled = true, ElevationDegrees = 48f, AzimuthDegrees = 135f, IntensityLux = 95000f },
                GlobalIllumination = new() { Mode = GlobalIlluminationMode.SkyIrradiance }
            };
            if(local) settings.TerrainLayers=[];
            renderer.UpdateRenderSettings(settings);
            renderer.UploadTerrainWeightMap(mask.BuildGpuRgbaWeightTexture(512,preserveBase:local), 512);
            renderer.WaitForGpu();
            renderer.ClearMeshes();
            foreach (var mesh in terrain.CollectChunkUpdates(Vector3.Zero, forceAll: true))
                renderer.UploadOrUpdateMesh(mesh.Id, mesh);
            renderer.SetSceneRenderables(terrain.EnumerateChunks().Select(chunk => new SceneRenderable
            {
                EntityId = terrain.EntityId,
                MeshId = chunk.MeshId,
                Visible = true,
                WorldMatrix = Matrix4x4.Identity,
                Material = new TerrainMaterialParams
                {
                    IsCheckerboard = local,
                    IsTerrainChunk = true,
                    TerrainChunkX = chunk.ChunkX,
                    TerrainChunkZ = chunk.ChunkZ
                }
            }).ToArray());

            string folder = Path.Combine(outputRoot, slug);
            Directory.CreateDirectory(folder);
            var distances = local?new[]{14f,1f,1f,1f}:new[] { 0.5f, 5f, 50f, 250f, 1000f };
            int shot=0;foreach (float distance in distances)
            {
                if(local){settings.Layer1PhysicalSizeMeters=new[]{4f,1f,2f,4f}[shot++];renderer.UpdateRenderSettings(settings);}
                var target = new Vector3(0f, heightmap.SampleHeight(0f, 0f), 0f);
                var eye = target + new Vector3(0f, 0.8f, 0.6f) * distance;
                renderer.SetCamera(
                    CoordinateSystem.CreateLookAtRH(eye, target, Vector3.UnitY),
                    CoordinateSystem.CreatePerspectiveFieldOfViewRH(1f, 16f / 9f, 0.03f, 6000f), eye);
                for (int warmup = 0; warmup < 4; warmup++) renderer.RenderFrame();
                string label = distance switch { 0.5f => "0_5m", 5f => "5m", 50f => "50m", 250f => "250m", _ => "1km" };
                if(local) label=shot==1?"Brush":$"Tile-{settings.Layer1PhysicalSizeMeters}m";
                string path = Path.Combine(folder, $"Hills-{label}.png");
                bool captured = false;
                renderer.RequestNativeCapture(path, 1920, 1080, (success, _) => captured = success);
                renderer.RenderFrame();
                renderer.WaitForGpu();
                if (!captured) throw new IOException($"Captura falhou: {path}");
            }

            double averageMs = Enumerable.Range(0, 60).Select(_ => renderer.RenderFrame().RawFrameTimeMs).Average();
            report.Add(new
            {
                slug,
                Name=local?baseEntry.Name:entry.Name,
                Gpu = renderer.GpuName,
                paintedSamples,
                maxPaintWeight,
                averageGpuFrameMs = averageMs,
                averageFps = 1000f / averageMs,
                material = renderer.GetTerrainMaterialDiagnostics()
            });
            File.WriteAllText(Path.Combine(outputRoot, "results.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        }

        return entries.Length == 9 ? 0 : 1;
    }
}
