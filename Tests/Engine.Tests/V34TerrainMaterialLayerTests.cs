using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using Engine.Assets;
using Engine.Graphics;
using Engine.Terrain;
using Xunit;

namespace Engine.Tests;

public sealed class V34TerrainMaterialLayerTests
{
    [Fact]
    public void LayerStack_NormalizeWeights_FallsBackToLayer0WhenAllZero()
    {
        Span<float> weights = stackalloc float[4];
        weights[0] = 0f; weights[1] = 0f; weights[2] = -0.5f; weights[3] = float.NaN;

        TerrainMaterialLayerStack.NormalizeWeights(weights);

        Assert.Equal(1f, weights[0], 4);
        Assert.Equal(0f, weights[1], 4);
        Assert.Equal(0f, weights[2], 4);
        Assert.Equal(0f, weights[3], 4);
    }

    [Fact]
    public void WeightMapChannels_MatchPrimaryAndIndependentMaterialTextureSlots()
    {
        var mask = new TerrainPaintMask(9);
        mask.AddLayer(new TerrainMaterialLayer { Id = "primary", Name = "Primary", AssetId = "material.primary" });
        mask.AddLayer(new TerrainMaterialLayer { Id = "soil", Name = "Soil", AssetId = "material.soil", Intensity = 0.7f });
        mask.AddLayer(new TerrainMaterialLayer { Id = "rock", Name = "Rock", AssetId = "material.rock", Intensity = 0.9f });
        mask.AddLayer(new TerrainMaterialLayer { Id = "grass", Name = "Grass", AssetId = "material.grass", Intensity = 0.45f });

        for (int i = 0; i < mask.Resolution * mask.Resolution; i++)
        {
            for (int layer = 0; layer < mask.LayerCount; layer++) mask.Weights[layer][i] = 0f;
            mask.Weights[1][i] = 1f;
        }
        byte[] primary = mask.BuildGpuRgbaWeightTexture(1);
        Assert.Equal(new byte[] { 0, 255, 0, 0 }, primary);

        // The selected independent layer is encoded into the channel consumed by
        // the correspondingly indexed secondary texture slot.
        for (int layer = 0; layer < mask.LayerCount; layer++) mask.Weights[layer][0] = 0f;
        mask.Weights[2][0] = 1f;
        byte[] secondary1 = mask.BuildGpuRgbaWeightTexture(1);
        Assert.Equal(new byte[] { 0, 0, 255, 0 }, secondary1);

        for (int layer = 0; layer < mask.LayerCount; layer++) mask.Weights[layer][0] = 0f;
        mask.Weights[3][0] = 1f;
        byte[] secondary2 = mask.BuildGpuRgbaWeightTexture(1);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, secondary2);

        for (int layer = 0; layer < mask.LayerCount; layer++) mask.Weights[layer][0] = 0f;
        mask.Weights[4][0] = 1f;
        byte[] secondary3 = mask.BuildGpuRgbaWeightTexture(1);
        Assert.Equal(new byte[] { 255, 0, 0, 0 }, secondary3);

