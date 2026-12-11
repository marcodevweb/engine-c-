using System.Text.Json;
using Engine.Graphics;
using Engine.Scene;
using Engine.Serialization;
using Xunit;

namespace Engine.Tests;

public sealed class Phase4VolumetricLightingTests
{
    [Fact]
    public void VolumetricLightingSettings_DefaultsAndAtmosphericPresetsWork()
    {
        var v = new VolumetricLightingSettings();
        Assert.True(v.Enabled);
        Assert.True(v.GodRaysEnabled);
        Assert.Equal(VolumetricLightingPreset.NaturalDaylight, v.Preset);
        Assert.Equal(VolumetricQualityPreset.Gtx1650Optimized, v.QualityPreset);
        Assert.InRange(v.FogDensity, 0.0005f, 0.005f); // clean daytime visibility

        VolumetricLightingSettings.ApplyAtmosphericPreset(v, VolumetricLightingPreset.CloudBreak);
        Assert.True(v.DensityNoiseEnabled);
        Assert.True(v.ScatteringIntensity > 1.0f);

        VolumetricLightingSettings.ApplyAtmosphericPreset(v, VolumetricLightingPreset.RealisticCloudGodRays);
        Assert.True(v.AtmosphericLightShaftsEnabled);
        Assert.InRange(v.NearFieldDistanceMeters, 150f, 450f);
        Assert.True(v.FarFieldDistanceMeters >= 5000f);
        Assert.True(v.CloudShadowContrast >= 1.5f);

        VolumetricLightingSettings.ApplyAtmosphericPreset(v, VolumetricLightingPreset.DenseFog);
        Assert.True(v.FogDensity >= 0.015f);
        Assert.True(v.MultipleScattering >= 0.5f);
    }

    [Fact]
    public void VolumetricQualityPresets_ConfigureFroxelGridAndTemporal()
    {
        var v = new VolumetricLightingSettings();

        VolumetricLightingSettings.ApplyQualityPreset(v, VolumetricQualityPreset.Low);
        Assert.Equal((120, 64, 64), (v.FroxelWidth, v.FroxelHeight, v.DepthSlices));
        Assert.Equal(64, v.Noise3DResolution);
        Assert.False(v.ShadowFiltering);

        VolumetricLightingSettings.ApplyQualityPreset(v, VolumetricQualityPreset.Ultra);
        Assert.Equal((240, 135, 96), (v.FroxelWidth, v.FroxelHeight, v.DepthSlices));
        Assert.Equal(128, v.Noise3DResolution);
        Assert.True(v.ShadowFiltering);
        Assert.True(v.HighQualityUpsampling);

        VolumetricLightingSettings.ApplyQualityPreset(v, VolumetricQualityPreset.Gtx1650Optimized);
        Assert.Equal((160, 90, 64), (v.FroxelWidth, v.FroxelHeight, v.DepthSlices));
        Assert.Equal(2, v.InterpolationQuality);
        Assert.Equal(1, v.IntegrationQuality);
        Assert.InRange(v.SpatialSmoothing, 0.5f, 1.0f);
        Assert.True(v.TemporalReprojection);
    }

    [Fact]
    public void SceneEnvironmentHelper_AddsVolumetricLightingWithoutDuplicates()
    {
        var scene = new SceneDocument();
        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);
        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);

        var volEntities = scene.Entities.Where(e => e.Kind == EntityKind.VolumetricLighting).ToList();
        Assert.Single(volEntities);
        Assert.Equal("Iluminação Volumétrica", volEntities[0].Name);
        Assert.Equal(SceneEnvironmentHelper.EnvFolderId, volEntities[0].ParentId);
    }

    [Fact]
    public void SceneSerialization_PreservesVolumetricLightingSettings()
    {
        var scene = new SceneDocument();
        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);
        scene.Environment.VolumetricLighting.Preset = VolumetricLightingPreset.GoldenHour;
        VolumetricLightingSettings.ApplyAtmosphericPreset(scene.Environment.VolumetricLighting, VolumetricLightingPreset.GoldenHour);
        scene.Environment.VolumetricLighting.FroxelWidth = 160;
        scene.Environment.VolumetricLighting.FroxelHeight = 90;
        scene.Environment.VolumetricLighting.DepthSlices = 64;
        scene.Environment.VolumetricLighting.Noise3DResolution = 64;
        scene.Environment.VolumetricLighting.InterpolationQuality = 2;
        scene.Environment.VolumetricLighting.IntegrationQuality = 1;
        scene.Environment.VolumetricLighting.SpatialSmoothing = 0.78f;

        var json = JsonSerializer.Serialize(scene, EngineJsonOptions.Default);
        var restored = JsonSerializer.Deserialize<SceneDocument>(json, EngineJsonOptions.Default)!;
        SceneEnvironmentHelper.EnsureEnvironmentEntities(restored);

        Assert.Equal(VolumetricLightingPreset.GoldenHour, restored.Environment.VolumetricLighting.Preset);
        Assert.Equal(160, restored.Environment.VolumetricLighting.FroxelWidth);
        Assert.Equal(90, restored.Environment.VolumetricLighting.FroxelHeight);
        Assert.Equal(64, restored.Environment.VolumetricLighting.DepthSlices);
        Assert.Equal(64, restored.Environment.VolumetricLighting.Noise3DResolution);
        Assert.Equal(2, restored.Environment.VolumetricLighting.InterpolationQuality);
        Assert.Equal(1, restored.Environment.VolumetricLighting.IntegrationQuality);
        Assert.Equal(0.78f, restored.Environment.VolumetricLighting.SpatialSmoothing, 2);
        Assert.Equal(0.80f, restored.Environment.VolumetricLighting.Anisotropy, 2);
        Assert.InRange(restored.Environment.VolumetricLighting.NearFieldDistanceMeters, 200f, 500f);
        Assert.True(restored.Environment.VolumetricLighting.FarFieldDistanceMeters >= 5000f);
        Assert.True(restored.Environment.VolumetricLighting.CloudShadowContrast >= 1.4f);
    }

    [Fact]
    public void ApplyGraphicsPreset_UpdatesVolumetricQualityPreset()
    {
        var env = new SceneEnvironmentData();
        SceneEnvironmentHelper.ApplyGraphicsPreset(env, GraphicsPreset.Low);
        Assert.Equal(VolumetricQualityPreset.Low, env.VolumetricLighting.QualityPreset);

        SceneEnvironmentHelper.ApplyGraphicsPreset(env, GraphicsPreset.Ultra);
        Assert.Equal(VolumetricQualityPreset.Ultra, env.VolumetricLighting.QualityPreset);

        SceneEnvironmentHelper.ApplyGraphicsPreset(env, GraphicsPreset.Gtx1650Optimized);
        Assert.Equal(VolumetricQualityPreset.Gtx1650Optimized, env.VolumetricLighting.QualityPreset);
    }
}
