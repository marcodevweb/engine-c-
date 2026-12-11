using Engine.Assets;
using System.Text.Json;
using Xunit;

namespace Engine.Tests;

public sealed class PbrMaterialProfileTests
{
    [Theory]
    [InlineData("Ground079S", "soil", PbrMaterialCategory.Soil)]
    [InlineData("Oak Planks", "wood", PbrMaterialCategory.Wood)]
    [InlineData("Road Asphalt", "surfaces", PbrMaterialCategory.Asphalt)]
    [InlineData("Brushed Aluminum", "metal", PbrMaterialCategory.Metal)]
    [InlineData("Clear Glass", "architecture", PbrMaterialCategory.Glass)]
    public void Classify_RecognizesMaterialFamilies(string name, string categoryKey, PbrMaterialCategory expected)
    {
        Assert.Equal(expected, PbrMaterialClassifier.Classify(name, categoryKey: categoryKey));
    }

    [Fact]
    public void DirectionalMaterialProfile_PreservesUvOrientation()
    {
        var profile = PbrMaterialClassifier.GetProfile(PbrMaterialCategory.Wood);

        Assert.Equal("UV", profile.MappingMode);
        Assert.True(profile.Tileable);
        Assert.True(profile.PreserveUvOrientation);
        Assert.False(profile.Triplanar);
        Assert.True(profile.AntiTilingEnabled);
    }

    [Fact]
    public void UniqueObjectProfile_DoesNotApplyTileAntiTiling()
    {
        var profile = PbrMaterialClassifier.GetProfile(PbrMaterialCategory.Custom);

        Assert.Equal("UV", profile.MappingMode);
        Assert.False(profile.Tileable);
        Assert.True(profile.PreserveUvOrientation);
        Assert.False(profile.AntiTilingEnabled);
    }

    [Fact]
    public void MetalProfile_UsesMetallicWorkflowDefaults()
    {
        var profile = PbrMaterialClassifier.GetProfile(PbrMaterialCategory.Metal);

        Assert.Equal(1f, profile.Metallic);
        Assert.True(profile.Roughness is >= 0f and <= 1f);
        Assert.False(profile.Triplanar);
    }

    [Fact]
    public void LegacyMaterialMigration_AddsProfileAndPreservesExistingTuning()
    {
        var legacy = JsonSerializer.Deserialize<PbrMaterialAssetDocument>(
            """{"id":"material.oak","name":"Oak Planks","version":"1.0.0","tuning":{"roughness":0.63,"metallic":0.0,"physicalSizeMeters":2.0}}""",
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

        var upgraded = PbrMaterialDocumentMigration.Upgrade(legacy);
        var upgradedAgain = PbrMaterialDocumentMigration.Upgrade(upgraded);

        Assert.Same(upgraded, upgradedAgain);
        Assert.Equal(PbrMaterialDocumentMigration.CurrentSchemaVersion, upgraded.SchemaVersion);
        Assert.Equal(nameof(PbrMaterialCategory.Wood), upgraded.MaterialCategory);
        Assert.True(upgraded.IsTileable);
        Assert.True(upgraded.PreserveUvOrientation);
        Assert.Equal(0.63f, upgraded.Tuning.Roughness);
        Assert.Equal(2f, upgraded.Tuning.PhysicalSizeMeters);
    }
}
