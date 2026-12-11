using System.Numerics;
using System.Runtime.InteropServices;
using Engine.Core;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using ShaderResourceViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension;

namespace Engine.Graphics.D3D12;

/// <summary>
/// Manages GPU StructuredBuffer upload/culling for Phase 5 Volumetric Fog Volumes
/// and DirectX 12 overlay line rendering for 3D Gizmos, volume bounds, and creation previews.
/// </summary>
public sealed class D3D12VolumetricFogSystem : IDisposable
{
    public const int MaxFogVolumes = 64;
    public const int MaxOverlayVertices = 16384;

    private ID3D12Device _device = null!;
    private ID3D12Resource? _fogBuffer;
    private ID3D12Resource? _fogUpload;
    private unsafe void* _fogUploadMapped;

    private ID3D12Resource? _overlayVb;
    private unsafe EditorOverlayLineVertex* _overlayMapped;
    private VertexBufferView _overlayVbView;
    private ID3D12RootSignature? _overlayRootSig;
    private ID3D12PipelineState? _overlayPso;

    private int _uploadedCount;
    private int _overlayVertexCount;
    private bool _fogBufferReadable;

    public int ActiveFogVolumeCount => _uploadedCount;

    public unsafe void Initialize(ID3D12Device device, Func<int, CpuDescriptorHandle> getCpuHandle)
    {
        _device = device;

        // 1. StructuredBuffer<GpuFogVolume> at slot 132
        int stride = Marshal.SizeOf<GpuFogVolumeData>();
        ulong bufBytes = (ulong)(stride * MaxFogVolumes);

        _fogBuffer = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Buffer(bufBytes),
            ResourceStates.Common);
        _fogBuffer.Name = "FogVolumesStructuredBuffer";

