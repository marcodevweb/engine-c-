using System.Numerics;
using Engine.Core;
using Vortice.D3DCompiler;
using Vortice.Direct3D12;
using Vortice.DXGI;
using ShaderResourceViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension;

namespace Engine.Graphics.D3D12;

public sealed class D3D12BloomSystem : IDisposable
{
    private const int MipCount = 5;

    private ID3D12Device _device = null!;
    private Func<int, CpuDescriptorHandle> _getCpuHandle = null!;
    private Func<int, GpuDescriptorHandle> _getGpuHandle = null!;

    private ID3D12RootSignature? _rootSig;
    private ID3D12PipelineState? _psoPrefilter;
    private ID3D12PipelineState? _psoDownsample;
    private ID3D12PipelineState? _psoUpsample;

    private readonly ID3D12Resource?[] _downMips = new ID3D12Resource?[MipCount];
    private readonly ID3D12Resource?[] _upMips = new ID3D12Resource?[MipCount - 1];
    private readonly int[] _mipW = new int[MipCount];
    private readonly int[] _mipH = new int[MipCount];
    private int _viewportW;
    private int _viewportH;

    public void Initialize(
        ID3D12Device device,
        Func<int, CpuDescriptorHandle> getCpuHandle,
        Func<int, GpuDescriptorHandle> getGpuHandle)
    {
        _device = device;
        _getCpuHandle = getCpuHandle;
        _getGpuHandle = getGpuHandle;

        var sampler = new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.All, 0, 0);
        var p = new[]
        {
            new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.All),
            new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 0, 0)), ShaderVisibility.All),
            new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 1, 0)), ShaderVisibility.All),
            new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 1, 0, 0)), ShaderVisibility.All)
        };

        _rootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
            new RootSignatureDescription1(RootSignatureFlags.None, p, new[] { sampler })));

        var path = Path.Combine(EnginePaths.ShadersDirectory, "HdrBloom.hlsl");
        var csPre = Compiler.CompileFromFile(path, "CS_BloomPrefilter", "cs_5_0");
        var csDown = Compiler.CompileFromFile(path, "CS_BloomDownsample", "cs_5_0");
        var csUp = Compiler.CompileFromFile(path, "CS_BloomUpsample", "cs_5_0");

        _psoPrefilter = _device.CreateComputePipelineState(new ComputePipelineStateDescription { RootSignature = _rootSig, ComputeShader = csPre.Span.ToArray() });
        _psoDownsample = _device.CreateComputePipelineState(new ComputePipelineStateDescription { RootSignature = _rootSig, ComputeShader = csDown.Span.ToArray() });
        _psoUpsample = _device.CreateComputePipelineState(new ComputePipelineStateDescription { RootSignature = _rootSig, ComputeShader = csUp.Span.ToArray() });
    }

    public void EnsureResources(int viewportW, int viewportH, ID3D12Resource hdrColor)
    {
        // Always update HdrColor SRV at slot 100
        CreateSrv(hdrColor, 100);

        if (_downMips[0] is not null && viewportW == _viewportW && viewportH == _viewportH)
        {
            return;
        }

        _viewportW = viewportW;
        _viewportH = viewportH;

        for (int i = 0; i < MipCount; i++) _downMips[i]?.Dispose();
        for (int i = 0; i < MipCount - 1; i++) _upMips[i]?.Dispose();

        int w = Math.Max(32, viewportW / 2);
        int h = Math.Max(32, viewportH / 2);

        for (int i = 0; i < MipCount; i++)
        {
            _mipW[i] = w;
            _mipH[i] = h;
            _downMips[i] = CreateTex(w, h, $"BloomDown_{i}");
            CreateSrv(_downMips[i]!, 90 + i);
            CreateUav(_downMips[i]!, 95 + i);

            if (i < MipCount - 1)
            {
                _upMips[i] = CreateTex(w, h, $"BloomUp_{i}");
                CreateSrv(_upMips[i]!, 102 + i);
                CreateUav(_upMips[i]!, 106 + i);
            }

            w = Math.Max(8, w / 2);
            h = Math.Max(8, h / 2);
        }

        // Bind BloomUp[0] to ToneMap t1 at slot 27
        CreateSrv(_upMips[0]!, 27);
    }

    internal unsafe void Dispatch(
        ID3D12GraphicsCommandList cmd,
        PostProcessingSettings pp,
        Func<BloomCbData, ulong> allocBloomCb)
    {
        cmd.SetComputeRootSignature(_rootSig);

        // 1. Prefilter (HdrColor slot 100 -> downMips[0] slot 95)
        cmd.ResourceBarrierTransition(_downMips[0]!, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource, ResourceStates.UnorderedAccess);
        cmd.SetPipelineState(_psoPrefilter);
        cmd.SetComputeRootConstantBufferView(0, allocBloomCb(new BloomCbData
        {
            SrcTexelSize = new Vector2(1f / Math.Max(_viewportW, 1), 1f / Math.Max(_viewportH, 1)),
            DstTexelSize = new Vector2(1f / _mipW[0], 1f / _mipH[0]),
            BloomThreshold = pp.BloomThreshold,
            BloomRadius = pp.BloomRadius,
            BloomSoftKnee = 0.5f
        }));
        cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(100));
        cmd.SetComputeRootDescriptorTable(2, _getGpuHandle(100));
        cmd.SetComputeRootDescriptorTable(3, _getGpuHandle(95));
        cmd.Dispatch((uint)(_mipW[0] + 7) / 8, (uint)(_mipH[0] + 7) / 8, 1);
        cmd.ResourceBarrierUnorderedAccessView(_downMips[0]!);
        cmd.ResourceBarrierTransition(_downMips[0]!, ResourceStates.UnorderedAccess, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);

        // 2. Downsample chain (downMips[i-1] -> downMips[i])
        cmd.SetPipelineState(_psoDownsample);
        for (int i = 1; i < MipCount; i++)
        {
            cmd.ResourceBarrierTransition(_downMips[i]!, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource, ResourceStates.UnorderedAccess);
            cmd.SetComputeRootConstantBufferView(0, allocBloomCb(new BloomCbData
            {
                SrcTexelSize = new Vector2(1f / _mipW[i - 1], 1f / _mipH[i - 1]),
                DstTexelSize = new Vector2(1f / _mipW[i], 1f / _mipH[i]),
                BloomThreshold = pp.BloomThreshold,
                BloomRadius = pp.BloomRadius,
                BloomSoftKnee = 0.5f
            }));
            cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(90 + i - 1));
            cmd.SetComputeRootDescriptorTable(2, _getGpuHandle(90 + i - 1));
            cmd.SetComputeRootDescriptorTable(3, _getGpuHandle(95 + i));
            cmd.Dispatch((uint)(_mipW[i] + 7) / 8, (uint)(_mipH[i] + 7) / 8, 1);
            cmd.ResourceBarrierUnorderedAccessView(_downMips[i]!);
            cmd.ResourceBarrierTransition(_downMips[i]!, ResourceStates.UnorderedAccess, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
        }

        // 3. Upsample chain (mip 3 down to mip 0)
        cmd.SetPipelineState(_psoUpsample);
        for (int i = MipCount - 2; i >= 0; i--)
        {
            int srcSlot = (i == MipCount - 2) ? (90 + i + 1) : (102 + i + 1);
            cmd.ResourceBarrierTransition(_upMips[i]!, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource, ResourceStates.UnorderedAccess);
            cmd.SetComputeRootConstantBufferView(0, allocBloomCb(new BloomCbData
            {
                SrcTexelSize = new Vector2(1f / _mipW[i + 1], 1f / _mipH[i + 1]),
                DstTexelSize = new Vector2(1f / _mipW[i], 1f / _mipH[i]),
                BloomThreshold = pp.BloomThreshold,
                BloomRadius = pp.BloomRadius,
                BloomSoftKnee = 0.5f
            }));
            cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(srcSlot));
            cmd.SetComputeRootDescriptorTable(2, _getGpuHandle(90 + i));
            cmd.SetComputeRootDescriptorTable(3, _getGpuHandle(106 + i));
            cmd.Dispatch((uint)(_mipW[i] + 7) / 8, (uint)(_mipH[i] + 7) / 8, 1);
            cmd.ResourceBarrierUnorderedAccessView(_upMips[i]!);
            cmd.ResourceBarrierTransition(_upMips[i]!, ResourceStates.UnorderedAccess, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
        }
    }

    private ID3D12Resource CreateTex(int width, int height, string name)
    {
        var tex = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R16G16B16A16_Float, (uint)width, (uint)height, 1, 1, 1, 0, ResourceFlags.AllowUnorderedAccess),
            ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
        tex.Name = name;
        return tex;
    }

    private void CreateSrv(ID3D12Resource res, int slot)
    {
        _device.CreateShaderResourceView(res, new ShaderResourceViewDescription
        {
            Format = Format.R16G16B16A16_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, _getCpuHandle(slot));
    }

    private void CreateUav(ID3D12Resource res, int slot)
    {
        _device.CreateUnorderedAccessView(res, null, new UnorderedAccessViewDescription
        {
            Format = Format.R16G16B16A16_Float,
            ViewDimension = UnorderedAccessViewDimension.Texture2D,
            Texture2D = new Texture2DUnorderedAccessView { MipSlice = 0 }
        }, _getCpuHandle(slot));
    }

    public void Dispose()
    {
        for (int i = 0; i < MipCount; i++) _downMips[i]?.Dispose();
        for (int i = 0; i < MipCount - 1; i++) _upMips[i]?.Dispose();
        _psoPrefilter?.Dispose();
        _psoDownsample?.Dispose();
        _psoUpsample?.Dispose();
        _rootSig?.Dispose();
    }
}
