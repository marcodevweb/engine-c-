using System.Numerics;
using Engine.Core;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using ShaderResourceViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension;

namespace Engine.Graphics.D3D12;

public sealed class D3D12VolumetricLightingSystem : IDisposable
{
    private ID3D12Device _device = null!;
    private Func<int, CpuDescriptorHandle> _getCpuHandle = null!;
    private Func<int, GpuDescriptorHandle> _getGpuHandle = null!;

    private ID3D12Resource? _froxelScatA;
    private ID3D12Resource? _froxelScatB;
    private ID3D12Resource? _froxelDebug;
    private ID3D12Resource? _froxelIntegrated;
    private ID3D12Resource? _terrainHeightTex;
    private ID3D12Resource? _terrainHeightUpload;
    private Vector4 _terrainHeightBoundsXZ = new(-1000f, -1000f, 1f / 2000f, 1f / 2000f);
    private bool _hasTerrainHeightfield;

    private ID3D12RootSignature? _injectRootSig;
    private ID3D12PipelineState? _psoInject;

    private ID3D12RootSignature? _integrateRootSig;
    private ID3D12PipelineState? _psoIntegrate;

    private ID3D12RootSignature? _compositeRootSig;
    private ID3D12PipelineState? _psoComposite;

    private int _froxelW;
    private int _froxelH;
    private int _froxelD;

    private int _pingPong;
    private int _frameCounter;
    private double _lastTimeSec;
    private bool _historyValid;
    private Matrix4x4 _prevView = Matrix4x4.Identity;
    private Matrix4x4 _prevViewProj = Matrix4x4.Identity;

    public (int W, int H, int D) FroxelResolution => (_froxelW, _froxelH, _froxelD);

