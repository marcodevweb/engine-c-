using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Engine.Core;
using Engine.Editor.Bridge;
using Engine.Graphics;
using Engine.Input;
using Engine.Lighting;
using Engine.ProjectSystem;
using Engine.Scene;
using Engine.Serialization;
using Xunit;

namespace Engine.Tests;

public class Phase5VolumetricFogTests
{
    [Fact]
    public void GpuFogVolumeStruct_Has320ByteAlignedSize()
    {
        Assert.Equal(320, Marshal.SizeOf<GpuFogVolumeData>());
    }

    [Fact]
    public void CreateForType_InitializesAllFiveFogKindsAndFiveShapes()
    {
        foreach (FogVolumeKind kind in Enum.GetValues<FogVolumeKind>())
        {
            var fog = FogVolumeComponentData.CreateForType(kind);
            Assert.Equal(kind, fog.Kind);
            Assert.True(fog.Enabled);
            Assert.True(fog.Density > 0f);
            Assert.InRange(fog.TransparencyPercent, 0f, 100f);
            Assert.Equal(0f, fog.EmissiveIntensity);
        }

        foreach (FogVolumeShape shape in Enum.GetValues<FogVolumeShape>())
        {
            var fog = FogVolumeComponentData.CreateForType(FogVolumeKind.Local, shape);
            Assert.Equal(FogVolumeKind.Local, fog.Kind);
            Assert.Equal(shape, fog.Shape);
        }
    }

    [Fact]
    public void ApplyPreset_ConfiguresAllTenFogPresetsCleanly()
    {
        foreach (FogPreset preset in Enum.GetValues<FogPreset>())
        {
            var fog = FogVolumeComponentData.CreateForType(FogVolumeKind.Local, FogVolumeShape.Box);
            FogVolumeComponentData.ApplyPreset(fog, preset);
            Assert.Equal(preset, fog.Preset);
            Assert.True(fog.Density >= 0f);
            Assert.StartsWith("#", fog.ColorHex);
        }
    }

    [Fact]
    public void CoverTerrain_FitsExactTerrainBoundsWithMargin()
    {
        var terrain = new SceneEntity
        {
            Id = "terrain-1",
            Name = "Terreno Principal",
            Kind = EntityKind.Terrain,
            Transform = new TransformData { Position = new Vector3(120f, 0f, -80f) },
            Terrain = new TerrainComponentData { WidthMeters = 1000f, LengthMeters = 600f }
        };
        var fogEnt = new SceneEntity
        {
            Id = "fog-1",
            Name = "Névoa",
            Kind = EntityKind.FogVolume,
            FogVolume = FogVolumeComponentData.CreateForType(FogVolumeKind.Ground, FogVolumeShape.Box)
        };

        fogEnt.FogVolume!.CoverTerrain(terrain, marginMeters: 25f);

        Assert.Equal(FogCoverageMode.SelectedTerrain, fogEnt.FogVolume.CoverageMode);
        Assert.Equal("terrain-1", fogEnt.FogVolume.TargetTerrainId);
        Assert.Equal(1050f, fogEnt.FogVolume.WidthMeters, 3);
        Assert.Equal(650f, fogEnt.FogVolume.LengthMeters, 3);
    }

    [Fact]
    public void BuildGpuFogVolumes_Respects100PercentTransparencyAndInvisibleVolumes()
    {
        var doc = new SceneDocument();
        var visibleFog = FogVolumeComponentData.CreateForType(FogVolumeKind.Local, FogVolumeShape.Sphere);
        visibleFog.TransparencyPercent = 0f;
        visibleFog.Density = 0.05f;

        var transparentFog = FogVolumeComponentData.CreateForType(FogVolumeKind.Local, FogVolumeShape.Box);
        transparentFog.TransparencyPercent = 100f;
        transparentFog.Density = 0.05f;

        var hiddenFog = FogVolumeComponentData.CreateForType(FogVolumeKind.Local, FogVolumeShape.Box);
        hiddenFog.Density = 0.05f;

        doc.Entities.Add(new SceneEntity { Id = "v", Kind = EntityKind.FogVolume, Visible = true, FogVolume = visibleFog });
        doc.Entities.Add(new SceneEntity { Id = "t", Kind = EntityKind.FogVolume, Visible = true, FogVolume = transparentFog });
        doc.Entities.Add(new SceneEntity { Id = "h", Kind = EntityKind.FogVolume, Visible = false, FogVolume = hiddenFog });

        var gpu = ViewportGizmoController.BuildGpuFogVolumes(doc, 1.5f);
        Assert.Single(gpu);
        Assert.Equal((int)FogVolumeShape.Sphere, gpu[0].Shape);
    }

