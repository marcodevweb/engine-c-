using System.Collections.Concurrent;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Engine.Core;
using Engine.Mathematics;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Vortice.Mathematics;
using ShaderResourceViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension;

namespace Engine.Graphics.D3D12;

[StructLayout(LayoutKind.Sequential, Pack = 4)]
internal struct GridVertex
{
    public Vector3 Position;
    public Vector4 Color;

    public GridVertex(Vector3 position, Vector4 color)
    {
        Position = position;
        Color = color;
    }
}

internal sealed record PendingThumbnailRequest(
    string OutputPngPath,
    int TargetWidth,
    int TargetHeight,
    Action<bool, string?>? OnCompleted
);

internal sealed record PendingNativeCaptureRequest(
    string OutputPngPath,
    int Width,
    int Height,
    Action<bool, string?>? OnCompleted
);

public sealed class D3D12Renderer : IViewportRenderer
{
    private const int MaxRenderablesPerFrame = 8192;
    private const int MaxMeshUploadsPerFrame = 64;
    private const int MaxProbes = 64;
    private const int DescriptorCount = 576;

    private readonly D3D12DeviceContext _context = new();
    private D3D12SwapChain _swapChain = null!;
    private readonly D3D12AtmosphereSystem _atmosphere = new();
    private readonly D3D12TerrainMaterialResources _terrainMaterials = new(140);
    private readonly D3D12TerrainMultiLayerPool _terrainMultiLayerPool = new();
    private readonly D3D12ObjectMaterialLibrary _objectMaterials = new();
    private readonly List<ID3D12Resource> _frameStagingScratch = new(32);
    private readonly D3D12VolumetricCloudSystem _clouds = new();
    private readonly D3D12VolumetricLightingSystem _volumetrics = new();
    private readonly D3D12VolumetricFogSystem _fogSystem = new();
    private readonly D3D12BloomSystem _bloom = new();
    private readonly D3D12TimestampProfiler _profiler = new();
    private long _renderedFrameCounter;

    private readonly ID3D12CommandAllocator[] _frameAllocators = new ID3D12CommandAllocator[D3D12SwapChain.BufferCount];
    private ID3D12GraphicsCommandList _commandList = null!;
    private ID3D12Fence _fence = null!;
    private AutoResetEvent _fenceEvent = null!;
    private ulong _fenceValue;
    private readonly ulong[] _frameFenceValues = new ulong[D3D12SwapChain.BufferCount];
    private readonly List<ID3D12Resource>[] _deferredStaging = Enumerable.Range(0, D3D12SwapChain.BufferCount).Select(_ => new List<ID3D12Resource>()).ToArray();

    // Descriptor heaps
    private ID3D12DescriptorHeap _srvUavHeap = null!;
    private uint _srvInc;
    private ID3D12DescriptorHeap _rtvHeap = null!; // 0:Normal, 1:AoRaw, 2:AoBlur, 3:HdrColor
    private uint _rtvInc;
    private ID3D12DescriptorHeap _dsvHeap = null!; // 0:SceneDepth, 1..4:ShadowCascades[0..3]
    private uint _dsvInc;

    // Root Signatures & PSOs
    private ID3D12RootSignature _shadowRootSig = null!;
    private ID3D12PipelineState _shadowPso = null!;
    private ID3D12PipelineState _shadowReverseCullPso = null!;

    private ID3D12RootSignature _prepassRootSig = null!;
    private ID3D12PipelineState _prepassPso = null!;
    private ID3D12PipelineState _prepassReverseCullPso = null!;

    private ID3D12RootSignature _aoRootSig = null!;
    private ID3D12PipelineState _aoRawPso = null!;
    private ID3D12PipelineState _aoBlurPso = null!;

    private ID3D12RootSignature _litRootSig = null!;
    private ID3D12PipelineState _litPso = null!;
    private ID3D12PipelineState _litReverseCullPso = null!;
    private ID3D12PipelineState _litWireframePso = null!;

    private ID3D12RootSignature _skyRootSig = null!;
    private ID3D12PipelineState _skyPso = null!;

    private ID3D12RootSignature _gridRootSig = null!;
    private ID3D12PipelineState _gridPso = null!;

    private ID3D12RootSignature _toneMapRootSig = null!;
    private ID3D12PipelineState _toneMapPso = null!;

    private ID3D12RootSignature _autoExpRootSig = null!;
    private ID3D12PipelineState _autoExpPso = null!;

    // Render target resources (viewport-sized)
    private ID3D12Resource? _sceneDepth;
    private ID3D12Resource? _normalBuffer;
    private ID3D12Resource? _aoRaw;
    private ID3D12Resource? _aoBlur;
    private ID3D12Resource? _hdrColor;
    private ID3D12Resource? _hdrPreCloudCopy;
    private ID3D12Resource? _prevHdrColor;
    private ID3D12Resource? _offscreenCaptureColor;
    private int _offscreenCaptureW;
    private int _offscreenCaptureH;
    private Vector3 _prevCamPosForClouds;
    private bool _hasPrevCamPos;
    private int _rtWidth;
    private int _rtHeight;
    private bool _aoHalfRes = true;

    // Shadow Cascade resources
    private ID3D12Resource? _shadowCascades;
    private int _currentShadowRes = 2048;

    // Probes, Lightmap, Auto-Exposure buffers
    private ID3D12Resource _probesBuffer = null!;
    private ID3D12Resource _probesUpload = null!;
    private bool _probesReadable;
    private int _probeCount;
    private bool _probesDirty = true;
    private List<GpuProbeData> _pendingProbes = new();

    private ID3D12Resource? _lightmapAtlas;
    private bool _hasLightmap;
    private GpuLightmapData? _pendingLightmap;
    private bool _lightmapDirty;

    private bool _terrainHeightDirty;
    private float[]? _pendingTerrainHeightGrid;
    private float _pendingTerrainMinX;
    private float _pendingTerrainMinZ;
    private float _pendingTerrainW;
    private float _pendingTerrainL;

    private ID3D12Resource _meteringOutBuffer = null!;
    private bool _meteringInitialized;
    private ID3D12Resource? _aoDummyTex;
    private readonly ID3D12Resource[] _meteringReadback = new ID3D12Resource[D3D12SwapChain.BufferCount];
    private float _currentAutoEv100 = 14.2f;
    private float _lastAvgLuminance = 0.18f;

    // Persistent Upload Constant Buffers (ring of 3 frames)
    private ID3D12Resource _cbUpload = null!;
    private unsafe byte* _cbMapped;
    private const int PerFrameCbStride = 32 * 1024 * 1024; // generous 256-aligned frame + object slots

    private ID3D12Resource? _gridVertexBuffer;
    private VertexBufferView _gridVbView;
    private int _gridVertexCount;

    private readonly Dictionary<string, D3D12MeshResource> _meshes = new();
    private readonly ConcurrentQueue<(string MeshId, MeshData? Data)> _pendingMeshOps = new();
    private readonly ConcurrentQueue<PendingThumbnailRequest> _pendingThumbnails = new();
    private readonly ConcurrentQueue<PendingNativeCaptureRequest> _pendingNativeCaptures = new();
    private readonly object _stateLock = new();

    private List<SceneRenderable> _renderables = new();
    private List<GpuFogVolumeData> _fogVolumes = new();
    private List<EditorOverlayLineVertex> _overlayLines = new();
    private Matrix4x4 _viewMatrix = Matrix4x4.Identity;
    private Matrix4x4 _projMatrix = Matrix4x4.Identity;
    private Vector3 _cameraPosition = new(0f, 18f, 38f);
    private float _cameraFovRad = CoordinateSystem.DegreesToRadians(60f);
    private float _cameraNear = 0.25f;
    private RenderSettings _settings = new();
    private byte[]? _pendingWeightRgba;
    private int _pendingWeightSize;
    private bool _weightDirty;
    private (string? bc, string? n, string? r, string? ao, string? h, string? m, string? e, string? cc, string? ccr,
        string? meso, string? regional, string? macro, string? mesoNormal)? _pendingLayerTextures;
    private bool _layerTexturesDirty;
    private readonly ObjectPbrTextureSet?[] _pendingSecondaryLayers = new ObjectPbrTextureSet?[D3D12TerrainMultiLayerPool.MaxSecondarySlots];
    private readonly bool[] _secondaryLayerDirty = new bool[D3D12TerrainMultiLayerPool.MaxSecondarySlots];
    private byte[]? _pendingCurvatureRgba;
    private int _pendingCurvatureSize;
    private bool _curvatureDirty;
    private int _uploadedCurvatureSize = 1;
    private ulong _cachedVramUsedMb;

    private int _pendingResizeWidth;
    private int _pendingResizeHeight;

    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private double _lastFrameSeconds;
    private double _smoothedFps;
    private double _smoothedFrameMs;
    private double _smoothedCpuMs;
    private readonly double[] _recentFrameMs = new double[120];
    private int _recentFrameIdx;
    private int _recentFrameCount;

    public string GpuName => _context.GpuName;
    public ulong DedicatedVramMb => _context.DedicatedVramMb;
    public bool IsInitialized { get; private set; }

    public void InitializeForComposition(int width, int height)
    {
        if (IsInitialized) return;

        _context.Initialize(enableDebugLayer: Environment.GetEnvironmentVariable("ENGINE_DX12_DEBUG") == "1");
        _swapChain = new D3D12SwapChain(_context);
        _swapChain.InitializeForComposition(width, height);
        _profiler.Initialize(_context.Device, _context.GraphicsQueue);

        for (int i = 0; i < D3D12SwapChain.BufferCount; i++)
        {
            _frameAllocators[i] = _context.Device.CreateCommandAllocator(CommandListType.Direct);
        }

        _commandList = _context.Device.CreateCommandList<ID3D12GraphicsCommandList>(
            0, CommandListType.Direct, _frameAllocators[0], null);
        _commandList.Close();

        _fence = _context.Device.CreateFence(0, FenceFlags.None);
        _fenceEvent = new AutoResetEvent(false);

        CreateDescriptorHeaps();
        _atmosphere.Initialize(_context.Device, GetSrvUavCpuHandle);
        _clouds.Initialize(
            _context.Device,
            GetSrvUavCpuHandle,
            GetSrvUavGpuHandle,
            _atmosphere.TransmittanceLut!,
            _atmosphere.SkyViewLut!,
            _atmosphere.SkyShBuffer!);
        _volumetrics.Initialize(
            _context.Device,
            GetSrvUavCpuHandle,
            GetSrvUavGpuHandle,
            _atmosphere.TransmittanceLut!,
            _atmosphere.SkyShBuffer!,
            _clouds.BaseShapeTex!,
            _clouds.BlueNoiseTex!);
        _fogSystem.Initialize(_context.Device, GetSrvUavCpuHandle);
        _bloom.Initialize(_context.Device, GetSrvUavCpuHandle, GetSrvUavGpuHandle);
        CreateRootSignaturesAndPsos();
        CreatePersistentBuffers();
        CreateShadowCascadeResources(_currentShadowRes);
        _volumetrics.BindSharedResources(_shadowCascades!, _clouds.CloudShadowMap!);
        CreateViewportRenderTargets(_swapChain.Width, _swapChain.Height, _settings.AmbientOcclusion.HalfResolution);
        _clouds.EnsureViewportResources(_rtWidth, _rtHeight, _settings.VolumetricClouds.RenderResolution);
        _clouds.BindViewportSrvs(_sceneDepth!, _hdrPreCloudCopy!);
        _volumetrics.EnsureFroxelResources(_settings.VolumetricLighting.FroxelWidth, _settings.VolumetricLighting.FroxelHeight, _settings.VolumetricLighting.DepthSlices);
        _volumetrics.BindViewportSrvs(_hdrPreCloudCopy!, _sceneDepth!);
        _bloom.EnsureResources(_rtWidth, _rtHeight, _hdrColor!);
        CreateReferenceGrid();

        _lastFrameSeconds = _clock.Elapsed.TotalSeconds;
        IsInitialized = true;
        EngineLogger.Info("D3D12", "Phase 4 HDR/Atmosphere/VolumetricClouds/FroxelGodRays/Bloom/CSM/IBL/AO D3D12Renderer initialized successfully.");
    }

    private void CreateDescriptorHeaps()
    {
        _srvUavHeap = _context.Device.CreateDescriptorHeap(new DescriptorHeapDescription(
            DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView,
            DescriptorCount,
            DescriptorHeapFlags.ShaderVisible));
        _srvInc = _context.Device.GetDescriptorHandleIncrementSize(DescriptorHeapType.ConstantBufferViewShaderResourceViewUnorderedAccessView);

        _rtvHeap = _context.Device.CreateDescriptorHeap(new DescriptorHeapDescription(
            DescriptorHeapType.RenderTargetView, 8));
        _rtvInc = _context.Device.GetDescriptorHandleIncrementSize(DescriptorHeapType.RenderTargetView);

        _dsvHeap = _context.Device.CreateDescriptorHeap(new DescriptorHeapDescription(
            DescriptorHeapType.DepthStencilView, 8));
        _dsvInc = _context.Device.GetDescriptorHandleIncrementSize(DescriptorHeapType.DepthStencilView);
    }

    private CpuDescriptorHandle GetSrvUavCpuHandle(int slot)
    {
        var h = _srvUavHeap.GetCPUDescriptorHandleForHeapStart();
        h.Ptr += (nuint)(slot * _srvInc);
        return h;
    }

    private GpuDescriptorHandle GetSrvUavGpuHandle(int slot)
    {
        var h = _srvUavHeap.GetGPUDescriptorHandleForHeapStart();
        h.Ptr += (nuint)(slot * _srvInc);
        return h;
    }

    private CpuDescriptorHandle GetRtvHandle(int slot)
    {
        var h = _rtvHeap.GetCPUDescriptorHandleForHeapStart();
        h.Ptr += (nuint)(slot * _rtvInc);
        return h;
    }

    private CpuDescriptorHandle GetDsvHandle(int slot)
    {
        var h = _dsvHeap.GetCPUDescriptorHandleForHeapStart();
        h.Ptr += (nuint)(slot * _dsvInc);
        return h;
    }

    private void CreateRootSignaturesAndPsos()
    {
        using var includeHandler = new ShaderIncludeHandler(EnginePaths.ShadersDirectory);

        var meshInputLayout = new InputLayoutDescription(new[]
        {
            new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0),
            new InputElementDescription("NORMAL", 0, Format.R32G32B32_Float, 12, 0),
            new InputElementDescription("TEXCOORD", 0, Format.R32G32_Float, 24, 0),
            new InputElementDescription("TEXCOORD", 1, Format.R32G32_Float, 32, 0),
            new InputElementDescription("TANGENT", 0, Format.R32G32B32A32_Float, 40, 0)
        });