        _fogUpload = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(bufBytes),
            ResourceStates.GenericRead);
        void* pFog = null;
        _fogUpload.Map(0, null, &pFog);
        _fogUploadMapped = pFog;

        _device.CreateShaderResourceView(_fogBuffer, new ShaderResourceViewDescription
        {
            Format = Format.Unknown,
            ViewDimension = ShaderResourceViewDimension.Buffer,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Buffer = new BufferShaderResourceView
            {
                FirstElement = 0,
                NumElements = MaxFogVolumes,
                StructureByteStride = (uint)stride
            }
        }, getCpuHandle(132));

        // 2. Dynamic Upload Vertex Buffer + PSO for 3D Editor Gizmos & Fog Volume Bounds
        int vtxStride = Marshal.SizeOf<EditorOverlayLineVertex>();
        ulong vbBytes = (ulong)(vtxStride * MaxOverlayVertices);
        _overlayVb = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(vbBytes),
            ResourceStates.GenericRead);
        void* pVb = null;
        _overlayVb.Map(0, null, &pVb);
        _overlayMapped = (EditorOverlayLineVertex*)pVb;
        _overlayVbView = new VertexBufferView(_overlayVb.GPUVirtualAddress, (uint)vbBytes, (uint)vtxStride);

        var rootParams = new[]
        {
            new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.Vertex)
        };
        _overlayRootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
            new RootSignatureDescription1(RootSignatureFlags.AllowInputAssemblerInputLayout, rootParams)));

        var shaderPath = Path.Combine(EnginePaths.ShadersDirectory, "EditorOverlayLines.hlsl");
        var vs = Compiler.CompileFromFile(shaderPath, "VSMain", "vs_5_0");
        var ps = Compiler.CompileFromFile(shaderPath, "PSMain", "ps_5_0");

        var inputElements = new[]
        {
            new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0, InputClassification.PerVertexData, 0),
            new InputElementDescription("COLOR", 0, Format.R32G32B32A32_Float, 12, 0, InputClassification.PerVertexData, 0)
        };

        var blendDesc = BlendDescription.AlphaBlend;
        blendDesc.RenderTarget[0].BlendEnable = true;
        blendDesc.RenderTarget[0].SourceBlend = Blend.SourceAlpha;
        blendDesc.RenderTarget[0].DestinationBlend = Blend.InverseSourceAlpha;
        blendDesc.RenderTarget[0].BlendOperation = BlendOperation.Add;
        blendDesc.RenderTarget[0].SourceBlendAlpha = Blend.One;
        blendDesc.RenderTarget[0].DestinationBlendAlpha = Blend.InverseSourceAlpha;
        blendDesc.RenderTarget[0].BlendOperationAlpha = BlendOperation.Add;
        blendDesc.RenderTarget[0].RenderTargetWriteMask = ColorWriteEnable.All;

        _overlayPso = _device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
        {
            RootSignature = _overlayRootSig,
            VertexShader = vs.Span.ToArray(),
            PixelShader = ps.Span.ToArray(),
            InputLayout = new InputLayoutDescription(inputElements),
            RasterizerState = RasterizerDescription.CullNone,
            BlendState = blendDesc,
            DepthStencilState = DepthStencilDescription.None,
            SampleMask = uint.MaxValue,
            PrimitiveTopologyType = PrimitiveTopologyType.Line,
            RenderTargetFormats = new[] { D3D12SwapChain.BackBufferFormat },
            DepthStencilFormat = Format.Unknown,
            SampleDescription = new SampleDescription(1, 0)
        });

        EngineLogger.Info("D3D12", "VolumetricFogSystem (Global/Ground/Local/Height/Layered + 3D Gizmos) initialized.");
    }

    public unsafe void UploadVolumesAndOverlays(
        ID3D12GraphicsCommandList cmd,
        IReadOnlyList<GpuFogVolumeData> volumes,
        Vector3 cameraPos,
        IReadOnlyList<EditorOverlayLineVertex> overlayLines)
    {
        int stride = Marshal.SizeOf<GpuFogVolumeData>();
        int written = 0;

        if (_fogUploadMapped is not null && _fogBuffer is not null)
        {
            byte* dst = (byte*)_fogUploadMapped;
            for (int i = 0; i < volumes.Count && written < MaxFogVolumes; i++)
            {
                var v = volumes[i];
                // CPU Distance + Bounds Culling for local volumes
                if (v.Kind == (int)FogVolumeKind.Local)
                {
                    float maxR = v.HalfExtents.Length() + MathF.Max(v.MaxDistance, 250f);
                    if (Vector3.DistanceSquared(cameraPos, v.WorldCenter) > maxR * maxR)
                        continue;
                }

                Buffer.MemoryCopy(&v, dst + written * stride, stride, stride);
                written++;
            }

            if (written > 0 || !_fogBufferReadable)
            {
                if (written == 0)
                {
                    var zero = default(GpuFogVolumeData);
                    Buffer.MemoryCopy(&zero, dst, stride, stride);
                }
                ulong copyBytes = (ulong)(Math.Max(written, 1) * stride);
                cmd.ResourceBarrierTransition(_fogBuffer,
                    _fogBufferReadable ? (ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource) : ResourceStates.Common,
                    ResourceStates.CopyDest);
                cmd.CopyBufferRegion(_fogBuffer, 0, _fogUpload!, 0, copyBytes);
                cmd.ResourceBarrierTransition(_fogBuffer, ResourceStates.CopyDest, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
                _fogBufferReadable = true;
            }
        }
        _uploadedCount = written;

        _overlayVertexCount = Math.Min(overlayLines.Count, MaxOverlayVertices);
        if (_overlayMapped is not null && _overlayVertexCount > 0)
        {
            for (int i = 0; i < _overlayVertexCount; i++)
            {
                _overlayMapped[i] = overlayLines[i];
            }
        }
    }

    public void DrawEditorOverlays(ID3D12GraphicsCommandList cmd, ulong gridFrameCbAddr)
    {
        if (_overlayVertexCount <= 1 || _overlayPso is null || _overlayRootSig is null) return;

        cmd.SetGraphicsRootSignature(_overlayRootSig);
        cmd.SetPipelineState(_overlayPso);
        cmd.SetGraphicsRootConstantBufferView(0, gridFrameCbAddr);
        cmd.IASetPrimitiveTopology(PrimitiveTopology.LineList);
        cmd.IASetVertexBuffers(0, _overlayVbView);
        cmd.DrawInstanced((uint)_overlayVertexCount, 1, 0, 0);
    }

    public unsafe void Dispose()
    {
        _fogUpload?.Unmap(0);
        _fogUpload?.Dispose();
        _fogBuffer?.Dispose();
        _overlayVb?.Unmap(0);
        _overlayVb?.Dispose();
        _overlayPso?.Dispose();
        _overlayRootSig?.Dispose();
    }
}
