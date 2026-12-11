using System.Numerics;
using System.Text.Json;
using Engine.Graphics;
using Engine.Scene;
using Engine.Serialization;
using Xunit;

namespace Engine.Tests;

public sealed class Phase3VolumetricCloudsTests
{
    [Fact]
    public void VolumetricCloudSettings_DefaultsAndWeatherPresetsWork()
    {
        var clouds = new VolumetricCloudSettings();
        Assert.True(clouds.Enabled);
        Assert.Equal(WeatherPreset.PartlyCloudy, clouds.WeatherPreset);
        Assert.Equal(CloudQualityPreset.Gtx1650Optimized, clouds.QualityPreset);
        Assert.InRange(clouds.WindSpeedMps, 1f, 15f);

        VolumetricCloudSettings.ApplyWeatherPreset(clouds, WeatherPreset.ClearSky);
        Assert.False(clouds.Enabled);
        Assert.Equal(0f, clouds.Coverage);

        VolumetricCloudSettings.ApplyWeatherPreset(clouds, WeatherPreset.Overcast);
        Assert.True(clouds.Enabled);
        Assert.Equal(CloudType.Stratus, clouds.CloudType);
        Assert.True(clouds.Coverage >= 0.85f);

        VolumetricCloudSettings.ApplyWeatherPreset(clouds, WeatherPreset.ToweringCumulus);
        Assert.Equal(CloudType.Cumulonimbus, clouds.CloudType);
        Assert.True(clouds.TopAltitudeMeters >= 6000f);
    }

    [Fact]
    public void CloudQualityPresets_ConfigureResolutionAndRaySteps()
    {
        var clouds = new VolumetricCloudSettings();

        VolumetricCloudSettings.ApplyQualityPreset(clouds, CloudQualityPreset.Low);
        Assert.Equal(CloudRenderResolution.Quarter, clouds.RenderResolution);
        Assert.True(clouds.PrimaryRaySteps <= 36);

        VolumetricCloudSettings.ApplyQualityPreset(clouds, CloudQualityPreset.Ultra);
        Assert.Equal(CloudRenderResolution.Full, clouds.RenderResolution);
        Assert.True(clouds.PrimaryRaySteps >= 96);
        Assert.True(clouds.LightRaySteps >= 12);

        VolumetricCloudSettings.ApplyQualityPreset(clouds, CloudQualityPreset.Gtx1650Optimized);
        Assert.Equal(CloudRenderResolution.Half, clouds.RenderResolution);
        Assert.True(clouds.TemporalReprojection);
        Assert.True(clouds.EmptySpaceSkipping);
        Assert.True(clouds.AdaptiveSampling);
    }

    [Fact]
    public void SceneEnvironmentHelper_AddsVolumetricCloudsWithoutDuplicates()
    {
        var scene = new SceneDocument();
        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);
        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);

        var cloudEntities = scene.Entities.Where(e => e.Kind == EntityKind.VolumetricClouds).ToList();
        Assert.Single(cloudEntities);
        Assert.Equal("Nuvens Volumétricas", cloudEntities[0].Name);
        Assert.Equal(SceneEnvironmentHelper.EnvFolderId, cloudEntities[0].ParentId);
    }

    [Fact]
    public void SceneSerialization_PreservesCloudsSunAndBloomSettings()
    {
        var scene = new SceneDocument();
        SceneEnvironmentHelper.EnsureEnvironmentEntities(scene);
        scene.Environment.VolumetricClouds.Seed = 9876;
        scene.Environment.VolumetricClouds.Coverage = 0.68f;
        scene.Environment.VolumetricClouds.WindSpeedMps = 6.5f;
        scene.Environment.Sun.AtmosphericHalo = 1.45f;
        scene.Environment.Sun.LimbDarkening = 0.55f;
        scene.Environment.Sun.CloudOcclusion = false;
        scene.Environment.PostProcessing.BloomIntensity = 0.28f;

        var json = JsonSerializer.Serialize(scene, EngineJsonOptions.Default);
        var restored = JsonSerializer.Deserialize<SceneDocument>(json, EngineJsonOptions.Default)!;
        SceneEnvironmentHelper.EnsureEnvironmentEntities(restored);

        Assert.Equal(9876, restored.Environment.VolumetricClouds.Seed);
        Assert.Equal(0.68f, restored.Environment.VolumetricClouds.Coverage, 2);
        Assert.Equal(6.5f, restored.Environment.VolumetricClouds.WindSpeedMps, 2);
        Assert.Equal(1.45f, restored.Environment.Sun.AtmosphericHalo, 2);
        Assert.Equal(0.55f, restored.Environment.Sun.LimbDarkening, 2);
        Assert.False(restored.Environment.Sun.CloudOcclusion);
        Assert.Equal(0.28f, restored.Environment.PostProcessing.BloomIntensity, 2);
    }

    [Fact]
    public void ApplyGraphicsPreset_UpdatesCloudQualityPreset()
    {
        var env = new SceneEnvironmentData();
        SceneEnvironmentHelper.ApplyGraphicsPreset(env, GraphicsPreset.Low);
        Assert.Equal(CloudQualityPreset.Low, env.VolumetricClouds.QualityPreset);

        SceneEnvironmentHelper.ApplyGraphicsPreset(env, GraphicsPreset.Ultra);
        Assert.Equal(CloudQualityPreset.Ultra, env.VolumetricClouds.QualityPreset);

        SceneEnvironmentHelper.ApplyGraphicsPreset(env, GraphicsPreset.Gtx1650Optimized);
        Assert.Equal(CloudQualityPreset.Gtx1650Optimized, env.VolumetricClouds.QualityPreset);
    }
}
