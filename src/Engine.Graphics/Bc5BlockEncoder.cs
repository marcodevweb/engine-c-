using System;

namespace Engine.Graphics;

/// <summary>
/// Native C# BC5_UNorm block compressor for tangent-space Normal Maps (X/Y stored in 8-byte BC4 blocks per 4x4 texel tile).
/// Reduces 4096x4096 (13 mips) normal map VRAM usage by 4x (~85.3 MB RGBA8 -> ~21.3 MB BC5_UNorm) while keeping full 4K detail.
/// </summary>
public static class Bc5BlockEncoder
{
    public static int GetRowBlocks(int width) => Math.Max(1, (width + 3) >> 2);
    public static int GetColBlocks(int height) => Math.Max(1, (height + 3) >> 2);

    /// <summary>
    /// Compresses an RGBA8 linear normal mip into BC5_UNorm blocks (16 bytes per 4x4 block: 8B X + 8B Y).
    /// </summary>
    public static byte[] CompressRgbaToBc5(byte[] rgba, int width, int height)
    {
        int bxCount = GetRowBlocks(width);
        int byCount = GetColBlocks(height);
        var output = new byte[bxCount * byCount * 16];

        byte[] rVals = new byte[16];
        byte[] gVals = new byte[16];

        for (int by = 0; by < byCount; by++)
        {
            for (int bx = 0; bx < bxCount; bx++)
            {
                for (int py = 0; py < 4; py++)
                {
                    int sy = Math.Min(by * 4 + py, height - 1);
                    for (int px = 0; px < 4; px++)
                    {
                        int sx = Math.Min(bx * 4 + px, width - 1);
                        int si = (sy * width + sx) * 4;
                        int k = py * 4 + px;
                        rVals[k] = rgba[si + 0];
                        gVals[k] = rgba[si + 1];
                    }
                }

                int dst = (by * bxCount + bx) * 16;
                EncodeBc4Block(rVals, output, dst);
                EncodeBc4Block(gVals, output, dst + 8);
            }
        }

        return output;
    }

    private static void EncodeBc4Block(byte[] vals, byte[] dst, int offset)
    {
        byte minV = 255, maxV = 0;
        for (int i = 0; i < 16; i++)
        {
            byte v = vals[i];
            if (v < minV) minV = v;
            if (v > maxV) maxV = v;
        }

        dst[offset] = maxV;
        dst[offset + 1] = minV;

        if (maxV == minV)
        {
            Array.Clear(dst, offset + 2, 6);
            return;
        }

        // 8-value palette when e0 > e1
        ulong bits = 0;
        float invSpan = 7.0f / (maxV - minV);
        for (int i = 0; i < 16; i++)
        {
            // Nearest index on 0..7 ramp (0=maxV, 1=minV, 2..7=(6..1)/7 maxV + (1..6)/7 minV)
            int q = Math.Clamp((int)MathF.Round((vals[i] - minV) * invSpan), 0, 7);
            ulong idx = q switch
            {
                7 => 0UL,
                0 => 1UL,
                6 => 2UL,
                5 => 3UL,
                4 => 4UL,
                3 => 5UL,
                2 => 6UL,
                _ => 7UL
            };
            bits |= idx << (i * 3);
        }

        for (int b = 0; b < 6; b++)
        {
            dst[offset + 2 + b] = (byte)((bits >> (b * 8)) & 0xFF);
        }
    }
}
