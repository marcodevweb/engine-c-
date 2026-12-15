using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Engine.Core;
using Engine.Graphics;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Engine.Graphics.D3D12;

/// <summary>
/// Manages GPU Texture2D resources for Terrain Weight Maps (t10, slot 140) and
/// painted PBR Material Layers (t11..t13, slots 141..143) with full sRGB/linear mipmap generation,
/// normal map mip renormalization, Toksvig variance roughness filtering, and diagnostics.
/// </summary>
internal sealed class D3D12TerrainMaterialResources : IDisposable
{
    public const int SlotsPerMaterial = 11;
    private readonly int _baseSlot;

    public D3D12TerrainMaterialResources(int baseSlot = 140)
    {
        _baseSlot = baseSlot;
    }

    public int BaseSlot => _baseSlot;

    internal enum MipKind
    {
        SrgbColor,
        NormalMap,
        PackedRoughAoHeight
    }

    private ID3D12Resource? _weightTex;
    private int _weightSize;

    private ID3D12Resource? _albedoTex;
    private ID3D12Resource? _normalTex;
    private ID3D12Resource? _roughAoHeightTex;
    private ID3D12Resource? _metallicCoatTex;
    private ID3D12Resource? _clearCoatTex;
    private ID3D12Resource? _emissiveTex;
    private ID3D12Resource? _mesoModulationTex;
    private ID3D12Resource? _regionalModulationTex;
    private ID3D12Resource? _macroModulationTex;
    private ID3D12Resource? _mesoNormalTex;

    public int LoadedWidth { get; private set; }
    public int LoadedHeight { get; private set; }
    public int LoadedMipLevels { get; private set; }
    public int NormalWidth { get; private set; }
    public int NormalHeight { get; private set; }
    public int NormalMipLevels { get; private set; }
    public int PackedWidth { get; private set; }
    public int PackedHeight { get; private set; }
    public int PackedMipLevels { get; private set; }
    public long EstimatedVramBytes { get; private set; }
    public int WeightMapSize => _weightSize;

    private static readonly float[] SrgbToLinearLut = BuildSrgbToLinearLut();

    private static float[] BuildSrgbToLinearLut()
    {
        var lut = new float[256];
        for (int i = 0; i < 256; i++)
        {
            float c = i / 255f;
            lut[i] = c <= 0.04045f ? c / 12.92f : MathF.Pow((c + 0.055f) / 1.055f, 2.4f);
        }
        return lut;
    }

    private static byte LinearToSrgbByte(float lin)
    {
        lin = Math.Clamp(lin, 0f, 1f);
        float s = lin <= 0.0031308f ? lin * 12.92f : 1.055f * MathF.Pow(lin, 1f / 2.4f) - 0.055f;
        return (byte)Math.Clamp((int)MathF.Round(s * 255f), 0, 255);
    }

