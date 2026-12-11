using Engine.Graphics;
using Xunit;

namespace Engine.Tests;

public sealed class PbrNormalMipChainTests
{
    [Fact]
    public void FlatNormal_RemainsFlatAcrossTheCompleteMipChain()
    {
        byte[] rgba = CreateNormalMap(4, 4, static (_, _) => (128, 128));

        var mips = PbrNormalMipChain.Build(rgba, 4, 4);

        Assert.Equal(new[] { (4, 4), (2, 2), (1, 1) }, mips.Select(m => (m.Width, m.Height)));
        Assert.InRange(mips[1].MeanVectorLengths[0], 0.99f, 1f);
        Assert.InRange(mips[2].MeanVectorLengths[0], 0.99f, 1f);
        Assert.InRange(mips[2].Rgba[0], (byte)127, (byte)129);
        Assert.InRange(mips[2].Rgba[1], (byte)127, (byte)129);
        Assert.Equal((byte)255, mips[2].Rgba[2]);
    }

    [Fact]
    public void FilteredMips_PreserveSubpixelNormalVarianceAtEveryScale()
    {
        byte[] rgba = CreateNormalMap(4, 4, static (x, _) => (x % 2 == 0 ? (26, 128) : (230, 128)));

        var mips = PbrNormalMipChain.Build(rgba, 4, 4);

        Assert.InRange(mips[1].MeanVectorLengths[0], 0.58f, 0.64f);
        Assert.InRange(mips[2].MeanVectorLengths[0], 0.58f, 0.64f);
        Assert.InRange(mips[2].MeanVectorLengths[0], mips[1].MeanVectorLengths[0] - 0.015f, mips[1].MeanVectorLengths[0] + 0.015f);
        Assert.InRange(mips[2].Rgba[0], (byte)127, (byte)129);
    }

    [Fact]
    public void Build_RejectsMismatchedImageStorage()
    {
        Assert.Throws<ArgumentException>(() => PbrNormalMipChain.Build(new byte[12], 2, 2));
    }

    [Fact]
    public void OddNonSquareDimensions_AreCoveredByEveryMipLevel()
    {
        byte[] rgba = CreateNormalMap(5, 3, static (_, _) => (128, 128));

        var mips = PbrNormalMipChain.Build(rgba, 5, 3);

        Assert.Equal(new[] { (5, 3), (2, 1), (1, 1) }, mips.Select(m => (m.Width, m.Height)));
        Assert.InRange(mips[^1].MeanVectorLengths[0], 0.99f, 1f);
        Assert.InRange(mips[^1].Rgba[0], (byte)127, (byte)129);
        Assert.InRange(mips[^1].Rgba[1], (byte)127, (byte)129);
    }

    [Fact]
    public void ForcedNormalMipDebugViews_MatchShaderViewIds()
    {
        Assert.Equal(91, (int)DebugViewMode.MaterialNormalMip0);
        Assert.Equal(103, (int)DebugViewMode.MaterialNormalMip12);
        Assert.Equal(104, (int)DebugViewMode.MaterialFootprintLod);
        Assert.Equal(109, (int)DebugViewMode.MaterialNormalVariance);
    }

    private static byte[] CreateNormalMap(int width, int height, Func<int, int, (int x, int y)> encode)
    {
        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            var (nx, ny) = encode(x, y);
            int p = (y * width + x) * 4;
            rgba[p] = (byte)nx;
            rgba[p + 1] = (byte)ny;
            rgba[p + 2] = 255;
            rgba[p + 3] = 255;
        }
        return rgba;
    }
}
