using System.Numerics;
using System.Text.Json;
using Engine.Editor.Bridge;
using Engine.Graphics;
using Engine.Input;
using Engine.ProjectSystem;
using Engine.Terrain;
using Xunit;

namespace Engine.Tests;

internal sealed class FakeViewportRenderer : IViewportRenderer
{
    public string GpuName => "Fake Test GPU";
    public ulong DedicatedVramMb => 4096;
    public bool IsInitialized => true;
    public Dictionary<string, MeshData> UploadedMeshes { get; } = new();
    public List<SceneRenderable> Renderables { get; private set; } = new();
    public RenderSettings? LastRenderSettings { get; private set; }
    public byte[]? LastWeightMap { get; private set; }
    public int LastWeightMapSize { get; private set; }
    public string? LastLayerBaseColor { get; private set; }
    public string? LastLayerNormal { get; private set; }

    public void InitializeForComposition(int width, int height) { }
    public void Resize(int width, int height) { }
    public void UploadOrUpdateMesh(string meshId, MeshData mesh) => UploadedMeshes[meshId] = mesh;
    public void RemoveMesh(string meshId) => UploadedMeshes.Remove(meshId);
    public void ClearMeshes() => UploadedMeshes.Clear();
    public void SetSceneRenderables(IReadOnlyList<SceneRenderable> renderables) => Renderables = renderables.ToList();
    public void SetCamera(Matrix4x4 viewMatrix, Matrix4x4 projectionMatrix, Vector3 cameraPosition) { }
    public void UpdateRenderSettings(RenderSettings settings) => LastRenderSettings = settings;
    public void UploadTerrainWeightMap(byte[] rgbaWeights, int size)
    {
        LastWeightMap = rgbaWeights.ToArray();
        LastWeightMapSize = size;
    }
    public void UploadTerrainLayerPbrTextures(string? baseColorPath, string? normalPath, string? roughnessPath, string? aoPath, string? heightPath)
    {
        LastLayerBaseColor = baseColorPath;
        LastLayerNormal = normalPath;
    }
    public void UploadBakedProbes(IReadOnlyList<GpuProbeData> probes) { }
    public void UploadLightmapAtlas(GpuLightmapData? lightmap) { }
    public List<GpuFogVolumeData> FogVolumes { get; private set; } = new();
    public List<EditorOverlayLineVertex> OverlayLines { get; private set; } = new();
    public void SetFogVolumes(IReadOnlyList<GpuFogVolumeData> volumes) => FogVolumes = volumes.ToList();
    public void SetEditorOverlayLines(IReadOnlyList<EditorOverlayLineVertex> lines) => OverlayLines = lines.ToList();
    public RenderTelemetry RenderFrame() => new();
    public void RequestThumbnailCapture(string outputPngPath, int targetWidth = 640, int targetHeight = 360, Action<bool, string?>? onCompleted = null) => onCompleted?.Invoke(true, outputPngPath);
    public nint GetSwapChainHandle() => 0;
    public void Dispose() { }
}

internal sealed class FakeHostServices : IHostPlatformServices
{
    public bool IsWindowMaximized => false;
    public string? PickFolder(string initialDirectory, string title) => initialDirectory;
    public void MinimizeWindow() { }
    public void ToggleMaximizeWindow() { }
    public void CloseWindow() { }
    public void SetViewportRect(double x, double y, double width, double height, bool visible, double dpr = 0) { }
    public void SetTextInputActive(bool active) { }
    public void SetUiBlockingViewport(bool blocking) { }
}

