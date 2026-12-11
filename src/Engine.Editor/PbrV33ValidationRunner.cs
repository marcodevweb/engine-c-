using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Engine.Assets;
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

/// <summary>
/// Headless D3D12 1920x1080 visual validation & multi-material 3D PBR capture suite for Universal PBR V3.3.
/// Preserves Terra 4K (Ground079S) on terrain while validating 6 independent Asset Store categories,
/// mirrored UVs, negative/non-uniform scales, and multi-material GLB import.
/// </summary>
public static class PbrV33ValidationRunner
{
    public static int Run(string outputDirectory, int width = 1920, int height = 1080)
    {
        try
        {
            EnginePaths.EnsureBaseDirectories();
            Directory.CreateDirectory(outputDirectory);
            string validationProj = Path.Combine(EnginePaths.RootDirectory, "Cache", "ValidationProject");
            Directory.CreateDirectory(validationProj);

            var store = new AssetStoreService();

            // 1. Ensure 6 distinct Asset Store PBR categories + Terra 4K
            var categorySpecs = new[]
            {
                ("Rocha",    "material.rock060",       "rock060",       "Materiais PBR / Superfícies / Rocha",    "rock",     @"C:\Users\Cliente Xpert\Downloads\Rock060_4K-JPG.zip",       "CC0 1.0 Universal (AmbientCG Rock060)",       "2K"),
                ("Asfalto",  "material.asphalt023s",   "asphalt023s",   "Materiais PBR / Superfícies / Asfalto",  "asphalt",  @"C:\Users\Cliente Xpert\Downloads\Asphalt023S_4K-JPG.zip",   "CC0 1.0 Universal (AmbientCG Asphalt023S)",   "2K"),
                ("Concreto", "material.concrete044c",  "concrete044c",  "Materiais PBR / Superfícies / Concreto", "concrete", @"C:\Users\Cliente Xpert\Downloads\Concrete044C_4K-JPG.zip",  "CC0 1.0 Universal (AmbientCG Concrete044C)",  "2K"),
                ("Metal",    "material.metal011",      "metal011",      "Materiais PBR / Superfícies / Metal",    "metal",    @"C:\Users\Cliente Xpert\Downloads\Metal011_4K-JPG.zip",      "CC0 1.0 Universal (AmbientCG Metal011)",      "2K"),
                ("Madeira",  "material.wood_oak_cc0",  "wood_oak_cc0",  "Materiais PBR / Superfícies / Madeira",  "wood",     EnsureWoodCalibratedZip(),                                    "CC0 1.0 Universal (Calibrado Engine C# Wood)",  "1K"),
                ("Vidro",    "material.glass_cc0",     "glass_cc0",     "Materiais PBR / Superfícies / Vidro",    "glass",    EnsureGlassCalibratedZip(),                                   "CC0 1.0 Universal (Calibrado Engine C# Glass)", "1K"),
            };

            var installedDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var objectTexSets = new Dictionary<string, ObjectPbrTextureSet>(StringComparer.OrdinalIgnoreCase);

            foreach (var (name, id, slug, catPath, catKey, zipPath, license, res) in categorySpecs)
            {
                if (!store.GetCatalog(validationProj).Any(a => a.Id == id))
                {
                    store.ImportPackageFromZip(
                        id, slug, name, catPath, catKey,
                        $"Material PBR calibrado ({name}) importado pela Asset Store.",
                        license, zipPath, true, true, new[] { name, catKey, "PBR", "CC0" });
                }

                var profile = PbrMaterialClassifier.GetProfile(PbrMaterialClassifier.Classify(name, name, catKey));
                string expectedDir = Path.Combine(validationProj, "Assets", "Materials", profile.AssetFolder, name);
                if (!File.Exists(Path.Combine(expectedDir, "Textures", "BaseColor.png")))
                {
                    var prog = store.InstallToProjectAsync(id, validationProj, res, _ => { }, CancellationToken.None).GetAwaiter().GetResult();
                    if (!string.IsNullOrWhiteSpace(prog.InstalledDirectory))
                        expectedDir = prog.InstalledDirectory;
                }

                installedDirs[name] = expectedDir;
                var texSet = PbrMaterialProcessing.ResolveObjectTextureSet(expectedDir, id)
                    ?? throw new InvalidOperationException($"Falha ao resolver mapas PBR independentes para '{name}'.");

                if (texSet.BaseColorPath?.Contains("Terra", StringComparison.OrdinalIgnoreCase) == true ||
                    texSet.BaseColorPath?.Contains("Ground079S", StringComparison.OrdinalIgnoreCase) == true)
                {
                    throw new InvalidOperationException($"Contaminação detectada: '{name}' referencia Terra/Ground079S!");
                }
                objectTexSets[name] = texSet;
            }

            // Ensure Terra 4K on terrain
            string terraDir = Path.Combine(validationProj, "Assets", "Materials", "Ground", "Terra");
            if (!File.Exists(Path.Combine(terraDir, "Textures", "BaseColor.png")))
            {
                var prog = store.InstallToProjectAsync(AssetStoreService.Ground079sId, validationProj, "4K", _ => { }, CancellationToken.None).GetAwaiter().GetResult();
                if (!string.IsNullOrWhiteSpace(prog.InstalledDirectory)) terraDir = prog.InstalledDirectory;
            }
            var terraDoc = PbrMaterialProcessing.EnsureInstalledMaterialProcessed(terraDir)
                ?? throw new InvalidOperationException("Terra 4K não encontrado para validação.");

            // 2. Build/load multi-material GLB mesh
            string glbPath = Path.Combine(validationProj, "Assets", "Models", "MultiMatSpecimen.glb");
            Directory.CreateDirectory(Path.GetDirectoryName(glbPath)!);
            WriteValidationMultiMaterialGlb(glbPath);
            MeshData glbMesh = GltfMeshImporter.Import(glbPath, "v33-glb-specimen", Path.Combine(validationProj, "Assets", "Models", "MultiMat_TexCache"));

            // 3. Initialize D3D12 Renderer
            using var renderer = new D3D12Renderer();
            renderer.InitializeForComposition(width, height);

            // Upload Terra 4K onto Terrain Layer 1
            string terraTexDir = Path.Combine(terraDir, "Textures");
            string terraDerDir = Path.Combine(terraTexDir, "Derived");
            string? TerraMap(string key, params string[] names)
            {
                if (terraDoc.Textures.TryGetValue(key, out var rel) && !string.IsNullOrWhiteSpace(rel))
                {
                    var abs = Path.GetFullPath(Path.Combine(terraDir, rel.Replace('/', Path.DirectorySeparatorChar)));
                    if (File.Exists(abs)) return abs;
                }
                foreach (var n in names)
                {
                    var p = Path.Combine(terraTexDir, n);
                    if (File.Exists(p)) return p;
                }
                return null;
            }
            string? DerMap(string n) { var p = Path.Combine(terraDerDir, n); return File.Exists(p) ? p : null; }

            renderer.UploadTerrainLayerPbrTextures(
                TerraMap("BaseColor", "BaseColor.png"),
                TerraMap("NormalDX", "Normal.png", "NormalDX.png") ?? TerraMap("NormalGL", "NormalGL.png"),
                TerraMap("Roughness", "Roughness.png"),
                TerraMap("AmbientOcclusion", "AmbientOcclusion.png"),
                TerraMap("Height", "Height.png"),
                TerraMap("Metallic", "Metallic.png"),
                TerraMap("Emissive", "Emissive.png"),
                TerraMap("ClearCoat", "ClearCoat.png"),
                TerraMap("ClearCoatRoughness", "ClearCoatRoughness.png"),
                DerMap("MesoModulation.png"), DerMap("RegionalModulation.png"), DerMap("MacroModulation.png"), DerMap("MesoNormal.png"));

            const int wSz = 512;
            var weights = new byte[wSz * wSz * 4];
            for (int i = 0; i < wSz * wSz; i++) { weights[i * 4 + 1] = 255; weights[i * 4 + 3] = 255; }
            renderer.UploadTerrainWeightMap(weights, wSz);

            // Build 2x2 km mountainous terrain (preserving V3.2 relief & coverage)
            var hm = new TerrainHeightmap(1025, 2000f, 2000f, -300f, 600f);
            var terrainData = new TerrainData("v33-terrain", hm, 64);
            new TerrainSculptSystem().GenerateProceduralRelief(terrainData, TerrainProceduralPreset.Mountains, 110f, 0.0022f, 404, 4, false, true, null);
            foreach (var m in terrainData.CollectChunkUpdates(Vector3.Zero, forceAll: true))
                renderer.UploadOrUpdateMesh(m.Id, m);

            // Upload 3D object meshes
            var cubeMesh = PrimitiveMeshGenerator.Generate("v33-cube", PrimitiveKind.Cube);
            var sphereMesh = PrimitiveMeshGenerator.Generate("v33-sphere", PrimitiveKind.Sphere);
            var mirroredQuadMesh = BuildMirroredUvTestQuad("v33-mirrored-quad");
            renderer.UploadOrUpdateMesh(cubeMesh.Id, cubeMesh);
            renderer.UploadOrUpdateMesh(sphereMesh.Id, sphereMesh);
            renderer.UploadOrUpdateMesh(mirroredQuadMesh.Id, mirroredQuadMesh);
            renderer.UploadOrUpdateMesh(glbMesh.Id, glbMesh);

            float SampleTerrainY(float x, float z) => hm.SampleHeight(x, z);

            var valScene = ValidationSceneBuilder.CreateValidationScene();
            RenderSettings MakeSettings(DebugViewMode debugView = DebugViewMode.Lit)
            {
                var rs = new RenderSettings
                {
                    Preset = GraphicsPreset.Gtx1650Optimized,
                    ShowGrid = false,
                    ShowEditorOverlays = false,
                    DebugView = debugView,
                    Atmosphere = valScene.Environment.Atmosphere,
                    Sun = valScene.Environment.Sun,
                    GlobalIllumination = valScene.Environment.GlobalIllumination,
                    AmbientOcclusion = valScene.Environment.AmbientOcclusion,
                    PostProcessing = valScene.Environment.PostProcessing,
                    VolumetricClouds = new VolumetricCloudSettings { Enabled = false },
                    VolumetricLighting = new VolumetricLightingSettings { Enabled = false },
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
                    Layer1MaterialTextureResolution = new Vector2(terraDoc.Statistics.BaseColorWidth, terraDoc.Statistics.BaseColorHeight)
                };
                if (terraDoc.Statistics.MeanBaseColorLinear.Length >= 3)
                    rs.Layer1MaterialMeanBaseColor = new Vector3(terraDoc.Statistics.MeanBaseColorLinear[0], terraDoc.Statistics.MeanBaseColorLinear[1], terraDoc.Statistics.MeanBaseColorLinear[2]);
                if (terraDoc.Statistics.BaseColorStdDevLinear.Length >= 3)
                    rs.Layer1MaterialBaseColorStdDev = new Vector3(terraDoc.Statistics.BaseColorStdDevLinear[0], terraDoc.Statistics.BaseColorStdDevLinear[1], terraDoc.Statistics.BaseColorStdDevLinear[2]);
                return rs;
            }

            // Build object lineup around origin, lifted above local slope so all 6 categories stay clearly visible
            List<SceneRenderable> BuildRenderables(Matrix4x4 vp, bool showObjects)
            {
                var list = new List<SceneRenderable>();
                var planes = TerrainData.ExtractFrustumPlanes(vp);
                foreach (var ch in terrainData.EnumerateChunks())
                {
                    if (!ch.IntersectsFrustum(planes)) continue;
                    list.Add(new SceneRenderable
                    {
                        EntityId = "v33-terrain",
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

                if (!showObjects) return list;

                float deckY = MathF.Max(SampleTerrainY(0f, 0f), 115f) + 2.5f;

                // 6 Asset Store category spheres + cubes along X (-9 .. +9m)
                string[] orderedCats = ["Rocha", "Asfalto", "Madeira", "Metal", "Concreto", "Vidro"];
                for (int i = 0; i < orderedCats.Length; i++)
                {
                    string cat = orderedCats[i];
                    float x = (i - 2.5f) * 3.4f;
                    float z = 0f;
                    float objBaseY = MathF.Max(SampleTerrainY(x, z) + 1.4f, deckY - 1.5f);
                    var tex = objectTexSets[cat];
                    var mat = new TerrainMaterialParams
                    {
                        IsCheckerboard = false,
                        BaseColor = Vector3.One,
                        Roughness = 1.0f,
                        Metallic = cat == "Metal" ? 1.0f : 0.0f,
                        AoFactor = 1.0f,
                        MaterialId = tex.MaterialId,
                        ObjectTextures = tex,
                        NormalStrength = 1.15f,
                        UvScale = 1.0f,
                        HasMetallicMap = !string.IsNullOrEmpty(tex.MetallicPath)
                    };

                    list.Add(new SceneRenderable
                    {
                        EntityId = $"cat-sphere-{cat}",
                        MeshId = sphereMesh.Id,
                        Visible = true,
                        WorldMatrix = Matrix4x4.CreateScale(2.1f) * Matrix4x4.CreateTranslation(x, objBaseY + 1.1f, z),
                        Material = mat
                    });

                    list.Add(new SceneRenderable
                    {
                        EntityId = $"cat-cube-{cat}",
                        MeshId = cubeMesh.Id,
                        Visible = true,
                        WorldMatrix = Matrix4x4.CreateScale(1.9f) * Matrix4x4.CreateRotationY(0.45f) * Matrix4x4.CreateTranslation(x, objBaseY + 1.0f, z + 3.2f),
                        Material = mat
                    });
                }

                // Multi-material GLB centerpiece
                {
                    float gz = -6.2f;
                    float gy = MathF.Max(SampleTerrainY(0f, gz) + 0.5f, deckY - 1.0f);
                    list.Add(new SceneRenderable
                    {
                        EntityId = "v33-glb-entity",
                        MeshId = glbMesh.Id,
                        Visible = true,
                        WorldMatrix = Matrix4x4.CreateScale(2.1f) * Matrix4x4.CreateRotationY(0.45f) * Matrix4x4.CreateTranslation(0f, gy, gz),
                        Material = new TerrainMaterialParams { IsCheckerboard = false, BaseColor = Vector3.One, Roughness = 1.0f }
                    });
                }

                // Mirrored UV quad + Negative scale (-1, 1, 1) cube facing sunlit camera
                {
                    float mz = -6.5f;
                    float my = MathF.Max(SampleTerrainY(-4.8f, mz) + 1.2f, deckY - 0.5f);
                    var asphaltTex = objectTexSets["Asfalto"];
                    var rockTex = objectTexSets["Rocha"];

                    list.Add(new SceneRenderable
                    {
                        EntityId = "v33-mirrored-uv-entity",
                        MeshId = mirroredQuadMesh.Id,
                        Visible = true,
                        WorldMatrix = Matrix4x4.CreateScale(1.5f) * Matrix4x4.CreateRotationY(MathF.PI) * Matrix4x4.CreateTranslation(-4.8f, my + 1.4f, mz),
                        Material = new TerrainMaterialParams
                        {
                            IsCheckerboard = false,
                            BaseColor = Vector3.One,
                            Roughness = 1.0f,
                            MaterialId = asphaltTex.MaterialId,
                            ObjectTextures = asphaltTex,
                            NormalStrength = 1.3f
                        }
                    });

                    list.Add(new SceneRenderable
                    {
                        EntityId = "v33-negscale-cube",
                        MeshId = cubeMesh.Id,
                        Visible = true,
                        WorldMatrix = Matrix4x4.CreateScale(-2.1f, 2.1f, 2.1f) * Matrix4x4.CreateRotationY(0.4f) * Matrix4x4.CreateTranslation(4.8f, my + 1.1f, mz),
                        Material = new TerrainMaterialParams
                        {
                            IsCheckerboard = false,
                            BaseColor = Vector3.One,
                            Roughness = 1.0f,
                            MaterialId = rockTex.MaterialId,
                            ObjectTextures = rockTex,
                            NormalStrength = 1.3f
                        }
                    });
                }

                return list;
            }

            var proj = CoordinateSystem.CreatePerspectiveFieldOfViewRH(CoordinateSystem.DegreesToRadians(58f), width / (float)height, 0.1f, 15000f);

            bool CaptureShot(string filename, Vector3 camPos, Vector3 target, DebugViewMode debugView, bool showObjects)
            {
                string outPath = Path.Combine(outputDirectory, filename);
                renderer.UpdateRenderSettings(MakeSettings(debugView));
                var view = CoordinateSystem.CreateLookAtRH(camPos, target, Vector3.UnitY);
                renderer.SetCamera(view, proj, camPos);
                renderer.SetSceneRenderables(BuildRenderables(view * proj, showObjects));
                for (int i = 0; i < 4; i++) renderer.RenderFrame();

                bool doneOk = false;
                renderer.RequestNativeCapture(outPath, width, height, (ok, _) => doneOk = ok);
                renderer.RenderFrame();
                renderer.WaitForGpu();
                return doneOk && File.Exists(outPath);
            }

            var capturedFiles = new List<string>();

            // A) Terra 4K distance series: 0.5m, 5m, 25m, 100m, 500m, 2km
            float cy0 = SampleTerrainY(0f, 0f);
            var terraShots = new (string Name, Vector3 Pos, Vector3 Target)[]
            {
                ($"Terra_0.5m_{width}x{height}.png", new Vector3(0f, cy0 + 0.55f, 1.0f), new Vector3(0f, SampleTerrainY(0f, -0.5f), -0.5f)),
                ($"Terra_5m_{width}x{height}.png",   new Vector3(0f, SampleTerrainY(0f, 5f) + 2.2f, 5f), new Vector3(0f, SampleTerrainY(0f, -6f), -6f)),
                ($"Terra_25m_{width}x{height}.png",  new Vector3(0f, SampleTerrainY(0f, 25f) + 8.5f, 25f), new Vector3(0f, SampleTerrainY(0f, -15f), -15f)),
                ($"Terra_100m_{width}x{height}.png", new Vector3(0f, SampleTerrainY(0f, 100f) + 28f, 100f), new Vector3(0f, SampleTerrainY(0f, -40f), -40f)),
                ($"Terra_500m_{width}x{height}.png", new Vector3(0f, SampleTerrainY(0f, 450f) + 140f, 450f), new Vector3(0f, SampleTerrainY(0f, -120f), -120f)),
                ($"Terra_2km_{width}x{height}.png",  new Vector3(0f, 460f, 950f), new Vector3(0f, 20f, -450f)),
            };
            foreach (var s in terraShots)
            {
                if (!CaptureShot(s.Name, s.Pos, s.Target, DebugViewMode.Lit, showObjects: false))
                    throw new InvalidOperationException($"Falha na captura '{s.Name}'.");
                capturedFiles.Add(s.Name);
            }

            // B) 3D Objects showcase + Debug views (lit by direct sun from -Z/+X)
            float deckYCam = MathF.Max(SampleTerrainY(0f, 0f), 115f) + 2.5f;
            if (!CaptureShot($"3D_6Categories_AssetStore_Gallery_{width}x{height}.png",
                new Vector3(4.5f, deckYCam + 7.2f, -15.5f), new Vector3(0f, deckYCam + 1.0f, 0.5f), DebugViewMode.Lit, showObjects: true))
                throw new InvalidOperationException("Falha na captura da galeria de 6 categorias.");
            capturedFiles.Add($"3D_6Categories_AssetStore_Gallery_{width}x{height}.png");

            if (!CaptureShot($"3D_DirectionalNormal_Sphere_Cube_{width}x{height}.png",
                new Vector3(4.2f, deckYCam + 3.4f, -4.8f), new Vector3(0.5f, deckYCam + 0.8f, 1.5f), DebugViewMode.Lit, showObjects: true))
                throw new InvalidOperationException("Falha na captura esfera/cubo com Normal Map direcional.");
            capturedFiles.Add($"3D_DirectionalNormal_Sphere_Cube_{width}x{height}.png");

            if (!CaptureShot($"3D_MirroredUV_NegativeScale_{width}x{height}.png",
                new Vector3(2.2f, deckYCam + 4.0f, -14.5f), new Vector3(0f, deckYCam + 1.4f, -6.3f), DebugViewMode.Lit, showObjects: true))
                throw new InvalidOperationException("Falha na captura UV espelhada / escala negativa.");
            capturedFiles.Add($"3D_MirroredUV_NegativeScale_{width}x{height}.png");

            var glbCam = new Vector3(4.8f, deckYCam + 4.5f, -12.8f);
            var glbTarget = new Vector3(0f, deckYCam + 1.8f, -6.2f);
            var glbDebugViews = new (string File, DebugViewMode Mode)[]
            {
                ($"3D_MultiMaterial_GLB_Lit_{width}x{height}.png", DebugViewMode.Lit),
                ($"Debug_BaseColor_{width}x{height}.png", DebugViewMode.MaterialBaseColor),
                ($"Debug_Normal_{width}x{height}.png", DebugViewMode.MaterialNormalMap),
                ($"Debug_Roughness_{width}x{height}.png", DebugViewMode.MaterialRoughness),
                ($"Debug_Metallic_{width}x{height}.png", DebugViewMode.MaterialMetallic),
                ($"Debug_AO_{width}x{height}.png", DebugViewMode.MaterialAo),
            };
            foreach (var dv in glbDebugViews)
            {
                if (!CaptureShot(dv.File, glbCam, glbTarget, dv.Mode, showObjects: true))
                    throw new InvalidOperationException($"Falha na captura '{dv.File}'.");
                capturedFiles.Add(dv.File);
            }

            // Prove every category was genuinely uploaded independently on GPU
            var diagReport = new Dictionary<string, object>();
            foreach (var kv in objectTexSets)
            {
                bool ok = renderer.TryGetObjectMaterialDiagnostics(kv.Value.MaterialId, out int mw, out int mh);
                if (!ok || mw < 256 || mh < 256)
                    throw new InvalidOperationException($"Material 3D '{kv.Key}' não foi carregado corretamente na GPU ({mw}x{mh}).");
                diagReport[kv.Key] = new { materialId = kv.Value.MaterialId, gpuWidth = mw, gpuHeight = mh, baseColorPath = kv.Value.BaseColorPath };
            }

            var terraDiag = renderer.GetTerrainMaterialDiagnostics();
            var summary = new
            {
                generatedUtc = DateTime.UtcNow,
                resolution = $"{width}x{height}",
                terra4kGpu = new { terraDiag.AlbedoWidth, terraDiag.AlbedoHeight, terraDiag.NormalWidth, terraDiag.NormalHeight },
                assetStore3DCategories = diagReport,
                glbSubmeshCount = glbMesh.Submeshes?.Count ?? 0,
                capturedFiles
            };
            File.WriteAllText(Path.Combine(outputDirectory, "v33_validation_summary.json"),
                JsonSerializer.Serialize(summary, EngineJsonOptions.Default));
            EngineLogger.Info("V3.3Validation", $"Completed 1920x1080 V3.3 capture suite ({capturedFiles.Count} images) -> {outputDirectory}");
            return 0;
        }
        catch (Exception ex)
        {
            EngineLogger.Error("V3.3Validation", "PBR V3.3 validation suite failed", ex);
            return 1;
        }
    }

    private static MeshData BuildMirroredUvTestQuad(string id)
    {
        var verts = new[]
        {
            // Left half: standard UVs (0..1)
            new VertexPositionNormalUv(new Vector3(-1.4f, -1f, 0f), Vector3.UnitZ, new Vector2(0, 1)),
            new VertexPositionNormalUv(new Vector3( 0.0f, -1f, 0f), Vector3.UnitZ, new Vector2(1, 1)),
            new VertexPositionNormalUv(new Vector3( 0.0f,  1f, 0f), Vector3.UnitZ, new Vector2(1, 0)),
            new VertexPositionNormalUv(new Vector3(-1.4f,  1f, 0f), Vector3.UnitZ, new Vector2(0, 0)),
            // Right half: mirrored UVs (1..0)
            new VertexPositionNormalUv(new Vector3( 0.0f, -1f, 0f), Vector3.UnitZ, new Vector2(1, 1)),
            new VertexPositionNormalUv(new Vector3( 1.4f, -1f, 0f), Vector3.UnitZ, new Vector2(0, 1)),
            new VertexPositionNormalUv(new Vector3( 1.4f,  1f, 0f), Vector3.UnitZ, new Vector2(0, 0)),
            new VertexPositionNormalUv(new Vector3( 0.0f,  1f, 0f), Vector3.UnitZ, new Vector2(1, 0)),
        };
        uint[] indices = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7];
        MeshTangentGenerator.ComputeTangents(verts, indices);
        return new MeshData
        {
            Id = id,
            Vertices = verts,
            Indices = indices,
            BoundsMin = new Vector3(-1.4f, -1f, -0.1f),
            BoundsMax = new Vector3(1.4f, 1f, 0.1f)
        };
    }

    private static string EnsureWoodCalibratedZip()
    {
        string pkgZip = Path.Combine(EnginePaths.RootDirectory, "AssetStore", "Packages", "wood_oak_cc0", "package.zip");
        if (File.Exists(pkgZip)) return pkgZip;
        Directory.CreateDirectory(Path.GetDirectoryName(pkgZip)!);

        const int sz = 1024;
        byte[] bc = new byte[sz * sz * 4];
        byte[] nrm = new byte[sz * sz * 4];
        byte[] rgh = new byte[sz * sz * 4];
        byte[] ao = new byte[sz * sz * 4];
        byte[] hgt = new byte[sz * sz * 4];

        float[] heightF = new float[sz * sz];
        for (int y = 0; y < sz; y++)
        {
            float v = y / (float)sz;
            int plankIdx = (int)(v * 6f);
            float plankV = (v * 6f) - plankIdx;
            float seamY = MathF.Min(plankV, 1f - plankV);
            float groove = seamY < 0.025f ? (1f - seamY / 0.025f) : 0f;

            for (int x = 0; x < sz; x++)
            {
                float u = (x / (float)sz) + plankIdx * 0.37f;
                float grain = MathF.Sin((u * 18f + MathF.Sin(v * 24f + plankIdx) * 0.4f) * MathF.PI * 2f) * 0.5f + 0.5f;
                float fine = MathF.Sin(v * 340f + u * 45f) * 0.5f + 0.5f;
                float hVal = Math.Clamp(0.55f + 0.25f * grain + 0.10f * fine - 0.50f * groove, 0.02f, 1f);
                heightF[y * sz + x] = hVal;

                byte r = (byte)Math.Clamp((int)((0.42f + 0.16f * grain - 0.22f * groove) * 255f), 0, 255);
                byte g = (byte)Math.Clamp((int)((0.26f + 0.10f * grain - 0.15f * groove) * 255f), 0, 255);
                byte b = (byte)Math.Clamp((int)((0.13f + 0.05f * grain - 0.08f * groove) * 255f), 0, 255);
                int i4 = (y * sz + x) * 4;
                bc[i4] = b; bc[i4 + 1] = g; bc[i4 + 2] = r; bc[i4 + 3] = 255;

                byte rv = (byte)Math.Clamp((int)((0.62f + 0.18f * (1f - grain) + 0.18f * groove) * 255f), 0, 255);
                rgh[i4] = rgh[i4 + 1] = rgh[i4 + 2] = rv; rgh[i4 + 3] = 255;

                byte av = (byte)Math.Clamp((int)((1f - 0.65f * groove) * 255f), 0, 255);
                ao[i4] = ao[i4 + 1] = ao[i4 + 2] = av; ao[i4 + 3] = 255;

                byte hv = (byte)Math.Clamp((int)(hVal * 255f), 0, 255);
                hgt[i4] = hgt[i4 + 1] = hgt[i4 + 2] = hv; hgt[i4 + 3] = 255;
            }
        }
        FillNormalDxFromHeight(heightF, sz, 4.5f, nrm);
        WritePbrPackageZip(pkgZip, "WoodOak", sz, bc, nrm, rgh, null, ao, hgt);
        return pkgZip;
    }

    private static string EnsureGlassCalibratedZip()
    {
        string pkgZip = Path.Combine(EnginePaths.RootDirectory, "AssetStore", "Packages", "glass_cc0", "package.zip");
        if (File.Exists(pkgZip)) return pkgZip;
        Directory.CreateDirectory(Path.GetDirectoryName(pkgZip)!);

        const int sz = 1024;
        byte[] bc = new byte[sz * sz * 4];
        byte[] nrm = new byte[sz * sz * 4];
        byte[] rgh = new byte[sz * sz * 4];
        byte[] ao = new byte[sz * sz * 4];
        byte[] hgt = new byte[sz * sz * 4];
        float[] heightF = new float[sz * sz];

        for (int y = 0; y < sz; y++)
        {
            float v = y / (float)sz;
            for (int x = 0; x < sz; x++)
            {
                float u = x / (float)sz;
                float edge = MathF.Min(MathF.Min(u, 1f - u), MathF.Min(v, 1f - v));
                float bevel = edge < 0.06f ? edge / 0.06f : 1f;
                float ripple = MathF.Sin(u * 28f) * MathF.Sin(v * 28f) * 0.05f;
                float hVal = Math.Clamp(0.4f + 0.5f * bevel + ripple, 0f, 1f);
                heightF[y * sz + x] = hVal;

                int i4 = (y * sz + x) * 4;
                bc[i4] = 232; bc[i4 + 1] = 224; bc[i4 + 2] = 198; bc[i4 + 3] = 255; // architectural tinted glass
                byte rv = (byte)Math.Clamp((int)((0.07f + 0.10f * (1f - bevel)) * 255f), 0, 255);
                rgh[i4] = rgh[i4 + 1] = rgh[i4 + 2] = rv; rgh[i4 + 3] = 255;
                byte av = (byte)Math.Clamp((int)((0.85f + 0.15f * bevel) * 255f), 0, 255);
                ao[i4] = ao[i4 + 1] = ao[i4 + 2] = av; ao[i4 + 3] = 255;
                byte hv = (byte)Math.Clamp((int)(hVal * 255f), 0, 255);
                hgt[i4] = hgt[i4 + 1] = hgt[i4 + 2] = hv; hgt[i4 + 3] = 255;
            }
        }
        FillNormalDxFromHeight(heightF, sz, 3.0f, nrm);
        WritePbrPackageZip(pkgZip, "GlassArchitectural", sz, bc, nrm, rgh, null, ao, hgt);
        return pkgZip;
    }

    private static void FillNormalDxFromHeight(float[] h, int sz, float strength, byte[] bgraOut)
    {
        for (int y = 0; y < sz; y++)
        {
            int ym = (y - 1 + sz) % sz;
            int yp = (y + 1) % sz;
            for (int x = 0; x < sz; x++)
            {
                int xm = (x - 1 + sz) % sz;
                int xp = (x + 1) % sz;
                float dx = (h[y * sz + xp] - h[y * sz + xm]) * strength;
                float dy = (h[yp * sz + x] - h[ym * sz + x]) * strength;
                // NormalDX: +X right, -Y down (V increases downward)
                var n = Vector3.Normalize(new Vector3(-dx, dy, 1f));
                int i4 = (y * sz + x) * 4;
                bgraOut[i4 + 0] = (byte)Math.Clamp((int)((n.Z * 0.5f + 0.5f) * 255f), 0, 255);
                bgraOut[i4 + 1] = (byte)Math.Clamp((int)((n.Y * 0.5f + 0.5f) * 255f), 0, 255);
                bgraOut[i4 + 2] = (byte)Math.Clamp((int)((n.X * 0.5f + 0.5f) * 255f), 0, 255);
                bgraOut[i4 + 3] = 255;
            }
        }
    }

    private static void WritePbrPackageZip(
        string zipPath, string prefix, int sz,
        byte[] bcBgra, byte[] nrmBgra, byte[] rghBgra, byte[]? metBgra, byte[] aoBgra, byte[] hgtBgra)
    {
        using var fs = File.Create(zipPath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        void AddPng(string name, byte[] bgra)
        {
            var e = zip.CreateEntry(name);
            using var es = e.Open();
            using var bmp = new Bitmap(sz, sz, PixelFormat.Format32bppArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, sz, sz), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            Marshal.Copy(bgra, 0, data.Scan0, bgra.Length);
            bmp.UnlockBits(data);
            bmp.Save(es, ImageFormat.Png);
        }
        AddPng($"{prefix}_1K-PNG_Color.png", bcBgra);
        AddPng($"{prefix}_1K-PNG_NormalDX.png", nrmBgra);
        AddPng($"{prefix}_1K-PNG_Roughness.png", rghBgra);
        if (metBgra is not null) AddPng($"{prefix}_1K-PNG_Metallic.png", metBgra);
        AddPng($"{prefix}_1K-PNG_AmbientOcclusion.png", aoBgra);
        AddPng($"{prefix}_1K-PNG_Displacement.png", hgtBgra);
    }

    private static byte[] MakePatternPng(int size, Func<int, int, (byte R, byte G, byte B)> pixelFn)
    {
        var bgra = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            var (r, g, b) = pixelFn(x, y);
            int i = (y * size + x) * 4;
            bgra[i] = b; bgra[i + 1] = g; bgra[i + 2] = r; bgra[i + 3] = 255;
        }
        using var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, size, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        Marshal.Copy(bgra, 0, data.Scan0, bgra.Length);
        bmp.UnlockBits(data);
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    private static void WriteValidationMultiMaterialGlb(string outputPath)
    {
        // Build a 3-part pedestal monument GLB (Metal frame + Oak Wood core + Cyan Glass crown)
        using var bin = new MemoryStream();
        using var bw = new BinaryWriter(bin);
        var views = new List<object>();

        int AddView(byte[] bytes)
        {
            while (bin.Position % 4 != 0) bw.Write((byte)0);
            int off = (int)bin.Position;
            bw.Write(bytes);
            int idx = views.Count;
            views.Add(new { buffer = 0, byteOffset = off, byteLength = bytes.Length });
            return idx;
        }

        byte[] ToBytesV3(Vector3[] arr) { var b = new byte[arr.Length * 12]; MemoryMarshal.AsBytes(arr.AsSpan()).CopyTo(b); return b; }
        byte[] ToBytesV2(Vector2[] arr) { var b = new byte[arr.Length * 8]; MemoryMarshal.AsBytes(arr.AsSpan()).CopyTo(b); return b; }
        byte[] ToBytesV4(Vector4[] arr) { var b = new byte[arr.Length * 16]; MemoryMarshal.AsBytes(arr.AsSpan()).CopyTo(b); return b; }
        byte[] ToBytesU32(uint[] arr) { var b = new byte[arr.Length * 4]; MemoryMarshal.AsBytes(arr.AsSpan()).CopyTo(b); return b; }

        MeshData BoxPart(Vector3 offset, Vector3 scale)
        {
            var m = PrimitiveMeshGenerator.Generate("part", PrimitiveKind.Cube);
            var verts = (VertexPositionNormalUv[])m.Vertices.Clone();
            for (int i = 0; i < verts.Length; i++)
                verts[i].Position = verts[i].Position * scale + offset;
            return new MeshData { Id = "part", Vertices = verts, Indices = m.Indices };
        }

        var part0Metal = BoxPart(new Vector3(0f, 0.2f, 0f), new Vector3(1.8f, 0.4f, 1.8f));
        var part1Wood = BoxPart(new Vector3(0f, 1.0f, 0f), new Vector3(1.25f, 1.2f, 1.25f));
        var part2Glass = BoxPart(new Vector3(0f, 1.85f, 0f), new Vector3(0.85f, 0.5f, 0.85f));

        int p0Pos = AddView(ToBytesV3(part0Metal.Vertices.Select(v => v.Position).ToArray()));
        int p0Nrm = AddView(ToBytesV3(part0Metal.Vertices.Select(v => v.Normal).ToArray()));
        int p0Uv  = AddView(ToBytesV2(part0Metal.Vertices.Select(v => v.TexCoord).ToArray()));
        int p0Idx = AddView(ToBytesU32(part0Metal.Indices));

        int p1Pos = AddView(ToBytesV3(part1Wood.Vertices.Select(v => v.Position).ToArray()));
        int p1Nrm = AddView(ToBytesV3(part1Wood.Vertices.Select(v => v.Normal).ToArray()));
        int p1Uv  = AddView(ToBytesV2(part1Wood.Vertices.Select(v => v.TexCoord).ToArray()));
        int p1Tan = AddView(ToBytesV4(part1Wood.Vertices.Select(v => v.Tangent).ToArray()));
        int p1Idx = AddView(ToBytesU32(part1Wood.Indices));

        int p2Pos = AddView(ToBytesV3(part2Glass.Vertices.Select(v => v.Position).ToArray()));
        int p2Nrm = AddView(ToBytesV3(part2Glass.Vertices.Select(v => v.Normal).ToArray()));
        int p2Uv  = AddView(ToBytesV2(part2Glass.Vertices.Select(v => v.TexCoord).ToArray()));
        int p2Tan = AddView(ToBytesV4(part2Glass.Vertices.Select(v => v.Tangent).ToArray()));
        int p2Idx = AddView(ToBytesU32(part2Glass.Indices));

        const int ts = 256;
        int img0Bc = AddView(MakePatternPng(ts, (x, y) => ((byte)(190 + 35 * MathF.Sin(x * 0.25f)), (byte)(155 + 25 * MathF.Sin(x * 0.25f)), (byte)(82 + 15 * MathF.Sin(x * 0.25f)))));
        int img0Nrm = AddView(MakePatternPng(ts, (x, y) => ((byte)(128 + 30 * MathF.Cos(x * 0.35f)), (byte)(128 + 30 * MathF.Sin(y * 0.35f)), 245)));
        int img0Mr = AddView(MakePatternPng(ts, (x, y) => (0, (byte)(55 + 25 * MathF.Sin(x * 0.2f)), 255))); // G=Roughness(~0.22), B=Metallic(1.0)

        int img1Bc = AddView(MakePatternPng(ts, (x, y) => { float g = 0.5f + 0.5f * MathF.Sin(x * 0.18f + MathF.Sin(y * 0.08f) * 2f); return ((byte)(105 + 45 * g), (byte)(66 + 28 * g), (byte)(34 + 16 * g)); }));
        int img1Nrm = AddView(MakePatternPng(ts, (x, y) => ((byte)(128 + 40 * MathF.Cos(x * 0.18f)), 128, 240)));
        int img1Mr = AddView(MakePatternPng(ts, (x, y) => (0, 175, 0))); // G=Roughness(~0.69), B=Metallic(0.0)

        int img2Bc = AddView(MakePatternPng(ts, (x, y) => (185, 226, 238)));
        int img2Nrm = AddView(MakePatternPng(ts, (x, y) => ((byte)(128 + 18 * MathF.Sin(x * 0.15f)), (byte)(128 + 18 * MathF.Sin(y * 0.15f)), 250)));
        int img2Mr = AddView(MakePatternPng(ts, (x, y) => (0, 24, 0))); // G=Roughness(~0.09), B=Metallic(0.0)

        var jsonObj = new
        {
            asset = new { version = "2.0", generator = "Engine C# PBR V3.3" },
            buffers = new[] { new { byteLength = (int)bin.Length } },
            bufferViews = views,
            accessors = new object[]
            {
                new { bufferView = p0Pos, componentType = 5126, count = part0Metal.Vertices.Length, type = "VEC3" },
                new { bufferView = p0Nrm, componentType = 5126, count = part0Metal.Vertices.Length, type = "VEC3" },
                new { bufferView = p0Uv,  componentType = 5126, count = part0Metal.Vertices.Length, type = "VEC2" },
                new { bufferView = p0Idx, componentType = 5125, count = part0Metal.Indices.Length, type = "SCALAR" },

                new { bufferView = p1Pos, componentType = 5126, count = part1Wood.Vertices.Length, type = "VEC3" },
                new { bufferView = p1Nrm, componentType = 5126, count = part1Wood.Vertices.Length, type = "VEC3" },
                new { bufferView = p1Uv,  componentType = 5126, count = part1Wood.Vertices.Length, type = "VEC2" },
                new { bufferView = p1Tan, componentType = 5126, count = part1Wood.Vertices.Length, type = "VEC4" },
                new { bufferView = p1Idx, componentType = 5125, count = part1Wood.Indices.Length, type = "SCALAR" },

                new { bufferView = p2Pos, componentType = 5126, count = part2Glass.Vertices.Length, type = "VEC3" },
                new { bufferView = p2Nrm, componentType = 5126, count = part2Glass.Vertices.Length, type = "VEC3" },
                new { bufferView = p2Uv,  componentType = 5126, count = part2Glass.Vertices.Length, type = "VEC2" },
                new { bufferView = p2Tan, componentType = 5126, count = part2Glass.Vertices.Length, type = "VEC4" },
                new { bufferView = p2Idx, componentType = 5125, count = part2Glass.Indices.Length, type = "SCALAR" },
            },
            images = new[]
            {
                new { bufferView = img0Bc, mimeType = "image/png" },
                new { bufferView = img0Nrm, mimeType = "image/png" },
                new { bufferView = img0Mr, mimeType = "image/png" },
                new { bufferView = img1Bc, mimeType = "image/png" },
                new { bufferView = img1Nrm, mimeType = "image/png" },
                new { bufferView = img1Mr, mimeType = "image/png" },
                new { bufferView = img2Bc, mimeType = "image/png" },
                new { bufferView = img2Nrm, mimeType = "image/png" },
                new { bufferView = img2Mr, mimeType = "image/png" },
            },
            textures = Enumerable.Range(0, 9).Select(i => new { source = i }).ToArray(),
            materials = new object[]
            {
                new { name = "BrushedBrass", pbrMetallicRoughness = new { baseColorTexture = new { index = 0 }, metallicRoughnessTexture = new { index = 2 }, metallicFactor = 1.0, roughnessFactor = 1.0 }, normalTexture = new { index = 1 } },
                new { name = "OakWood",      pbrMetallicRoughness = new { baseColorTexture = new { index = 3 }, metallicRoughnessTexture = new { index = 5 }, metallicFactor = 0.0, roughnessFactor = 1.0 }, normalTexture = new { index = 4 } },
                new { name = "GlossGlass",   pbrMetallicRoughness = new { baseColorTexture = new { index = 6 }, metallicRoughnessTexture = new { index = 8 }, metallicFactor = 0.0, roughnessFactor = 1.0 }, normalTexture = new { index = 7 } },
            },
            meshes = new[]
            {
                new
                {
                    name = "MultiMatPedestal",
                    primitives = new object[]
                    {
                        new { attributes = new { POSITION = 0, NORMAL = 1, TEXCOORD_0 = 2 }, indices = 3, material = 0 },
                        new { attributes = new { POSITION = 4, NORMAL = 5, TEXCOORD_0 = 6, TANGENT = 7 }, indices = 8, material = 1 },
                        new { attributes = new { POSITION = 9, NORMAL = 10, TEXCOORD_0 = 11, TANGENT = 12 }, indices = 13, material = 2 },
                    }
                }
            },
            nodes = new[] { new { name = "Pedestal", mesh = 0 } }
        };

        byte[] jsonBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(jsonObj));
        int jsonPad = (4 - (jsonBytes.Length % 4)) % 4;
        byte[] binBytes = bin.ToArray();
        int binPad = (4 - (binBytes.Length % 4)) % 4;
        int totalLen = 12 + 8 + jsonBytes.Length + jsonPad + 8 + binBytes.Length + binPad;

        using var fs = File.Create(outputPath);
        using var outBw = new BinaryWriter(fs);
        outBw.Write(0x46546C67u);
        outBw.Write(2u);
        outBw.Write((uint)totalLen);
        outBw.Write((uint)(jsonBytes.Length + jsonPad));
        outBw.Write(0x4E4F534Au);
        outBw.Write(jsonBytes);
        for (int i = 0; i < jsonPad; i++) outBw.Write((byte)0x20);
        outBw.Write((uint)(binBytes.Length + binPad));
        outBw.Write(0x004E4942u);
        outBw.Write(binBytes);
        for (int i = 0; i < binPad; i++) outBw.Write((byte)0);
    }
}
