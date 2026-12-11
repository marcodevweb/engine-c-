using System.Reflection;
using System.Runtime.InteropServices;
using Xunit;

namespace Engine.Tests;

public sealed class PbrConstantBufferLayoutTests
{
    [Fact]
    public void LitFrameMaterialStatistics_MatchHlslConstantBufferPacking()
    {
        Assembly assembly = Assembly.Load("Engine.Graphics.D3D12");
        Type type = assembly.GetType("Engine.Graphics.D3D12.LitFrameCbData", throwOnError: true)!;

        Assert.Equal(1024, Marshal.SizeOf(type));
        Assert.Equal(948, Marshal.OffsetOf(type, "Layer1MesoNormalMaxDist").ToInt32());
        Assert.Equal(952, Marshal.OffsetOf(type, "Layer1MesoAlbedoAmplitude").ToInt32());
        Assert.Equal(956, Marshal.OffsetOf(type, "Layer1RegionalAlbedoAmplitude").ToInt32());
        Assert.Equal(960, Marshal.OffsetOf(type, "Layer1MaterialMeanBaseColor").ToInt32());
        Assert.Equal(972, Marshal.OffsetOf(type, "Layer1PhysicalTextureSize").ToInt32());
        Assert.Equal(976, Marshal.OffsetOf(type, "Layer1MaterialBaseColorStdDev").ToInt32());
        Assert.Equal(988, Marshal.OffsetOf(type, "Layer1TextureResolutionWidth").ToInt32());
        Assert.Equal(992, Marshal.OffsetOf(type, "Layer1TextureResolutionHeight").ToInt32());
        Assert.Equal(996, Marshal.OffsetOf(type, "Layer1MaterialSeed").ToInt32());
        Assert.Equal(1000, Marshal.OffsetOf(type, "Layer1MaterialCategory").ToInt32());
        Assert.Equal(1004, Marshal.OffsetOf(type, "Layer1MaterialFlags").ToInt32());
    }
}