public sealed class BridgeAndCameraTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "EngineBridgeTests_" + Guid.NewGuid().ToString("N"));

    public BridgeAndCameraTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public async Task EndToEnd_CreateProject_CreateTerrain_Edit_Save_Reopen_RestoresState()
    {
        var renderer = new FakeViewportRenderer();
        var host = new FakeHostServices();
        var catalogPath = Path.Combine(_tempRoot, "catalog.json");

        string projectFilePath;
        using (var controller = new EditorEngineController(
            renderer,
            host,
            new InputState(),
            new EditorCameraController(),
            new ProjectManager(new ProjectCatalog(catalogPath))))
        {
            var createProjRes = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
            {
                id = "1",
                type = "projects.create",
                payload = new { name = "Teste Engine", location = _tempRoot }
            }));
            Assert.True(createProjRes.Ok);

            projectFilePath = Path.Combine(_tempRoot, "Teste Engine", "Teste Engine.engineproject");

            var createTerrainRes = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
            {
                id = "2",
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
            Assert.True(createTerrainRes.Ok);
            Assert.Equal(4, renderer.UploadedMeshes.Count);
            Assert.Equal(4, renderer.Renderables.Count);

            controller.Camera.Position = new Vector3(123f, 45f, 678f);
            await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new { id = "3", type = "scene.save" }));
        }

        // Reopen in fresh controller instance
        var renderer2 = new FakeViewportRenderer();
        using var controller2 = new EditorEngineController(
            renderer2,
            host,
            new InputState(),
            new EditorCameraController(),
            new ProjectManager(new ProjectCatalog(catalogPath)));

        var openRes = await controller2.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "4",
            type = "projects.open",
            payload = new { projectFilePath }
        }));

        Assert.True(openRes.Ok);
        Assert.Equal(4, renderer2.UploadedMeshes.Count);
        Assert.Equal(4, renderer2.Renderables.Count);
        Assert.Equal(new Vector3(123f, 45f, 678f), controller2.Camera.Position);
    }

    [Fact]
    public async Task ImportCreate_Png16_CreatesTerrainAndPersistsHeightfieldAcrossProjectReload()
    {
        string source = Path.Combine(_tempRoot, "source-height.png");
        ushort[] pixels = [0, 16384, 32768, 65535, 8192, 24576, 40960, 57344, 65535, 49152, 32768, 0];
        Png16Codec.WriteGray16Png(source, 4, 3, pixels);
        string catalogPath = Path.Combine(_tempRoot, "catalog-import.json");
        string projectFile = Path.Combine(_tempRoot, "Imported", "Imported.engineproject");

        using (var controller = new EditorEngineController(new FakeViewportRenderer(), new FakeHostServices(), new InputState(), new EditorCameraController(), new ProjectManager(new ProjectCatalog(catalogPath))))
        {
            var created = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
            {
                id = "p", type = "projects.create", payload = new { name = "Imported", location = _tempRoot }
            }));
            Assert.True(created.Ok, created.Error);

            var imported = await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new
            {
                id = "i", type = "terrain.importCreate", payload = new
                {
                    path = source, format = "png", name = "Imported Heightfield", widthMeters = 300f, lengthMeters = 200f,
                    resolution = 9, minHeightMeters = 0f, maxHeightMeters = 600f, materialName = "Quadriculado Procedural"
                }
            }));
            Assert.True(imported.Ok, imported.Error);
            await controller.HandleRequestJsonAsync(JsonSerializer.Serialize(new { id = "s", type = "scene.save" }));
        }

        var renderer = new FakeViewportRenderer();
        using var reopened = new EditorEngineController(renderer, new FakeHostServices(), new InputState(), new EditorCameraController(), new ProjectManager(new ProjectCatalog(catalogPath)));
        var opened = await reopened.HandleRequestJsonAsync(JsonSerializer.Serialize(new { id = "o", type = "projects.open", payload = new { projectFilePath = projectFile } }));
        Assert.True(opened.Ok, opened.Error);
        Assert.Single(renderer.UploadedMeshes);
        var mesh = renderer.UploadedMeshes.Values.Single();
        Assert.Equal(81, mesh.Vertices.Length);
        Assert.Contains(mesh.Vertices, vertex => vertex.Position.Y > 590f);
    }

    [Fact]
    public void InputState_BlocksMovementWhenTextInputActive()
    {
        var input = new InputState();
        input.SetViewportFocused(true);
        input.SetTextInputActive(true);
        input.OnKeyDown(EngineKey.W);

        var snap = input.ConsumeFrameSnapshot();
        Assert.False(snap.W);

        input.SetTextInputActive(false);
        input.OnKeyDown(EngineKey.W);
        snap = input.ConsumeFrameSnapshot();
        Assert.True(snap.W);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }
}
