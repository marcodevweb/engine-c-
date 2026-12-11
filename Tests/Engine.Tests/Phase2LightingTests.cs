using System.Numerics;
using System.Text.Json;
using Engine.Editor.Bridge;
using Engine.Graphics;
using Engine.Input;
using Engine.Lighting;
using Engine.ProjectSystem;
using Engine.Scene;
using Xunit;

namespace Engine.Tests;

public sealed class Phase2LightingTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "EngineP2Tests_" + Guid.NewGuid().ToString("N"));

    public Phase2LightingTests()
    {
        Directory.CreateDirectory(_tempRoot);
    }

    [Fact]
    public void CameraController_ScrollWheelZoomsAlongForwardAndShiftAdjustsSpeed()
    {
        var cam = new EditorCameraController { Position = new Vector3(0f, 10f, 30f), MoveSpeed = 20f };
        var startPos = cam.Position;

        var zoomSnap = new InputSnapshot(false, false, false, false, false, false, false, false, false, false, false, false, 0f, 0f, 1.0f, false);
        cam.Update(0.016f, zoomSnap, null, 40f);
        Assert.True(cam.Position.Z < startPos.Z, "Scroll up should zoom forward (-Z)");

        var speedSnap = new InputSnapshot(false, false, false, false, false, false, true, false, false, false, false, false, 0f, 0f, 1.0f, false);
        cam.Update(0.016f, speedSnap, null, 40f);
        Assert.True(cam.MoveSpeed > 20f, "Shift+Scroll should increase MoveSpeed");
    }

    [Fact]
    public void EnsureEnvironmentEntities_DoesNotDuplicateOnRepeatedCalls()
    {
        var doc = new SceneDocument();
        SceneEnvironmentHelper.EnsureEnvironmentEntities(doc);
        int firstCount = doc.Entities.Count;

        SceneEnvironmentHelper.EnsureEnvironmentEntities(doc);
        Assert.Equal(firstCount, doc.Entities.Count);
        Assert.Contains(doc.Entities, e => e.Kind == EntityKind.Atmosphere);
        Assert.Contains(doc.Entities, e => e.Kind == EntityKind.Sun);
        Assert.Contains(doc.Entities, e => e.Kind == EntityKind.SkyLight);
        Assert.Contains(doc.Entities, e => e.Kind == EntityKind.PostProcessing);
    }

    [Fact]
    public async Task EditorController_UndoAndRedoRestoreEntityMutations()
    {
        var renderer = new FakeViewportRenderer();
        var host = new FakeHostServices();
        using var ctrl = new EditorEngineController(
            renderer, host, new InputState(), new EditorCameraController(),
            new ProjectManager(new ProjectCatalog(Path.Combine(_tempRoot, "cat.json"))));

        await ctrl.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "1",
            type = "projects.create",
            payload = new { name = "UndoTest", location = _tempRoot }
        }));

        await ctrl.HandleRequestJsonAsync(JsonSerializer.Serialize(new
        {
            id = "2",
            type = "primitive.create",
            payload = new { shape = "Cube", name = "MeuCubo" }
        }));

        Assert.Single(renderer.UploadedMeshes);

        ctrl.Undo();
        Assert.Empty(renderer.UploadedMeshes);

        ctrl.Redo();
        Assert.Single(renderer.UploadedMeshes);
    }

    [Fact]
    public async Task LightingBaker_ProducesProbesAndLightmapForValidationScene()
    {
        var scene = ValidationSceneBuilder.CreateValidationScene();
        scene.Environment.BakedLighting.LightmapResolution = 64;
        scene.Environment.BakedLighting.SamplesPerTexel = 8;
        scene.Environment.BakedLighting.BounceCount = 1;

        var result = await LightingBaker.BakeAsync(scene, null, CancellationToken.None);

        Assert.NotEmpty(result.Probes);
        Assert.Equal(64, result.Lightmap.Width);
        Assert.Equal(64 * 64, result.Lightmap.Pixels.Length);
        Assert.NotEmpty(result.EntityLightmapRects);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot)) Directory.Delete(_tempRoot, recursive: true);
        }
        catch { }
    }
}