    public void InitializeFallbacks(ID3D12Device device, Func<int, CpuDescriptorHandle> getCpuHandle)
    {
        _weightTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(_baseSlot + 0));
        _albedoTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm_SRgb, getCpuHandle(_baseSlot + 1));
        _normalTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(_baseSlot + 2));
        _roughAoHeightTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(_baseSlot + 3));
        _metallicCoatTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(_baseSlot + 4));
        _clearCoatTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(_baseSlot + 5));
        _emissiveTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm_SRgb, getCpuHandle(_baseSlot + 6));
        _mesoModulationTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(_baseSlot + 7));
        _regionalModulationTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(_baseSlot + 8));
        _macroModulationTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(_baseSlot + 9));
        _mesoNormalTex = Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(_baseSlot + 10));
    }

    internal static ID3D12Resource Create1x1Texture(ID3D12Device device, Format fmt, CpuDescriptorHandle srvCpu)
    {
        var tex = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(fmt, 1, 1, 1, 1),
            ResourceStates.PixelShaderResource);
        device.CreateShaderResourceView(tex, new ShaderResourceViewDescription
        {
            Format = fmt,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, srvCpu);
        return tex;
    }

    public unsafe void UploadWeightMap(
        ID3D12Device device,
        ID3D12GraphicsCommandList cmd,
        byte[] rgbaWeights,
        int size,
        Func<int, CpuDescriptorHandle> getCpuHandle,
        List<ID3D12Resource> staging)
    {
        if (rgbaWeights.Length < size * size * 4 || size <= 0) return;

        if (_weightTex is null || _weightSize != size)
        {
            if (_weightTex is not null) staging.Add(_weightTex);
            _weightSize = size;
            _weightTex = device.CreateCommittedResource(
                new HeapProperties(HeapType.Default),
                HeapFlags.None,
                ResourceDescription.Texture2D(Format.R8G8B8A8_UNorm, (uint)size, (uint)size, 1, 1),
                ResourceStates.CopyDest);
            device.CreateShaderResourceView(_weightTex, new ShaderResourceViewDescription
            {
                Format = Format.R8G8B8A8_UNorm,
                ViewDimension = ShaderResourceViewDimension.Texture2D,
                Shader4ComponentMapping = ShaderComponentMapping.Default,
                Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
            }, getCpuHandle(_baseSlot + 0));
        }
        else
        {
            cmd.ResourceBarrierTransition(_weightTex, ResourceStates.PixelShaderResource, ResourceStates.CopyDest);
        }

        uint rowBytes = (uint)(size * 4);
        uint pitch = (rowBytes + 255u) & ~255u;
        ulong totalBytes = (ulong)pitch * (ulong)size;

        var upload = device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(totalBytes),
            ResourceStates.GenericRead);

        void* pMapped = null;
        upload.Map(0, null, &pMapped);
        byte* dst = (byte*)pMapped;
        fixed (byte* pSrc = rgbaWeights)
        {
            for (int y = 0; y < size; y++)
            {
                Buffer.MemoryCopy(pSrc + y * size * 4, dst + (ulong)y * pitch, pitch, rowBytes);
            }
        }
        upload.Unmap(0);

        var fp = new PlacedSubresourceFootPrint
        {
            Offset = 0,
            Footprint = new SubresourceFootPrint(Format.R8G8B8A8_UNorm, (uint)size, (uint)size, 1, pitch)
        };
        cmd.CopyTextureRegion(new TextureCopyLocation(_weightTex, 0), 0, 0, 0, new TextureCopyLocation(upload, fp), null);
        cmd.ResourceBarrierTransition(_weightTex, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        staging.Add(upload);
    }

    public void UploadPbrLayerTextures(
        ID3D12Device device,
        ID3D12GraphicsCommandList cmd,
        string? baseColorPath,
        string? normalPath,
        string? roughnessPath,
        string? aoPath,
        string? heightPath,
        string? metallicPath,
        string? emissivePath,
        string? clearCoatPath,
        string? clearCoatRoughnessPath,
        string? mesoModulationPath,
        string? regionalModulationPath,
        string? macroModulationPath,
        string? mesoNormalPath,
        Func<int, CpuDescriptorHandle> getCpuHandle,
        List<ID3D12Resource> staging)
    {
        long totalVram = _weightSize * _weightSize * 4L;

        // Replace the previous layer as one unit so missing maps cannot leak the last
        // material's data into this one.
        if (_albedoTex is not null) staging.Add(_albedoTex);
        if (_normalTex is not null) staging.Add(_normalTex);
        if (_roughAoHeightTex is not null) staging.Add(_roughAoHeightTex);
        if (_metallicCoatTex is not null) staging.Add(_metallicCoatTex);
        if (_clearCoatTex is not null) staging.Add(_clearCoatTex);
        if (_emissiveTex is not null) staging.Add(_emissiveTex);
        if (_mesoModulationTex is not null) staging.Add(_mesoModulationTex);
        if (_regionalModulationTex is not null) staging.Add(_regionalModulationTex);
        if (_macroModulationTex is not null) staging.Add(_macroModulationTex);
        if (_mesoNormalTex is not null) staging.Add(_mesoNormalTex);
        _albedoTex = _normalTex = _roughAoHeightTex = _metallicCoatTex = _clearCoatTex = _emissiveTex = null;
        _mesoModulationTex = _regionalModulationTex = _macroModulationTex = _mesoNormalTex = null;

        if (!string.IsNullOrEmpty(baseColorPath) && File.Exists(baseColorPath))
        {
            var (rgba, w, h) = LoadRgbaFromFile(baseColorPath);
            _albedoTex = UploadTextureWithMips(device, cmd, rgba, w, h, Format.R8G8B8A8_UNorm_SRgb, MipKind.SrgbColor, null, out int mips, out long bytes, getCpuHandle(_baseSlot + 1), staging);
            LoadedWidth = w;
            LoadedHeight = h;
            LoadedMipLevels = mips;
            totalVram += bytes;
        }

        List<float[]>? normalLengths = null;
        if (!string.IsNullOrEmpty(normalPath) && File.Exists(normalPath))
        {
            var (rgba, w, h) = LoadRgbaFromFile(normalPath);
            normalLengths = new List<float[]>();
            if ((w & 3) == 0 && (h & 3) == 0 && w >= 4 && h >= 4)
            {
                _normalTex = UploadNormalBc5WithCache(device, cmd, normalPath, rgba, w, h, normalLengths, out int mips, out long bytes, getCpuHandle(_baseSlot + 2), staging);
                NormalWidth = w;
                NormalHeight = h;
                NormalMipLevels = mips;
                totalVram += bytes;
            }
            else
            {
                _normalTex = UploadTextureWithMips(device, cmd, rgba, w, h, Format.R8G8B8A8_UNorm, MipKind.NormalMap, normalLengths, out int mips, out long bytes, getCpuHandle(_baseSlot + 2), staging);
                NormalWidth = w;
                NormalHeight = h;
                NormalMipLevels = mips;
                totalVram += bytes;
            }
        }

        // Pack Roughness (R), AO (G), Height (B) into a single linear RGBA8 texture to save VRAM & sampler slots on GTX 1650
        if ((!string.IsNullOrEmpty(roughnessPath) && File.Exists(roughnessPath)) ||
            (!string.IsNullOrEmpty(aoPath) && File.Exists(aoPath)) ||
            (!string.IsNullOrEmpty(heightPath) && File.Exists(heightPath)) ||
            (!string.IsNullOrEmpty(metallicPath) && File.Exists(metallicPath)) ||
            (!string.IsNullOrEmpty(clearCoatPath) && File.Exists(clearCoatPath)) ||
            (!string.IsNullOrEmpty(clearCoatRoughnessPath) && File.Exists(clearCoatRoughnessPath)))
        {
            var (rBytes, rw, rh) = !string.IsNullOrEmpty(roughnessPath) && File.Exists(roughnessPath)
                ? LoadRgbaFromFile(roughnessPath)
                : (Array.Empty<byte>(), 0, 0);
            var (aBytes, aw, ah) = !string.IsNullOrEmpty(aoPath) && File.Exists(aoPath)
                ? LoadRgbaFromFile(aoPath)
                : (Array.Empty<byte>(), 0, 0);
            var (hBytes, hw, hh) = !string.IsNullOrEmpty(heightPath) && File.Exists(heightPath)
                ? LoadRgbaFromFile(heightPath)
                : (Array.Empty<byte>(), 0, 0);
            var (mBytes, mw, mh) = !string.IsNullOrEmpty(metallicPath) && File.Exists(metallicPath)
                ? LoadRgbaFromFile(metallicPath)
                : (Array.Empty<byte>(), 0, 0);
            var (cBytes, cw, ch) = !string.IsNullOrEmpty(clearCoatPath) && File.Exists(clearCoatPath)
                ? LoadRgbaFromFile(clearCoatPath)
                : (Array.Empty<byte>(), 0, 0);
            var (crBytes, crw, crh) = !string.IsNullOrEmpty(clearCoatRoughnessPath) && File.Exists(clearCoatRoughnessPath)
                ? LoadRgbaFromFile(clearCoatRoughnessPath)
                : (Array.Empty<byte>(), 0, 0);

            int w = Math.Max(Math.Max(rw, Math.Max(aw, hw)), Math.Max(Math.Max(mw, cw), crw));
            int h = Math.Max(Math.Max(rh, Math.Max(ah, hh)), Math.Max(Math.Max(mh, ch), crh));
            if (w > 0 && h > 0)
            {
                var packed = new byte[w * h * 4];
                var coatPacked = new byte[w * h * 4];
                var coatRoughPacked = new byte[w * h * 4];
                for (int i = 0; i < w * h; i++)
                {
                    int px = i % w;
                    int py = i / w;
                    packed[i * 4 + 0] = SampleMapChannel(rBytes, rw, rh, px, py, w, h, 0, 215); // R = Roughness
                    packed[i * 4 + 1] = SampleMapChannel(aBytes, aw, ah, px, py, w, h, 0, 255); // G = AO
                    packed[i * 4 + 2] = SampleMapChannel(hBytes, hw, hh, px, py, w, h, 0, 128); // B = Height
                    packed[i * 4 + 3] = 255;
                    coatPacked[i * 4 + 0] = SampleMapChannel(mBytes, mw, mh, px, py, w, h, 0, 0); // R = Metallic
                    coatPacked[i * 4 + 1] = SampleMapChannel(cBytes, cw, ch, px, py, w, h, 0, 0); // G = Clear Coat
                    coatPacked[i * 4 + 3] = 255;
                    coatRoughPacked[i * 4 + 0] = SampleMapChannel(crBytes, crw, crh, px, py, w, h, 0, 128);
                    coatRoughPacked[i * 4 + 1] = coatRoughPacked[i * 4 + 2] = coatRoughPacked[i * 4 + 3] = 255;
                }
                var toksvigLengths = (normalLengths is not null && NormalWidth == w && NormalHeight == h) ? normalLengths : null;
                _roughAoHeightTex = UploadTextureWithMips(device, cmd, packed, w, h, Format.R8G8B8A8_UNorm, MipKind.PackedRoughAoHeight, toksvigLengths, out int mips, out long bytes, getCpuHandle(_baseSlot + 3), staging);
                PackedWidth = w;
                PackedHeight = h;
                PackedMipLevels = mips;
                totalVram += bytes;

                _metallicCoatTex = UploadTextureWithMips(device, cmd, coatPacked, w, h, Format.R8G8B8A8_UNorm,
                    MipKind.PackedRoughAoHeight, null, out _, out long coatBytes, getCpuHandle(_baseSlot + 4), staging);
                totalVram += coatBytes;
                _clearCoatTex = UploadTextureWithMips(device, cmd, coatRoughPacked, w, h, Format.R8G8B8A8_UNorm,
                    MipKind.PackedRoughAoHeight, null, out _, out long coatRoughBytes, getCpuHandle(_baseSlot + 5), staging);
                totalVram += coatRoughBytes;
            }
        }

        if (!string.IsNullOrEmpty(emissivePath) && File.Exists(emissivePath))
        {
            var (rgba, w, h) = LoadRgbaFromFile(emissivePath);
            _emissiveTex = UploadTextureWithMips(device, cmd, rgba, w, h, Format.R8G8B8A8_UNorm_SRgb,
                MipKind.SrgbColor, null, out _, out long emissiveBytes, getCpuHandle(_baseSlot + 6), staging);
            totalVram += emissiveBytes;
        }

        _mesoModulationTex = UploadDerivedOrFallback(device, cmd, mesoModulationPath,
            [128, 128, 128, 255], _baseSlot + 7, getCpuHandle, staging, out long mesoBytes);
        _regionalModulationTex = UploadDerivedOrFallback(device, cmd, regionalModulationPath,
            [128, 128, 128, 255], _baseSlot + 8, getCpuHandle, staging, out long regionalBytes);
        _macroModulationTex = UploadDerivedOrFallback(device, cmd, macroModulationPath,
            [128, 128, 128, 255], _baseSlot + 9, getCpuHandle, staging, out long macroBytes);
        _mesoNormalTex = UploadDerivedOrFallback(device, cmd, mesoNormalPath,
            [128, 128, 255, 255], _baseSlot + 10, getCpuHandle, staging, out long mesoNormalBytes, normalMap: true);
        totalVram += mesoBytes + regionalBytes + macroBytes + mesoNormalBytes;

        _weightTex ??= UploadSinglePixel(device, cmd, [0, 0, 0, 255], Format.R8G8B8A8_UNorm, MipKind.PackedRoughAoHeight, _baseSlot + 0, getCpuHandle, staging);
        _albedoTex ??= UploadSinglePixel(device, cmd, [255, 255, 255, 255], Format.R8G8B8A8_UNorm_SRgb, MipKind.SrgbColor, _baseSlot + 1, getCpuHandle, staging);
        _normalTex ??= UploadSinglePixel(device, cmd, [128, 128, 255, 255], Format.R8G8B8A8_UNorm, MipKind.NormalMap, _baseSlot + 2, getCpuHandle, staging);
        _roughAoHeightTex ??= UploadSinglePixel(device, cmd, [215, 255, 128, 255], Format.R8G8B8A8_UNorm, MipKind.PackedRoughAoHeight, _baseSlot + 3, getCpuHandle, staging);
        _metallicCoatTex ??= UploadSinglePixel(device, cmd, [0, 0, 0, 255], Format.R8G8B8A8_UNorm, MipKind.PackedRoughAoHeight, _baseSlot + 4, getCpuHandle, staging);
        _clearCoatTex ??= UploadSinglePixel(device, cmd, [128, 255, 255, 255], Format.R8G8B8A8_UNorm, MipKind.PackedRoughAoHeight, _baseSlot + 5, getCpuHandle, staging);
        _emissiveTex ??= UploadSinglePixel(device, cmd, [0, 0, 0, 255], Format.R8G8B8A8_UNorm_SRgb, MipKind.SrgbColor, _baseSlot + 6, getCpuHandle, staging);

        EstimatedVramBytes = totalVram;
    }

    private static ID3D12Resource UploadDerivedOrFallback(
        ID3D12Device device,
        ID3D12GraphicsCommandList cmd,
        string? path,
        byte[] fallback,
        int slot,
        Func<int, CpuDescriptorHandle> getCpuHandle,
        List<ID3D12Resource> staging,
        out long vramBytes,
        bool normalMap = false)
    {
        byte[] rgba;
        int width, height;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            (rgba, width, height) = LoadRgbaFromFile(path);
        else
        {
            rgba = fallback;
            width = height = 1;
        }
        return UploadTextureWithMips(device, cmd, rgba, width, height, Format.R8G8B8A8_UNorm,
            normalMap ? MipKind.NormalMap : MipKind.PackedRoughAoHeight, null, out _, out vramBytes,
            getCpuHandle(slot), staging);
    }

    private static ID3D12Resource UploadSinglePixel(ID3D12Device device, ID3D12GraphicsCommandList cmd, byte[] rgba,
        Format format, MipKind kind, int descriptorSlot, Func<int, CpuDescriptorHandle> getCpuHandle, List<ID3D12Resource> staging)
        => UploadTextureWithMips(device, cmd, rgba, 1, 1, format, kind, null, out _, out _, getCpuHandle(descriptorSlot), staging);

    internal static byte SampleMapChannel(byte[] rgba, int sourceWidth, int sourceHeight, int x, int y, int targetWidth, int targetHeight, int channel, byte fallback)
    {
        if (rgba.Length == 0 || sourceWidth <= 0 || sourceHeight <= 0) return fallback;
        int sx = Math.Clamp((int)((x + 0.5f) * sourceWidth / targetWidth), 0, sourceWidth - 1);
        int sy = Math.Clamp((int)((y + 0.5f) * sourceHeight / targetHeight), 0, sourceHeight - 1);
        return rgba[(sy * sourceWidth + sx) * 4 + channel];
    }

    internal static (byte[] rgba, int w, int h) LoadRgbaFromFile(string filePath, int maxDimension = 0)
    {
        using var srcBmp = new Bitmap(filePath);
        int w = srcBmp.Width;
        int h = srcBmp.Height;
        Bitmap bmp = srcBmp;
        Bitmap? scaledBmp = null;
        if (maxDimension > 0 && Math.Max(w, h) > maxDimension)
        {
            float scale = maxDimension / (float)Math.Max(w, h);
            int nw = Math.Max(4, (int)MathF.Round(w * scale) & ~3);
            int nh = Math.Max(4, (int)MathF.Round(h * scale) & ~3);
            scaledBmp = new Bitmap(nw, nh, PixelFormat.Format32bppArgb);
            using var g = System.Drawing.Graphics.FromImage(scaledBmp);
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(srcBmp, 0, 0, nw, nh);
            bmp = scaledBmp;
            w = nw;
            h = nh;
        }
        var rect = new Rectangle(0, 0, w, h);
        var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var rgba = new byte[w * h * 4];
        try
        {
            var bgra = new byte[w * h * 4];
            Marshal.Copy(data.Scan0, bgra, 0, bgra.Length);
            for (int i = 0; i < w * h; i++)
            {
                rgba[i * 4 + 0] = bgra[i * 4 + 2]; // R
                rgba[i * 4 + 1] = bgra[i * 4 + 1]; // G
                rgba[i * 4 + 2] = bgra[i * 4 + 0]; // B
                rgba[i * 4 + 3] = bgra[i * 4 + 3]; // A
            }
        }
        finally
        {
            bmp.UnlockBits(data);
            scaledBmp?.Dispose();
        }
        return (rgba, w, h);
    }

    internal static unsafe ID3D12Resource UploadTextureWithMips(
        ID3D12Device device,
        ID3D12GraphicsCommandList cmd,
        byte[] baseRgba,
        int w,
        int h,
        Format fmt,
        MipKind kind,
        List<float[]>? normalLengthsOutOrIn,
        out int outMipLevels,
        out long outVramBytes,
        CpuDescriptorHandle srvCpu,
        List<ID3D12Resource> staging)
    {
        // Full mip chain down to 1x1 (e.g., 13 levels for 4096x4096)
        int mipLevels = Math.Max(1, (int)MathF.Floor(MathF.Log2(Math.Max(w, h))) + 1);
        outMipLevels = mipLevels;

        var tex = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(fmt, (uint)w, (uint)h, 1, (ushort)mipLevels),
            ResourceStates.CopyDest);

        var mips = new List<(byte[] data, int mw, int mh)> { (baseRgba, w, h) };
        if (kind == MipKind.NormalMap && normalLengthsOutOrIn is not null)
        {
            var baseLens = new float[w * h];
            Array.Fill(baseLens, 1f);
            normalLengthsOutOrIn.Add(baseLens);
        }

        long vram = (long)w * h * 4L;
        for (int m = 1; m < mipLevels; m++)
        {
            var (prev, pw, ph) = mips[m - 1];
            int nw = Math.Max(1, pw >> 1);
            int nh = Math.Max(1, ph >> 1);
            var next = new byte[nw * nh * 4];
            float[]? curNormalLens = kind == MipKind.NormalMap && normalLengthsOutOrIn is not null ? new float[nw * nh] : null;
            float[]? toksvigLens = kind == MipKind.PackedRoughAoHeight && normalLengthsOutOrIn is not null && m < normalLengthsOutOrIn.Count
                ? normalLengthsOutOrIn[m]
                : null;

            for (int y = 0; y < nh; y++)
            {
                int sy = Math.Min(y * 2, ph - 1);
                int sy1 = Math.Min(sy + 1, ph - 1);
                for (int x = 0; x < nw; x++)
                {
                    int sx = Math.Min(x * 2, pw - 1);
                    int sx1 = Math.Min(sx + 1, pw - 1);
                    int i00 = (sy * pw + sx) * 4;
                    int i10 = (sy * pw + sx1) * 4;
                    int i01 = (sy1 * pw + sx) * 4;
                    int i11 = (sy1 * pw + sx1) * 4;
                    int di = (y * nw + x) * 4;

                    if (kind == MipKind.SrgbColor)
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            float avgLin = 0.25f * (SrgbToLinearLut[prev[i00 + c]] + SrgbToLinearLut[prev[i10 + c]] + SrgbToLinearLut[prev[i01 + c]] + SrgbToLinearLut[prev[i11 + c]]);
                            next[di + c] = LinearToSrgbByte(avgLin);
                        }
                        next[di + 3] = (byte)((prev[i00 + 3] + prev[i10 + 3] + prev[i01 + 3] + prev[i11 + 3] + 2) >> 2);
                    }
                    else if (kind == MipKind.NormalMap)
                    {
                        float nx = 0.25f * ((prev[i00] + prev[i10] + prev[i01] + prev[i11]) * (2f / 255f) - 4f);
                        float ny = 0.25f * ((prev[i00 + 1] + prev[i10 + 1] + prev[i01 + 1] + prev[i11 + 1]) * (2f / 255f) - 4f);
                        float nz = 0.25f * ((prev[i00 + 2] + prev[i10 + 2] + prev[i01 + 2] + prev[i11 + 2]) * (2f / 255f) - 4f);
                        float len = MathF.Sqrt(nx * nx + ny * ny + nz * nz);
                        if (curNormalLens is not null)
                        {
                            curNormalLens[y * nw + x] = Math.Clamp(len, 0.05f, 1.0f);
                        }
                        if (len > 1e-4f)
                        {
                            float inv = 1f / len;
                            nx *= inv;
                            ny *= inv;
                            nz *= inv;
                        }
                        else
                        {
                            nx = 0f; ny = 0f; nz = 1f;
                        }
                        next[di + 0] = (byte)Math.Clamp((int)MathF.Round((nx * 0.5f + 0.5f) * 255f), 0, 255);
                        next[di + 1] = (byte)Math.Clamp((int)MathF.Round((ny * 0.5f + 0.5f) * 255f), 0, 255);
                        next[di + 2] = (byte)Math.Clamp((int)MathF.Round((nz * 0.5f + 0.5f) * 255f), 0, 255);
                        next[di + 3] = 255;
                    }
                    else
                    {
                        float rLin = ((prev[i00 + 0] + prev[i10 + 0] + prev[i01 + 0] + prev[i11 + 0]) * 0.25f) / 255f;
                        if (toksvigLens is not null)
                        {
                            float nLen = toksvigLens[y * nw + x];
                            float variance = Math.Clamp((1f - nLen) / Math.Max(nLen, 0.08f) * 0.42f, 0f, 0.55f);
                            rLin = MathF.Sqrt(Math.Min(1f, rLin * rLin + variance));
                        }
                        next[di + 0] = (byte)Math.Clamp((int)MathF.Round(rLin * 255f), 0, 255);
                        next[di + 1] = (byte)((prev[i00 + 1] + prev[i10 + 1] + prev[i01 + 1] + prev[i11 + 1] + 2) >> 2);
                        next[di + 2] = (byte)((prev[i00 + 2] + prev[i10 + 2] + prev[i01 + 2] + prev[i11 + 2] + 2) >> 2);
                        next[di + 3] = (byte)((prev[i00 + 3] + prev[i10 + 3] + prev[i01 + 3] + prev[i11 + 3] + 2) >> 2);
                    }
                }
            }

            if (curNormalLens is not null && normalLengthsOutOrIn is not null)
            {
                normalLengthsOutOrIn.Add(curNormalLens);
            }
            mips.Add((next, nw, nh));
            vram += (long)nw * nh * 4L;
        }
        outVramBytes = vram;

        ulong totalUploadBytes = 0;
        var footprints = new PlacedSubresourceFootPrint[mipLevels];
        for (int m = 0; m < mipLevels; m++)
        {
            var (_, mw, mh) = mips[m];
            uint rowBytes = (uint)(mw * 4);
            uint pitch = (rowBytes + 255u) & ~255u;
            totalUploadBytes = (totalUploadBytes + 511UL) & ~511UL;
            footprints[m] = new PlacedSubresourceFootPrint
            {
                Offset = totalUploadBytes,
                Footprint = new SubresourceFootPrint(fmt, (uint)mw, (uint)mh, 1, pitch)
            };
            totalUploadBytes += (ulong)pitch * (ulong)mh;
        }

        var upload = device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(totalUploadBytes),
            ResourceStates.GenericRead);

        void* pMapped = null;
        upload.Map(0, null, &pMapped);
        byte* dstBase = (byte*)pMapped;
        for (int m = 0; m < mipLevels; m++)
        {
            var (mData, mw, mh) = mips[m];
            uint rowBytes = (uint)(mw * 4);
            uint pitch = footprints[m].Footprint.RowPitch;
            byte* mDst = dstBase + footprints[m].Offset;
            fixed (byte* pSrc = mData)
            {
                for (int y = 0; y < mh; y++)
                {
                    Buffer.MemoryCopy(pSrc + y * mw * 4, mDst + (ulong)y * pitch, pitch, rowBytes);
                }
            }
        }
        upload.Unmap(0);

        for (int m = 0; m < mipLevels; m++)
        {
            cmd.CopyTextureRegion(new TextureCopyLocation(tex, (uint)m), 0, 0, 0, new TextureCopyLocation(upload, footprints[m]), null);
        }
        cmd.ResourceBarrierTransition(tex, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        staging.Add(upload);

        device.CreateShaderResourceView(tex, new ShaderResourceViewDescription
        {
            Format = fmt,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = (uint)mipLevels }
        }, srvCpu);

        return tex;
    }

    internal static unsafe ID3D12Resource UploadNormalBc5WithCache(
        ID3D12Device device,
        ID3D12GraphicsCommandList cmd,
        string normalPath,
        byte[] baseRgba,
        int w,
        int h,
        List<float[]> normalLengthsOut,
        out int outMipLevels,
        out long outVramBytes,
        CpuDescriptorHandle srvCpu,
        List<ID3D12Resource> staging)
    {
        var rgbaMips = PbrNormalMipChain.Build(baseRgba, w, h);
        int mipLevels = rgbaMips.Count;
        outMipLevels = mipLevels;
        // Index zero is unused by the packed roughness mip filter; keeping its
        // slot preserves direct mip-index correspondence without a 64 MB array.
        normalLengthsOut.Add(Array.Empty<float>());
        for (int m = 1; m < mipLevels; m++) normalLengthsOut.Add(rgbaMips[m].MeanVectorLengths);

        // Check/write BC5 compressed cache on disk to save load time
        var bc5Mips = new List<(byte[] data, int mw, int mh, int rowBlocks, int colBlocks)>(mipLevels);
        string cacheDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "AssetStore", "Cache", "Compressed");
        using var sourceHash = File.OpenRead(normalPath);
        string contentKey = Convert.ToHexString(SHA256.HashData(sourceHash))[..16];
        string cacheKey = $"NormalMipV2_{contentKey}_{w}x{h}.bc5cache";
        string cacheFile = Path.Combine(cacheDir, cacheKey);

        bool loadedCache = false;
        if (File.Exists(cacheFile))
        {
            try
            {
                using var fs = new FileStream(cacheFile, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var br = new BinaryReader(fs);
                if (br.ReadInt32() == 0x36434245 && br.ReadInt32() == mipLevels) // 'EBC6': vector-variance mip chain v2
                {
                    for (int m = 0; m < mipLevels; m++)
                    {
                        int mw = br.ReadInt32();
                        int mh = br.ReadInt32();
                        int rb = br.ReadInt32();
                        int cb = br.ReadInt32();
                        int len = br.ReadInt32();
                        int expectedWidth = Math.Max(1, w >> m);
                        int expectedHeight = Math.Max(1, h >> m);
                        int expectedRows = Bc5BlockEncoder.GetRowBlocks(expectedWidth);
                        int expectedColumns = Bc5BlockEncoder.GetColBlocks(expectedHeight);
                        if (mw != expectedWidth || mh != expectedHeight || rb != expectedRows || cb != expectedColumns || len != expectedRows * expectedColumns * 16)
                        {
                            bc5Mips.Clear();
                            break;
                        }
                        byte[] bytes = br.ReadBytes(len);
                        if (bytes.Length != len)
                        {
                            bc5Mips.Clear();
                            break;
                        }
                        bc5Mips.Add((bytes, mw, mh, rb, cb));
                    }
                    loadedCache = bc5Mips.Count == mipLevels && fs.Position == fs.Length;
                }
            }
            catch
            {
                bc5Mips.Clear();
                loadedCache = false;
            }
        }

        if (!loadedCache)
        {
            bc5Mips.Clear();
            for (int m = 0; m < mipLevels; m++)
            {
                var mip = rgbaMips[m];
                var bc5 = Bc5BlockEncoder.CompressRgbaToBc5(mip.Rgba, mip.Width, mip.Height);
                bc5Mips.Add((bc5, mip.Width, mip.Height, Bc5BlockEncoder.GetRowBlocks(mip.Width), Bc5BlockEncoder.GetColBlocks(mip.Height)));
            }
            try
            {
                Directory.CreateDirectory(cacheDir);
                using var fs = new FileStream(cacheFile, FileMode.Create, FileAccess.Write, FileShare.None);
                using var bw = new BinaryWriter(fs);
                bw.Write(0x36434245);
                bw.Write(mipLevels);
                for (int m = 0; m < mipLevels; m++)
                {
                    var (data, mw, mh, rb, cb) = bc5Mips[m];
                    bw.Write(mw); bw.Write(mh); bw.Write(rb); bw.Write(cb); bw.Write(data.Length);
                    bw.Write(data);
                }
            }
            catch { /* non-fatal cache write error */ }
        }

        var tex = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.BC5_UNorm, (uint)w, (uint)h, 1, (ushort)mipLevels),
            ResourceStates.CopyDest);

        long vram = 0;
        ulong totalUploadBytes = 0;
        var footprints = new PlacedSubresourceFootPrint[mipLevels];
        for (int m = 0; m < mipLevels; m++)
        {
            var (data, mw, mh, rb, cb) = bc5Mips[m];
            vram += data.Length;
            uint rowBytes = (uint)(rb * 16);
            uint pitch = (rowBytes + 255u) & ~255u;
            totalUploadBytes = (totalUploadBytes + 511UL) & ~511UL;
            footprints[m] = new PlacedSubresourceFootPrint
            {
                Offset = totalUploadBytes,
                Footprint = new SubresourceFootPrint(Format.BC5_UNorm, (uint)mw, (uint)mh, 1, pitch)
            };
            totalUploadBytes += (ulong)pitch * (ulong)cb;
        }
        outVramBytes = vram;

        var upload = device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(totalUploadBytes),
            ResourceStates.GenericRead);

        void* pMapped = null;
        upload.Map(0, null, &pMapped);
        byte* dstBase = (byte*)pMapped;
        for (int m = 0; m < mipLevels; m++)
        {
            var (mData, _, _, rb, cb) = bc5Mips[m];
            uint rowBytes = (uint)(rb * 16);
            uint pitch = footprints[m].Footprint.RowPitch;
            byte* mDst = dstBase + footprints[m].Offset;
            fixed (byte* pSrc = mData)
            {
                for (int by = 0; by < cb; by++)
                {
                    Buffer.MemoryCopy(pSrc + by * (int)rowBytes, mDst + (ulong)by * pitch, pitch, rowBytes);
                }
            }
        }
        upload.Unmap(0);

        for (int m = 0; m < mipLevels; m++)
        {
            cmd.CopyTextureRegion(new TextureCopyLocation(tex, (uint)m), 0, 0, 0, new TextureCopyLocation(upload, footprints[m]), null);
        }
        cmd.ResourceBarrierTransition(tex, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        staging.Add(upload);

        device.CreateShaderResourceView(tex, new ShaderResourceViewDescription
        {
            Format = Format.BC5_UNorm,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = (uint)mipLevels }
        }, srvCpu);

        return tex;
    }

    public void Dispose()
    {
        _weightTex?.Dispose();
        _albedoTex?.Dispose();
        _normalTex?.Dispose();
        _roughAoHeightTex?.Dispose();
        _metallicCoatTex?.Dispose();
        _clearCoatTex?.Dispose();
        _emissiveTex?.Dispose();
        _mesoModulationTex?.Dispose();
        _regionalModulationTex?.Dispose();
        _macroModulationTex?.Dispose();
        _mesoNormalTex?.Dispose();
        _weightTex = null;
        _albedoTex = null;
        _normalTex = null;
        _roughAoHeightTex = null;
        _metallicCoatTex = null;
        _clearCoatTex = null;
        _emissiveTex = null;
        _mesoModulationTex = null;
        _regionalModulationTex = null;
        _macroModulationTex = null;
        _mesoNormalTex = null;
    }
}

