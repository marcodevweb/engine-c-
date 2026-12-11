using Engine.Assets;
using Xunit;

namespace Engine.Tests;

public sealed class PbrMaterialV32Tests
{
    [Theory]
    [InlineData(PbrMaterialCategory.Soil, true, false, true)]
    [InlineData(PbrMaterialCategory.Sand, true, false, true)]
    [InlineData(PbrMaterialCategory.Gravel, true, false, true)]
    [InlineData(PbrMaterialCategory.Rock, true, false, true)]
    [InlineData(PbrMaterialCategory.Grass, true, false, true)]
    [InlineData(PbrMaterialCategory.Mud, true, false, true)]
    [InlineData(PbrMaterialCategory.Asphalt, true, true, false)]
    [InlineData(PbrMaterialCategory.Concrete, true, false, false)]
    [InlineData(PbrMaterialCategory.Brick, true, true, false)]
    [InlineData(PbrMaterialCategory.Wood, true, true, false)]
    [InlineData(PbrMaterialCategory.Metal, true, true, false)]
    [InlineData(PbrMaterialCategory.Glass, false, true, false)]
    [InlineData(PbrMaterialCategory.Ceramic, true, true, false)]
    [InlineData(PbrMaterialCategory.Fabric, true, true, false)]
    [InlineData(PbrMaterialCategory.Plastic, true, true, false)]
    public void MaterialProfiles_DefineExpectedCategoryMappingAndUvRules(
        PbrMaterialCategory category,
        bool expectedTileable,
        bool expectedPreserveUv,
        bool expectedTriplanar)
    {
        var profile = PbrMaterialClassifier.GetProfile(category);
        Assert.Equal(category, profile.Category);
        Assert.Equal(expectedTileable, profile.Tileable);
        Assert.Equal(expectedPreserveUv, profile.PreserveUvOrientation);
        Assert.Equal(expectedTriplanar, profile.Triplanar);
        if (!expectedTileable)
        {
            Assert.False(profile.AntiTilingEnabled);
        }
    }

    [Fact]
    public void MaterialSynthesisV2_GeneratesCorrelatedGeologicalMapsAndProvenance()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"pbr_v32_synth_{Guid.NewGuid():N}");
        try
        {
            var stats = new PbrMaterialStatistics
            {
                BaseColorWidth = 4096,
                BaseColorHeight = 4096,
                NormalWidth = 4096,
                NormalHeight = 4096,
                MeanBaseColorLinear = [0.46f, 0.32f, 0.17f],
                BaseColorStdDevLinear = [0.12f, 0.08f, 0.05f],
                HeightP05 = 0.45f,
                HeightP95 = 0.78f,
                SourceHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["BaseColor"] = "ABC123",
                    ["NormalDX"] = "DEF456"
                }
            };

            var derived = PbrMaterialSynthesis.Generate(
                dir, null, null, stats, "Soil", "DirectX", true, false, 4.0f, false);

            Assert.Equal(2, derived.ProcessingVersion);
            Assert.Equal("procedural_geological_synthesis", derived.Provenance);
            Assert.Equal("original_4k", derived.MapProvenance["BaseColor"]);
            Assert.Equal("derived_from_source_height_and_synthesis", derived.MapProvenance["MesoNormal"]);
            Assert.True(File.Exists(Path.Combine(dir, "MesoModulation.png")));
            Assert.True(File.Exists(Path.Combine(dir, "RegionalModulation.png")));
            Assert.True(File.Exists(Path.Combine(dir, "MacroModulation.png")));
            Assert.True(File.Exists(Path.Combine(dir, "MesoNormal.png")));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
