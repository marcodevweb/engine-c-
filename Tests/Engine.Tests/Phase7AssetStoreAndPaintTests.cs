using System.Numerics;
using System.Text.Json;
using Engine.Assets;
using Engine.Editor.Bridge;
using Engine.Input;
using Engine.ProjectSystem;
using Engine.Terrain;
using Xunit;

namespace Engine.Tests;

public sealed class Phase7AssetStoreAndPaintTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "EnginePaintTests_" + Guid.NewGuid().ToString("N"));

    public Phase7AssetStoreAndPaintTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    [Fact]
    public async Task PaintMode_InstallMaterial_BrushClick_UploadsTexturesAndGreenWeightChannel()
    {
        var projectsDir = Path.Combine(_tempRoot, "Projects");
        Directory.CreateDirectory(projectsDir);
        var catalogPath = Path.Combine(_tempRoot, "catalog.json");
        var renderer = new FakeViewportRenderer();
        var host = new FakeHostServices();

        using var controller = new EditorEngineController(
            renderer,
            host,
            new InputState(),
            new EditorCameraController(),
            new ProjectManager(new ProjectCatalog(catalogPath)));

        var createProj = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "1",
            type = "projects.create",
            payload = new { name = "PaintTestProj", location = projectsDir }
        }));
        Assert.True(createProj.Ok, createProj.Error);

        var createTerrain = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "1b",
            type = "terrain.create",
            payload = new
            {
                name = "Terreno 2km",
                widthMeters = 2000,
                lengthMeters = 2000,
                resolution = 129,
                maxHeightMeters = 120,
                materialName = "Checkerboard Procedural",
                tileSizeMeters = 10
            }
        }));
        Assert.True(createTerrain.Ok, createTerrain.Error);

        // Prepare a real installed PBR material directory in the project so the test does not depend on external ZIP
        var projDir = Path.Combine(projectsDir, "PaintTestProj");
        var texDir = Path.Combine(projDir, "Assets", "Materials", "Ground", "Terra", "Textures");
        Directory.CreateDirectory(texDir);
        File.WriteAllBytes(Path.Combine(texDir, "BaseColor.png"), new byte[] { 137, 80, 78, 71 });
        File.WriteAllBytes(Path.Combine(texDir, "Normal.png"), new byte[] { 137, 80, 78, 71 });

        var matJson = JsonSerializer.Serialize(new
        {
            id = AssetStoreService.Ground079sId,
            name = "Terra",
            resolution = "1K",
            textures = new Dictionary<string, string>
            {
                ["BaseColor"] = "Textures/BaseColor.png",
                ["NormalDX"] = "Textures/Normal.png"
            }
        });
        File.WriteAllText(Path.Combine(projDir, "Assets", "Materials", "Ground", "Terra", "Material.json"), matJson);

        // Switch to Paint mode and add the Terra layer
        var setMode = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "2",
            type = "landscape.setMode",
            payload = new { mode = "Paint" }
        }));
        Assert.True(setMode.Ok, setMode.Error);
        Assert.True(controller.IsLandscapeSculptMode);

        // Position camera looking straight down at terrain center (0, 0, 0)
        controller.UpdateViewportDimensions(1280, 720);
        controller.Camera.Position = new Vector3(0f, 80f, 0f);
        controller.Camera.YawDegrees = 0f;
        controller.Camera.PitchDegrees = -89f;

        controller.HandleViewportPointerMove(640f, 360f, leftButtonDown: false);

        // Call paint.addLayer for material.ground079s (uses existing Terra folder inside project!)
        var addRes = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "3",
            type = "paint.addLayer",
            payload = new { assetId = AssetStoreService.Ground079sId, resolution = "1K" }
        }));
        Assert.True(addRes.Ok, addRes.Error);
        Assert.NotNull(renderer.LastLayerBaseColor);
        Assert.True(renderer.LastRenderSettings?.HasPaintedPbrLayer ?? false);

        Assert.Equal(0,renderer.LastWeightMap![1]);
        var scale = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new { id="tile", type="paint.updateLayer",payload=new {layerId=AssetStoreService.Ground079sId.Replace("material.",""),physicalScaleMeters=1.25f}}));
        Assert.True(scale.Ok,scale.Error);
        Assert.Equal(1.25f,renderer.LastRenderSettings!.Layer1PhysicalSizeMeters);
        // Click & hold center of viewport to paint Terra on terrain
        bool downConsumed = controller.HandleViewportPointerDown(640f, 360f, isLeftButton: true);
        Assert.True(downConsumed);
        controller.UpdateCameraAndSync(0.05f, 1280, 720);
        controller.HandleViewportPointerUp(640f, 360f, isLeftButton: true);

        Assert.NotNull(renderer.LastWeightMap);
        int sz = renderer.LastWeightMapSize;
        Assert.True(sz > 0);
        int centerIdx = ((sz / 2) * sz + (sz / 2)) * 4;
        Assert.Equal(0,renderer.LastWeightMap![1]);
        Assert.True(renderer.LastWeightMap![centerIdx + 1] > 10, $"Expected green channel > 10 at painted center, got {renderer.LastWeightMap[centerIdx + 1]}");

        // Undo restores the unpainted base.
        var undoRes = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new { id = "4", type = "paint.undo", payload = new { } }));
        Assert.True(undoRes.Ok);
        Assert.Equal(0, renderer.LastWeightMap![centerIdx + 1]);
    }

    [Fact]
    public async Task MaterialPresets_CustomPresets_And_MaterialValidationScene_WorkEndToEnd()
    {
        var catalogPath = Path.Combine(_tempRoot, "catalog2.json");
        var renderer = new FakeViewportRenderer();
        var host = new FakeHostServices();

        using var controller = new EditorEngineController(
            renderer,
            host,
            new InputState(),
            new EditorCameraController(),
            new ProjectManager(new ProjectCatalog(catalogPath)));

        var openVal = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "v1",
            type = "terrain.openMaterialValidation",
            payload = new { }
        }));
        Assert.True(openVal.Ok, openVal.Error);
        Assert.True(renderer.Renderables.Count >= 4);

        foreach (var preset in new[] { "Baixo", "Médio", "GTX 1650 Otimizado", "Alto", "Ultra" })
        {
            var pRes = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
            {
                id = "p_" + preset,
                type = "material.applyQualityPreset",
                payload = new { preset }
            }));
            Assert.True(pRes.Ok, pRes.Error);
        }

        Assert.Equal(16, renderer.LastRenderSettings?.Layer1AnisotropicLevel);
        Assert.Equal(48, renderer.LastRenderSettings?.Layer1PomSamples);

        var resetRes = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "r1",
            type = "material.resetDefaults",
            payload = new { }
        }));
        Assert.True(resetRes.Ok, resetRes.Error);
        Assert.Equal(8, renderer.LastRenderSettings?.Layer1AnisotropicLevel);
        Assert.Equal(16, renderer.LastRenderSettings?.Layer1PomSamples);

        var saveRes = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "s1",
            type = "material.saveCustomPreset",
            payload = new { name = "MeuPresetSolo" }
        }));
        Assert.True(saveRes.Ok, saveRes.Error);

        var diagRes = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "d1",
            type = "material.getDiagnostics",
            payload = new { }
        }));
        Assert.True(diagRes.Ok, diagRes.Error);
    }

    [Fact]
    public void Bc5BlockEncoder_Compresses4x4Blocks_To4xSmallerThanRgba8()
    {
        int w = 16, h = 16;
        var rgba = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            rgba[i * 4 + 0] = (byte)(100 + (i % 64));
            rgba[i * 4 + 1] = (byte)(120 + (i % 32));
            rgba[i * 4 + 2] = 255;
            rgba[i * 4 + 3] = 255;
        }
        var bc5 = Engine.Graphics.Bc5BlockEncoder.CompressRgbaToBc5(rgba, w, h);
        // 16x16 = 4x4 blocks = 16 blocks * 16 bytes = 256 bytes (vs 1024 bytes RGBA8 -> exact 4x compression)
        Assert.Equal(256, bc5.Length);
        Assert.Equal(rgba.Length / 4, bc5.Length);
    }
}