/// <summary>
/// Manages up to 4 independent secondary PBR terrain material layers (slots 1..4 -> t21..t32)
/// plus a world-space heightfield curvature/basin map (t33) at descriptor slots 512..524.
/// Uses BC5 normal compression cache, source-resolution-aware secondary uploads (preserving source files),
/// fingerprint deduplication, and neutral 1x1 fallbacks so D3D12 descriptors are never null.
/// </summary>
internal sealed class D3D12TerrainMultiLayerPool : IDisposable
{
    public const int BaseDescriptorSlot = 512;
    public const int MaxSecondarySlots = 4;
    public const int DescriptorsPerLayer = 3; // Albedo, Normal, PackedRaoH
    public const int CurvatureDescriptorSlot = BaseDescriptorSlot + MaxSecondarySlots * DescriptorsPerLayer; // 524 -> t33
    public const int TotalDescriptorCount = MaxSecondarySlots * DescriptorsPerLayer + 1; // 13 (t21..t33)
    public const int DefaultSecondaryGpuDimension = 2048;

    private sealed class LayerSlot
    {
        public ID3D12Resource? Albedo;
        public ID3D12Resource? Normal;
        public ID3D12Resource? PackedRaoH;
        public string Fingerprint = string.Empty;
        public long VramBytes;
        public int Width;
        public int Height;
        public bool HasIndependentTextures;
    }