    [Fact]
    public void Serialization_RoundtripAndLegacyMigrationPreserveScenes()
    {
        var scene = ValidationSceneBuilder.CreateValidationScene();
        var fogCount = scene.Entities.Count(e => e.Kind == EntityKind.FogVolume);
        Assert.True(fogCount >= 4);

        string json = JsonSerializer.Serialize(scene, EngineJsonOptions.Default);
        var loaded = JsonSerializer.Deserialize<SceneDocument>(json, EngineJsonOptions.Default)!;
        Assert.Equal(fogCount, loaded.Entities.Count(e => e.Kind == EntityKind.FogVolume));

        // Legacy scene without fog volumes migrates idempotently
        var legacy = new SceneDocument();
        SceneEnvironmentHelper.EnsureEnvironmentEntities(legacy);
        SceneEnvironmentHelper.EnsureEnvironmentEntities(legacy);
        Assert.Equal(1, legacy.Entities.Count(e => e.Id == SceneEnvironmentHelper.FogFolderId));
    }

    [Fact]
    public void ViewportGizmo_RayPickingWorksEvenAt100PercentTransparency()
    {
        var gizmos = new ViewportGizmoController();
        var doc = new SceneDocument();
        var fog = FogVolumeComponentData.CreateForType(FogVolumeKind.Local, FogVolumeShape.Box);
        fog.WidthMeters = 10f;
        fog.LengthMeters = 10f;
        fog.HeightMeters = 10f;
        fog.TransparencyPercent = 100f;

        var entity = new SceneEntity
        {
            Id = "transparent-box",
            Name = "Caixa Invisível",
            Kind = EntityKind.FogVolume,
            Visible = true,
            Transform = new TransformData { Position = new Vector3(0f, 0f, -20f) },
            FogVolume = fog
        };
        doc.Entities.Add(entity);

        string? hit = ViewportGizmoController.PickEntityByRay(new Vector3(0f, 5f, 10f), new Vector3(0f, 0f, -1f), doc.Entities);
        Assert.Equal("transparent-box", hit);

        var overlays = gizmos.BuildOverlayLines(doc, new Vector3(0f, 5f, 10f));
        Assert.NotEmpty(overlays);
    }

    [Fact]
    public async Task EditorController_CreateFogUpdateUndoRedo_WorksEndToEnd()
    {
        var projectRoot = Path.Combine(Path.GetTempPath(), "EngineCSharpPhase5Test_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(projectRoot);
        var catalogPath = Path.Combine(projectRoot, "catalog.json");
        var renderer = new FakeViewportRenderer();
        var host = new FakeHostServices();
        using var controller = new EditorEngineController(
            renderer,
            host,
            new InputState(),
            new EditorCameraController(),
            new ProjectManager(new ProjectCatalog(catalogPath)));
        try
        {
            var created = await controller.HandleRequestJsonAsync(
                JsonSerializer.Serialize(new
                {
                    id = "1",
                    type = "projects.create",
                    payload = new { name = "TesteNevoa", location = projectRoot }
                }));
            Assert.True(created.Ok);

            var fogRes = await controller.HandleRequestJsonAsync(
                JsonSerializer.Serialize(new
                {
                    id = "2",
                    type = "fog.create",
                    payload = new { kind = "local", shape = "cylinder", coverTerrain = false }
                }));
            Assert.True(fogRes.Ok);
            string fogJson = JsonSerializer.Serialize(fogRes, EngineJsonOptions.Default);
            Assert.Contains("\"cylinder\"", fogJson);

            var gizmoRes = await controller.HandleRequestJsonAsync(
                JsonSerializer.Serialize(new
                {
                    id = "3",
                    type = "editor.setGizmo",
                    payload = new { gizmoMode = "scale", snapEnabled = true, showFogBounds = true }
                }));
            Assert.True(gizmoRes.Ok);
            string gizmoJson = JsonSerializer.Serialize(gizmoRes, EngineJsonOptions.Default);
            Assert.Contains("\"scale\"", gizmoJson);

            var undoRes = await controller.HandleRequestJsonAsync(
                JsonSerializer.Serialize(new { id = "4", type = "scene.undo" }));
            Assert.True(undoRes.Ok);

            var redoRes = await controller.HandleRequestJsonAsync(
                JsonSerializer.Serialize(new { id = "5", type = "scene.redo" }));
            Assert.True(redoRes.Ok);
        }
        finally
        {
            if (Directory.Exists(projectRoot)) Directory.Delete(projectRoot, recursive: true);
        }
    }
}
