using System.Numerics;
using System.Runtime.InteropServices;
using Engine.Core;
using Vortice.D3DCompiler;
using Vortice.Direct3D12;
using Vortice.DXGI;
using ShaderResourceViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension;

namespace Engine.Graphics.D3D12;

public sealed class D3D12AtmosphereSystem : IDisposable
{
    public const int TransmittanceW = 256;
    public const int TransmittanceH = 64;
    public const int MultiScatterW = 32;
    public const int MultiScatterH = 32;
    public const int SkyViewW = 192;
    public const int SkyViewH = 108;

    private ID3D12RootSignature? _computeRootSig;
    private ID3D12PipelineState? _psoTransmittance;
    private ID3D12PipelineState? _psoMultiScatter;
    private ID3D12PipelineState? _psoSkyView;
    private ID3D12PipelineState? _psoSkySH;

    public ID3D12Resource? TransmittanceLut { get; private set; }
    public ID3D12Resource? MultiScatterLut { get; private set; }
    public ID3D12Resource? SkyViewLut { get; private set; }
    public ID3D12Resource? SkyShBuffer { get; private set; }

    private int _lastConfigHash = int.MinValue;
    private bool _dirty = true;
    private bool _skyShReadable;

    public void Initialize(
        ID3D12Device device,
        Func<int, CpuDescriptorHandle> getCpuHandle)
    {
        // Root Sig: [0] CBV(b2), [1] DescriptorTable SRV(t0..t2), [2] DescriptorTable UAV(u0..u3)
        var staticSampler = new StaticSamplerDescription(
            SamplerDescription.LinearClamp,
            ShaderVisibility.All,
            0,
            0);

        var rootParams = new[]
        {
            new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(2, 0), ShaderVisibility.All),
            new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 3, 0, 0) { Flags = DescriptorRangeFlags.DataVolatile }), ShaderVisibility.All),
            new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 4, 0, 0) { Flags = DescriptorRangeFlags.DataVolatile }), ShaderVisibility.All),
        };

        _computeRootSig = device.CreateRootSignature(new VersionedRootSignatureDescription(
            new RootSignatureDescription1(RootSignatureFlags.None, rootParams, new[] { staticSampler })));

        var shaderPath = Path.Combine(EnginePaths.ShadersDirectory, "AtmosphereLuts.hlsl");
        using var includeHandler = new ShaderIncludeHandler(EnginePaths.ShadersDirectory);

        var csTrans = Compiler.CompileFromFile(shaderPath, null!, includeHandler, "CS_TransmittanceLUT", "cs_5_0");
        var csMs = Compiler.CompileFromFile(shaderPath, null!, includeHandler, "CS_MultiScatterLUT", "cs_5_0");
        var csSky = Compiler.CompileFromFile(shaderPath, null!, includeHandler, "CS_SkyViewLUT", "cs_5_0");
        var csSh = Compiler.CompileFromFile(shaderPath, null!, includeHandler, "CS_SkyIrradianceSH", "cs_5_0");

        _psoTransmittance = device.CreateComputePipelineState(new ComputePipelineStateDescription { RootSignature = _computeRootSig, ComputeShader = csTrans.Span.ToArray() });
        _psoMultiScatter = device.CreateComputePipelineState(new ComputePipelineStateDescription { RootSignature = _computeRootSig, ComputeShader = csMs.Span.ToArray() });
        _psoSkyView = device.CreateComputePipelineState(new ComputePipelineStateDescription { RootSignature = _computeRootSig, ComputeShader = csSky.Span.ToArray() });
        _psoSkySH = device.CreateComputePipelineState(new ComputePipelineStateDescription { RootSignature = _computeRootSig, ComputeShader = csSh.Span.ToArray() });

        TransmittanceLut = CreateRwTexture(device, TransmittanceW, TransmittanceH, Format.R16G16B16A16_Float, "TransmittanceLUT");
        MultiScatterLut = CreateRwTexture(device, MultiScatterW, MultiScatterH, Format.R16G16B16A16_Float, "MultiScatterLUT");
        SkyViewLut = CreateRwTexture(device, SkyViewW, SkyViewH, Format.R16G16B16A16_Float, "SkyViewLUT");

        SkyShBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Buffer((ulong)(9 * 16), ResourceFlags.AllowUnorderedAccess),
            ResourceStates.Common);
        SkyShBuffer.Name = "SkyIrradianceSH";

        // Create SRVs at slots 10, 11, 12 (Compute) and 2, 3, 4 (Lit) and 13, 14 (SkyPass)
        var texSrvDesc = new ShaderResourceViewDescription
        {
            Format = Format.R16G16B16A16_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1, MostDetailedMip = 0 }
        };

        var shSrvDesc = new ShaderResourceViewDescription
        {
            Format = Format.Unknown,
            ViewDimension = ShaderResourceViewDimension.Buffer,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Buffer = new BufferShaderResourceView { FirstElement = 0, NumElements = 9, StructureByteStride = 16 }
        };

        device.CreateShaderResourceView(TransmittanceLut, texSrvDesc, getCpuHandle(10));
        device.CreateShaderResourceView(MultiScatterLut, texSrvDesc, getCpuHandle(11));
        device.CreateShaderResourceView(SkyViewLut, texSrvDesc, getCpuHandle(12));

        // Slots for Lit Pass
        device.CreateShaderResourceView(SkyViewLut, texSrvDesc, getCpuHandle(2));
        device.CreateShaderResourceView(TransmittanceLut, texSrvDesc, getCpuHandle(3));
        device.CreateShaderResourceView(SkyShBuffer, shSrvDesc, getCpuHandle(4));

        // Slots for Sky Pass (t0=Transmittance, t1=SkyView)
        device.CreateShaderResourceView(TransmittanceLut, texSrvDesc, getCpuHandle(13));
        device.CreateShaderResourceView(SkyViewLut, texSrvDesc, getCpuHandle(14));

        // UAVs at slots 16..19
        var texUavDesc = new UnorderedAccessViewDescription
        {
            Format = Format.R16G16B16A16_Float,
            ViewDimension = UnorderedAccessViewDimension.Texture2D,
            Texture2D = new Texture2DUnorderedAccessView { MipSlice = 0 }
        };
        device.CreateUnorderedAccessView(TransmittanceLut, null, texUavDesc, getCpuHandle(16));
        device.CreateUnorderedAccessView(MultiScatterLut, null, texUavDesc, getCpuHandle(17));
        device.CreateUnorderedAccessView(SkyViewLut, null, texUavDesc, getCpuHandle(18));

        var shUavDesc = new UnorderedAccessViewDescription
        {
            Format = Format.Unknown,
            ViewDimension = UnorderedAccessViewDimension.Buffer,
            Buffer = new BufferUnorderedAccessView { FirstElement = 0, NumElements = 9, StructureByteStride = 16 }
        };
        device.CreateUnorderedAccessView(SkyShBuffer, null, shUavDesc, getCpuHandle(19));

        EngineLogger.Info("D3D12", "Atmospheric scattering LUT compute pipelines initialized.");
    }

    public void MarkDirty() => _dirty = true;

    public bool NeedsUpdate(AtmosphereSettings atmo, SunSettings sun)
    {
        int hash = ComputeHash(atmo, sun);
        if (hash != _lastConfigHash || _dirty)
        {
            _lastConfigHash = hash;
            return true;
        }
        return false;
    }

    public void DispatchLutUpdates(
        ID3D12GraphicsCommandList cmd,
        ulong atmosphereCbGpuAddr,
        GpuDescriptorHandle srvTableBaseSlot10,
        GpuDescriptorHandle uavTableBaseSlot16)
    {
        _dirty = false;

        cmd.SetComputeRootSignature(_computeRootSig);
        cmd.SetComputeRootConstantBufferView(0, atmosphereCbGpuAddr);

        // 1. Transmittance LUT (UAV -> SRV)
        cmd.ResourceBarrierTransition(TransmittanceLut!, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource, ResourceStates.UnorderedAccess);
        cmd.SetComputeRootDescriptorTable(1, srvTableBaseSlot10);
        cmd.SetComputeRootDescriptorTable(2, uavTableBaseSlot16);
        cmd.SetPipelineState(_psoTransmittance);
        cmd.Dispatch((TransmittanceW + 7) / 8, (TransmittanceH + 7) / 8, 1);
        cmd.ResourceBarrierUnorderedAccessView(TransmittanceLut!);
        cmd.ResourceBarrierTransition(TransmittanceLut!, ResourceStates.UnorderedAccess, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);

        // 2. Multi-Scattering LUT
        cmd.ResourceBarrierTransition(MultiScatterLut!, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource, ResourceStates.UnorderedAccess);
        cmd.SetComputeRootDescriptorTable(1, srvTableBaseSlot10);
        cmd.SetComputeRootDescriptorTable(2, uavTableBaseSlot16);
        cmd.SetPipelineState(_psoMultiScatter);
        cmd.Dispatch((MultiScatterW + 7) / 8, (MultiScatterH + 7) / 8, 1);
        cmd.ResourceBarrierUnorderedAccessView(MultiScatterLut!);
        cmd.ResourceBarrierTransition(MultiScatterLut!, ResourceStates.UnorderedAccess, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);

        // 3. Sky View LUT
        cmd.ResourceBarrierTransition(SkyViewLut!, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource, ResourceStates.UnorderedAccess);
        cmd.SetComputeRootDescriptorTable(1, srvTableBaseSlot10);
        cmd.SetComputeRootDescriptorTable(2, uavTableBaseSlot16);
        cmd.SetPipelineState(_psoSkyView);
        cmd.Dispatch((SkyViewW + 7) / 8, (SkyViewH + 7) / 8, 1);
        cmd.ResourceBarrierUnorderedAccessView(SkyViewLut!);
        cmd.ResourceBarrierTransition(SkyViewLut!, ResourceStates.UnorderedAccess, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);

        // 4. Sky Irradiance SH (integrates SkyViewLUT into 9 L2 SH coefficients)
        cmd.ResourceBarrierTransition(SkyShBuffer!,
            _skyShReadable ? (ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource) : ResourceStates.Common,
            ResourceStates.UnorderedAccess);
        cmd.SetComputeRootDescriptorTable(1, srvTableBaseSlot10);
        cmd.SetComputeRootDescriptorTable(2, uavTableBaseSlot16);
        cmd.SetPipelineState(_psoSkySH);
        cmd.Dispatch(1, 1, 1);
        cmd.ResourceBarrierUnorderedAccessView(SkyShBuffer!);
        cmd.ResourceBarrierTransition(SkyShBuffer!, ResourceStates.UnorderedAccess, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);
        _skyShReadable = true;
    }

    public void EnsureSkyShReadable(ID3D12GraphicsCommandList cmd, ulong atmosphereCbGpuAddr, GpuDescriptorHandle srvTableBaseSlot10, GpuDescriptorHandle uavTableBaseSlot16)
    {
        if (_skyShReadable) return;
        DispatchLutUpdates(cmd, atmosphereCbGpuAddr, srvTableBaseSlot10, uavTableBaseSlot16);
    }

    private static ID3D12Resource CreateRwTexture(ID3D12Device device, int width, int height, Format format, string name)
    {
        var tex = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(format, (uint)width, (uint)height, 1, 1, 1, 0, ResourceFlags.AllowUnorderedAccess),
            ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);
        tex.Name = name;
        return tex;
    }

    private static int ComputeHash(AtmosphereSettings a, SunSettings s)
    {
        var h = new HashCode();
        h.Add(a.Enabled);
        h.Add(a.RayleighScattering);
        h.Add(a.RayleighDensityKm);
        h.Add(a.MieScattering);
        h.Add(a.MieAbsorption);
        h.Add(a.MieAnisotropy);
        h.Add(a.OzoneAbsorption);
        h.Add(a.AtmosphereHeightKm);
        h.Add(a.GroundAlbedo);
        h.Add(a.SkyIntensity);
        h.Add(a.SkyQuality);
        h.Add(s.ElevationDegrees);
        h.Add(s.AzimuthDegrees);
        h.Add(s.IntensityLux);
        h.Add(s.TemperatureKelvin);
        return h.ToHashCode();
    }

    public void Dispose()
    {
        TransmittanceLut?.Dispose();
        MultiScatterLut?.Dispose();
        SkyViewLut?.Dispose();
        SkyShBuffer?.Dispose();
        _psoTransmittance?.Dispose();
        _psoMultiScatter?.Dispose();
        _psoSkyView?.Dispose();
        _psoSkySH?.Dispose();
        _computeRootSig?.Dispose();
    }
}

internal sealed class ShaderIncludeHandler : SharpGen.Runtime.CallbackBase, Vortice.Direct3D.Include
{
    private readonly string _baseDir;

    public ShaderIncludeHandler(string baseDir)
    {
        _baseDir = baseDir;
    }

    public Stream Open(Vortice.Direct3D.IncludeType type, string fileName, Stream? parentStream)
    {
        var path = Path.Combine(_baseDir, fileName);
        return File.OpenRead(path);
    }

    public void Close(Stream stream)
    {
        stream?.Dispose();
    }
}