    public void Initialize(
        ID3D12Device device,
        Func<int, CpuDescriptorHandle> getCpuHandle,
        Func<int, GpuDescriptorHandle> getGpuHandle,
        ID3D12Resource transmittanceLut,
        ID3D12Resource skyShBuffer,
        ID3D12Resource baseShapeNoise,
        ID3D12Resource blueNoise)
    {
        _device = device;
        _getCpuHandle = getCpuHandle;
        _getGpuHandle = getGpuHandle;

        CreatePipelines();
        CreateSrv2D(transmittanceLut, Format.R16G16B16A16_Float, 112);
        CreateSrv2D(transmittanceLut, Format.R16G16B16A16_Float, 130);
        _device.CreateShaderResourceView(skyShBuffer, new ShaderResourceViewDescription
        {
            Format = Format.Unknown,
            ViewDimension = ShaderResourceViewDimension.Buffer,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Buffer = new BufferShaderResourceView { FirstElement = 0, NumElements = 9, StructureByteStride = 16 }
        }, _getCpuHandle(113));
        CreateSrv3D(baseShapeNoise, Format.R8G8B8A8_UNorm, 114);
        CreateSrv3D(baseShapeNoise, Format.R8G8B8A8_UNorm, 133);
        CreateSrv2D(blueNoise, Format.R8G8B8A8_UNorm, 115);
        CreateSrv2D(blueNoise, Format.R8G8B8A8_UNorm, 131);

        // Fallback 128x128 Terrain Heightfield (slot 134 SRV, t8 in VolumetricInjection)
        _terrainHeightTex = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(Format.R32_Float, 128, 128, 1, 1),
            ResourceStates.NonPixelShaderResource);
        _terrainHeightUpload = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(256UL * 128UL * 2UL),
            ResourceStates.GenericRead);
        CreateSrv2D(_terrainHeightTex, Format.R32_Float, 134);

        EngineLogger.Info("D3D12", "VolumetricLightingSystem (Froxels + God Rays + Height Fog + Terrain Heightfield + Temporal) initialized.");
    }

    private void CreatePipelines()
    {
        using var includeHandler = new ShaderIncludeHandler(EnginePaths.ShadersDirectory);

        var shadowCmpSampler = new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.All, 2, 0)
        {
            Filter = Filter.ComparisonMinMagLinearMipPoint,
            AddressU = TextureAddressMode.Clamp,
            AddressV = TextureAddressMode.Clamp,
            AddressW = TextureAddressMode.Clamp,
            ComparisonFunction = ComparisonFunction.LessEqual,
            BorderColor = StaticBorderColor.OpaqueWhite,
            MaxAnisotropy = 1
        };

        // 1. Injection + Temporal Compute Pipeline (b2 + b4 + t0..t5 + t6 + u0 + u1)
        {
            var samplers = new[]
            {
                new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.All, 0, 0),
                new StaticSamplerDescription(SamplerDescription.LinearWrap, ShaderVisibility.All, 1, 0),
                shadowCmpSampler
            };
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(2, 0), ShaderVisibility.All),
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(4, 0), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 6, 0, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 6, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 7, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 1, 0, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 1, 1, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 8, 0)), ShaderVisibility.All)
            };
            _injectRootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p, samplers)));

            var cs = Compiler.CompileFromFile(Path.Combine(EnginePaths.ShadersDirectory, "VolumetricInjection.hlsl"), null!, includeHandler, "CS_VolumetricInjectAndLight", "cs_5_0");
            _psoInject = _device.CreateComputePipelineState(new ComputePipelineStateDescription
            {
                RootSignature = _injectRootSig,
                ComputeShader = cs.Span.ToArray()
            });
        }

        // 2. Integration Compute Pipeline (b4 + t0 + u0)
        {
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(4, 0), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 0, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 1, 0, 0)), ShaderVisibility.All)
            };
            _integrateRootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p)));

            var cs = Compiler.CompileFromFile(Path.Combine(EnginePaths.ShadersDirectory, "VolumetricIntegration.hlsl"), null!, includeHandler, "CS_VolumetricIntegrate", "cs_5_0");
            _psoIntegrate = _device.CreateComputePipelineState(new ComputePipelineStateDescription
            {
                RootSignature = _integrateRootSig,
                ComputeShader = cs.Span.ToArray()
            });
        }

        // 3. HDR Composite Graphics Pipeline (b2 + b4 + t0..t3 + t4 + t5..t9)
        {
            var samplers = new[]
            {
                new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.Pixel, 0, 0),
                new StaticSamplerDescription(SamplerDescription.PointClamp, ShaderVisibility.Pixel, 1, 0),
                new StaticSamplerDescription(SamplerDescription.LinearWrap, ShaderVisibility.Pixel, 2, 0)
            };
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(2, 0), ShaderVisibility.Pixel),
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(4, 0), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 4, 0, 0)), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 4, 0)), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 5, 5, 0)), ShaderVisibility.Pixel)
            };
            _compositeRootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p, samplers)));

            var compPath = Path.Combine(EnginePaths.ShadersDirectory, "VolumetricComposite.hlsl");
            var vs = Compiler.CompileFromFile(compPath, null!, includeHandler, "VSMain", "vs_5_0");
            var ps = Compiler.CompileFromFile(compPath, null!, includeHandler, "PSMain", "ps_5_0");

            _psoComposite = _device.CreateGraphicsPipelineState(new GraphicsPipelineStateDescription
            {
                RootSignature = _compositeRootSig,
                VertexShader = vs.Span.ToArray(),
                PixelShader = ps.Span.ToArray(),
                RasterizerState = RasterizerDescription.CullNone,
                BlendState = BlendDescription.Opaque,
                DepthStencilState = DepthStencilDescription.None,
                SampleMask = uint.MaxValue,
                PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
                RenderTargetFormats = new[] { Format.R16G16B16A16_Float },
                DepthStencilFormat = Format.Unknown,
                SampleDescription = new SampleDescription(1, 0)
            });
        }
    }

    public void BindSharedResources(ID3D12Resource shadowCascades, ID3D12Resource cloudShadowMap)
    {
        _device.CreateShaderResourceView(shadowCascades, new ShaderResourceViewDescription
        {
            Format = Format.R32_Float,
            ViewDimension = ShaderResourceViewDimension.Texture2DArray,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2DArray = new Texture2DArrayShaderResourceView { ArraySize = 4, FirstArraySlice = 0, MipLevels = 1 }
        }, _getCpuHandle(110));

        CreateSrv2D(cloudShadowMap, Format.R16_Float, 111);
        CreateSrv2D(cloudShadowMap, Format.R16_Float, 129);
    }

    public void BindViewportSrvs(ID3D12Resource hdrPreCopy, ID3D12Resource sceneDepth)
    {
        CreateSrv2D(hdrPreCopy, Format.R16G16B16A16_Float, 125);
        CreateSrv2D(sceneDepth, Format.R32_Float, 126);
    }

    public void EnsureFroxelResources(int w, int h, int d)
    {
        int cw = Math.Clamp(w, 48, 320);
        int ch = Math.Clamp(h, 32, 180);
        int cd = Math.Clamp(d, 24, 128);

        if (_froxelIntegrated is not null && cw == _froxelW && ch == _froxelH && cd == _froxelD)
        {
            return;
        }

        _froxelScatA?.Dispose();
        _froxelScatB?.Dispose();
        _froxelDebug?.Dispose();
        _froxelIntegrated?.Dispose();

        _froxelW = cw;
        _froxelH = ch;
        _froxelD = cd;
        _historyValid = false;

        _froxelScatA = CreateTex3D(cw, ch, cd, Format.R16G16B16A16_Float, "FroxelScatteringA");
        _froxelScatB = CreateTex3D(cw, ch, cd, Format.R16G16B16A16_Float, "FroxelScatteringB");
        _froxelDebug = CreateTex3D(cw, ch, cd, Format.R8G8B8A8_UNorm, "FroxelDebug");
        _froxelIntegrated = CreateTex3D(cw, ch, cd, Format.R16G16B16A16_Float, "FroxelIntegrated");

        CreateSrv3D(_froxelScatA, Format.R16G16B16A16_Float, 116);
        CreateSrv3D(_froxelScatB, Format.R16G16B16A16_Float, 117);
        CreateUav3D(_froxelScatA, cd, Format.R16G16B16A16_Float, 118);
        CreateUav3D(_froxelScatB, cd, Format.R16G16B16A16_Float, 119);
        CreateUav3D(_froxelDebug, cd, Format.R8G8B8A8_UNorm, 120);

        CreateUav3D(_froxelIntegrated, cd, Format.R16G16B16A16_Float, 121);
        CreateSrv3D(_froxelIntegrated, Format.R16G16B16A16_Float, 127);
        CreateSrv3D(_froxelDebug, Format.R8G8B8A8_UNorm, 128);
    }

    public void InvalidateHistory() => _historyValid = false;

    internal VolumetricCbData BuildConstantBuffer(
        Matrix4x4 view,
        Matrix4x4 viewProj,
        Matrix4x4 invViewProj,
        Matrix4x4[] cascadeVps,
        Vector4 cascadeSplits,
        Vector3 cameraPos,
        float nearZ,
        double timeSec,
        Vector3 sunDirToSky,
        Vector3 sunColorIntensity,
        int viewportW,
        int viewportH,
        int activeFogCount,
        float terrainBaseY,
        Vector3 dominantFogVelocity,
        RenderSettings settings)
    {
        var v = settings.VolumetricLighting;
        var c = settings.VolumetricClouds;
        var s = settings.Sun;
        _frameCounter++;
        float dt = _lastTimeSec > 0.0 ? (float)Math.Clamp(timeSec - _lastTimeSec, 0.0001, 0.1) : 0.0166f;
        _lastTimeSec = timeSec;

        return new VolumetricCbData
        {
            ViewProj = viewProj,
            InvViewProj = invViewProj,
            PrevViewProj = _historyValid ? _prevViewProj : viewProj,
            View = view,
            PrevView = _historyValid ? _prevView : view,
            CascadeViewProj0 = cascadeVps[0],
            CascadeViewProj1 = cascadeVps[1],
            CascadeViewProj2 = cascadeVps[2],
            CascadeViewProj3 = cascadeVps[3],
            CascadeSplits = cascadeSplits,
            CameraPos = cameraPos,
            Time = (float)timeSec,
            SunDir = sunDirToSky,
            Enabled = (v.Enabled && settings.Atmosphere.Enabled) ? 1f : 0f,
            SunColor = s.Enabled ? sunColorIntensity : Vector3.Zero,
            GodRaysEnabled = (v.GodRaysEnabled && s.Enabled) ? 1 : 0,
            ScatteringAlbedo = v.ScatteringAlbedo,
            ScatteringIntensity = v.ScatteringIntensity,
            Absorption = v.Absorption,
            Extinction = v.Extinction,
            Anisotropy = v.Anisotropy,
            MultiScatter = v.MultipleScattering,
            AmbientContrib = v.AmbientContribution,
            HeightFogEnabled = v.HeightFogEnabled ? 1 : 0,
            FogDensity = v.FogDensity,
            BaseHeight = v.BaseHeightMeters,
            HeightFalloff = v.HeightFalloff,
            MaxFogDist = Math.Min(v.MaxFogDistanceMeters, Math.Max(v.NearFieldDistanceMeters, 60f)),
            CloudShadowsEnabled = (v.CloudShadowsEnabled && c.Enabled && c.CloudShadowsEnabled) ? 1 : 0,
            ObjectShadowsEnabled = (v.ObjectShadowsEnabled && s.CastShadows) ? 1 : 0,
            ShadowStrength = v.ShadowStrength,
            ShadowFiltering = v.ShadowFiltering ? 1 : 0,
            DensityNoiseEnabled = v.DensityNoiseEnabled ? 1 : 0,
            NoiseScale = v.NoiseScale,
            NoiseStrength = v.NoiseStrength,
            NoiseSpeed = v.NoiseSpeed,
            WindDirRad = c.WindDirectionDegrees * (MathF.PI / 180f),
            CloudShadowDist = c.ShadowDistanceMeters,
            FroxelDims = new Vector3(_froxelW, _froxelH, _froxelD),
            NearZ = Math.Max(nearZ, 0.25f),
            FarZ = Math.Max(v.NearFieldDistanceMeters, 60f),
            CascadeCount = Math.Clamp(s.CascadeCount, 1, 4),
            TemporalEnabled = v.TemporalReprojection ? 1 : 0,
            TemporalBlend = v.TemporalBlend,
            JitterEnabled = v.JitterEnabled ? 1 : 0,
            HighQualityUpsample = v.HighQualityUpsampling ? 1 : 0,
            DebugView = (int)settings.DebugView,
            FrameIndex = _frameCounter,
            ViewportSize = new Vector2(viewportW, viewportH),
            HistoryValid = _historyValid ? 1f : 0f,
            SunShadowDist = s.ShadowDistance,
            NearFieldDist = Math.Max(v.NearFieldDistanceMeters, 60f),
            FarFieldDist = Math.Max(v.FarFieldDistanceMeters, v.NearFieldDistanceMeters + 100f),
            FarFieldEnabled = v.AtmosphericLightShaftsEnabled ? 1 : 0,
            CloudShadowContrast = v.CloudShadowContrast,
            CloudBaseAlt = c.BaseAltitudeMeters,
            CloudTopAlt = Math.Max(c.TopAltitudeMeters, c.BaseAltitudeMeters + 200f),
            HaloIntensity = s.AtmosphericHalo,
            BloomIntensity = settings.PostProcessing.BloomEnabled ? settings.PostProcessing.BloomIntensity : 0f,
            FogVolumeCount = activeFogCount,
            TerrainBaseY = terrainBaseY,
            SpatialSmoothing = Math.Clamp(v.SpatialSmoothing, 0f, 1f),
            InterpolationQuality = Math.Clamp(v.InterpolationQuality, 0, 2),
            IntegrationQuality = Math.Clamp(v.IntegrationQuality, 0, 1),
            Noise3DRes = v.Noise3DResolution <= 64 ? 64 : 128,
            DominantFogVelocity = dominantFogVelocity,
            DeltaTime = dt,
            TerrainHeightBoundsXZ = _terrainHeightBoundsXZ,
            HasTerrainHeightfield = _hasTerrainHeightfield ? 1 : 0
        };
    }

    public unsafe void UploadTerrainHeightfield(ID3D12GraphicsCommandList cmd, float[]? grid128x128, float minX, float minZ, float width, float length)
    {
        if (grid128x128 is null || grid128x128.Length != 128 * 128 || _terrainHeightTex is null || _terrainHeightUpload is null)
        {
            _hasTerrainHeightfield = false;
            return;
        }

        _terrainHeightBoundsXZ = new Vector4(minX, minZ, 1f / Math.Max(width, 1f), 1f / Math.Max(length, 1f));
        _hasTerrainHeightfield = true;

        const uint rowPitch = 512; // 128 * 4 bytes = 512 bytes (already 256B aligned)
        void* pMapped = null;
        _terrainHeightUpload.Map(0, null, &pMapped);
        fixed (float* pSrc = grid128x128)
        {
            Buffer.MemoryCopy(pSrc, pMapped, rowPitch * 128, 128 * 128 * sizeof(float));
        }
        _terrainHeightUpload.Unmap(0);

        cmd.ResourceBarrierTransition(_terrainHeightTex, ResourceStates.NonPixelShaderResource, ResourceStates.CopyDest);
        var dstLoc = new TextureCopyLocation(_terrainHeightTex, 0);
        var srcLoc = new TextureCopyLocation(_terrainHeightUpload, new PlacedSubresourceFootPrint
        {
            Offset = 0,
            Footprint = new SubresourceFootPrint(Format.R32_Float, 128, 128, 1, rowPitch)
        });
        cmd.CopyTextureRegion(dstLoc, 0, 0, 0, srcLoc);
        cmd.ResourceBarrierTransition(_terrainHeightTex, ResourceStates.CopyDest, ResourceStates.NonPixelShaderResource);
    }

    public int DispatchInject(ID3D12GraphicsCommandList cmd, ulong atmoCbAddr, ulong volCbAddr, Matrix4x4 view, Matrix4x4 viewProj)
    {
        int prevSrvSlot = _pingPong == 0 ? 116 : 117;
        ID3D12Resource currScat = _pingPong == 0 ? _froxelScatB! : _froxelScatA!;
        int currUavSlot = _pingPong == 0 ? 119 : 118;
        int currSrvSlot = _pingPong == 0 ? 117 : 116;

        cmd.ResourceBarrierTransition(currScat, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource, ResourceStates.UnorderedAccess);
        cmd.ResourceBarrierTransition(_froxelDebug!, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource, ResourceStates.UnorderedAccess);

        cmd.SetComputeRootSignature(_injectRootSig);
        cmd.SetPipelineState(_psoInject);
        cmd.SetComputeRootConstantBufferView(0, atmoCbAddr);
        cmd.SetComputeRootConstantBufferView(1, volCbAddr);
        cmd.SetComputeRootDescriptorTable(2, _getGpuHandle(110));
        cmd.SetComputeRootDescriptorTable(3, _getGpuHandle(prevSrvSlot));
        cmd.SetComputeRootDescriptorTable(4, _getGpuHandle(132));
        cmd.SetComputeRootDescriptorTable(5, _getGpuHandle(currUavSlot));
        cmd.SetComputeRootDescriptorTable(6, _getGpuHandle(120));
        cmd.SetComputeRootDescriptorTable(7, _getGpuHandle(134));
        cmd.Dispatch((uint)(_froxelW + 7) / 8, (uint)(_froxelH + 7) / 8, (uint)_froxelD);

        cmd.ResourceBarrierUnorderedAccessView(currScat);
        cmd.ResourceBarrierUnorderedAccessView(_froxelDebug!);
        cmd.ResourceBarrierTransition(currScat, ResourceStates.UnorderedAccess, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
        cmd.ResourceBarrierTransition(_froxelDebug!, ResourceStates.UnorderedAccess, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);

        _pingPong = 1 - _pingPong;
        _prevView = view;
        _prevViewProj = viewProj;
        _historyValid = true;
        return currSrvSlot;
    }

    public void DispatchIntegrate(ID3D12GraphicsCommandList cmd, ulong volCbAddr, int activeScatSrvSlot)
    {
        cmd.ResourceBarrierTransition(_froxelIntegrated!, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource, ResourceStates.UnorderedAccess);

        cmd.SetComputeRootSignature(_integrateRootSig);
        cmd.SetPipelineState(_psoIntegrate);
        cmd.SetComputeRootConstantBufferView(0, volCbAddr);
        cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(activeScatSrvSlot));
        cmd.SetComputeRootDescriptorTable(2, _getGpuHandle(121));
        cmd.Dispatch((uint)(_froxelW + 7) / 8, (uint)(_froxelH + 7) / 8, 1);

        cmd.ResourceBarrierUnorderedAccessView(_froxelIntegrated!);
        cmd.ResourceBarrierTransition(_froxelIntegrated!, ResourceStates.UnorderedAccess, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);
    }

    public void DrawComposite(ID3D12GraphicsCommandList cmd, ulong atmoCbAddr, ulong volCbAddr, int activeScatSrvSlot)
    {
        cmd.SetGraphicsRootSignature(_compositeRootSig);
        cmd.SetPipelineState(_psoComposite);
        cmd.SetGraphicsRootConstantBufferView(0, atmoCbAddr);
        cmd.SetGraphicsRootConstantBufferView(1, volCbAddr);
        cmd.SetGraphicsRootDescriptorTable(2, _getGpuHandle(125));
        cmd.SetGraphicsRootDescriptorTable(3, _getGpuHandle(activeScatSrvSlot));
        cmd.SetGraphicsRootDescriptorTable(4, _getGpuHandle(129));
        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.DrawInstanced(3, 1, 0, 0);
    }

    private ID3D12Resource CreateTex3D(int w, int h, int d, Format format, string name)
    {
        var tex = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture3D(format, (uint)w, (uint)h, (ushort)d, 1, ResourceFlags.AllowUnorderedAccess),
            ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
        tex.Name = name;
        return tex;
    }

    private void CreateSrv2D(ID3D12Resource res, Format format, int slot)
    {
        _device.CreateShaderResourceView(res, new ShaderResourceViewDescription
        {
            Format = format,
            ViewDimension = ShaderResourceViewDimension.Texture2D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture2D = new Texture2DShaderResourceView { MipLevels = 1 }
        }, _getCpuHandle(slot));
    }

    private void CreateSrv3D(ID3D12Resource res, Format format, int slot)
    {
        _device.CreateShaderResourceView(res, new ShaderResourceViewDescription
        {
            Format = format,
            ViewDimension = ShaderResourceViewDimension.Texture3D,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Texture3D = new Texture3DShaderResourceView { MipLevels = 1 }
        }, _getCpuHandle(slot));
    }

    private void CreateUav3D(ID3D12Resource res, int depth, Format format, int slot)
    {
        _device.CreateUnorderedAccessView(res, null, new UnorderedAccessViewDescription
        {
            Format = format,
            ViewDimension = UnorderedAccessViewDimension.Texture3D,
            Texture3D = new Texture3DUnorderedAccessView { MipSlice = 0, FirstWSlice = 0, WSize = (uint)depth }
        }, _getCpuHandle(slot));
    }

    public void Dispose()
    {
        _froxelScatA?.Dispose();
        _froxelScatB?.Dispose();
        _froxelDebug?.Dispose();
        _froxelIntegrated?.Dispose();

        _psoInject?.Dispose();
        _injectRootSig?.Dispose();
        _psoIntegrate?.Dispose();
        _integrateRootSig?.Dispose();
        _psoComposite?.Dispose();
        _compositeRootSig?.Dispose();
    }
}