        // 1. Shadow Depth PSO
        {
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.Vertex),
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(1, 0), ShaderVisibility.Vertex)
            };
            _shadowRootSig = _context.Device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.AllowInputAssemblerInputLayout, p)));

            var vs = Compiler.CompileFromFile(Path.Combine(EnginePaths.ShadersDirectory, "ShadowDepth.hlsl"), "VSMain", "vs_5_0");
            var rast = new RasterizerDescription(CullMode.Back, FillMode.Solid)
            {
                FrontCounterClockwise = true,
                DepthClipEnable = true,
                DepthBias = 250,
                SlopeScaledDepthBias = 1.6f
            };
            _shadowPso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _shadowRootSig,
                VertexShader = vs.Span.ToArray(),
                InputLayout = meshInputLayout,
                RasterizerState = rast,
                BlendState = BlendDescription.Opaque,
                DepthStencilState = DepthStencilDescription.Default,
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = Array.Empty<Format>(),
                DepthStencilFormat = Format.D32_Float,
                SampleDescription = new SampleDescription(1, 0)
            });

            var rastReverse = rast;
            rastReverse.CullMode = CullMode.Front;
            _shadowReverseCullPso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _shadowRootSig,
                VertexShader = vs.Span.ToArray(),
                InputLayout = meshInputLayout,
                RasterizerState = rastReverse,
                BlendState = BlendDescription.Opaque,
                DepthStencilState = DepthStencilDescription.Default,
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = Array.Empty<Format>(),
                DepthStencilFormat = Format.D32_Float,
                SampleDescription = new SampleDescription(1, 0)
            });
        }

        // 2. Normal + Depth Prepass PSO
        {
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.Vertex),
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(1, 0), ShaderVisibility.All)
            };
            _prepassRootSig = _context.Device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.AllowInputAssemblerInputLayout, p)));

            var path = Path.Combine(EnginePaths.ShadersDirectory, "NormalDepthPrepass.hlsl");
            var vs = Compiler.CompileFromFile(path, "VSMain", "vs_5_0");
            var ps = Compiler.CompileFromFile(path, "PSMain", "ps_5_0");
            _prepassPso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _prepassRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = ps.Span.ToArray(),
                InputLayout = meshInputLayout,
                RasterizerState = new RasterizerDescription(CullMode.Back, FillMode.Solid) { FrontCounterClockwise = true, DepthClipEnable = true },
                BlendState = BlendDescription.Opaque,
                DepthStencilState = DepthStencilDescription.Default,
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = new[] { Format.R16G16B16A16_Float },
                DepthStencilFormat = Format.D32_Float,
                SampleDescription = new SampleDescription(1, 0)
            });

            _prepassReverseCullPso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _prepassRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = ps.Span.ToArray(),
                InputLayout = meshInputLayout,
                RasterizerState = new RasterizerDescription(CullMode.Front, FillMode.Solid) { FrontCounterClockwise = true, DepthClipEnable = true },
                BlendState = BlendDescription.Opaque,
                DepthStencilState = DepthStencilDescription.Default,
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = new[] { Format.R16G16B16A16_Float },
                DepthStencilFormat = Format.D32_Float,
                SampleDescription = new SampleDescription(1, 0)
            });
        }

        // 3. Ambient Occlusion Raw & Blur PSOs
        {
            var samplers = new[]
            {
                new StaticSamplerDescription(SamplerDescription.PointClamp, ShaderVisibility.Pixel, 0, 0),
                new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.Pixel, 1, 0)
            };
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 2, 0, 0)), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 2, 0)), ShaderVisibility.Pixel)
            };
            _aoRootSig = _context.Device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p, samplers)));

            var path = Path.Combine(EnginePaths.ShadersDirectory, "AmbientOcclusion.hlsl");
            var vs = Compiler.CompileFromFile(path, "VSMain", "vs_5_0");
            var psRaw = Compiler.CompileFromFile(path, "PS_AoRaw", "ps_5_0");
            var psBlur = Compiler.CompileFromFile(path, "PS_AoBlur", "ps_5_0");

            var baseDesc = new GraphicsPipelineStateDescription
            {
                RootSignature = _aoRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = psRaw.Span.ToArray(),
                RasterizerState = RasterizerDescription.CullNone,
                BlendState = BlendDescription.Opaque,
                DepthStencilState = DepthStencilDescription.None,
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = new[] { Format.R16_Float },
                DepthStencilFormat = Format.Unknown,
                SampleDescription = new SampleDescription(1, 0)
            };
            _aoRawPso = _context.Device.CreateGraphicsPipelineState(baseDesc);

            baseDesc.PixelShader = psBlur.Span.ToArray();
            _aoBlurPso = _context.Device.CreateGraphicsPipelineState(baseDesc);
        }

        // 4. Main PBR Lit PSO
        {
            var shadowCmpSampler = new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.Pixel, 1, 0)
            {
                Filter = Filter.ComparisonMinMagLinearMipPoint,
                AddressU = TextureAddressMode.Clamp,
                AddressV = TextureAddressMode.Clamp,
                AddressW = TextureAddressMode.Clamp,
                ComparisonFunction = ComparisonFunction.LessEqual,
                BorderColor = StaticBorderColor.OpaqueWhite,
                MaxAnisotropy = 1
            };

            static StaticSamplerDescription MakeAnisoWrap(uint reg, uint maxAniso) => new(SamplerDescription.AnisotropicWrap, ShaderVisibility.Pixel, reg, 0)
            {
                Filter = Filter.Anisotropic,
                AddressU = TextureAddressMode.Wrap,
                AddressV = TextureAddressMode.Wrap,
                AddressW = TextureAddressMode.Wrap,
                MaxAnisotropy = maxAniso,
                MinLOD = 0f,
                MaxLOD = float.MaxValue
            };

            var samplers = new[]
            {
                new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.Pixel, 0, 0),
                shadowCmpSampler,
                new StaticSamplerDescription(SamplerDescription.PointClamp, ShaderVisibility.Pixel, 2, 0),
                MakeAnisoWrap(3, 2),
                MakeAnisoWrap(4, 4),
                MakeAnisoWrap(5, 8),
                MakeAnisoWrap(6, 16)
            };

            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.All),
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(1, 0), ShaderVisibility.All),
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(2, 0), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 10, 0, 0)), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 11, 10, 0)), ShaderVisibility.Pixel),
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(3, 0), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, D3D12TerrainMultiLayerPool.TotalDescriptorCount, 21, 0)), ShaderVisibility.Pixel)
            };

            _litRootSig = _context.Device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.AllowInputAssemblerInputLayout, p, samplers)));

            var path = Path.Combine(EnginePaths.ShadersDirectory, "PbrLit.hlsl");
            var vs = Compiler.CompileFromFile(path, null!, includeHandler, "VSMain", "vs_5_0");
            var ps = Compiler.CompileFromFile(path, null!, includeHandler, "PSMain", "ps_5_0");

            _litPso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _litRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = ps.Span.ToArray(),
                InputLayout = meshInputLayout,
                RasterizerState = new RasterizerDescription(CullMode.Back, FillMode.Solid) { FrontCounterClockwise = true, DepthClipEnable = true },
                BlendState = BlendDescription.Opaque,
                DepthStencilState = new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual),
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = new[] { Format.R16G16B16A16_Float },
                DepthStencilFormat = Format.D32_Float,
                SampleDescription = new SampleDescription(1, 0)
            });

            _litReverseCullPso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _litRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = ps.Span.ToArray(),
                InputLayout = meshInputLayout,
                RasterizerState = new RasterizerDescription(CullMode.Front, FillMode.Solid) { FrontCounterClockwise = true, DepthClipEnable = true },
                BlendState = BlendDescription.Opaque,
                DepthStencilState = new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual),
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = new[] { Format.R16G16B16A16_Float },
                DepthStencilFormat = Format.D32_Float,
                SampleDescription = new SampleDescription(1, 0)
            });

            _litWireframePso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _litRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = ps.Span.ToArray(),
                InputLayout = meshInputLayout,
                RasterizerState = new RasterizerDescription(CullMode.None, FillMode.Wireframe) { FrontCounterClockwise = true, DepthClipEnable = true },
                BlendState = BlendDescription.Opaque,
                DepthStencilState = new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual),
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = new[] { Format.R16G16B16A16_Float },
                DepthStencilFormat = Format.D32_Float,
                SampleDescription = new SampleDescription(1, 0)
            });
        }

        // 5. Sky Pass PSO
        {
            var samplers = new[] { new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.Pixel, 0, 0) };
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.Pixel),
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(2, 0), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 2, 0, 0)), ShaderVisibility.Pixel)
            };
            _skyRootSig = _context.Device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p, samplers)));

            var path = Path.Combine(EnginePaths.ShadersDirectory, "SkyPass.hlsl");
            var vs = Compiler.CompileFromFile(path, null!, includeHandler, "VSMain", "vs_5_0");
            var ps = Compiler.CompileFromFile(path, null!, includeHandler, "PSMain", "ps_5_0");

            _skyPso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _skyRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = ps.Span.ToArray(),
                RasterizerState = RasterizerDescription.CullNone,
                BlendState = BlendDescription.Opaque,
                DepthStencilState = new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual),
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = new[] { Format.R16G16B16A16_Float },
                DepthStencilFormat = Format.D32_Float,
                SampleDescription = new SampleDescription(1, 0)
            });
        }

        // 6. Reference Grid PSO (renders to HDR target)
        {
            var p = new[] { new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.All) };
            _gridRootSig = _context.Device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.AllowInputAssemblerInputLayout, p)));

            var path = Path.Combine(EnginePaths.ShadersDirectory, "ReferenceGrid.hlsl");
            var vs = Compiler.CompileFromFile(path, "VSMain", "vs_5_0");
            var ps = Compiler.CompileFromFile(path, "PSMain", "ps_5_0");
            var gridLayout = new InputLayoutDescription(new[]
            {
                new InputElementDescription("POSITION", 0, Format.R32G32B32_Float, 0, 0),
                new InputElementDescription("COLOR", 0, Format.R32G32B32A32_Float, 12, 0)
            });

            _gridPso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _gridRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = ps.Span.ToArray(),
                InputLayout = gridLayout,
                RasterizerState = new RasterizerDescription(CullMode.None, FillMode.Solid) { DepthClipEnable = true },
                BlendState = BlendDescription.NonPremultiplied,
                DepthStencilState = new DepthStencilDescription(true, DepthWriteMask.Zero, ComparisonFunction.LessEqual),
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Line,
                RenderTargetFormats = new[] { Format.R16G16B16A16_Float },
                DepthStencilFormat = Format.D32_Float,
                SampleDescription = new SampleDescription(1, 0)
            });
        }

        // 7. ToneMap PSO (HDR + Bloom -> SwapChain SDR)
        {
            var samplers = new[] { new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.Pixel, 0, 0) };
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 2, 0, 0)), ShaderVisibility.Pixel)
            };
            _toneMapRootSig = _context.Device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p, samplers)));

            var path = Path.Combine(EnginePaths.ShadersDirectory, "ToneMap.hlsl");
            var vs = Compiler.CompileFromFile(path, "VSMain", "vs_5_0");
            var ps = Compiler.CompileFromFile(path, "PSMain", "ps_5_0");

            _toneMapPso = _context.Device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _toneMapRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = ps.Span.ToArray(),
                RasterizerState = RasterizerDescription.CullNone,
                BlendState = BlendDescription.Opaque,
                DepthStencilState = DepthStencilDescription.None,
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = new[] { D3D12SwapChain.BackBufferFormat },
                DepthStencilFormat = Format.Unknown,
                SampleDescription = new SampleDescription(1, 0)
            });
        }

        // 8. Auto-Exposure Compute PSO
        {
            var p = new[]
            {
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 0, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 1, 0, 0)), ShaderVisibility.All)
            };
            _autoExpRootSig = _context.Device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p)));

            var cs = Compiler.CompileFromFile(Path.Combine(EnginePaths.ShadersDirectory, "AutoExposure.hlsl"), "CS_LuminanceMeter", "cs_5_0");
            _autoExpPso = _context.Device.CreateComputePipelineState(new ComputePipelineStateDescription
            {
                RootSignature = _autoExpRootSig,
                ComputeShader = cs.Span.ToArray()
            });
        }
    }

    private unsafe void CreatePersistentBuffers()
    {
        ulong totalCb = (ulong)(PerFrameCbStride * D3D12SwapChain.BufferCount);
        _cbUpload = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(totalCb),
            ResourceStates.GenericRead);

        void* pMapped = null;
        _cbUpload.Map(0, null, &pMapped);
        _cbMapped = (byte*)pMapped;

        // Probes structured buffer (slot 6 SRV)
        ulong probeBufSize = (ulong)(Marshal.SizeOf<ProbeGpuStruct>() * MaxProbes);
        _probesBuffer = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Buffer(probeBufSize),
            ResourceStates.Common);
        _probesUpload = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(probeBufSize),
            ResourceStates.GenericRead);

        _context.Device.CreateShaderResourceView(_probesBuffer, new ShaderResourceViewDescription
        {
            Format = Format.Unknown,
            ViewDimension = ShaderResourceViewDimension.Buffer,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Buffer = new BufferShaderResourceView { FirstElement = 0, NumElements = MaxProbes, StructureByteStride = (uint)Marshal.SizeOf<ProbeGpuStruct>() }
        }, GetSrvUavCpuHandle(6));

        // 1x1 fallback lightmap atlas (slot 5 SRV)
        _lightmapAtlas = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R32G32B32A32_Float, 1, 1, 1, 1),
            ResourceStates.PixelShaderResource);
        _context.Device.CreateShaderResourceView(_lightmapAtlas, new ShaderResourceViewDescription
        {
            Format = Format.R32G32B32A32_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, GetSrvUavCpuHandle(5));

        _terrainMaterials.InitializeFallbacks(_context.Device, GetSrvUavCpuHandle);
        _terrainMultiLayerPool.InitializeFallbacks(_context.Device, GetSrvUavCpuHandle);

        // Auto-exposure metering buffer (UAV slot 25) + 3-frame readback
        _meteringOutBuffer = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Buffer(16, ResourceFlags.AllowUnorderedAccess),
            ResourceStates.Common);
        _context.Device.CreateUnorderedAccessView(_meteringOutBuffer, null, new UnorderedAccessViewDescription
        {
            Format = Format.Unknown,
            ViewDimension = UnorderedAccessViewDimension.Buffer,
            Buffer = new BufferUnorderedAccessView { FirstElement = 0, NumElements = 1, StructureByteStride = 16 }
        }, GetSrvUavCpuHandle(25));

        _aoDummyTex = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R16_Float, 1, 1, 1, 1),
            ResourceStates.PixelShaderResource);
        _context.Device.CreateShaderResourceView(_aoDummyTex, new ShaderResourceViewDescription
        {
            Format = Format.R16_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, GetSrvUavCpuHandle(23));

        for (int i = 0; i < D3D12SwapChain.BufferCount; i++)
        {
            _meteringReadback[i] = _context.Device.CreateCommittedResource(
                new HeapProperties(HeapType.Readback),
                HeapFlags.None,
                ResourceDescription.Buffer(16),
                ResourceStates.CopyDest);
        }
    }

    private void CreateShadowCascadeResources(int resolution)
    {
        _shadowCascades?.Dispose();
        _currentShadowRes = Math.Clamp(resolution, 512, 4096);

        var desc = ResourceDescription.Texture2D(
            Format.R32_Typeless,
            (uint)_currentShadowRes,
            (uint)_currentShadowRes,
            arraySize: 4,
            mipLevels: 1,
            sampleCount: 1,
            sampleQuality: 0,
            flags: ResourceFlags.AllowDepthStencil);

        _shadowCascades = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            desc,
            ResourceStates.PixelShaderResource,
            new ClearValue(Format.D32_Float, new DepthStencilValue(1f, 0)));

        for (int i = 0; i < 4; i++)
        {
            _context.Device.CreateDepthStencilView(_shadowCascades, new DepthStencilViewDescription
            {
                Format = Format.D32_Float,
                ViewDimension = DepthStencilViewDimension.Texture2DArray,
                Texture2DArray = new Texture2DArrayDepthStencilView { ArraySize = 1, FirstArraySlice = (uint)i, MipSlice = 0 }
            }, GetDsvHandle(1 + i));
        }

        _context.Device.CreateShaderResourceView(_shadowCascades, new ShaderResourceViewDescription
        {
            Format = Format.R32_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2DArray,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2DArray = new Texture2DArrayShaderResourceView { ArraySize = 4, FirstArraySlice = 0, MipLevels = 1 }
        }, GetSrvUavCpuHandle(0));
    }

    private void CreateViewportRenderTargets(int width, int height, bool aoHalfRes)
    {
        _sceneDepth?.Dispose();
        _normalBuffer?.Dispose();
        _aoRaw?.Dispose();
        _aoBlur?.Dispose();
        _hdrColor?.Dispose();
        _hdrPreCloudCopy?.Dispose();
        _prevHdrColor?.Dispose();

        _rtWidth = Math.Max(width, 64);
        _rtHeight = Math.Max(height, 64);
        _aoHalfRes = aoHalfRes;

        int aoW = aoHalfRes ? Math.Max(32, _rtWidth / 2) : _rtWidth;
        int aoH = aoHalfRes ? Math.Max(32, _rtHeight / 2) : _rtHeight;

        // Scene Depth (typeless so both D32 DSV and R32_Float SRV work!)
        _sceneDepth = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R32_Typeless, (uint)_rtWidth, (uint)_rtHeight, 1, 1, 1, 0, ResourceFlags.AllowDepthStencil),
            ResourceStates.DepthWrite,
            new ClearValue(Format.D32_Float, new DepthStencilValue(1f, 0)));

        _context.Device.CreateDepthStencilView(_sceneDepth, new DepthStencilViewDescription
        {
            Format = Format.D32_Float,
            ViewDimension = DepthStencilViewDimension.Texture2D
        }, GetDsvHandle(0));

        var depthSrv = new ShaderResourceViewDescription
        {
            Format = Format.R32_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        };
        _context.Device.CreateShaderResourceView(_sceneDepth, depthSrv, GetSrvUavCpuHandle(8));
        _context.Device.CreateShaderResourceView(_sceneDepth, depthSrv, GetSrvUavCpuHandle(20));

        // Normal Buffer
        _normalBuffer = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R16G16B16A16_Float, (uint)_rtWidth, (uint)_rtHeight, 1, 1, 1, 0, ResourceFlags.AllowRenderTarget),
            ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource,
            new ClearValue(Format.R16G16B16A16_Float, new Color4(0.5f, 1f, 0.5f, 0.5f)));
        _context.Device.CreateRenderTargetView(_normalBuffer, null, GetRtvHandle(0));
        _context.Device.CreateShaderResourceView(_normalBuffer, new ShaderResourceViewDescription
        {
            Format = Format.R16G16B16A16_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, GetSrvUavCpuHandle(21));

        // AO Raw & Blurred
        _aoRaw = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R16_Float, (uint)aoW, (uint)aoH, 1, 1, 1, 0, ResourceFlags.AllowRenderTarget),
            ResourceStates.PixelShaderResource,
            new ClearValue(Format.R16_Float, new Color4(1f, 1f, 1f, 1f)));
        _context.Device.CreateRenderTargetView(_aoRaw, null, GetRtvHandle(1));
        _context.Device.CreateShaderResourceView(_aoRaw, new ShaderResourceViewDescription
        {
            Format = Format.R16_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, GetSrvUavCpuHandle(22));

        _aoBlur = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R16_Float, (uint)aoW, (uint)aoH, 1, 1, 1, 0, ResourceFlags.AllowRenderTarget),
            ResourceStates.PixelShaderResource,
            new ClearValue(Format.R16_Float, new Color4(1f, 1f, 1f, 1f)));
        _context.Device.CreateRenderTargetView(_aoBlur, null, GetRtvHandle(2));
        _context.Device.CreateShaderResourceView(_aoBlur, new ShaderResourceViewDescription
        {
            Format = Format.R16_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, GetSrvUavCpuHandle(1));

        // HDR Color + PreCloudCopy + Previous HDR Color (for SSGI)
        _hdrColor = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R16G16B16A16_Float, (uint)_rtWidth, (uint)_rtHeight, 1, 1, 1, 0, ResourceFlags.AllowRenderTarget),
            ResourceStates.PixelShaderResource,
            new ClearValue(Format.R16G16B16A16_Float, new Color4(0f, 0f, 0f, 1f)));
        _context.Device.CreateRenderTargetView(_hdrColor, null, GetRtvHandle(3));
        var hdrSrvDesc = new ShaderResourceViewDescription
        {
            Format = Format.R16G16B16A16_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        };
        _context.Device.CreateShaderResourceView(_hdrColor, hdrSrvDesc, GetSrvUavCpuHandle(24));
        _context.Device.CreateShaderResourceView(_hdrColor, hdrSrvDesc, GetSrvUavCpuHandle(26));

        _hdrPreCloudCopy = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R16G16B16A16_Float, (uint)_rtWidth, (uint)_rtHeight, 1, 1, 1, 0, ResourceFlags.None),
            ResourceStates.PixelShaderResource);

        _prevHdrColor = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R16G16B16A16_Float, (uint)_rtWidth, (uint)_rtHeight, 1, 1, 1, 0, ResourceFlags.None),
            ResourceStates.PixelShaderResource);
        _context.Device.CreateShaderResourceView(_prevHdrColor, new ShaderResourceViewDescription
        {
            Format = Format.R16G16B16A16_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, GetSrvUavCpuHandle(7));
    }

    private unsafe void CreateReferenceGrid()
    {
        const int halfExtent = 250;
        const int step = 10;
        var verts = new List<GridVertex>();

        for (int i = -halfExtent; i <= halfExtent; i += step)
        {
            if (i == 0)
            {
                verts.Add(new GridVertex(new Vector3(-halfExtent, 0.02f, 0f), new Vector4(3.2f, 0.7f, 0.7f, 0.8f)));
                verts.Add(new GridVertex(new Vector3(halfExtent, 0.02f, 0f), new Vector4(3.2f, 0.7f, 0.7f, 0.8f)));
                verts.Add(new GridVertex(new Vector3(0f, 0.02f, -halfExtent), new Vector4(0.7f, 1.5f, 3.5f, 0.8f)));
                verts.Add(new GridVertex(new Vector3(0f, 0.02f, halfExtent), new Vector4(0.7f, 1.5f, 3.5f, 0.8f)));
                continue;
            }

            bool isMajor = i % 50 == 0;
            var color = isMajor
                ? new Vector4(1.4f, 1.5f, 1.7f, 0.25f)
                : new Vector4(1.0f, 1.1f, 1.3f, 0.12f);

            verts.Add(new GridVertex(new Vector3(i, 0.01f, -halfExtent), color));
            verts.Add(new GridVertex(new Vector3(i, 0.01f, halfExtent), color));
            verts.Add(new GridVertex(new Vector3(-halfExtent, 0.01f, i), color));
            verts.Add(new GridVertex(new Vector3(halfExtent, 0.01f, i), color));
        }

        _gridVertexCount = verts.Count;
        var array = verts.ToArray();
        uint stride = (uint)Marshal.SizeOf<GridVertex>();
        ulong byteSize = (ulong)(array.Length * stride);

        _gridVertexBuffer = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(byteSize),
            ResourceStates.GenericRead);

        void* pMapped = null;
        _gridVertexBuffer.Map(0, null, &pMapped);
        fixed (GridVertex* pSrc = array)
        {
            Buffer.MemoryCopy(pSrc, pMapped, byteSize, byteSize);
        }
        _gridVertexBuffer.Unmap(0);
        _gridVbView = new VertexBufferView(_gridVertexBuffer.GPUVirtualAddress, (uint)byteSize, stride);
    }

    public void Resize(int width, int height)
    {
        lock (_stateLock)
        {
            _pendingResizeWidth = Math.Max(width, 64);
            _pendingResizeHeight = Math.Max(height, 64);
        }
    }

    public void UploadOrUpdateMesh(string meshId, MeshData mesh) => _pendingMeshOps.Enqueue((meshId, mesh));
    public void RemoveMesh(string meshId) => _pendingMeshOps.Enqueue((meshId, null));
    public void ClearMeshes() => _pendingMeshOps.Enqueue(("__CLEAR__", null));

    public void SetSceneRenderables(IReadOnlyList<SceneRenderable> renderables)
    {
        lock (_stateLock) { _renderables = renderables.ToList(); }
    }

    public void SetFogVolumes(IReadOnlyList<GpuFogVolumeData> volumes)
    {
        lock (_stateLock) { _fogVolumes = volumes.ToList(); }
    }

    public void UploadTerrainHeightfield(float[]? heightGrid128x128, float minWorldX, float minWorldZ, float widthMeters, float lengthMeters)
    {
        lock (_stateLock)
        {
            _pendingTerrainHeightGrid = heightGrid128x128 is null ? null : (float[])heightGrid128x128.Clone();
            _pendingTerrainMinX = minWorldX;
            _pendingTerrainMinZ = minWorldZ;
            _pendingTerrainW = widthMeters;
            _pendingTerrainL = lengthMeters;
            _terrainHeightDirty = true;
        }
    }

    public void UploadTerrainWeightMap(byte[] rgbaWeights, int size)
    {
        lock (_stateLock)
        {
            _pendingWeightRgba = (byte[])rgbaWeights.Clone();
            _pendingWeightSize = size;
            _weightDirty = true;
        }
    }

    public bool TryGetObjectMaterialDiagnostics(string materialId, out int width, out int height)
        => _objectMaterials.TryGetDiagnostics(materialId, out width, out height);

    public TerrainMaterialDiagnostics GetTerrainMaterialDiagnostics()
    {
        var rs = _settings;
        return new TerrainMaterialDiagnostics(
            _terrainMaterials.LoadedWidth,
            _terrainMaterials.LoadedHeight,
            _terrainMaterials.LoadedMipLevels,
            _terrainMaterials.NormalWidth,
            _terrainMaterials.NormalHeight,
            _terrainMaterials.NormalMipLevels,
            _terrainMaterials.PackedWidth,
            _terrainMaterials.PackedHeight,
            _terrainMaterials.PackedMipLevels,
            _terrainMaterials.WeightMapSize,
            _terrainMaterials.EstimatedVramBytes,
            rs.Layer1AnisotropicLevel,
            rs.Layer1MipBias,
            _terrainMultiLayerPool.GetResidentDimensions().Select(d => d.Width).ToArray(),
            _terrainMultiLayerPool.GetResidentDimensions().Select(d => d.Height).ToArray());
    }

    public void UploadTerrainLayerPbrTextures(string? baseColorPath, string? normalPath, string? roughnessPath, string? aoPath, string? heightPath,
        string? metallicPath, string? emissivePath, string? clearCoatPath, string? clearCoatRoughnessPath)
        => UploadTerrainLayerPbrTextures(baseColorPath, normalPath, roughnessPath, aoPath, heightPath,
            metallicPath, emissivePath, clearCoatPath, clearCoatRoughnessPath, null, null, null, null);

    public void UploadTerrainLayerPbrTextures(string? baseColorPath, string? normalPath, string? roughnessPath, string? aoPath, string? heightPath,
        string? metallicPath, string? emissivePath, string? clearCoatPath, string? clearCoatRoughnessPath,
        string? mesoModulationPath, string? regionalModulationPath, string? macroModulationPath, string? mesoNormalPath)
    {
        lock (_stateLock)
        {
            _pendingLayerTextures = (baseColorPath, normalPath, roughnessPath, aoPath, heightPath, metallicPath, emissivePath,
                clearCoatPath, clearCoatRoughnessPath, mesoModulationPath, regionalModulationPath, macroModulationPath, mesoNormalPath);
            _layerTexturesDirty = true;
        }
    }

    public void UploadTerrainLayerPbrTextures(string? baseColorPath, string? normalPath, string? roughnessPath, string? aoPath, string? heightPath)
        => UploadTerrainLayerPbrTextures(baseColorPath, normalPath, roughnessPath, aoPath, heightPath, null, null, null, null);

    public void UploadTerrainSecondaryLayerTextures(int slotIndex, ObjectPbrTextureSet? textures)
    {
        int idx = slotIndex - 1;
        if ((uint)idx >= D3D12TerrainMultiLayerPool.MaxSecondarySlots) return;
        lock (_stateLock)
        {
            _pendingSecondaryLayers[idx] = textures;
            _secondaryLayerDirty[idx] = true;
        }
    }

    public void UploadTerrainCurvatureMap(byte[] rgbaCurvature, int size)
    {
        if (rgbaCurvature is null || rgbaCurvature.Length < size * size * 4 || size <= 0) return;
        lock (_stateLock)
        {
            _pendingCurvatureRgba = rgbaCurvature;
            _pendingCurvatureSize = size;
            _curvatureDirty = true;
        }
    }

    public TerrainVramDiagnostics GetTerrainVramDiagnostics()
    {
        long budgetBytes = (long)(_context.DedicatedVramMb * 1024UL * 1024UL * 70UL / 100UL);
        return new TerrainVramDiagnostics(
            _terrainMaterials.EstimatedVramBytes,
            _terrainMultiLayerPool.TotalVramBytes,
            _objectMaterials.TotalEstimatedVramBytes,
            _terrainMultiLayerPool.ActiveLayerCount,
            _terrainMultiLayerPool.CacheHitCount + _objectMaterials.CacheHitCount,
            _objectMaterials.LoadedCount,
            budgetBytes);
    }

    public void SetEditorOverlayLines(IReadOnlyList<EditorOverlayLineVertex> lines)
    {
        lock (_stateLock) { _overlayLines = lines.ToList(); }
    }

    public void SetCamera(Matrix4x4 viewMatrix, Matrix4x4 projectionMatrix, Vector3 cameraPosition)
    {
        lock (_stateLock)
        {
            _viewMatrix = viewMatrix;
            _projMatrix = projectionMatrix;
            _cameraPosition = cameraPosition;
            // Extract FOV from projection M22 = 1 / tan(fov/2)
            if (projectionMatrix.M22 > 0.01f)
            {
                _cameraFovRad = 2f * MathF.Atan(1f / projectionMatrix.M22);
            }
        }
    }

    public void UpdateRenderSettings(RenderSettings settings)
    {
        lock (_stateLock) { _settings = settings; }
    }

    public void UploadBakedProbes(IReadOnlyList<GpuProbeData> probes)
    {
        lock (_stateLock)
        {
            _pendingProbes = probes.Take(MaxProbes).ToList();
            _probesDirty = true;
        }
    }

    public void UploadLightmapAtlas(GpuLightmapData? lightmap)
    {
        lock (_stateLock)
        {
            _pendingLightmap = lightmap;
            _lightmapDirty = true;
        }
    }

    public void RequestThumbnailCapture(string outputPngPath, int targetWidth = 640, int targetHeight = 360, Action<bool, string?>? onCompleted = null)
    {
        _pendingThumbnails.Enqueue(new PendingThumbnailRequest(outputPngPath, targetWidth, targetHeight, onCompleted));
    }

    public void RequestNativeCapture(string outputPngPath, int width, int height, Action<bool, string?>? onCompleted = null)
    {
        if (string.IsNullOrWhiteSpace(outputPngPath)) throw new ArgumentException("Caminho de saída obrigatório.", nameof(outputPngPath));
        if (width is not (1280 or 1920 or 2560 or 3840) || height is not (720 or 1080 or 1440 or 2160) || width * 9 != height * 16)
            throw new ArgumentOutOfRangeException(nameof(width), "Resolução permitida: 1280×720, 1920×1080, 2560×1440 ou 3840×2160.");
        _pendingNativeCaptures.Enqueue(new PendingNativeCaptureRequest(outputPngPath, width, height, onCompleted));
    }

    public nint GetSwapChainHandle() => _swapChain.NativeSwapChain.NativePointer;

    public unsafe RenderTelemetry RenderFrame()
    {
        if (!IsInitialized) return new RenderTelemetry { DeviceHealthy = false };

        var cpuSw = Stopwatch.StartNew();
        double now = _clock.Elapsed.TotalSeconds;
        double dt = Math.Max(now - _lastFrameSeconds, 0.0001);
        _lastFrameSeconds = now;

        double instMs = dt * 1000.0;
        double instFps = 1.0 / dt;
        _smoothedFps = _smoothedFps <= 0 ? instFps : _smoothedFps * 0.92 + instFps * 0.08;
        _smoothedFrameMs = _smoothedFrameMs <= 0 ? instMs : _smoothedFrameMs * 0.92 + instMs * 0.08;

        _recentFrameMs[_recentFrameIdx] = instMs;
        _recentFrameIdx = (_recentFrameIdx + 1) % _recentFrameMs.Length;
        if (_recentFrameCount < _recentFrameMs.Length) _recentFrameCount++;

        int resizeW = 0, resizeH = 0;
        PendingNativeCaptureRequest? nativeCapture = null;
        int restoreWidth = 0, restoreHeight = 0;
        List<SceneRenderable> renderables;
        List<GpuFogVolumeData> fogVolumes;
        List<EditorOverlayLineVertex> overlayLines;
        Matrix4x4 view, proj;
        Vector3 camPos;
        float fovRad;
        RenderSettings settings;
        bool probesDirty, lightmapDirty, terrainHeightDirty, weightDirty, layerTexDirty;
        List<GpuProbeData> pendingProbes;
        GpuLightmapData? pendingLightmap;
        float[]? pendingTerrainGrid;
        float ptMinX, ptMinZ, ptW, ptL;
        byte[]? pendingWeight;
        int pendingWeightSz;
        (string? bc, string? n, string? r, string? ao, string? h, string? m, string? e, string? cc, string? ccr,
            string? meso, string? regional, string? macro, string? mesoNormal)? pendingLayerTex;
        ObjectPbrTextureSet? sLayer1 = null, sLayer2 = null, sLayer3 = null, sLayer4 = null;
        bool sDirty1 = false, sDirty2 = false, sDirty3 = false, sDirty4 = false;
        byte[]? pendingCurvature = null;
        int pendingCurvatureSz = 0;
        bool curvatureDirty = false;

        lock (_stateLock)
        {
            if (_pendingNativeCaptures.TryDequeue(out nativeCapture))
            {
                restoreWidth = _pendingResizeWidth > 0 ? _pendingResizeWidth : _swapChain.Width;
                restoreHeight = _pendingResizeHeight > 0 ? _pendingResizeHeight : _swapChain.Height;
                resizeW = nativeCapture.Width;
                resizeH = nativeCapture.Height;
                _pendingResizeWidth = 0;
                _pendingResizeHeight = 0;
            }
            if (_pendingResizeWidth > 0 && _pendingResizeHeight > 0)
            {
                resizeW = _pendingResizeWidth;
                resizeH = _pendingResizeHeight;
                _pendingResizeWidth = 0;
                _pendingResizeHeight = 0;
            }
            renderables = _renderables;
            fogVolumes = _fogVolumes;
            overlayLines = _overlayLines;
            view = _viewMatrix;
            proj = _projMatrix;
            camPos = _cameraPosition;
            fovRad = _cameraFovRad;
            settings = _settings;

            probesDirty = _probesDirty;
            pendingProbes = _pendingProbes;
            _probesDirty = false;

            lightmapDirty = _lightmapDirty;
            pendingLightmap = _pendingLightmap;
            _lightmapDirty = false;

            terrainHeightDirty = _terrainHeightDirty;
            pendingTerrainGrid = _pendingTerrainHeightGrid;
            ptMinX = _pendingTerrainMinX;
            ptMinZ = _pendingTerrainMinZ;
            ptW = _pendingTerrainW;
            ptL = _pendingTerrainL;
            _terrainHeightDirty = false;

            weightDirty = _weightDirty;
            pendingWeight = _pendingWeightRgba;
            pendingWeightSz = _pendingWeightSize;
            _weightDirty = false;

            layerTexDirty = _layerTexturesDirty;
            pendingLayerTex = _pendingLayerTextures;
            _layerTexturesDirty = false;

            if (_secondaryLayerDirty[0]) { sDirty1 = true; sLayer1 = _pendingSecondaryLayers[0]; _secondaryLayerDirty[0] = false; }
            if (_secondaryLayerDirty[1]) { sDirty2 = true; sLayer2 = _pendingSecondaryLayers[1]; _secondaryLayerDirty[1] = false; }
            if (_secondaryLayerDirty[2]) { sDirty3 = true; sLayer3 = _pendingSecondaryLayers[2]; _secondaryLayerDirty[2] = false; }
            if (_secondaryLayerDirty[3]) { sDirty4 = true; sLayer4 = _pendingSecondaryLayers[3]; _secondaryLayerDirty[3] = false; }

            curvatureDirty = _curvatureDirty;
            pendingCurvature = _pendingCurvatureRgba;
            pendingCurvatureSz = _pendingCurvatureSize;
            _curvatureDirty = false;
        }

        if (resizeW > 0 && resizeH > 0)
        {
            WaitForGpu();
            if (nativeCapture is null && (resizeW != _swapChain.Width || resizeH != _swapChain.Height))
            {
                _swapChain.Resize(resizeW, resizeH);
            }
            int targetW = nativeCapture is not null ? nativeCapture.Width : _swapChain.Width;
            int targetH = nativeCapture is not null ? nativeCapture.Height : _swapChain.Height;
            if (nativeCapture is not null)
            {
                EnsureOffscreenCaptureTarget(targetW, targetH);
            }
            if (targetW != _rtWidth || targetH != _rtHeight || settings.AmbientOcclusion.HalfResolution != _aoHalfRes)
            {
                CreateViewportRenderTargets(targetW, targetH, settings.AmbientOcclusion.HalfResolution);
                _clouds.EnsureViewportResources(_rtWidth, _rtHeight, settings.VolumetricClouds.RenderResolution);
                _clouds.BindViewportSrvs(_sceneDepth!, _hdrPreCloudCopy!);
                _volumetrics.BindViewportSrvs(_hdrPreCloudCopy!, _sceneDepth!);
                _volumetrics.InvalidateHistory();
                _bloom.EnsureResources(_rtWidth, _rtHeight, _hdrColor!);
            }
        }
        else if (nativeCapture is null && (_rtWidth != _swapChain.Width || _rtHeight != _swapChain.Height))
        {
            WaitForGpu();
            CreateViewportRenderTargets(_swapChain.Width, _swapChain.Height, settings.AmbientOcclusion.HalfResolution);
            _clouds.EnsureViewportResources(_rtWidth, _rtHeight, settings.VolumetricClouds.RenderResolution);
            _clouds.BindViewportSrvs(_sceneDepth!, _hdrPreCloudCopy!);
            _volumetrics.BindViewportSrvs(_hdrPreCloudCopy!, _sceneDepth!);
            _volumetrics.InvalidateHistory();
            _bloom.EnsureResources(_rtWidth, _rtHeight, _hdrColor!);
        }

        if (nativeCapture is not null)
        {
            float captureAspect = (float)nativeCapture.Width / Math.Max(nativeCapture.Height, 1);
            if (proj.M22 > 0.01f) proj.M11 = proj.M22 / captureAspect;
        }
        else if (settings.AmbientOcclusion.HalfResolution != _aoHalfRes)
        {
            WaitForGpu();
            CreateViewportRenderTargets(_swapChain.Width, _swapChain.Height, settings.AmbientOcclusion.HalfResolution);
            _clouds.EnsureViewportResources(_rtWidth, _rtHeight, settings.VolumetricClouds.RenderResolution);
            _clouds.BindViewportSrvs(_sceneDepth!, _hdrPreCloudCopy!);
            _volumetrics.BindViewportSrvs(_hdrPreCloudCopy!, _sceneDepth!);
            _bloom.EnsureResources(_rtWidth, _rtHeight, _hdrColor!);
        }

        if (settings.VolumetricClouds.RenderResolution != _clouds.CloudWidth switch
        {
            _ when _rtWidth / 4 == _clouds.CloudWidth => CloudRenderResolution.Quarter,
            _ when _rtWidth / 2 == _clouds.CloudWidth => CloudRenderResolution.Half,
            _ when _rtWidth == _clouds.CloudWidth => CloudRenderResolution.Full,
            _ => settings.VolumetricClouds.RenderResolution
        })
        {
            WaitForGpu();
            _clouds.EnsureViewportResources(_rtWidth, _rtHeight, settings.VolumetricClouds.RenderResolution);
        }

        int reqFroxelW = Math.Clamp(settings.VolumetricLighting.FroxelWidth, 48, 320);
        int reqFroxelH = Math.Clamp(settings.VolumetricLighting.FroxelHeight, 32, 180);
        int reqFroxelD = Math.Clamp(settings.VolumetricLighting.DepthSlices, 24, 128);
        if ((reqFroxelW, reqFroxelH, reqFroxelD) != _volumetrics.FroxelResolution)
        {
            WaitForGpu();
            _volumetrics.EnsureFroxelResources(reqFroxelW, reqFroxelH, reqFroxelD);
        }

        int desiredCloudShadowRes = Math.Clamp(settings.VolumetricClouds.ShadowResolution, 256, 2048);
        _clouds.EnsureCloudShadowResolution(desiredCloudShadowRes);

        int desiredShadowRes = Math.Clamp(settings.Sun.ShadowResolution, 512, 4096);
        if (desiredShadowRes != _currentShadowRes)
        {
            WaitForGpu();
            CreateShadowCascadeResources(desiredShadowRes);
        }
        _volumetrics.BindSharedResources(_shadowCascades!, _clouds.CloudShadowMap!);

        if (settings.VSync && nativeCapture is null)
        {
            _swapChain.WaitForNextFrameReady(100);
        }

        int frameIndex = _swapChain.CurrentBackBufferIndex;
        WaitForFenceValue(_frameFenceValues[frameIndex]);
        if (_deferredStaging[frameIndex].Count > 0)
        {
            foreach (var oldRes in _deferredStaging[frameIndex]) oldRes.Dispose();
            _deferredStaging[frameIndex].Clear();
        }
        long currentFrameNumber = _renderedFrameCounter++;
        _profiler.BeginFrame(frameIndex, currentFrameNumber);

        // Read auto-exposure result from completed frame
        ReadCompletedMetering(frameIndex, (float)dt, settings.PostProcessing);

        var allocator = _frameAllocators[frameIndex];
        allocator.Reset();
        _commandList.Reset(allocator, null);
        _commandList.SetDescriptorHeaps(_srvUavHeap);

        _frameStagingScratch.Clear();
        var stagingToDispose = _frameStagingScratch;
        ProcessPendingMeshes(stagingToDispose);

        if (probesDirty) UploadProbesNow(pendingProbes);
        else if (!_probesReadable) EnsureEmptyProbesReadable();
        if (lightmapDirty) UploadLightmapNow(pendingLightmap, stagingToDispose);
        if (terrainHeightDirty) _volumetrics.UploadTerrainHeightfield(_commandList, pendingTerrainGrid, ptMinX, ptMinZ, ptW, ptL);
        if (weightDirty && pendingWeight is not null) _terrainMaterials.UploadWeightMap(_context.Device, _commandList, pendingWeight, pendingWeightSz, GetSrvUavCpuHandle, stagingToDispose);
        if (curvatureDirty && pendingCurvature is not null)
        {
            _terrainMultiLayerPool.UploadCurvatureMap(_context.Device, _commandList, pendingCurvature, pendingCurvatureSz, GetSrvUavCpuHandle, stagingToDispose);
            _uploadedCurvatureSize = pendingCurvatureSz;
        }
        if (layerTexDirty && pendingLayerTex is { } lt)
            _terrainMaterials.UploadPbrLayerTextures(_context.Device, _commandList, lt.bc, lt.n, lt.r, lt.ao, lt.h, lt.m, lt.e,
                lt.cc, lt.ccr, lt.meso, lt.regional, lt.macro, lt.mesoNormal, GetSrvUavCpuHandle, stagingToDispose);
        if (sDirty1) _terrainMultiLayerPool.UploadSecondaryLayer(_context.Device, _commandList, 1, sLayer1, GetSrvUavCpuHandle, stagingToDispose);
        if (sDirty2) _terrainMultiLayerPool.UploadSecondaryLayer(_context.Device, _commandList, 2, sLayer2, GetSrvUavCpuHandle, stagingToDispose);
        if (sDirty3) _terrainMultiLayerPool.UploadSecondaryLayer(_context.Device, _commandList, 3, sLayer3, GetSrvUavCpuHandle, stagingToDispose);
        if (sDirty4) _terrainMultiLayerPool.UploadSecondaryLayer(_context.Device, _commandList, 4, sLayer4, GetSrvUavCpuHandle, stagingToDispose);
        if (sDirty1 || sDirty2 || sDirty3 || sDirty4)
        {
            string LayerId(ObjectPbrTextureSet? layer) => layer?.MaterialId ?? "(vazio)";
            EngineLogger.Info("D3D12", $"Terrain secondary upload: slot1={LayerId(sLayer1)}, slot2={LayerId(sLayer2)}, slot3={LayerId(sLayer3)}, slot4={LayerId(sLayer4)}, active={_terrainMultiLayerPool.ActiveLayerCount}");
        }

        // Enqueue and upload any independent 3D object/submesh PBR texture sets
        foreach (var r in renderables)
        {
            if (r.Material.ObjectTextures is not null)
                _objectMaterials.ResolveOrQueue(r.Material.ObjectTextures);
            if (r.SubmeshMaterials is not null)
            {
                foreach (var sm in r.SubmeshMaterials.Values)
                    if (sm.ObjectTextures is not null)
                        _objectMaterials.ResolveOrQueue(sm.ObjectTextures);
            }
            if (_meshes.TryGetValue(r.MeshId, out var rMesh) && rMesh.Submeshes is not null)
            {
                foreach (var sub in rMesh.Submeshes)
                    if (sub.DefaultMaterial?.ObjectTextures is not null)
                        _objectMaterials.ResolveOrQueue(sub.DefaultMaterial.ObjectTextures);
            }
        }
        _objectMaterials.UploadDirty(_context.Device, _commandList, GetSrvUavCpuHandle, stagingToDispose);

        // CB allocation cursor for this frame
        int frameCbBase = frameIndex * PerFrameCbStride;
        int cbCursor = 0;
        ulong AllocCb<T>(in T data, Vector4[]? plants=null) where T : unmanaged
        {
            int offset = frameCbBase + cbCursor;
            int alignedSize = (sizeof(T) + 255) & ~255;
            
            if(plants!=null) alignedSize=256+((plants.Length*16+255)&~255);
            if(cbCursor+alignedSize>PerFrameCbStride) throw new InvalidOperationException("Frame CB capacity");
            fixed (T* pSrc = &data)
            {
                Buffer.MemoryCopy(pSrc, _cbMapped + offset, alignedSize, sizeof(T));
            }
            if(plants!=null){
                var dst=_cbMapped+offset;
                ((float*)dst)[15]=-1;
                ((float*)dst)[3]=(float)now;
                plants.CopyTo(new Span<Vector4>(dst+256,plants.Length));
            }
            cbCursor += alignedSize;
            return _cbUpload.GPUVirtualAddress + (ulong)offset;
        }

        // Build Atmosphere CB
        var atmo = settings.Atmosphere;
        var sun = settings.Sun;
        Vector3 dirToSun = sun.GetDirectionToSun();
        Vector3 sunLinearRgb = SunSettings.KelvinToLinearRgb(sun.TemperatureKelvin);
        // 1 HDR unit = 1000 lux
        Vector3 sunColorIntensity = sunLinearRgb * (sun.IntensityLux * 0.001f);

        var atmoCb = new AtmosphereParamsCbData
        {
            RayleighScattering = atmo.RayleighScattering,
            RayleighDensityKm = atmo.RayleighDensityKm,
            MieScattering = atmo.MieScattering,
            MieAbsorption = atmo.MieAbsorption,
            MieAnisotropy = atmo.MieAnisotropy,
            AtmosphereHeightKm = atmo.AtmosphereHeightKm,
            OzoneAbsorption = atmo.OzoneAbsorption,
            SkyIntensity = atmo.SkyIntensity,
            GroundAlbedo = atmo.GroundAlbedo,
            AerialPerspective = atmo.AerialPerspective,
            SunDirToSky = dirToSun,
            SunAngularDiameterRad = CoordinateSystem.DegreesToRadians(sun.AngularDiameterDegrees),
            SunIlluminance = sunColorIntensity * 0.22f,
            AtmoQuality = atmo.SkyQuality
        };
        ulong atmoCbAddr = AllocCb(in atmoCb);

        // Pass 0: Atmospheric LUTs (only when dirty)
        if (_atmosphere.NeedsUpdate(atmo, sun))
        {
            int pAtmo = _profiler.BeginPass(_commandList, frameIndex, "Atmosfera LUTs");
            _atmosphere.DispatchLutUpdates(_commandList, atmoCbAddr, GetSrvUavGpuHandle(10), GetSrvUavGpuHandle(16));
            _profiler.EndPass(_commandList, frameIndex, pAtmo);
        }
        else
        {
            _atmosphere.EnsureSkyShReadable(_commandList, atmoCbAddr, GetSrvUavGpuHandle(10), GetSrvUavGpuHandle(16));
        }

        // Camera matrices & Cloud CB
        var viewProj = view * proj;
        Matrix4x4.Invert(viewProj, out var invViewProj);
        if (!_hasPrevCamPos || Vector3.DistanceSquared(camPos, _prevCamPosForClouds) > 150f * 150f)
        {
            _clouds.InvalidateHistory();
            _volumetrics.InvalidateHistory();
        }
        _prevCamPosForClouds = camPos;
        _hasPrevCamPos = true;

        var clouds = settings.VolumetricClouds;
        bool runClouds = (clouds.Enabled && atmo.Enabled && clouds.Coverage > 0.001f) || ((int)settings.DebugView >= 14 && (int)settings.DebugView <= 25);
        var vol = settings.VolumetricLighting;
        _fogSystem.UploadVolumesAndOverlays(_commandList, fogVolumes, camPos, overlayLines);
        bool runVolumetrics = (vol.Enabled && atmo.Enabled) || _fogSystem.ActiveFogVolumeCount > 0 || ((int)settings.DebugView >= 26 && (int)settings.DebugView <= 55);

        // Pass 0.5: Procedural 3D/2D Cloud Noise Generation (only when Seed / Weather changes)
        _clouds.DispatchProceduralNoiseIfNeeded(_commandList, clouds, cb => AllocCb(in cb));

        var cloudCb = _clouds.BuildConstantBuffer(viewProj, invViewProj, camPos, now, dirToSun, sunColorIntensity, settings);
        ulong cloudCbAddr = AllocCb(in cloudCb);

        // Pass 0.75: Cloud Shadow Map (amortized update rate)
        if (clouds.Enabled && clouds.CloudShadowsEnabled && atmo.Enabled && sun.Enabled)
        {
            int pCloudSh = _profiler.BeginPass(_commandList, frameIndex, "Sombras das Nuvens");
            _clouds.DispatchCloudShadowMapIfDue(_commandList, cloudCbAddr, clouds);
            _profiler.EndPass(_commandList, frameIndex, pCloudSh);
        }
        else if ((int)settings.DebugView == 21)
        {
            _clouds.DispatchCloudShadowMapIfDue(_commandList, cloudCbAddr, clouds);
        }

        // Compute Cascaded Shadow Map matrices
        var cascadeVps = new Matrix4x4[4];
        float aspect = (float)_rtWidth / Math.Max(_rtHeight, 1);
        CascadeShadowHelper.ComputeCascades(
            view, fovRad, aspect, _cameraNear,
            sun.ShadowDistance, sun.CascadeCount, sun.CascadeSplitLambda, _currentShadowRes,
            dirToSun, cascadeVps, out var cascadeSplits);

        // Pass 1: Cascaded Shadow Maps
        int cascadeCount = Math.Clamp(sun.CascadeCount, 1, 4);
        if (sun.Enabled && sun.CastShadows && settings.DebugView != DebugViewMode.Unlit)
        {
            int pShadow = _profiler.BeginPass(_commandList, frameIndex, "Sombras CSM");
            _commandList.ResourceBarrierTransition(_shadowCascades!, ResourceStates.PixelShaderResource, ResourceStates.DepthWrite);
            _commandList.SetGraphicsRootSignature(_shadowRootSig);
            _commandList.SetPipelineState(_shadowPso);
            _commandList.RSSetViewport(new Viewport(0, 0, _currentShadowRes, _currentShadowRes, 0f, 1f));
            _commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, _currentShadowRes, _currentShadowRes));
            _commandList.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);

            for (int c = 0; c < cascadeCount; c++)
            {
                var dsv = GetDsvHandle(1 + c);
                _commandList.ClearDepthStencilView(dsv, ClearFlags.Depth, 1f, 0);
                _commandList.OMSetRenderTargets(Array.Empty<CpuDescriptorHandle>(), dsv);

                var sFrame = new ShadowFrameCbData
                {
                    LightViewProj = cascadeVps[c],
                    LightDir = -dirToSun,
                    NormalBias = sun.NormalBias * (1f + c * 0.5f)
                };
                _commandList.SetGraphicsRootConstantBufferView(0, AllocCb(in sFrame));

                bool shadowReverseCull = false;
                Vector4[] shadowInstances=new Vector4[512];
                foreach (var item in renderables)
                {
                    if (!item.Visible || !item.Material.CastShadows) continue;
                    if (!_meshes.TryGetValue(item.MeshId, out var mesh) || mesh.IndexCount == 0) continue;

                    if(item.Material.IsTerrainChunk && mesh.Outside(item.WorldMatrix*cascadeVps[c],1f)) continue;
                    MeshTangentGenerator.ComputeNormalMatrixRows(item.WorldMatrix, out var sn0, out var sn1, out var sn2, out float sSign);
                    bool wantReverse = sSign < 0f;
                    if (wantReverse != shadowReverseCull)
                    {
                        shadowReverseCull = wantReverse;
                        _commandList.SetPipelineState(wantReverse ? _shadowReverseCullPso : _shadowPso);
                    }
                    var casters=item.Plants;
                    if(casters is {Length:>0} && item.MeshId.StartsWith("mega",StringComparison.Ordinal)){
                        // Sphere about pivot encloses any rotation, lean and the wind offset.
                        float radius=(mesh.Center.Length()+mesh.Extent.Length())*1.08f;
                        var m=cascadeVps[c];
                        float sx=new Vector3(m.M11,m.M21,m.M31).Length();
                        float sy=new Vector3(m.M12,m.M22,m.M32).Length();
                        int count=0;
                        for(int j=0;j<casters.Length;j+=2){
                            var p=casters[j];
                            var clip=Vector4.Transform(new Vector4(p.X,p.Y,p.Z,1),m);
                            float reach=radius*p.W+1;
                            if(Math.Abs(clip.X)>clip.W+reach*sx || Math.Abs(clip.Y)>clip.W+reach*sy)continue;
                            shadowInstances[count++]=p;shadowInstances[count++]=casters[j+1];
                        }
                        if(count==0)continue;
                        if(count<casters.Length)casters=shadowInstances[..count];
                    }
                    var sObj = new ShadowObjectCbData
                    {
                        World = item.WorldMatrix,
                        NormalMatrixRow0 = sn0,
                        NormalMatrixRow1 = sn1,
                        NormalMatrixRow2 = sn2
                    };
                    _commandList.SetGraphicsRootConstantBufferView(1, AllocCb(in sObj,casters));
                    _commandList.IASetVertexBuffers(0, mesh.VertexBufferView);
                    _commandList.IASetIndexBuffer(mesh.IndexBufferView);
                    _commandList.DrawIndexedInstanced((uint)mesh.IndexCount, (uint)(casters?.Length/2??1), 0, 0, 0);
                }
            }

            _commandList.ResourceBarrierTransition(_shadowCascades!, ResourceStates.DepthWrite, ResourceStates.PixelShaderResource);
            _profiler.EndPass(_commandList, frameIndex, pShadow);
        }

        // Pass 2: Normal + Depth Prepass
        int pPrepass = _profiler.BeginPass(_commandList, frameIndex, "Prepass Depth/Normal");
        _commandList.ResourceBarrierTransition(_normalBuffer!, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);

        var depthDsv = GetDsvHandle(0);
        var normalRtv = GetRtvHandle(0);
        _commandList.ClearDepthStencilView(depthDsv, ClearFlags.Depth, 1f, 0);
        _commandList.ClearRenderTargetView(normalRtv, new Color4(0.5f, 1f, 0.5f, 0.5f));
        _commandList.OMSetRenderTargets(normalRtv, depthDsv);
        _commandList.RSSetViewport(new Viewport(0, 0, _rtWidth, _rtHeight, 0f, 1f));
        _commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, _rtWidth, _rtHeight));

        _commandList.SetGraphicsRootSignature(_prepassRootSig);
        _commandList.SetPipelineState(_prepassPso);
        _commandList.SetGraphicsRootConstantBufferView(0, AllocCb(new NormalPrepassFrameCbData { ViewProj = viewProj }));
        _commandList.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);

        bool prepassReverseCull = false;
        foreach (var item in renderables)
        {
            if (!item.Visible) continue;
            if (!_meshes.TryGetValue(item.MeshId, out var mesh) || mesh.IndexCount == 0) continue;

            if(item.Material.IsTerrainChunk && mesh.Outside(item.WorldMatrix*viewProj,.1f)) continue;
            MeshTangentGenerator.ComputeNormalMatrixRows(item.WorldMatrix, out var pn0, out var pn1, out var pn2, out float pSign);
            bool wantReverse = pSign < 0f;
            if (wantReverse != prepassReverseCull)
            {
                prepassReverseCull = wantReverse;
                _commandList.SetPipelineState(wantReverse ? _prepassReverseCullPso : _prepassPso);
            }
            _commandList.SetGraphicsRootConstantBufferView(1, AllocCb(new NormalPrepassObjectCbData
            {
                World = item.WorldMatrix,
                RoughnessPad = new Vector4(item.Material.Roughness, 0, 0, 0),
                NormalMatrixRow0 = pn0,
                NormalMatrixRow1 = pn1,
                NormalMatrixRow2 = pn2
            },item.Plants));
            _commandList.IASetVertexBuffers(0, mesh.VertexBufferView);
            _commandList.IASetIndexBuffer(mesh.IndexBufferView);
            _commandList.DrawIndexedInstanced((uint)mesh.IndexCount, (uint)(item.Plants?.Length/2??1), 0, 0, 0);
        }

        _commandList.ResourceBarrierTransition(_normalBuffer!, ResourceStates.RenderTarget, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
        _commandList.ResourceBarrierTransition(_sceneDepth!, ResourceStates.DepthWrite, ResourceStates.DepthRead | ResourceStates.PixelShaderResource);
        _profiler.EndPass(_commandList, frameIndex, pPrepass);

        // Pass 3: Ambient Occlusion (Off / SSAO / GTAO + Bilateral Blur)
        var aoSettings = settings.AmbientOcclusion;
        int aoW = _aoHalfRes ? Math.Max(32, _rtWidth / 2) : _rtWidth;
        int aoH = _aoHalfRes ? Math.Max(32, _rtHeight / 2) : _rtHeight;

        int pAo = _profiler.BeginPass(_commandList, frameIndex, "Oclusão Ambiental");
        if (aoSettings.Mode == AmbientOcclusionMode.Off)
        {
            _commandList.ResourceBarrierTransition(_aoBlur!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            _commandList.ClearRenderTargetView(GetRtvHandle(2), new Color4(1f, 1f, 1f, 1f));
            _commandList.ResourceBarrierTransition(_aoBlur!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }
        else
        {
            Matrix4x4.Invert(proj, out var invProj);
            var aoCb = new AoParamsCbData
            {
                InvProj = invProj,
                View = view,
                Proj = proj,
                InvResolution = new Vector2(1f / aoW, 1f / aoH),
                Radius = aoSettings.Radius,
                Intensity = aoSettings.Intensity,
                Falloff = aoSettings.Falloff,
                Bias = aoSettings.Bias,
                Mode = (int)aoSettings.Mode,
                Time = (float)now
            };
            ulong aoCbAddr = AllocCb(in aoCb);

            _commandList.RSSetViewport(new Viewport(0, 0, aoW, aoH, 0f, 1f));
            _commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, aoW, aoH));
            _commandList.SetGraphicsRootSignature(_aoRootSig);
            _commandList.SetGraphicsRootConstantBufferView(0, aoCbAddr);
            _commandList.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);

            // Raw AO
            _commandList.ResourceBarrierTransition(_aoRaw!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            _commandList.OMSetRenderTargets(GetRtvHandle(1));
            _commandList.SetPipelineState(_aoRawPso);
            _commandList.SetGraphicsRootDescriptorTable(1, GetSrvUavGpuHandle(20));
            _commandList.SetGraphicsRootDescriptorTable(2, GetSrvUavGpuHandle(23));
            _commandList.DrawInstanced(3, 1, 0, 0);
            _commandList.ResourceBarrierTransition(_aoRaw!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);

            // Bilateral Blur
            _commandList.ResourceBarrierTransition(_aoBlur!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
            _commandList.OMSetRenderTargets(GetRtvHandle(2));
            _commandList.SetPipelineState(_aoBlurPso);
            _commandList.SetGraphicsRootDescriptorTable(1, GetSrvUavGpuHandle(20));
            _commandList.SetGraphicsRootDescriptorTable(2, GetSrvUavGpuHandle(22));
            _commandList.DrawInstanced(3, 1, 0, 0);
            _commandList.ResourceBarrierTransition(_aoBlur!, ResourceStates.RenderTarget, ResourceStates.PixelShaderResource);
        }
        _profiler.EndPass(_commandList, frameIndex, pAo);

        // Pass 4: Main HDR PBR Lighting Pass
        int pLit = _profiler.BeginPass(_commandList, frameIndex, "Iluminação HDR PBR");
        _commandList.ResourceBarrierTransition(_hdrColor!, ResourceStates.PixelShaderResource, ResourceStates.RenderTarget);
        var hdrRtv = GetRtvHandle(3);
        _commandList.ClearRenderTargetView(hdrRtv, new Color4(0f, 0f, 0f, 1f));
        _commandList.OMSetRenderTargets(hdrRtv, depthDsv);
        _commandList.RSSetViewport(new Viewport(0, 0, _rtWidth, _rtHeight, 0f, 1f));
        _commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, _rtWidth, _rtHeight));

        Matrix4x4.Invert(proj, out var invProjLit);
        var gi = settings.GlobalIllumination;
        var litFrameCb = new LitFrameCbData
        {
            ViewProj = viewProj,
            View = view,
            Proj = proj,
            InvProj = invProjLit,
            CascadeViewProj0 = cascadeVps[0],
            CascadeViewProj1 = cascadeVps[1],
            CascadeViewProj2 = cascadeVps[2],
            CascadeViewProj3 = cascadeVps[3],
            CascadeSplits = cascadeSplits,
            CameraPos = camPos,
            Time = (float)now,
            SunDirToSky = dirToSun,
            SunEnabled = sun.Enabled ? 1 : 0,
            SunColorIntensity = sunColorIntensity,
            CastShadows = sun.CastShadows ? 1 : 0,
            ShadowBias = sun.ShadowBias,
            NormalBias = sun.NormalBias,
            ShadowStrength = sun.ShadowStrength,
            ShadowSoftness = sun.ShadowSoftness,
            ShadowDistance = sun.ShadowDistance,
            CascadeCount = cascadeCount,
            ShadowFilter = (int)sun.ShadowFilter,
            LightingMode = (int)sun.LightingMode,
            GiMode = (int)gi.Mode,
            DebugView = (int)settings.DebugView,
            ProbeCount = _probeCount,
            HasLightmap = _hasLightmap ? 1 : 0,
            ViewportSize = new Vector2(_rtWidth, _rtHeight),
            IndirectIntensity = sun.IndirectLightingIntensity,
            SkyIrradianceIntensity = gi.SkyIrradianceIntensity,
            SsgiIntensity = gi.SsgiIntensity,
            SsgiDistance = gi.SsgiDistance,
            BounceIntensity = gi.BounceIntensity,
            AtmoEnabled = atmo.Enabled ? 1 : 0,
            CloudShadowDist = clouds.ShadowDistanceMeters,
            CloudCoverage = (clouds.Enabled && clouds.CloudShadowsEnabled && sun.Enabled && atmo.Enabled) ? clouds.Coverage : 0f,
            CloudShadowIntensity = clouds.ShadowIntensity,
            TerrainBrushHitValid = settings.TerrainBrushHitValid ? 1 : 0,
            TerrainBrushWorldPos = settings.TerrainBrushWorldPos,
            TerrainBrushRadius = settings.TerrainBrushRadius,
            TerrainWorldRectXZ = settings.TerrainWorldRectXZ,
            TerrainDirtyWorldRectXZ = settings.TerrainDirtyWorldRectXZ,
            TerrainHeightRange = settings.TerrainHeightRange,
            HasPaintedPbrLayer = settings.HasPaintedPbrLayer ? 1 : 0,
            Layer1BaseColorStrength = settings.Layer1BaseColorStrength,
            Layer1Tint = settings.Layer1Tint,
            Layer1RoughnessScale = settings.Layer1RoughnessScale,
            Layer1Metallic = settings.Layer1Metallic,
            Layer1AoStrength = settings.Layer1AoStrength,
            Layer1NormalStrength = settings.Layer1NormalStrength,
            Layer1HeightStrength = settings.Layer1HeightStrength,
            Layer1ParallaxStrength = settings.Layer1ParallaxStrength,
            Layer1PhysicalSizeMeters = Math.Max(settings.Layer1PhysicalSizeMeters, 0.25f),
            Layer1ScaleX = Math.Max(settings.Layer1ScaleX, 0.05f),
            Layer1ScaleY = Math.Max(settings.Layer1ScaleY, 0.05f),
            Layer1RotationRad = CoordinateSystem.DegreesToRadians(settings.Layer1RotationDeg),
            Layer1OffsetX = settings.Layer1OffsetX,
            Layer1OffsetY = settings.Layer1OffsetY,
            Layer1TriplanarEnabled = settings.Layer1TriplanarEnabled ? 1 : 0,
            Layer1TriplanarSharpness = Math.Clamp(settings.Layer1TriplanarSharpness, 1f, 16f),
            Layer1AntiTilingEnabled = settings.Layer1AntiTilingEnabled ? 1 : 0,
            Layer1AntiTilingIntensity = Math.Clamp(settings.Layer1AntiTilingIntensity, 0f, 1f),
            Layer1StochasticBlend = Math.Clamp(settings.Layer1StochasticBlend, 0.05f, 1f),
            Layer1RandomRotation = settings.Layer1RandomRotation ? 1 : 0,
            Layer1MacroEnabled = settings.Layer1MacroEnabled ? 1 : 0,
            Layer1MacroStrength = Math.Clamp(settings.Layer1MacroStrength, 0f, 1f),
            Layer1MacroScaleMeters = Math.Max(settings.Layer1MacroScaleMeters, 4f),
            Layer1MicroStrength = Math.Clamp(settings.Layer1MicroStrength, 0f, 1f),
            Layer1PomSamples = Math.Clamp(settings.Layer1PomSamples, 0, 64),
            Layer1PomMaxDistMeters = Math.Max(settings.Layer1PomMaxDistMeters, 1f),
            Layer1Saturation = Math.Clamp(settings.Layer1Saturation, 0f, 2f),
            Layer1Contrast = Math.Clamp(settings.Layer1Contrast, 0.25f, 2.5f),
            Layer1MicroScaleMeters = Math.Clamp(settings.Layer1MicroScaleMeters, 0.08f, 4f),
            Layer1MediumScaleMeters = Math.Clamp(settings.Layer1MediumScaleMeters, 4f, 60f),
            Layer1MicroMaxDist = Math.Clamp(settings.Layer1MicroMaxDistMeters, 2f, 40f),
            Layer1NearFadeEnd = Math.Clamp(settings.Layer1NearFadeEndMeters, 10f, 160f),
            Layer1MediumFadeEnd = Math.Clamp(settings.Layer1MediumFadeEndMeters, 60f, 800f),
            Layer1DetailNormalStrength = Math.Clamp(settings.Layer1DetailNormalStrength, 0f, 2f),
            Layer1ContrastPreservation = Math.Clamp(settings.Layer1ContrastPreservation, 0f, 1f),
            Layer1DomainWarpStrength = Math.Clamp(settings.Layer1DomainWarpStrength, 0f, 1.5f),
            Layer1SlopeVariation = Math.Clamp(settings.Layer1SlopeVariation, 0f, 1.5f),
            Layer1MipBias = Math.Clamp(settings.Layer1MipBias, -1f, 1f),
            Layer1AnisotropicLevel = settings.Layer1AnisotropicLevel switch { <= 2 => 2, <= 4 => 4, <= 8 => 8, _ => 16 },
            Layer1PomSelfShadow = settings.Layer1PomSelfShadow ? 1 : 0,
            Layer1MacroMaterialStrength = Math.Clamp(settings.Layer1MacroMaterialStrength, 0f, 1.5f),
            Layer1MacroColorContrast = Math.Clamp(settings.Layer1MacroColorContrast, 0.5f, 2.5f),
            Layer1MacroNormalStrength = Math.Clamp(settings.Layer1MacroNormalStrength, 0f, 1.5f),
            Layer1SedimentVariation = Math.Clamp(settings.Layer1SedimentVariation, 0f, 1.5f),
            Layer1ErosionVariation = Math.Clamp(settings.Layer1ErosionVariation, 0f, 1.5f),
            Layer1MediumDetailStrength = Math.Clamp(settings.Layer1MediumDetailStrength, 0f, 1.5f),
            Layer1DistContrastPreservation = Math.Clamp(settings.Layer1DistContrastPreservation, 0f, 1.5f),
            Layer1RoughnessMin = Math.Clamp(settings.Layer1RoughnessMin, 0.05f, 0.99f),
            Layer1RoughnessMax = Math.Clamp(settings.Layer1RoughnessMax, 0.08f, 1.0f),
            Layer1SpecularStrength = Math.Clamp(settings.Layer1SpecularStrength, 0f, 1.5f),
            Layer1NormalVariance = Math.Clamp(settings.Layer1NormalVariance, 0f, 2.0f),
            Layer1MaterialLodBias = Math.Clamp(settings.Layer1MaterialLodBias, -2f, 2f),
            Layer1MesoNormalMaxDist = Math.Clamp(settings.Layer1MesoNormalMaxDist, 25f, 500f),
            Layer1MesoAlbedoAmplitude = Math.Clamp(settings.Layer1MesoAlbedoAmplitude, 0f, 0.35f),
            Layer1RegionalAlbedoAmplitude = Math.Clamp(settings.Layer1RegionalAlbedoAmplitude, 0f, 0.35f),
            Layer1MaterialMeanBaseColor = Vector3.Clamp(settings.Layer1MaterialMeanBaseColor, Vector3.Zero, Vector3.One),
            Layer1PhysicalTextureSize = Math.Max(settings.Layer1PhysicalSizeMeters, 0.01f),
            Layer1MaterialBaseColorStdDev = Vector3.Clamp(settings.Layer1MaterialBaseColorStdDev, new Vector3(0.01f), Vector3.One),
            Layer1TextureResolutionWidth = Math.Max(settings.Layer1MaterialTextureResolution.X, 1f),
            Layer1TextureResolutionHeight = Math.Max(settings.Layer1MaterialTextureResolution.Y, 1f),
            Layer1MaterialSeed = settings.Layer1MaterialSeed,
            Layer1MaterialCategory = settings.Layer1MaterialCategory,
            Layer1MaterialFlags = (settings.HasPaintedPbrLayer ? 1 : 0) |
                (settings.Layer1HasMetallicMap ? 2 : 0) |
                (settings.Layer1RandomOffset ? 4 : 0),
            Layer1HeightBlendStrength = Math.Clamp(settings.Layer1HeightBlendStrength, 0f, 1.5f),
            Layer1MultiLayerStrength = Math.Clamp(settings.Layer1MultiLayerStrength, 0f, 1.5f),
            Layer1SlopeDistributionStrength = Math.Clamp(settings.Layer1SlopeDistributionStrength, 0f, 1.5f),
            Layer1AltitudeDistributionStrength = Math.Clamp(settings.Layer1AltitudeDistributionStrength, 0f, 1.5f),
            Layer1AntiTilingQuality = Math.Clamp(settings.Layer1AntiTilingQuality, 0, 3),
            Layer1PomQuality = Math.Clamp(settings.Layer1PomQuality, 0, 3),
            CarLightLeft=settings.CarLightLeft,CarLightRight=settings.CarLightRight,CarBeam=settings.CarBeam
        };

        var terrainLayersCb = BuildTerrainLayersCbData(settings, _uploadedCurvatureSize);
        _commandList.SetGraphicsRootSignature(_litRootSig);
        int activeLitPsoState = 0; // 0=normal, 1=wireframe, 2=reverseCull
        int activeMaterialBaseSlot = 140;
        _commandList.SetPipelineState(_litPso);
        _commandList.SetGraphicsRootConstantBufferView(0, AllocCb(in litFrameCb));
        _commandList.SetGraphicsRootConstantBufferView(2, atmoCbAddr);
        _commandList.SetGraphicsRootDescriptorTable(3, GetSrvUavGpuHandle(0));
        _commandList.SetGraphicsRootDescriptorTable(4, GetSrvUavGpuHandle(140));
        _commandList.SetGraphicsRootConstantBufferView(5, AllocCb(in terrainLayersCb));
        _commandList.SetGraphicsRootDescriptorTable(6, GetSrvUavGpuHandle(D3D12TerrainMultiLayerPool.BaseDescriptorSlot));
        _commandList.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);

        int drawCalls = 0;
        int triCount = 0;
        int objCounter = 0;

        foreach (var item in renderables)
        {
            if (!item.Visible || objCounter >= MaxRenderablesPerFrame) continue;
            if (!_meshes.TryGetValue(item.MeshId, out var mesh) || mesh.IndexCount == 0) continue;

            if(item.Material.IsTerrainChunk && mesh.Outside(item.WorldMatrix*viewProj,.1f)) continue;
            MeshTangentGenerator.ComputeNormalMatrixRows(item.WorldMatrix, out var nRow0, out var nRow1, out var nRow2, out float scaleSign);
            bool wantWire = settings.DebugView == DebugViewMode.TerrainWireframe && item.Material.IsTerrainChunk;
            int targetPsoState = wantWire ? 1 : (scaleSign < 0f ? 2 : 0);
            if (targetPsoState != activeLitPsoState)
            {
                activeLitPsoState = targetPsoState;
                _commandList.SetPipelineState(targetPsoState switch
                {
                    1 => _litWireframePso,
                    2 => _litReverseCullPso,
                    _ => _litPso
                });
            }

            _commandList.IASetVertexBuffers(0, mesh.VertexBufferView);
            _commandList.IASetIndexBuffer(mesh.IndexBufferView);

            void DrawWithMaterial(TerrainMaterialParams mat, int startIndex, int indexCount)
            {
                int desiredSlot = 140;
                int objMatMode = 0;
                bool normalFlipY = mat.NormalIsOpenGL;
                bool hasMetallicMap = mat.HasMetallicMap;

                if (!mat.IsTerrainChunk && !mat.IsCheckerboard)
                {
                    if (mat.ObjectTextures is not null)
                    {
                        desiredSlot = _objectMaterials.ResolveOrQueue(mat.ObjectTextures);
                        objMatMode = 1;
                        normalFlipY = mat.ObjectTextures.NormalIsOpenGL || mat.NormalIsOpenGL;
                        hasMetallicMap = !string.IsNullOrEmpty(mat.ObjectTextures.MetallicPath) || mat.HasMetallicMap;
                    }
                    else if (mat.UseSharedPbrMaterial)
                    {
                        objMatMode = 2;
                    }
                }

                if (desiredSlot != activeMaterialBaseSlot)
                {
                    activeMaterialBaseSlot = desiredSlot;
                    _commandList.SetGraphicsRootDescriptorTable(4, GetSrvUavGpuHandle(desiredSlot));
                }

                var objCb = new LitObjectCbData
                {
                    World = item.WorldMatrix,
                    BaseColor = mat.BaseColor,
                    Metallic = mat.Metallic,
                    Roughness = mat.Roughness,
                    AoFactor = mat.AoFactor,
                    TileSizeMeters = mat.TileSizeMeters,
                    LineIntensity = mat.LineIntensity,
                    EmissiveColor = mat.EmissiveColor,
                    IsCheckerboard = mat.IsCheckerboard ? 1 : 0,
                    CheckerPrimary = mat.PrimaryColor,
                    IsStatic = mat.IsStatic ? 1 : 0,
                    CheckerSecondary = mat.SecondaryColor,
                    CastObjectShadows = mat.CastShadows ? 1 : 0,
                    LightmapScaleOffset = mat.LightmapScaleOffset,
                    IsTerrainChunk = mat.IsTerrainChunk ? 1 : 0,
                    TerrainChunkX = mat.TerrainChunkX,
                    TerrainChunkZ = mat.TerrainChunkZ,
                    TerrainChunkLod = mat.TerrainChunkLod,
                    TriplanarCheckerboard = mat.TriplanarCheckerboard ? 1 : 0,
                    UseSharedPbrMaterial = mat.UseSharedPbrMaterial ? 1 : 0,
                    ObjectMaterialMode = objMatMode,
                    WorldScaleSign = scaleSign,
                    NormalMatrixRow0 = nRow0,
                    NormalMatrixRow1 = nRow1,
                    NormalMatrixRow2 = nRow2,
                    ObjectHasMetallicMap = hasMetallicMap ? 1 : 0,
                    ObjectNormalFlipY = normalFlipY ? 1 : 0,
                    ObjectNormalStrength = Math.Clamp(mat.NormalStrength, 0f, 3f),
                    ObjectUvScale = Math.Max(mat.UvScale, 0.01f)
                };

                _commandList.SetGraphicsRootConstantBufferView(1, AllocCb(in objCb,item.Plants));
                _commandList.DrawIndexedInstanced((uint)indexCount, (uint)(item.Plants?.Length/2??1), (uint)startIndex, 0, 0);
                drawCalls++;
                triCount += indexCount / 3;
            }

            if (mesh.Submeshes is { Count: > 0 } submeshes)
            {
                foreach (var sub in submeshes)
                {
                    if (sub.IndexCount <= 0) continue;
                    TerrainMaterialParams subMat = item.SubmeshMaterials is not null &&
                        item.SubmeshMaterials.TryGetValue(sub.MaterialSlotIndex, out var ov)
                        ? ov
                        : (sub.DefaultMaterial ?? item.Material);
                    DrawWithMaterial(subMat, sub.StartIndex, sub.IndexCount);
                }
            }
            else
            {
                DrawWithMaterial(item.Material, 0, mesh.IndexCount);
            }

            objCounter++;
        }
        _profiler.EndPass(_commandList, frameIndex, pLit);

        // Pass 5: Seamless Physical Sky + Enhanced 0.53 deg Sun Disk + Mie Halo
        int pSky = _profiler.BeginPass(_commandList, frameIndex, "Céu Atmosférico");
        var skyCb = new SkyPassCbData
        {
            InvViewProj = invViewProj,
            CameraPos = camPos,
            AtmoEnabled = atmo.Enabled ? 1 : 0,
            SunEnabled = sun.Enabled ? 1 : 0,
            DebugView = (int)settings.DebugView,
            SunHaloIntensity = sun.AtmosphericHalo,
            SunLimbDarkening = sun.LimbDarkening
        };
        _commandList.SetGraphicsRootSignature(_skyRootSig);
        _commandList.SetPipelineState(_skyPso);
        _commandList.SetGraphicsRootConstantBufferView(0, AllocCb(in skyCb));
        _commandList.SetGraphicsRootConstantBufferView(1, atmoCbAddr);
        _commandList.SetGraphicsRootDescriptorTable(2, GetSrvUavGpuHandle(13));
        _commandList.DrawInstanced(3, 1, 0, 0);
        drawCalls++;
        _profiler.EndPass(_commandList, frameIndex, pSky);

        // Pass 6: Reference Grid
        // A validation/cinematic capture must contain only the rendered scene, even if
        // the editor layout still has ShowGrid enabled in its persisted project state.
        if (nativeCapture is null && settings.ShowGrid && _gridVertexBuffer is not null && _gridVertexCount > 0 && settings.DebugView == DebugViewMode.Lit)
        {
            _commandList.SetGraphicsRootSignature(_gridRootSig);
            _commandList.SetPipelineState(_gridPso);
            _commandList.SetGraphicsRootConstantBufferView(0, AllocCb(new NormalPrepassFrameCbData { ViewProj = viewProj }));
            _commandList.IASetPrimitiveTopology(PrimitiveTopology.LineList);
            _commandList.IASetVertexBuffers(0, _gridVbView);
            _commandList.DrawInstanced((uint)_gridVertexCount, 1, 0, 0);
            drawCalls++;
        }

        // Transition SceneDepth to allow Compute + Pixel reading for Clouds
        _commandList.ResourceBarrierTransition(_sceneDepth!, ResourceStates.DepthRead | ResourceStates.PixelShaderResource, ResourceStates.DepthRead | ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);

        if (runClouds)
        {
            // Pass 7: Volumetric Cloud Ray Marching
            int pCloudRay = _profiler.BeginPass(_commandList, frameIndex, "Nuvens Raymarch");
            _clouds.DispatchRaymarch(_commandList, atmoCbAddr, cloudCbAddr);
            _profiler.EndPass(_commandList, frameIndex, pCloudRay);

            // Pass 8: Volumetric Cloud Temporal Reprojection
            int pCloudTemp = _profiler.BeginPass(_commandList, frameIndex, "Nuvens Temporal");
            int activeCloudHistorySlot = _clouds.DispatchTemporal(_commandList, cloudCbAddr, viewProj);
            _profiler.EndPass(_commandList, frameIndex, pCloudTemp);

            // Pass 9: Volumetric Cloud Composition (copy HdrColor -> PreCloudCopy, composite back into HdrColor)
            int pCloudComp = _profiler.BeginPass(_commandList, frameIndex, "Composição Nuvens");
            _commandList.ResourceBarrierTransition(_hdrColor!, ResourceStates.RenderTarget, ResourceStates.CopySource);
            _commandList.ResourceBarrierTransition(_hdrPreCloudCopy!, ResourceStates.PixelShaderResource, ResourceStates.CopyDest);
            _commandList.CopyResource(_hdrPreCloudCopy!, _hdrColor!);
            _commandList.ResourceBarrierTransition(_hdrPreCloudCopy!, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
            _commandList.ResourceBarrierTransition(_hdrColor!, ResourceStates.CopySource, ResourceStates.RenderTarget);

            _commandList.OMSetRenderTargets(hdrRtv);
            _commandList.RSSetViewport(new Viewport(0, 0, _rtWidth, _rtHeight, 0f, 1f));
            _commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, _rtWidth, _rtHeight));
            _clouds.DrawComposite(_commandList, atmoCbAddr, cloudCbAddr, activeCloudHistorySlot);
            drawCalls++;
            _profiler.EndPass(_commandList, frameIndex, pCloudComp);
        }

        // Passes 10-12: Froxel Volumetric Lighting, God Rays & Height Fog
        if (runVolumetrics)
        {
            Vector3 dominantFogVel = Vector3.Zero;
            for (int fi = 0; fi < _fogVolumes.Count; fi++)
            {
                var fv = _fogVolumes[fi];
                if (fv.AnimEnabled != 0 && fv.Opacity > 0.001f && fv.Density > 1e-6f)
                {
                    dominantFogVel = new Vector3(MathF.Cos(fv.WindDirRad), fv.VerticalMove * 0.25f, MathF.Sin(fv.WindDirRad))
                                     * (fv.WindSpeed * fv.TimeScale * fv.MoveScale);
                    break;
                }
            }
            var volCb = _volumetrics.BuildConstantBuffer(
                view, viewProj, invViewProj, cascadeVps, cascadeSplits,
                camPos, _cameraNear, now, dirToSun, sunColorIntensity,
                _rtWidth, _rtHeight, _fogSystem.ActiveFogVolumeCount, 0f, dominantFogVel, settings);
            ulong volCbAddr = AllocCb(in volCb);

            _commandList.ResourceBarrierTransition(_shadowCascades!, ResourceStates.PixelShaderResource, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);

            int pVolInject = _profiler.BeginPass(_commandList, frameIndex, "Volumétrico Injeção");
            int activeVolScatSlot = _volumetrics.DispatchInject(_commandList, atmoCbAddr, volCbAddr, view, viewProj);
            _profiler.EndPass(_commandList, frameIndex, pVolInject);

            _commandList.ResourceBarrierTransition(_shadowCascades!, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource, ResourceStates.PixelShaderResource);

            int pVolInt = _profiler.BeginPass(_commandList, frameIndex, "Volumétrico Integração");
            _volumetrics.DispatchIntegrate(_commandList, volCbAddr, activeVolScatSlot);
            _profiler.EndPass(_commandList, frameIndex, pVolInt);

            int pVolComp = _profiler.BeginPass(_commandList, frameIndex, "Composição Volumétrica");
            _commandList.ResourceBarrierTransition(_hdrColor!, ResourceStates.RenderTarget, ResourceStates.CopySource);
            _commandList.ResourceBarrierTransition(_hdrPreCloudCopy!, ResourceStates.PixelShaderResource, ResourceStates.CopyDest);
            _commandList.CopyResource(_hdrPreCloudCopy!, _hdrColor!);
            _commandList.ResourceBarrierTransition(_hdrPreCloudCopy!, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
            _commandList.ResourceBarrierTransition(_hdrColor!, ResourceStates.CopySource, ResourceStates.RenderTarget);

            _commandList.OMSetRenderTargets(hdrRtv);
            _commandList.RSSetViewport(new Viewport(0, 0, _rtWidth, _rtHeight, 0f, 1f));
            _commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, _rtWidth, _rtHeight));
            _volumetrics.DrawComposite(_commandList, atmoCbAddr, volCbAddr, activeVolScatSlot);
            drawCalls++;
            _profiler.EndPass(_commandList, frameIndex, pVolComp);
        }

        // Transition HdrColor & Depth back
        _commandList.ResourceBarrierTransition(_sceneDepth!, ResourceStates.DepthRead | ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource, ResourceStates.DepthWrite);
        _commandList.ResourceBarrierTransition(_hdrColor!, ResourceStates.RenderTarget, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);

        // Pass 10: HDR Bloom (Prefilter -> 5-mip Downsample -> Tent Upsample)
        var pp = settings.PostProcessing;
        if (pp.BloomEnabled && pp.BloomIntensity > 0.0001f && (settings.DebugView == DebugViewMode.Lit || settings.DebugView == DebugViewMode.BloomOnly))
        {
            int pBloom = _profiler.BeginPass(_commandList, frameIndex, "Bloom HDR");
            _bloom.Dispatch(_commandList, pp, cb => AllocCb(in cb));
            _profiler.EndPass(_commandList, frameIndex, pBloom);
        }

        // Pass 11: Auto-Exposure Metering + Copy HdrColor -> PrevHdrColor
        if (pp.ExposureMode == ExposureMode.Auto)
        {
            if (!_meteringInitialized)
            {
                _commandList.ResourceBarrierTransition(_meteringOutBuffer, ResourceStates.Common, ResourceStates.UnorderedAccess);
                _meteringInitialized = true;
            }
            _commandList.SetComputeRootSignature(_autoExpRootSig);
            _commandList.SetPipelineState(_autoExpPso);
            _commandList.SetComputeRootDescriptorTable(0, GetSrvUavGpuHandle(24));
            _commandList.SetComputeRootDescriptorTable(1, GetSrvUavGpuHandle(25));
            _commandList.Dispatch(1, 1, 1);

            _commandList.ResourceBarrierTransition(_meteringOutBuffer, ResourceStates.UnorderedAccess, ResourceStates.CopySource);
            _commandList.CopyBufferRegion(_meteringReadback[frameIndex], 0, _meteringOutBuffer, 0, 16);
            _commandList.ResourceBarrierTransition(_meteringOutBuffer, ResourceStates.CopySource, ResourceStates.UnorderedAccess);
        }

        // Copy HdrColor -> PrevHdrColor for SSGI
        _commandList.ResourceBarrierTransition(_hdrColor!, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource, ResourceStates.CopySource);
        _commandList.ResourceBarrierTransition(_prevHdrColor!, ResourceStates.PixelShaderResource, ResourceStates.CopyDest);
        _commandList.CopyResource(_prevHdrColor!, _hdrColor!);
        _commandList.ResourceBarrierTransition(_prevHdrColor!, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        _commandList.ResourceBarrierTransition(_hdrColor!, ResourceStates.CopySource, ResourceStates.PixelShaderResource);

        // Pass 12: HDR Exposure, Bloom Combine, White Balance & ACES Filmic Tone Mapping -> SwapChain BackBuffer
        int pTone = _profiler.BeginPass(_commandList, frameIndex, "Tone Mapping HDR");
        var backBuffer = _swapChain.CurrentBackBuffer;
        var rtvHandle = _swapChain.CurrentRtvHandle;

        _commandList.ResourceBarrierTransition(backBuffer, ResourceStates.Present, ResourceStates.RenderTarget);
        _commandList.OMSetRenderTargets(rtvHandle);
        _commandList.RSSetViewport(new Viewport(0, 0, _swapChain.Width, _swapChain.Height, 0f, 1f));
        _commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, _swapChain.Width, _swapChain.Height));

        var toneCb = new ToneMapCbData
        {
            ExposureMode = (int)pp.ExposureMode,
            ManualEv100 = pp.ManualEv100,
            AutoExposureEv100 = _currentAutoEv100,
            ToneMapper = (int)pp.ToneMapper,
            WhiteBalanceGain = ComputeWhiteBalanceGain(pp.WhiteBalanceTemperatureK, pp.WhiteBalanceTint),
            BloomIntensity = (pp.BloomEnabled && (settings.DebugView == DebugViewMode.Lit || settings.DebugView == DebugViewMode.BloomOnly)) ? pp.BloomIntensity : 0f,
            DebugView = (int)settings.DebugView
        };

        _commandList.SetGraphicsRootSignature(_toneMapRootSig);
        _commandList.SetPipelineState(_toneMapPso);
        _commandList.SetGraphicsRootConstantBufferView(0, AllocCb(in toneCb));
        _commandList.SetGraphicsRootDescriptorTable(1, GetSrvUavGpuHandle(26));
        _commandList.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        _commandList.DrawInstanced(3, 1, 0, 0);

        if (nativeCapture is not null && _offscreenCaptureColor is not null)
        {
            _commandList.ResourceBarrierTransition(_offscreenCaptureColor, ResourceStates.Present, ResourceStates.RenderTarget);
            _commandList.OMSetRenderTargets(GetRtvHandle(4));
            _commandList.RSSetViewport(new Viewport(0, 0, nativeCapture.Width, nativeCapture.Height, 0f, 1f));
            _commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, nativeCapture.Width, nativeCapture.Height));
            _commandList.DrawInstanced(3, 1, 0, 0);
            _commandList.ResourceBarrierTransition(_offscreenCaptureColor, ResourceStates.RenderTarget, ResourceStates.Present);
            _commandList.OMSetRenderTargets(rtvHandle);
            _commandList.RSSetViewport(new Viewport(0, 0, _swapChain.Width, _swapChain.Height, 0f, 1f));
            _commandList.RSSetScissorRect(new Vortice.RawRect(0, 0, _swapChain.Width, _swapChain.Height));
        }

        // Editor 3D Gizmos, Fog Volume Bounds & Creation Preview (omitted during clean thumbnail captures)
        if (nativeCapture is null && _pendingThumbnails.IsEmpty && settings.ShowEditorOverlays && overlayLines.Count > 1)
        {
            var overlayCbAddr = AllocCb(new NormalPrepassFrameCbData { ViewProj = viewProj });
            _fogSystem.DrawEditorOverlays(_commandList, overlayCbAddr);
        }

        _commandList.ResourceBarrierTransition(backBuffer, ResourceStates.RenderTarget, ResourceStates.Present);
        _profiler.EndPass(_commandList, frameIndex, pTone);

        _profiler.ResolveFrame(_commandList, frameIndex);
        _commandList.Close();

        _context.GraphicsQueue.ExecuteCommandList(_commandList);

        if (stagingToDispose.Count > 0)
        {
            _deferredStaging[frameIndex].AddRange(stagingToDispose);
        }

        _swapChain.Present(settings.VSync);

        _fenceValue++;
        _context.GraphicsQueue.Signal(_fence, _fenceValue);
        _frameFenceValues[frameIndex] = _fenceValue;

        while (_pendingThumbnails.TryDequeue(out var thumbReq))
        {
            bool ok = D3D12ThumbnailCapture.SaveBackBufferToPng(
                _context.Device,
                _context.GraphicsQueue,
                allocator,
                _commandList,
                backBuffer,
                _swapChain.Width,
                _swapChain.Height,
                thumbReq.OutputPngPath,
                thumbReq.TargetWidth,
                thumbReq.TargetHeight,
                WaitForGpu);
            thumbReq.OnCompleted?.Invoke(ok, ok ? thumbReq.OutputPngPath : "Thumbnail capture failed");
        }

        if (nativeCapture is not null && _offscreenCaptureColor is not null)
        {
            bool ok = D3D12ThumbnailCapture.SaveBackBufferToPng(
                _context.Device, _context.GraphicsQueue, allocator, _commandList, _offscreenCaptureColor,
                nativeCapture.Width, nativeCapture.Height, nativeCapture.OutputPngPath,
                nativeCapture.Width, nativeCapture.Height, WaitForGpu);
            if (ok)
            {
                TryWriteCaptureMetadata(nativeCapture, _rtWidth, _rtHeight, _swapChain.Width, _swapChain.Height,
                    fovRad, camPos, view, proj, settings, drawCalls, triCount);
            }
            nativeCapture.OnCompleted?.Invoke(ok, ok ? nativeCapture.OutputPngPath : "Native render capture failed");
            _context.FlushInfoQueueToLogger($"NativeCapture:{System.IO.Path.GetFileName(nativeCapture.OutputPngPath)}");
            lock (_stateLock)
            {
                // Restore internal RTs cleanly on next frame without resizing swapchain.
                if (_pendingResizeWidth <= 0 || _pendingResizeHeight <= 0)
                {
                    _pendingResizeWidth = restoreWidth;
                    _pendingResizeHeight = restoreHeight;
                }
            }
        }

        cpuSw.Stop();
        double cpuMs = cpuSw.Elapsed.TotalMilliseconds;
        _smoothedCpuMs = _smoothedCpuMs <= 0 ? cpuMs : _smoothedCpuMs * 0.9 + cpuMs * 0.1;

        double onePercentLow = ComputeOnePercentLowFps();
        long ramMb = Environment.WorkingSet / (1024L * 1024L);
        if (_cachedVramUsedMb == 0 || (currentFrameNumber & 7L) == 0)
        {
            _cachedVramUsedMb = QueryLocalVramUsageMb();
        }
        ulong vramUsedMb = _cachedVramUsedMb;

        return new RenderTelemetry
        {
            Fps = Math.Round(_smoothedFps, 1),
            OnePercentLowFps = Math.Round(onePercentLow, 1),
            FrameTimeMs = Math.Round(_smoothedFrameMs, 2),
            GpuFrameTimeMs = Math.Round(_profiler.LastTotalGpuMs, 2),
            CpuFrameTimeMs = Math.Round(_smoothedCpuMs, 2),
            RawFrameTimeMs = Math.Round(instMs, 4),
            RawGpuFrameTimeMs = Math.Round(_profiler.LastTotalGpuMs, 4),
            RawCpuFrameTimeMs = Math.Round(cpuMs, 4),
            GpuSampleFrameIndex = _profiler.LastSampleFrameNumber,
            GpuReadbackLatencyFrames = D3D12TimestampProfiler.ReadbackLatencyFrames,
            ViewportWidth = _swapChain.Width,
            ViewportHeight = _swapChain.Height,
            GpuName = _context.GpuName,
            GraphicsApi = "DirectX 12",
            DedicatedVramMb = _context.DedicatedVramMb,
            VramUsedMb = vramUsedMb,
            ProcessRamMb = ramMb,
            DrawCalls = drawCalls,
            TriangleCount = triCount,
            ActiveFogVolumeCount = _fogSystem.ActiveFogVolumeCount,
            DeviceHealthy = _context.CheckDeviceHealthy(),
            AverageLuminance = MathF.Round(_lastAvgLuminance, 4),
            CurrentEv100 = MathF.Round(settings.PostProcessing.ExposureMode == ExposureMode.Auto ? _currentAutoEv100 : settings.PostProcessing.ManualEv100, 2),
            PassTimings = _profiler.LastTimings
        };
    }

    public void ResetGpuProfiler()
    {
        if (!IsInitialized) return;
        WaitForGpu();
        _profiler.ResetHistory();
        _recentFrameCount = 0;
        _recentFrameIdx = 0;
        _smoothedFps = 0;
        _smoothedFrameMs = 0;
        _smoothedCpuMs = 0;
    }

    public long CurrentRenderedFrameCounter => _renderedFrameCounter;

    private double ComputeOnePercentLowFps()
    {
        if (_recentFrameCount < 10) return _smoothedFps;
        var arr = new double[_recentFrameCount];
        Array.Copy(_recentFrameMs, arr, _recentFrameCount);
        Array.Sort(arr);
        Array.Reverse(arr); // Slowest frametimes first
        int count = Math.Max(1, (int)Math.Ceiling(_recentFrameCount * 0.01));
        double sum = 0.0;
        for (int i = 0; i < count; i++) sum += arr[i];
        double avgSlowestMs = sum / count;
        return avgSlowestMs > 0.01 ? 1000.0 / avgSlowestMs : _smoothedFps;
    }

    private ulong QueryLocalVramUsageMb()
    {
        try
        {
            using var a3 = _context.Adapter.QueryInterfaceOrNull<IDXGIAdapter3>();
            if (a3 is not null)
            {
                var info = a3.QueryVideoMemoryInfo(0, MemorySegmentGroup.Local);
                return info.CurrentUsage / (1024UL * 1024UL);
            }
        }
        catch { }
        return 0;
    }

    private unsafe void ReadCompletedMetering(int frameIndex, float dt, PostProcessingSettings pp)
    {
        try
        {
            void* pData = null;
            _meteringReadback[frameIndex].Map(0, null, &pData);
            var val = *(Vector4*)pData;
            _meteringReadback[frameIndex].Unmap(0);

            if (val.X > 0.0001f && !float.IsNaN(val.Y))
            {
                _lastAvgLuminance = val.X;
                float targetEv = Math.Clamp(val.Y, pp.AutoExposureMinEv, pp.AutoExposureMaxEv);
                float adapt = 1f - MathF.Exp(-Math.Max(pp.AdaptationSpeed, 0.2f) * dt);
                _currentAutoEv100 = _currentAutoEv100 + (targetEv - _currentAutoEv100) * adapt;
            }
        }
        catch { }
    }

    private static Vector3 ComputeWhiteBalanceGain(float tempK, float tint)
    {
        // Reference D65 (6500K)
        var refCol = SunSettings.KelvinToLinearRgb(6500f);
        var curCol = SunSettings.KelvinToLinearRgb(Math.Clamp(tempK, 2000f, 12000f));
        var gain = new Vector3(
            refCol.X / MathF.Max(curCol.X, 0.01f),
            (refCol.Y / MathF.Max(curCol.Y, 0.01f)) * (1f - tint * 0.15f),
            refCol.Z / MathF.Max(curCol.Z, 0.01f));
        float maxC = MathF.Max(gain.X, MathF.Max(gain.Y, gain.Z));
        return gain / MathF.Max(maxC, 0.01f);
    }

    private unsafe void EnsureEmptyProbesReadable()
    {
        if (_probesReadable) return;
        ulong minSize = (ulong)Marshal.SizeOf<ProbeGpuStruct>();
        void* pMapped = null;
        _probesUpload.Map(0, null, &pMapped);
        new Span<byte>(pMapped, (int)minSize).Clear();
        _probesUpload.Unmap(0);

        _commandList.ResourceBarrierTransition(_probesBuffer, ResourceStates.Common, ResourceStates.CopyDest);
        _commandList.CopyBufferRegion(_probesBuffer, 0, _probesUpload, 0, minSize);
        _commandList.ResourceBarrierTransition(_probesBuffer, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        _probesReadable = true;
    }

    private unsafe void UploadProbesNow(List<GpuProbeData> probes)
    {
        _probeCount = Math.Min(probes.Count, MaxProbes);
        if (_probeCount == 0)
        {
            EnsureEmptyProbesReadable();
            return;
        }

        var gpuStructs = new ProbeGpuStruct[_probeCount];
        for (int i = 0; i < _probeCount; i++)
        {
            var p = probes[i];
            gpuStructs[i] = new ProbeGpuStruct
            {
                PositionAndRadius = new Vector4(p.Position, 20f),
                Sh0 = new Vector4(p.Sh[0], 0),
                Sh1 = new Vector4(p.Sh[1], 0),
                Sh2 = new Vector4(p.Sh[2], 0),
                Sh3 = new Vector4(p.Sh[3], 0),
                Sh4 = new Vector4(p.Sh[4], 0),
                Sh5 = new Vector4(p.Sh[5], 0),
                Sh6 = new Vector4(p.Sh[6], 0),
                Sh7 = new Vector4(p.Sh[7], 0),
                Sh8 = new Vector4(p.Sh[8], 0)
            };
        }

        ulong size = (ulong)(Marshal.SizeOf<ProbeGpuStruct>() * _probeCount);
        void* pMapped = null;
        _probesUpload.Map(0, null, &pMapped);
        fixed (ProbeGpuStruct* pSrc = gpuStructs)
        {
            Buffer.MemoryCopy(pSrc, pMapped, size, size);
        }
        _probesUpload.Unmap(0);

        _commandList.ResourceBarrierTransition(_probesBuffer,
            _probesReadable ? ResourceStates.PixelShaderResource : ResourceStates.Common,
            ResourceStates.CopyDest);
        _commandList.CopyBufferRegion(_probesBuffer, 0, _probesUpload, 0, size);
        _commandList.ResourceBarrierTransition(_probesBuffer, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);
        _probesReadable = true;
    }

    private unsafe void UploadLightmapNow(GpuLightmapData? lm, List<ID3D12Resource> staging)
    {
        if (lm is null || lm.Width <= 0 || lm.Height <= 0 || lm.Pixels.Length != lm.Width * lm.Height)
        {
            _hasLightmap = false;
            return;
        }

        _lightmapAtlas?.Dispose();
        _lightmapAtlas = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R32G32B32A32_Float, (uint)lm.Width, (uint)lm.Height, 1, 1),
            ResourceStates.CopyDest);

        var rowBytes = (ulong)(lm.Width * 16);
        ulong alignedPitch = (rowBytes + 255UL) & ~255UL;
        ulong totalBytes = alignedPitch * (ulong)lm.Height;

        var upload = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(totalBytes),
            ResourceStates.GenericRead);

        void* pMapped = null;
        upload.Map(0, null, &pMapped);
        byte* dst = (byte*)pMapped;
        for (int y = 0; y < lm.Height; y++)
        {
            var rowDst = (Vector4*)(dst + (ulong)y * alignedPitch);
            for (int x = 0; x < lm.Width; x++)
            {
                var c = lm.Pixels[y * lm.Width + x];
                rowDst[x] = new Vector4(c, 1f);
            }
        }
        upload.Unmap(0);

        var footprint = new PlacedSubresourceFootPrint
        {
            Offset = 0,
            Footprint = new SubresourceFootPrint(Format.R32G32B32A32_Float, (uint)lm.Width, (uint)lm.Height, 1, (uint)alignedPitch)
        };
        _commandList.CopyTextureRegion(new TextureCopyLocation(_lightmapAtlas, 0), 0, 0, 0, new TextureCopyLocation(upload, footprint), null);
        _commandList.ResourceBarrierTransition(_lightmapAtlas, ResourceStates.CopyDest, ResourceStates.PixelShaderResource);

        _context.Device.CreateShaderResourceView(_lightmapAtlas, new ShaderResourceViewDescription
        {
            Format = Format.R32G32B32A32_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, GetSrvUavCpuHandle(5));

        _terrainMaterials.InitializeFallbacks(_context.Device, GetSrvUavCpuHandle);
        _terrainMultiLayerPool.InitializeFallbacks(_context.Device, GetSrvUavCpuHandle);

        staging.Add(upload);
        _hasLightmap = true;
    }

    private void ProcessPendingMeshes(List<ID3D12Resource> stagingToDispose)
    {
        int uploadedThisFrame = 0;
        while (uploadedThisFrame < MaxMeshUploadsPerFrame && _pendingMeshOps.TryDequeue(out var op))
        {
            if (op.MeshId == "__CLEAR__")
            {
                WaitForGpu();
                foreach (var m in _meshes.Values) m.Dispose();
                _meshes.Clear();
                continue;
            }
            if (op.Data is null)
            {
                if (_meshes.Remove(op.MeshId, out var removed))
                {
                    WaitForGpu();
                    removed.Dispose();
                }
                continue;
            }
            if (!_meshes.TryGetValue(op.MeshId, out var meshRes))
            {
                meshRes = new D3D12MeshResource(op.MeshId);
                _meshes[op.MeshId] = meshRes;
            }
            meshRes.Upload(_context.Device, _commandList, op.Data, stagingToDispose);
            uploadedThisFrame++;
        }
    }

    public void WaitForGpu()
    {
        if (_fence is null || _context.IsDisposed) return;
        _fenceValue++;
        _context.GraphicsQueue.Signal(_fence, _fenceValue);
        WaitForFenceValue(_fenceValue);
    }

    private void WaitForFenceValue(ulong targetValue)
    {
        if (targetValue == 0 || _fence.CompletedValue >= targetValue) return;
        _fence.SetEventOnCompletion(targetValue, _fenceEvent);
        _fenceEvent.WaitOne();
    }

    private void EnsureOffscreenCaptureTarget(int w, int h)
    {
        if (_offscreenCaptureColor is not null && _offscreenCaptureW == w && _offscreenCaptureH == h) return;
        _offscreenCaptureColor?.Dispose();
        _offscreenCaptureW = Math.Max(w, 64);
        _offscreenCaptureH = Math.Max(h, 64);
        _offscreenCaptureColor = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(D3D12SwapChain.BackBufferFormat, (uint)_offscreenCaptureW, (uint)_offscreenCaptureH,
                1, 1, 1, 0, ResourceFlags.AllowRenderTarget),
            ResourceStates.Present);
        _context.Device.CreateRenderTargetView(_offscreenCaptureColor, new RenderTargetViewDescription
        {
            Format = D3D12SwapChain.BackBufferFormat,
            ViewDimension = RenderTargetViewDimension.Texture2D
        }, GetRtvHandle(4));
    }

    private static void TryWriteCaptureMetadata(
        PendingNativeCaptureRequest req,
        int internalWidth,
        int internalHeight,
        int swapChainWidth,
        int swapChainHeight,
        float fovRad,
        Vector3 camPos,
        Matrix4x4 view,
        Matrix4x4 proj,
        RenderSettings settings,
        int drawCalls,
        int triCount)
    {
        try
        {
            string metaPath = Path.ChangeExtension(req.OutputPngPath, ".meta.json");
            var payload = new
            {
                outputPngPath = req.OutputPngPath,
                internalWidth,
                internalHeight,
                swapChainWidth,
                swapChainHeight,
                fovDegrees = MathF.Round(fovRad * (180f / MathF.PI), 3),
                cameraPosition = new[] { camPos.X, camPos.Y, camPos.Z },
                viewMatrix = new[]
                {
                    view.M11, view.M12, view.M13, view.M14,
                    view.M21, view.M22, view.M23, view.M24,
                    view.M31, view.M32, view.M33, view.M34,
                    view.M41, view.M42, view.M43, view.M44
                },
                projMatrix = new[]
                {
                    proj.M11, proj.M12, proj.M13, proj.M14,
                    proj.M21, proj.M22, proj.M23, proj.M24,
                    proj.M31, proj.M32, proj.M33, proj.M34,
                    proj.M41, proj.M42, proj.M43, proj.M44
                },
                exposureMode = settings.PostProcessing.ExposureMode.ToString(),
                ev100 = settings.PostProcessing.ExposureMode == ExposureMode.Auto ? null : (float?)settings.PostProcessing.ManualEv100,
                solarElevationDegrees = settings.Sun.ElevationDegrees,
                solarAzimuthDegrees = settings.Sun.AzimuthDegrees,
                debugView = settings.DebugView.ToString(),
                materialSeed = settings.Layer1MaterialSeed,
                anisotropicLevel = settings.Layer1AnisotropicLevel,
                mesoNormalMaxDist = settings.Layer1MesoNormalMaxDist,
                mesoAlbedoAmplitude = settings.Layer1MesoAlbedoAmplitude,
                regionalAlbedoAmplitude = settings.Layer1RegionalAlbedoAmplitude,
                multiLayerStrength = settings.Layer1MultiLayerStrength,
                heightBlendStrength = settings.Layer1HeightBlendStrength,
                slopeDistributionStrength = settings.Layer1SlopeDistributionStrength,
                altitudeDistributionStrength = settings.Layer1AltitudeDistributionStrength,
                antiTilingQuality = settings.Layer1AntiTilingQuality,
                pomQuality = settings.Layer1PomQuality,
                drawCalls,
                triangleCount = triCount,
                capturedUtc = DateTime.UtcNow
            };
            File.WriteAllText(metaPath, System.Text.Json.JsonSerializer.Serialize(payload,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }

    private TerrainLayersCbData BuildTerrainLayersCbData(RenderSettings settings, int curvatureSize)
    {
        static void PackLayer(
            TerrainLayerGpuDescriptor? src,
            bool hasIndependentTex,
            out Vector4 a,
            out Vector4 b,
            out Vector4 c,
            out Int4 f)
        {
            if (src is null)
            {
                a = new Vector4(4.0f, 1.0f, 1.0f, 0.55f);
                b = new Vector4(0f, 90f, -250f, 450f);
                c = new Vector4(0f, 0.35f, 0.85f, 0f);
                f = new Int4(0, 0, 0, 17);
                return;
            }

            a = new Vector4(
                Math.Max(src.PhysicalScaleMeters, 0.1f),
                Math.Clamp(src.NormalStrength, 0f, 3f),
                Math.Clamp(src.RoughnessScale, 0.1f, 3f),
                Math.Clamp(src.HeightInfluence, 0f, 2f));
            b = new Vector4(
                Math.Clamp(src.SlopeMinDeg, 0f, 90f),
                Math.Clamp(src.SlopeMaxDeg, 0f, 90f),
                src.AltitudeMinM,
                src.AltitudeMaxM);
            c = new Vector4(
                Math.Clamp(src.CurvatureInfluence, -1f, 1f),
                Math.Clamp(src.RegionalVariationStrength, 0f, 1.5f),
                Math.Clamp(src.ManualPaintPriority, 0f, 1f),
                Math.Clamp(src.Intensity, 0f, 2f));

            int bitmask = (src.Enabled ? 1 : 0) |
                          (src.AutoDistribution ? 2 : 0) |
                          (src.AntiTilingEnabled ? 4 : 0) |
                          (src.TriplanarEnabled ? 8 : 0) |
                          (src.PreserveUvDirection ? 16 : 0) |
                          (src.NormalIsOpenGL ? 32 : 0) |
                          (hasIndependentTex ? 64 : 0);
            f = new Int4(bitmask, Math.Clamp(src.AntiTilingQuality, 0, 3), src.BlendPriority, src.DistributionSeed);
        }

        var l0 = new TerrainLayerGpuDescriptor
        {
            Enabled = settings.HasPaintedPbrLayer,
            PhysicalScaleMeters = settings.Layer1PhysicalSizeMeters,
            NormalStrength = settings.Layer1NormalStrength,
            RoughnessScale = settings.Layer1RoughnessScale,
            HeightInfluence = settings.Layer1HeightBlendStrength,
            AutoDistribution = false,
            SlopeMinDeg = 0f,
            SlopeMaxDeg = 90f,
            AltitudeMinM = settings.TerrainHeightRange.X - 50f,
            AltitudeMaxM = settings.TerrainHeightRange.Y + 50f,
            CurvatureInfluence = 0f,
            RegionalVariationStrength = settings.Layer1RegionalAlbedoAmplitude,
            AntiTilingEnabled = settings.Layer1AntiTilingEnabled,
            AntiTilingQuality = settings.Layer1AntiTilingQuality,
            TriplanarEnabled = settings.Layer1TriplanarEnabled,
            PreserveUvDirection = !settings.Layer1RandomRotation,
            BlendPriority = 0,
            DistributionSeed = settings.Layer1MaterialSeed,
            ManualPaintPriority = settings.TerrainManualPaintPriority,
            Intensity = 1.0f
        };

        var extra = settings.TerrainLayers ?? Array.Empty<TerrainLayerGpuDescriptor>();
        PackLayer(l0, true, out var a0, out var b0, out var c0, out var f0);
        PackLayer(extra.Length > 0 ? extra[0] : null, _terrainMultiLayerPool.IsSlotPopulated(1), out var a1, out var b1, out var c1, out var f1);
        PackLayer(extra.Length > 1 ? extra[1] : null, _terrainMultiLayerPool.IsSlotPopulated(2), out var a2, out var b2, out var c2, out var f2);
        PackLayer(extra.Length > 2 ? extra[2] : null, _terrainMultiLayerPool.IsSlotPopulated(3), out var a3, out var b3, out var c3, out var f3);
        PackLayer(extra.Length > 3 ? extra[3] : null, _terrainMultiLayerPool.IsSlotPopulated(4), out var a4, out var b4, out var c4, out var f4);

        return new TerrainLayersCbData
        {
            LayerParamsA0 = a0, LayerParamsA1 = a1, LayerParamsA2 = a2, LayerParamsA3 = a3, LayerParamsA4 = a4,
            LayerParamsB0 = b0, LayerParamsB1 = b1, LayerParamsB2 = b2, LayerParamsB3 = b3, LayerParamsB4 = b4,
            LayerParamsC0 = c0, LayerParamsC1 = c1, LayerParamsC2 = c2, LayerParamsC3 = c3, LayerParamsC4 = c4,
            LayerFlags0 = f0, LayerFlags1 = f1, LayerFlags2 = f2, LayerFlags3 = f3, LayerFlags4 = f4,
            GlobalBlendParams = new Vector4(
                Math.Clamp(settings.TerrainHeightBlendWidth, 0.02f, 0.6f),
                Math.Clamp(settings.TerrainHeightInfluence, 0f, 1.5f),
                Math.Clamp(settings.TerrainManualPaintPriority, 0f, 1f),
                Math.Clamp(settings.TerrainDistanceCullingMeters, 40f, 2000f)),
            GlobalScaleParams = new Vector4(
                Math.Clamp(settings.TerrainMinLayerContribution, 0.0005f, 0.1f),
                Math.Clamp(settings.Layer1MediumScaleMeters, 4f, 128f),
                Math.Clamp(settings.Layer1MacroScaleMeters, 24f, 512f),
                1 + _terrainMultiLayerPool.ActiveLayerCount),
            GlobalFlags = new Int4(
                settings.TerrainMultiLayerIndependentEnabled && _terrainMultiLayerPool.ActiveLayerCount > 0 ? 1 : 0,
                settings.TerrainCurvatureMapEnabled && curvatureSize > 1 ? 1 : 0,
                curvatureSize,
                0),
            AutoLandscapeParams = new Vector4(
                Math.Clamp(settings.TerrainAutoTransitionWidthDegrees, 1f, 30f),
                Math.Clamp(settings.TerrainAutoNoiseScale, 0.0001f, 1f),
                0f,
                0f)
        };
    }

    public unsafe void Dispose()
    {
        if (!IsInitialized) return;
        IsInitialized = false;
        try { WaitForGpu(); } catch { }

        foreach (var list in _deferredStaging)
        {
            foreach (var res in list) res.Dispose();
            list.Clear();
        }
        foreach (var mesh in _meshes.Values) mesh.Dispose();
        _meshes.Clear();

        _gridVertexBuffer?.Dispose();
        _cbUpload?.Unmap(0);
        _cbUpload?.Dispose();

        _probesBuffer?.Dispose();
        _probesUpload?.Dispose();
        _lightmapAtlas?.Dispose();
        _meteringOutBuffer?.Dispose();
        _aoDummyTex?.Dispose();
        for (int i = 0; i < D3D12SwapChain.BufferCount; i++) _meteringReadback[i]?.Dispose();

        _sceneDepth?.Dispose();
        _normalBuffer?.Dispose();
        _aoRaw?.Dispose();
        _aoBlur?.Dispose();
        _hdrColor?.Dispose();
        _hdrPreCloudCopy?.Dispose();
        _prevHdrColor?.Dispose();
        _offscreenCaptureColor?.Dispose();
        _shadowCascades?.Dispose();

        _atmosphere.Dispose();
        _clouds.Dispose();
        _volumetrics.Dispose();
        _fogSystem.Dispose();
        _bloom.Dispose();
        _terrainMaterials.Dispose();
        _terrainMultiLayerPool.Dispose();
        _objectMaterials.Dispose();
        _profiler.Dispose();

        _shadowPso?.Dispose(); _shadowReverseCullPso?.Dispose(); _shadowRootSig?.Dispose();
        _prepassPso?.Dispose(); _prepassReverseCullPso?.Dispose(); _prepassRootSig?.Dispose();
        _aoRawPso?.Dispose(); _aoBlurPso?.Dispose(); _aoRootSig?.Dispose();
        _litPso?.Dispose(); _litReverseCullPso?.Dispose(); _litWireframePso?.Dispose(); _litRootSig?.Dispose();
        _skyPso?.Dispose(); _skyRootSig?.Dispose();
        _gridPso?.Dispose(); _gridRootSig?.Dispose();
        _toneMapPso?.Dispose(); _toneMapRootSig?.Dispose();
        _autoExpPso?.Dispose(); _autoExpRootSig?.Dispose();

        _srvUavHeap?.Dispose();
        _rtvHeap?.Dispose();
        _dsvHeap?.Dispose();

        for (int i = 0; i < D3D12SwapChain.BufferCount; i++) _frameAllocators[i]?.Dispose();
        _commandList?.Dispose();
        _fence?.Dispose();
        _fenceEvent?.Dispose();

        _swapChain?.Dispose();
        _context.Dispose();
    }
}