    private readonly LayerSlot[] _slots = Enumerable.Range(0, MaxSecondarySlots).Select(_ => new LayerSlot()).ToArray();
    private ID3D12Resource? _curvatureTex;
    private int _curvatureSize;
    private long _curvatureVramBytes;

    public int CacheHitCount { get; private set; }
    public int ActiveLayerCount => _slots.Count(s => s.HasIndependentTextures);
    public long TotalVramBytes => _slots.Sum(s => s.VramBytes) + _curvatureVramBytes;

    public void InitializeFallbacks(ID3D12Device device, Func<int, CpuDescriptorHandle> getCpuHandle)
    {
        for (int s = 0; s < MaxSecondarySlots; s++)
        {
            int d = BaseDescriptorSlot + s * DescriptorsPerLayer;
            _slots[s].Albedo?.Dispose();
            _slots[s].Normal?.Dispose();
            _slots[s].PackedRaoH?.Dispose();
            _slots[s].Albedo = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm_SRgb, getCpuHandle(d + 0));
            _slots[s].Normal = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(d + 1));
            _slots[s].PackedRaoH = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(d + 2));
            _slots[s].Fingerprint = string.Empty;
            _slots[s].VramBytes = 0;
            _slots[s].Width = _slots[s].Height = 1;
            _slots[s].HasIndependentTextures = false;
        }
        _curvatureTex?.Dispose();
        _curvatureTex = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(CurvatureDescriptorSlot));
        _curvatureSize = 1;
        _curvatureVramBytes = 4;
    }

    public bool IsSlotPopulated(int oneBasedSlot)
    {
        int idx = oneBasedSlot - 1;
        return (uint)idx < MaxSecondarySlots && _slots[idx].HasIndependentTextures;
    }

    public bool TryGetSlotDiagnostics(int oneBasedSlot, out int width, out int height)
    {
        int idx = oneBasedSlot - 1;
        if ((uint)idx < MaxSecondarySlots && _slots[idx].HasIndependentTextures)
        {
            width = _slots[idx].Width;
            height = _slots[idx].Height;
            return width > 0 && height > 0;
        }
        width = height = 0;
        return false;
    }

    public (int Width, int Height)[] GetResidentDimensions()
        => _slots.Select(slot => slot.HasIndependentTextures ? (slot.Width, slot.Height) : (0, 0)).ToArray();

    public void UploadSecondaryLayer(
        ID3D12Device device,
        ID3D12GraphicsCommandList cmd,
        int oneBasedSlot,
        ObjectPbrTextureSet? texSet,
        Func<int, CpuDescriptorHandle> getCpuHandle,
        List<ID3D12Resource> staging)
    {
        int idx = oneBasedSlot - 1;
        if ((uint)idx >= MaxSecondarySlots) return;

        var slot = _slots[idx];
        int baseDesc = BaseDescriptorSlot + idx * DescriptorsPerLayer;

        string fp = texSet is null
            ? "NONE"
            : string.Join('|',
                texSet.MaterialId,
                texSet.BaseColorPath ?? "",
                texSet.NormalPath ?? "",
                texSet.RoughnessPath ?? "",
                texSet.AoPath ?? "",
                texSet.HeightPath ?? "",
                texSet.NormalIsOpenGL ? "GL" : "DX");

        if (string.Equals(slot.Fingerprint, fp, StringComparison.Ordinal))
        {
            CacheHitCount++;
            return;
        }

        if (slot.Albedo is not null) staging.Add(slot.Albedo);
        if (slot.Normal is not null) staging.Add(slot.Normal);
        if (slot.PackedRaoH is not null) staging.Add(slot.PackedRaoH);
        slot.Albedo = slot.Normal = slot.PackedRaoH = null;
        slot.VramBytes = 0;
        slot.Width = slot.Height = 1;
        slot.HasIndependentTextures = false;

        if (texSet is null)
        {
            slot.Albedo = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm_SRgb, getCpuHandle(baseDesc + 0));
            slot.Normal = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(baseDesc + 1));
            slot.PackedRaoH = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(baseDesc + 2));
            slot.Fingerprint = fp;
            return;
        }

        long vram = 0;
        // Respect the resolution explicitly installed in the material document.
        // A 4K source selected by the user must not be silently reduced here.
        int maxGpuDimension = texSet.TextureResolution is 1024 or 2048 or 4096
            ? texSet.TextureResolution
            : DefaultSecondaryGpuDimension;
        if (!string.IsNullOrEmpty(texSet.BaseColorPath) && File.Exists(texSet.BaseColorPath))
        {
            var (rgba, w, h) = D3D12TerrainMaterialResources.LoadRgbaFromFile(texSet.BaseColorPath, maxGpuDimension);
            slot.Albedo = D3D12TerrainMaterialResources.UploadTextureWithMips(
                device, cmd, rgba, w, h, Format.R8G8B8A8_UNorm_SRgb,
                D3D12TerrainMaterialResources.MipKind.SrgbColor, null,
                out _, out long bytes, getCpuHandle(baseDesc + 0), staging);
            slot.Width = w;
            slot.Height = h;
            slot.HasIndependentTextures = true;
            vram += bytes;
        }
        else
        {
            slot.Albedo = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm_SRgb, getCpuHandle(baseDesc + 0));
        }

        List<float[]>? normalLengths = null;
        int nWidth = 0, nHeight = 0;
        if (!string.IsNullOrEmpty(texSet.NormalPath) && File.Exists(texSet.NormalPath))
        {
            var (rgba, w, h) = D3D12TerrainMaterialResources.LoadRgbaFromFile(texSet.NormalPath, maxGpuDimension);
            normalLengths = new List<float[]>();
            if ((w & 3) == 0 && (h & 3) == 0 && w >= 4 && h >= 4)
            {
                slot.Normal = D3D12TerrainMaterialResources.UploadNormalBc5WithCache(
                    device, cmd, texSet.NormalPath, rgba, w, h, normalLengths,
                    out _, out long bytes, getCpuHandle(baseDesc + 1), staging);
                vram += bytes;
            }
            else
            {
                slot.Normal = D3D12TerrainMaterialResources.UploadTextureWithMips(
                    device, cmd, rgba, w, h, Format.R8G8B8A8_UNorm,
                    D3D12TerrainMaterialResources.MipKind.NormalMap, normalLengths,
                    out _, out long bytes, getCpuHandle(baseDesc + 1), staging);
                vram += bytes;
            }
            nWidth = w;
            nHeight = h;
        }
        else
        {
            slot.Normal = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(baseDesc + 1));
        }

        bool hasRaoH =
            (!string.IsNullOrEmpty(texSet.RoughnessPath) && File.Exists(texSet.RoughnessPath)) ||
            (!string.IsNullOrEmpty(texSet.AoPath) && File.Exists(texSet.AoPath)) ||
            (!string.IsNullOrEmpty(texSet.HeightPath) && File.Exists(texSet.HeightPath));

        if (hasRaoH)
        {
            var (rBytes, rw, rh) = !string.IsNullOrEmpty(texSet.RoughnessPath) && File.Exists(texSet.RoughnessPath)
                ? D3D12TerrainMaterialResources.LoadRgbaFromFile(texSet.RoughnessPath, maxGpuDimension) : (Array.Empty<byte>(), 0, 0);
            var (aBytes, aw, ah) = !string.IsNullOrEmpty(texSet.AoPath) && File.Exists(texSet.AoPath)
                ? D3D12TerrainMaterialResources.LoadRgbaFromFile(texSet.AoPath, maxGpuDimension) : (Array.Empty<byte>(), 0, 0);
            var (hBytes, hw, hh) = !string.IsNullOrEmpty(texSet.HeightPath) && File.Exists(texSet.HeightPath)
                ? D3D12TerrainMaterialResources.LoadRgbaFromFile(texSet.HeightPath, maxGpuDimension) : (Array.Empty<byte>(), 0, 0);

            int pw = Math.Max(rw, Math.Max(aw, hw));
            int ph = Math.Max(rh, Math.Max(ah, hh));
            if (pw > 0 && ph > 0)
            {
                var packed = new byte[pw * ph * 4];
                for (int i = 0; i < pw * ph; i++)
                {
                    int px = i % pw;
                    int py = i / pw;
                    packed[i * 4 + 0] = D3D12TerrainMaterialResources.SampleMapChannel(rBytes, rw, rh, px, py, pw, ph, 0, 215);
                    packed[i * 4 + 1] = D3D12TerrainMaterialResources.SampleMapChannel(aBytes, aw, ah, px, py, pw, ph, 0, 255);
                    packed[i * 4 + 2] = D3D12TerrainMaterialResources.SampleMapChannel(hBytes, hw, hh, px, py, pw, ph, 0, 128);
                    packed[i * 4 + 3] = 255;
                }
                var toksvig = (normalLengths is not null && nWidth == pw && nHeight == ph) ? normalLengths : null;
                slot.PackedRaoH = D3D12TerrainMaterialResources.UploadTextureWithMips(
                    device, cmd, packed, pw, ph, Format.R8G8B8A8_UNorm,
                    D3D12TerrainMaterialResources.MipKind.PackedRoughAoHeight, toksvig,
                    out _, out long bytes, getCpuHandle(baseDesc + 2), staging);
                vram += bytes;
            }
            else
            {
                slot.PackedRaoH = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(baseDesc + 2));
            }
        }
        else
        {
            slot.PackedRaoH = D3D12TerrainMaterialResources.Create1x1Texture(device, Format.R8G8B8A8_UNorm, getCpuHandle(baseDesc + 2));
        }

        slot.VramBytes = vram;
        slot.Fingerprint = fp;
    }

    public unsafe void UploadCurvatureMap(
        ID3D12Device device,
        ID3D12GraphicsCommandList cmd,
        byte[] rgbaCurvature,
        int size,
        Func<int, CpuDescriptorHandle> getCpuHandle,
        List<ID3D12Resource> staging)
    {
        if (rgbaCurvature.Length < size * size * 4 || size <= 0) return;

        if (_curvatureTex is null || _curvatureSize != size)
        {
            if (_curvatureTex is not null) staging.Add(_curvatureTex);
            _curvatureSize = size;
            _curvatureTex = device.CreateCommittedResource(
                new HeapProperties(HeapType.Default),
                HeapFlags.None,
                ResourceDescription.Texture2D(Format.R8G8B8A8_UNorm, (uint)size, (uint)size, 1, 1),
                ResourceStates.CopyDest);
            device.CreateShaderResourceView(_curvatureTex, new ShaderResourceViewDescription
            {
                Format = Format.R8G8B8A8_UNorm,
                ViewDimension = ShaderResourceViewDimension.Texture2D,
                Shader4ComponentMapping = ShaderComponentMapping.Default,
                Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
            }, getCpuHandle(CurvatureDescriptorSlot));
        }
        else
        {
            cmd.ResourceBarrierTransition(_curvatureTex, ResourceStates.PixelShaderResource, ResourceStates.CopyDest);
        }

        uint rowBytes = (uint)(size * 4);
        uint pitch = (rowBytes + 255u) & ~255u;
        ulong totalBytes = (ulong)pitch * (ulong)size;

        var upload = device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(totalBytes),
            ResourceStates.GenericRead);

        void* pMapped = null;
        upload.Map(0, null, &pMapped);
        byte* dst = (byte*)pMapped;
        fixed (byte* pSrc = rgbaCurvature)
        {
            for (int y = 0; y < size; y++)
                Buffer.MemoryCopy(pSrc + y * size * 4, dst + (ulong)y * pitch, pitch, rowBytes);
        }
        upload.Unmap(0);

        var fp = new PlacedSubresourceFootPrint
        {
            Offset = 0,
            Footprint = new SubresourceFootPrint(Format.R8G8B8A8_UNorm, (uint)size, (uint)size, 1, pitch)
        };
        cmd.CopyTextureRegion(new TextureCopyLocation(_curvatureTex, 0), 0, 0, 0, new TextureCopyLocation(upload, fp), null);
        cmd.ResourceBarrierTransition(_curvatureTex, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        staging.Add(upload);
        _curvatureVramBytes = (long)size * size * 4L;
    }

    public void Dispose()
    {
        foreach (var s in _slots)
        {
            s.Albedo?.Dispose();
            s.Normal?.Dispose();
            s.PackedRaoH?.Dispose();
            s.Albedo = s.Normal = s.PackedRaoH = null;
        }
        _curvatureTex?.Dispose();
        _curvatureTex = null;
    }
}