        // A newly created mask starts with default=1.0 and a primary PBR row at 0.
        // The remaining coverage belongs to the unpainted terrain.
        var mixed = new TerrainPaintMask(9);
        mixed.AddLayer(new TerrainMaterialLayer { Id = "ground", Name = "Ground", AssetId = "material.ground" });
        mixed.AddLayer(new TerrainMaterialLayer { Id = "rock", Name = "Rock", AssetId = "material.rock" });
        int center = (mixed.Resolution / 2) * mixed.Resolution + mixed.Resolution / 2;
        mixed.Weights[0][center] = 0.35f;
        mixed.Weights[2][center] = 0.65f;
        byte[] mixedTexture = mixed.BuildGpuRgbaWeightTexture(mixed.Resolution);
        int mixedCenter = center * 4;
        Assert.Equal(0, mixedTexture[mixedCenter]);
        Assert.Equal(0,mixedTexture[mixedCenter + 1]);
        Assert.InRange(mixedTexture[mixedCenter + 2], (byte)164, (byte)166);
        Assert.Equal(0, mixedTexture[mixedCenter + 3]);
    }

    [Fact]
    public void HeightBlend4_FallsBackToLayer0WhenZeroAndRespectsHeightContrast()
    {
        var zeroFallback = TerrainMaterialDistribution.ComputeHeightBlendWeights4(
            Vector4.Zero, new Vector4(0.2f, 0.9f, 0.5f, 0.1f), Vector4.Zero, 0.7f, 0.18f);
        Assert.Equal(1f, zeroFallback.X, 4);
        Assert.Equal(0f, zeroFallback.Y + zeroFallback.Z + zeroFallback.W, 4);

        var blended = TerrainMaterialDistribution.ComputeHeightBlendWeights4(
            new Vector4(0.5f, 0.5f, 0f, 0f),
            new Vector4(0.15f, 0.90f, 0f, 0f),
            new Vector4(0f, 1f, 0f, 0f),
            heightInfluence: 0.75f,
            blendWidth: 0.20f);
        Assert.True(blended.Y > blended.X, "Higher height + priority layer should dominate height blend.");
        Assert.Equal(1f, blended.X + blended.Y + blended.Z + blended.W, 4);
    }

    [Fact]
    public void LayerStack_MigrateLegacyAndSidecarPersistence_PreservesLayers()
    {
        var legacy = new List<TerrainMaterialLayer>
        {
            new() { Id = "default", Name = "Base", AssetId = "builtin.checkerboard" },
            new() { Id = "ground079s", Name = "Terra", AssetId = "material.ground079s", CategoryKey = "soil" }
        };

        var stack = TerrainMaterialLayerStack.MigrateLegacy(legacy);
        Assert.Equal(2, stack.Layers.Count);
        Assert.True(stack.Layers[1].PhysicalScaleMeters > 0.1f);

        string tempPath = Path.Combine(Path.GetTempPath(), $"v34_stack_{Guid.NewGuid():N}.paint");
        try
        {
            TerrainPaintMask.SaveStackSidecar(tempPath, stack);
            var loaded = TerrainPaintMask.LoadStackSidecar(tempPath);
            Assert.NotNull(loaded);
            Assert.Equal(2, loaded!.Layers.Count);
            Assert.Equal("ground079s", loaded.Layers[1].Id);
        }
        finally
        {
            if (File.Exists(tempPath + ".stack.json"))
                File.Delete(tempPath + ".stack.json");
        }
    }

    [Fact]
    public void Distribution_IsDeterministicInWorldSpaceAndBuildsCurvatureTexture()
    {
        var hm = new TerrainHeightmap(33, 256f, 256f, -50f, 200f);
        for (int z = 0; z < 33; z++)
            for (int x = 0; x < 33; x++)
                hm.Heights[z * 33 + x] = 20f * MathF.Sin(x * 0.25f) * MathF.Cos(z * 0.25f);

        byte[] curv = TerrainMaterialDistribution.BuildGpuCurvatureTexture(hm, 64);
        Assert.Equal(64 * 64 * 4, curv.Length);

        var rock = new TerrainMaterialLayer { Id = "rock", CategoryKey = "rock" };
        rock.ApplyRecommendedDefaults("rock");

        float wA = TerrainMaterialDistribution.EvaluateLayerAutoMask(rock, new Vector3(45f, 60f, -20f), 42f, 0.4f);
        float wB = TerrainMaterialDistribution.EvaluateLayerAutoMask(rock, new Vector3(45f, 60f, -20f), 42f, 0.4f);
        Assert.Equal(wA, wB, 6);
        Assert.True(wA > 0.2f);
    }

    [Fact]
    public void AutoLandscapePreset_ConfiguresIndependentSecondaryMaterialsAndPersistsSettings()
    {
        var mask = new TerrainPaintMask(17);
        mask.AddLayer(new TerrainMaterialLayer { Id = "ground085", Name = "Terra Ground085", AssetId = "material.ground085", CategoryKey = "soil" });
        mask.AddLayer(new TerrainMaterialLayer { Id = "ground037", Name = "TerraFina", AssetId = "material.ground037", CategoryKey = "custom" });
        mask.AddLayer(new TerrainMaterialLayer { Id = "rock060", Name = "Rocha", AssetId = "material.rock060", CategoryKey = "rock" });

        TerrainMaterialDistribution.ApplyPresetDistribution(mask, TerrainAutoLandscapePreset.MontanhasRochosas, 0.5f, 0.75f, 901);

        Assert.False(mask.Layers[1].AutoDistribution);
        Assert.True(mask.Layers[2].AutoDistribution, "Ground037 remains eligible even when its imported category was not recognized.");
        Assert.True(mask.Layers[3].AutoDistribution);
        Assert.Equal(901, mask.Layers[2].DistributionSeed);
        Assert.Equal(0.5f, mask.Layers[2].RegionalVariationStrength, 4);

        string tempPath = Path.Combine(Path.GetTempPath(), $"auto_landscape_{Guid.NewGuid():N}.weights");
        try
        {
            mask.AutoLandscape = new TerrainAutoLandscapeSettings
            {
                Enabled = true,
                Preset = TerrainAutoLandscapePreset.MontanhasRochosas,
                Seed = 901,
                NoiseStrength = 0.5f,
                NoiseScale = 0.02f,
                TransitionWidthDegrees = 12f
            };
            TerrainPaintMask.SaveAutoLandscapeSidecar(tempPath, mask.AutoLandscape);
            var loaded = TerrainPaintMask.LoadAutoLandscapeSidecar(tempPath);
            Assert.NotNull(loaded);
            Assert.True(loaded!.Enabled);
            Assert.Equal(TerrainAutoLandscapePreset.MontanhasRochosas, loaded.Preset);
            Assert.Equal(901, loaded.Seed);
            Assert.Equal(0.02f, loaded.NoiseScale, 4);
            Assert.Equal(12f, loaded.TransitionWidthDegrees, 4);
        }
        finally
        {
            if (File.Exists(tempPath + ".auto.json")) File.Delete(tempPath + ".auto.json");
        }
    }

    [Fact]
    public void TerrainLayersCb_AndDescriptorPoolLimits_MatchD3D12Layout()
    {
        var asm = Assembly.Load("Engine.Graphics.D3D12");
        var cbType = asm.GetType("Engine.Graphics.D3D12.TerrainLayersCbData", throwOnError: true)!;
        Assert.Equal(512, Marshal.SizeOf(cbType));

        var poolType = asm.GetType("Engine.Graphics.D3D12.D3D12TerrainMultiLayerPool", throwOnError: true)!;
        int baseSlot = (int)poolType.GetField("BaseDescriptorSlot")!.GetRawConstantValue()!;
        int totalDesc = (int)poolType.GetField("TotalDescriptorCount")!.GetRawConstantValue()!;
        Assert.Equal(512, baseSlot);
        Assert.Equal(13, totalDesc);
    }

    [Fact]
    public void MikkTSpaceCornerWeight_AndSharedMirroredSeam_DoNotCancelToZero()
    {
        float wRightAngle = MeshTangentGenerator.ComputeCornerAngleWeight(
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY);
        Assert.Equal(MathF.PI * 0.5f, wRightAngle, 4);

        var verts = new[]
        {
            new VertexPositionNormalUv(new Vector3(-1f, 0f, 0f), Vector3.UnitY, new Vector2(0f, 0f)),
            new VertexPositionNormalUv(new Vector3( 0f, 0f, 0f), Vector3.UnitY, new Vector2(1f, 0f)),
            new VertexPositionNormalUv(new Vector3( 0f, 0f, 1f), Vector3.UnitY, new Vector2(1f, 1f)),
            new VertexPositionNormalUv(new Vector3( 1f, 0f, 0f), Vector3.UnitY, new Vector2(0f, 0f)),
            new VertexPositionNormalUv(new Vector3( 1f, 0f, 1f), Vector3.UnitY, new Vector2(0f, 1f)),
        };
        uint[] idx = [0, 1, 2, 1, 3, 4];
        MeshTangentGenerator.ComputeTangents(verts, idx);

        foreach (var v in verts)
        {
            Assert.InRange(v.Tangent.X * v.Tangent.X + v.Tangent.Y * v.Tangent.Y + v.Tangent.Z * v.Tangent.Z, 0.98f, 1.02f);
            Assert.True(MathF.Abs(v.Tangent.W) == 1f);
        }
    }

    [Fact]
    public void PbrMaterialMigration_UpgradesToSchemaV5AndPreservesNormalConvention()
    {
        var doc = new PbrMaterialAssetDocument
        {
            Id = "material.rock060",
            Name = "Rocha Exposta",
            MaterialCategory = "Rock",
            NormalConvention = "OpenGL",
            SchemaVersion = 2
        };
        PbrMaterialDocumentMigration.Upgrade(doc);
        Assert.Equal(PbrMaterialDocumentMigration.CurrentSchemaVersion, doc.SchemaVersion);
        Assert.Equal("OpenGL", doc.NormalConvention);
    }
}
