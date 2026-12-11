using System.Numerics;
using Engine.Core;
using Vortice.D3DCompiler;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using ShaderResourceViewDimension = Vortice.Direct3D12.ShaderResourceViewDimension;

namespace Engine.Graphics.D3D12;

public sealed class D3D12VolumetricCloudSystem : IDisposable
{
    public const int BaseShapeSize = 128;
    public const int DetailSize = 32;
    public const int WeatherSize = 512;
    public const int CurlSize = 128;
    public const int BlueNoiseSize = 64;

    private ID3D12Device _device = null!;
    private Func<int, CpuDescriptorHandle> _getCpuHandle = null!;
    private Func<int, GpuDescriptorHandle> _getGpuHandle = null!;

    // Procedural Noise Resources
    private ID3D12Resource? _baseShapeTex;
    private ID3D12Resource? _detailTex;
    private ID3D12Resource? _weatherTex;
    private ID3D12Resource? _curlTex;
    private ID3D12Resource? _blueNoiseTex;

    // Runtime Volumetric Resources
    public ID3D12Resource? BaseShapeTex => _baseShapeTex;
    public ID3D12Resource? BlueNoiseTex => _blueNoiseTex;
    public ID3D12Resource? CloudShadowMap { get; private set; }
    private ID3D12Resource? _cloudRaw;
    private ID3D12Resource? _cloudDebug;
    private ID3D12Resource? _cloudHistoryA;
    private ID3D12Resource? _cloudHistoryB;
    private ID3D12Resource? _historyRejection;

    // Root Signatures & PSOs
    private ID3D12RootSignature? _noiseRootSig;
    private ID3D12PipelineState? _psoBaseShape;
    private ID3D12PipelineState? _psoDetail;
    private ID3D12PipelineState? _psoWeather;
    private ID3D12PipelineState? _psoCurl;
    private ID3D12PipelineState? _psoBlueNoise;

    private ID3D12RootSignature? _cloudShadowRootSig;
    private ID3D12PipelineState? _psoCloudShadow;

    private ID3D12RootSignature? _raymarchRootSig;
    private ID3D12PipelineState? _psoRaymarch;

    private ID3D12RootSignature? _temporalRootSig;
    private ID3D12PipelineState? _psoTemporal;

    private ID3D12RootSignature? _compositeRootSig;
    private ID3D12PipelineState? _psoComposite;

    private int _cloudWidth;
    private int _cloudHeight;
    private int _shadowRes = 512;
    private CloudRenderResolution _currentResolution = CloudRenderResolution.Half;

    private bool _noiseDirty = true;
    private bool _weatherDirty = true;
    private int _lastSeed = int.MinValue;
    private WeatherPreset _lastWeatherPreset = (WeatherPreset)(-1);

    private int _historyPingPong;
    private int _frameCounter;
    private int _shadowFrameCounter;
    private bool _historyValid;
    private Matrix4x4 _prevViewProj = Matrix4x4.Identity;

    public int CloudWidth => _cloudWidth;
    public int CloudHeight => _cloudHeight;

    public void Initialize(
        ID3D12Device device,
        Func<int, CpuDescriptorHandle> getCpuHandle,
        Func<int, GpuDescriptorHandle> getGpuHandle,
        ID3D12Resource transmittanceLut,
        ID3D12Resource skyViewLut,
        ID3D12Resource skyShBuffer)
    {
        _device = device;
        _getCpuHandle = getCpuHandle;
        _getGpuHandle = getGpuHandle;

        CreatePipelines();
        CreateProceduralNoiseResources();
        BindSharedAtmosphereSrvs(transmittanceLut, skyViewLut, skyShBuffer);
        CreateCloudShadowResource(_shadowRes);

        EngineLogger.Info("D3D12", "VolumetricCloudSystem initialized (3D Perlin-Worley + Raymarch + Temporal + CloudShadows).");
    }

    private void CreatePipelines()
    {
        using var includeHandler = new ShaderIncludeHandler(EnginePaths.ShadersDirectory);

        // 1. Noise Gen Pipeline (b0 + u0)
        {
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(0, 0), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 1, 0, 0)), ShaderVisibility.All)
            };
            _noiseRootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p)));

            var noisePath = Path.Combine(EnginePaths.ShadersDirectory, "CloudNoiseGen.hlsl");
            _psoBaseShape = CreateComputePso(_noiseRootSig, Compiler.CompileFromFile(noisePath, null!, includeHandler, "CS_GenerateBaseShape3D", "cs_5_0"));
            _psoDetail = CreateComputePso(_noiseRootSig, Compiler.CompileFromFile(noisePath, null!, includeHandler, "CS_GenerateDetail3D", "cs_5_0"));
            _psoWeather = CreateComputePso(_noiseRootSig, Compiler.CompileFromFile(noisePath, null!, includeHandler, "CS_GenerateWeatherMap2D", "cs_5_0"));
            _psoCurl = CreateComputePso(_noiseRootSig, Compiler.CompileFromFile(noisePath, null!, includeHandler, "CS_GenerateCurlNoise2D", "cs_5_0"));
            _psoBlueNoise = CreateComputePso(_noiseRootSig, Compiler.CompileFromFile(noisePath, null!, includeHandler, "CS_GenerateBlueNoise2D", "cs_5_0"));
        }

        // 2. Cloud Shadow Map Pipeline (b3 + t0..t1 + u0)
        {
            var wrapSampler = new StaticSamplerDescription(SamplerDescription.LinearWrap, ShaderVisibility.All, 0, 0);
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(3, 0), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 2, 0, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 1, 0, 0)), ShaderVisibility.All)
            };
            _cloudShadowRootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p, new[] { wrapSampler })));

            var cs = Compiler.CompileFromFile(Path.Combine(EnginePaths.ShadersDirectory, "CloudShadowMap.hlsl"), null!, includeHandler, "CS_CloudShadowMap", "cs_5_0");
            _psoCloudShadow = CreateComputePso(_cloudShadowRootSig, cs);
        }

        // 3. Volumetric Raymarch Pipeline (b2 + b3 + t0..t8 + u0..u1)
        {
            var samplers = new[]
            {
                new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.All, 0, 0),
                new StaticSamplerDescription(SamplerDescription.LinearWrap, ShaderVisibility.All, 1, 0),
                new StaticSamplerDescription(SamplerDescription.PointClamp, ShaderVisibility.All, 2, 0)
            };
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(2, 0), ShaderVisibility.All),
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(3, 0), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 9, 0, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 2, 0, 0)), ShaderVisibility.All)
            };
            _raymarchRootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p, samplers)));

            var cs = Compiler.CompileFromFile(Path.Combine(EnginePaths.ShadersDirectory, "VolumetricClouds.hlsl"), null!, includeHandler, "CS_VolumetricClouds", "cs_5_0");
            _psoRaymarch = CreateComputePso(_raymarchRootSig, cs);
        }

        // 4. Temporal Reprojection Pipeline (b3 + t0 + t1 + u0 + u1)
        {
            var samplers = new[]
            {
                new StaticSamplerDescription(SamplerDescription.LinearClamp, ShaderVisibility.All, 0, 0),
                new StaticSamplerDescription(SamplerDescription.PointClamp, ShaderVisibility.All, 1, 0)
            };
            var p = new[]
            {
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(3, 0), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 0, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 1, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 1, 0, 0)), ShaderVisibility.All),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.UnorderedAccessView, 1, 1, 0)), ShaderVisibility.All)
            };
            _temporalRootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p, samplers)));

            var cs = Compiler.CompileFromFile(Path.Combine(EnginePaths.ShadersDirectory, "CloudTemporal.hlsl"), null!, includeHandler, "CS_CloudTemporalReproject", "cs_5_0");
            _psoTemporal = CreateComputePso(_temporalRootSig, cs);
        }

        // 5. Cloud Composite Graphics Pipeline (b2 + b3 + t0..t7 + t8)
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
                new RootParameter1(RootParameterType.ConstantBufferView, new RootDescriptor1(3, 0), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 8, 0, 0)), ShaderVisibility.Pixel),
                new RootParameter1(new RootDescriptorTable1(new DescriptorRange1(DescriptorRangeType.ShaderResourceView, 1, 8, 0)), ShaderVisibility.Pixel)
            };
            _compositeRootSig = _device.CreateRootSignature(new VersionedRootSignatureDescription(
                new RootSignatureDescription1(RootSignatureFlags.None, p, samplers)));

            var compPath = Path.Combine(EnginePaths.ShadersDirectory, "CloudComposite.hlsl");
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

    private ID3D12PipelineState CreateComputePso(ID3D12RootSignature rootSig, ReadOnlyMemory<byte> bytecode)
    {
        return _device.CreateComputePipelineState(new ComputePipelineStateDescription
        {
            RootSignature = rootSig,
            ComputeShader = bytecode.Span.ToArray()
        });
    }

    private void CreateProceduralNoiseResources()
    {
        _baseShapeTex = CreateTex3D(BaseShapeSize, Format.R8G8B8A8_UNorm, "CloudBaseShape3D");
        _detailTex = CreateTex3D(DetailSize, Format.R8G8B8A8_UNorm, "CloudDetail3D");
        _weatherTex = CreateTex2D(WeatherSize, WeatherSize, Format.R8G8B8A8_UNorm, "CloudWeatherMap2D");
        _curlTex = CreateTex2D(CurlSize, CurlSize, Format.R8G8B8A8_UNorm, "CloudCurlNoise2D");
        _blueNoiseTex = CreateTex2D(BlueNoiseSize, BlueNoiseSize, Format.R8G8B8A8_UNorm, "CloudBlueNoise2D");

        // Noise UAVs at 30..34
        CreateUav3D(_baseShapeTex, BaseShapeSize, Format.R8G8B8A8_UNorm, 30);
        CreateUav3D(_detailTex, DetailSize, Format.R8G8B8A8_UNorm, 31);
        CreateUav2D(_weatherTex, Format.R8G8B8A8_UNorm, 32);
        CreateUav2D(_curlTex, Format.R8G8B8A8_UNorm, 33);
        CreateUav2D(_blueNoiseTex, Format.R8G8B8A8_UNorm, 34);

        // CloudShadowMap inputs at 35..36
        CreateSrv3D(_baseShapeTex, Format.R8G8B8A8_UNorm, 35);
        CreateSrv2D(_weatherTex, Format.R8G8B8A8_UNorm, 36);

        // Raymarch SRVs at 40..44
        CreateSrv3D(_baseShapeTex, Format.R8G8B8A8_UNorm, 40);
        CreateSrv3D(_detailTex, Format.R8G8B8A8_UNorm, 41);
        CreateSrv2D(_weatherTex, Format.R8G8B8A8_UNorm, 42);
        CreateSrv2D(_curlTex, Format.R8G8B8A8_UNorm, 43);
        CreateSrv2D(_blueNoiseTex, Format.R8G8B8A8_UNorm, 44);

        // Composite debug SRVs at 64..66
        CreateSrv2D(_weatherTex, Format.R8G8B8A8_UNorm, 64);
        CreateSrv3D(_baseShapeTex, Format.R8G8B8A8_UNorm, 65);
        CreateSrv3D(_detailTex, Format.R8G8B8A8_UNorm, 66);
    }

    public void BindSharedAtmosphereSrvs(ID3D12Resource transmittanceLut, ID3D12Resource skyViewLut, ID3D12Resource skyShBuffer)
    {
        CreateSrv2D(transmittanceLut, Format.R16G16B16A16_Float, 45);
        CreateSrv2D(skyViewLut, Format.R16G16B16A16_Float, 46);
        _device.CreateShaderResourceView(skyShBuffer, new ShaderResourceViewDescription
        {
            Format = Format.Unknown,
            ViewDimension = ShaderResourceViewDimension.Buffer,
            Shader4ComponentMapping = ShaderComponentMapping.Default,
            Buffer = new BufferShaderResourceView { FirstElement = 0, NumElements = 9, StructureByteStride = 16 }
        }, _getCpuHandle(47));
    }

    public void BindViewportSrvs(ID3D12Resource sceneDepth, ID3D12Resource hdrPreCloudCopy)
    {
        CreateSrv2D(sceneDepth, Format.R32_Float, 48);
        CreateSrv2D(hdrPreCloudCopy, Format.R16G16B16A16_Float, 60);
        CreateSrv2D(sceneDepth, Format.R32_Float, 61);
    }

    public void EnsureCloudShadowResolution(int resolution)
    {
        int clamped = Math.Clamp(resolution, 256, 2048);
        if (CloudShadowMap is not null && clamped == _shadowRes) return;
        CreateCloudShadowResource(clamped);
    }

    private void CreateCloudShadowResource(int res)
    {
        CloudShadowMap?.Dispose();
        _shadowRes = res;
        CloudShadowMap = CreateTex2D(res, res, Format.R16_Float, "CloudShadowMap");

        // Slot 9 for PBR Lit Pass
        CreateSrv2D(CloudShadowMap, Format.R16_Float, 9);
        // Slot 63 for Composite Debug View
        CreateSrv2D(CloudShadowMap, Format.R16_Float, 63);
        // Slot 37 UAV for CloudShadowMap CS
        CreateUav2D(CloudShadowMap, Format.R16_Float, 37);
    }

    public void EnsureViewportResources(int viewportW, int viewportH, CloudRenderResolution resolutionMode)
    {
        int div = resolutionMode switch
        {
            CloudRenderResolution.Quarter => 4,
            CloudRenderResolution.Half => 2,
            _ => 1
        };
        int cw = Math.Max(64, viewportW / div);
        int ch = Math.Max(64, viewportH / div);

        if (_cloudRaw is not null && cw == _cloudWidth && ch == _cloudHeight && resolutionMode == _currentResolution)
        {
            return;
        }

        _cloudRaw?.Dispose();
        _cloudDebug?.Dispose();
        _cloudHistoryA?.Dispose();
        _cloudHistoryB?.Dispose();
        _historyRejection?.Dispose();

        _cloudWidth = cw;
        _cloudHeight = ch;
        _currentResolution = resolutionMode;
        _historyValid = false;

        _cloudRaw = CreateTex2D(cw, ch, Format.R16G16B16A16_Float, "CloudRaw");
        _cloudDebug = CreateTex2D(cw, ch, Format.R16G16B16A16_Float, "CloudDebug");
        _cloudHistoryA = CreateTex2D(cw, ch, Format.R16G16B16A16_Float, "CloudHistoryA");
        _cloudHistoryB = CreateTex2D(cw, ch, Format.R16G16B16A16_Float, "CloudHistoryB");
        _historyRejection = CreateTex2D(cw, ch, Format.R16_Float, "CloudHistoryRejection");

        // UAVs for Raymarch (50, 51)
        CreateUav2D(_cloudRaw, Format.R16G16B16A16_Float, 50);
        CreateUav2D(_cloudDebug, Format.R16G16B16A16_Float, 51);

        // SRVs & UAVs for Temporal
        CreateSrv2D(_cloudRaw, Format.R16G16B16A16_Float, 54);
        CreateSrv2D(_cloudHistoryA, Format.R16G16B16A16_Float, 55);
        CreateSrv2D(_cloudHistoryB, Format.R16G16B16A16_Float, 56);
        CreateUav2D(_cloudHistoryA, Format.R16G16B16A16_Float, 57);
        CreateUav2D(_cloudHistoryB, Format.R16G16B16A16_Float, 58);
        CreateUav2D(_historyRejection, Format.R16_Float, 59);

        // SRVs for Composite (62, 67)
        CreateSrv2D(_cloudDebug, Format.R16G16B16A16_Float, 62);
        CreateSrv2D(_historyRejection, Format.R16_Float, 67);
    }

    public void InvalidateHistory() => _historyValid = false;

    internal unsafe void DispatchProceduralNoiseIfNeeded(
        ID3D12GraphicsCommandList cmd,
        VolumetricCloudSettings clouds,
        Func<NoiseGenCbData, ulong> allocNoiseCb)
    {
        if (clouds.Seed != _lastSeed)
        {
            _lastSeed = clouds.Seed;
            _noiseDirty = true;
            _weatherDirty = true;
            _historyValid = false;
        }
        if (clouds.WeatherPreset != _lastWeatherPreset)
        {
            _lastWeatherPreset = clouds.WeatherPreset;
            _weatherDirty = true;
        }

        if (!_noiseDirty && !_weatherDirty) return;

        cmd.SetComputeRootSignature(_noiseRootSig);

        if (_noiseDirty)
        {
            _noiseDirty = false;
            const ResourceStates shaderReadable = ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource;

            // Base Shape 3D (128^3)
            cmd.ResourceBarrierTransition(_baseShapeTex!, shaderReadable, ResourceStates.UnorderedAccess);
            cmd.SetPipelineState(_psoBaseShape);
            cmd.SetComputeRootConstantBufferView(0, allocNoiseCb(new NoiseGenCbData { TexSize = BaseShapeSize, Seed = clouds.Seed, WeatherCoverage = clouds.Coverage, WeatherScale = clouds.WeatherMapScale }));
            cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(30));
            cmd.Dispatch(BaseShapeSize / 4, BaseShapeSize / 4, BaseShapeSize / 4);
            cmd.ResourceBarrierUnorderedAccessView(_baseShapeTex!);
            cmd.ResourceBarrierTransition(_baseShapeTex!, ResourceStates.UnorderedAccess, shaderReadable);

            // Detail 3D (32^3)
            cmd.ResourceBarrierTransition(_detailTex!, shaderReadable, ResourceStates.UnorderedAccess);
            cmd.SetPipelineState(_psoDetail);
            cmd.SetComputeRootConstantBufferView(0, allocNoiseCb(new NoiseGenCbData { TexSize = DetailSize, Seed = clouds.Seed, WeatherCoverage = clouds.Coverage, WeatherScale = clouds.WeatherMapScale }));
            cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(31));
            cmd.Dispatch(DetailSize / 4, DetailSize / 4, DetailSize / 4);
            cmd.ResourceBarrierUnorderedAccessView(_detailTex!);
            cmd.ResourceBarrierTransition(_detailTex!, ResourceStates.UnorderedAccess, shaderReadable);

            // Curl 2D (128^2)
            cmd.ResourceBarrierTransition(_curlTex!, shaderReadable, ResourceStates.UnorderedAccess);
            cmd.SetPipelineState(_psoCurl);
            cmd.SetComputeRootConstantBufferView(0, allocNoiseCb(new NoiseGenCbData { TexSize = CurlSize, Seed = clouds.Seed }));
            cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(33));
            cmd.Dispatch(CurlSize / 8, CurlSize / 8, 1);
            cmd.ResourceBarrierUnorderedAccessView(_curlTex!);
            cmd.ResourceBarrierTransition(_curlTex!, ResourceStates.UnorderedAccess, shaderReadable);

            // Blue Noise 2D (64^2)
            cmd.ResourceBarrierTransition(_blueNoiseTex!, shaderReadable, ResourceStates.UnorderedAccess);
            cmd.SetPipelineState(_psoBlueNoise);
            cmd.SetComputeRootConstantBufferView(0, allocNoiseCb(new NoiseGenCbData { TexSize = BlueNoiseSize, Seed = clouds.Seed }));
            cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(34));
            cmd.Dispatch(BlueNoiseSize / 8, BlueNoiseSize / 8, 1);
            cmd.ResourceBarrierUnorderedAccessView(_blueNoiseTex!);
            cmd.ResourceBarrierTransition(_blueNoiseTex!, ResourceStates.UnorderedAccess, shaderReadable);
        }

        if (_weatherDirty)
        {
            _weatherDirty = false;
            const ResourceStates shaderReadable = ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource;
            cmd.ResourceBarrierTransition(_weatherTex!, shaderReadable, ResourceStates.UnorderedAccess);
            cmd.SetPipelineState(_psoWeather);
            cmd.SetComputeRootConstantBufferView(0, allocNoiseCb(new NoiseGenCbData { TexSize = WeatherSize, Seed = clouds.Seed, WeatherCoverage = clouds.Coverage, WeatherScale = clouds.WeatherMapScale }));
            cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(32));
            cmd.Dispatch(WeatherSize / 8, WeatherSize / 8, 1);
            cmd.ResourceBarrierUnorderedAccessView(_weatherTex!);
            cmd.ResourceBarrierTransition(_weatherTex!, ResourceStates.UnorderedAccess, shaderReadable);
        }
    }

    internal CloudCbData BuildConstantBuffer(
        Matrix4x4 viewProj,
        Matrix4x4 invViewProj,
        Vector3 cameraPos,
        double timeSec,
        Vector3 sunDirToSky,
        Vector3 sunColorIntensity,
        RenderSettings settings)
    {
        var c = settings.VolumetricClouds;
        float windRad = c.WindDirectionDegrees * (MathF.PI / 180f);
        float simTime = c.AnimationEnabled ? (float)timeSec : 0f;
        float windOffsetMag = simTime * c.WindSpeedMps * c.ShapeAnimationSpeed;

        // Reset temporal history on large camera teleports (> 80m in 1 frame)
        _frameCounter++;

        return new CloudCbData
        {
            ViewProj = viewProj,
            InvViewProj = invViewProj,
            PrevViewProj = _historyValid ? _prevViewProj : viewProj,
            CameraPos = cameraPos,
            Time = simTime,
            SunDir = sunDirToSky,
            Enabled = (c.Enabled && settings.Atmosphere.Enabled) ? 1.0f : 0.0f,
            SunColor = sunColorIntensity,
            Seed = c.Seed,
            ViewportSize = new Vector2(Math.Max(1, _cloudWidth * (c.RenderResolution == CloudRenderResolution.Quarter ? 4 : c.RenderResolution == CloudRenderResolution.Half ? 2 : 1)), Math.Max(1, _cloudHeight * (c.RenderResolution == CloudRenderResolution.Quarter ? 4 : c.RenderResolution == CloudRenderResolution.Half ? 2 : 1))),
            RenderSize = new Vector2(_cloudWidth, _cloudHeight),
            Coverage = c.Coverage,
            Density = c.Density,
            BaseScale = c.BaseShapeScale,
            DetailScale = c.DetailScale,
            Erosion = c.ErosionStrength,
            Turbulence = c.Turbulence,
            WeatherScale = c.WeatherMapScale,
            CloudType = (int)c.CloudType,
            BaseAlt = c.BaseAltitudeMeters,
            TopAlt = Math.Max(c.TopAltitudeMeters, c.BaseAltitudeMeters + 250f),
            MaxDist = c.MaxRenderDistanceMeters,
            ShadowDist = c.ShadowDistanceMeters,
            Scattering = c.Scattering,
            Absorption = c.Absorption,
            Extinction = c.Extinction,
            ForwardG = c.ForwardScattering,
            BackG = c.BackScattering,
            MultiScatter = c.MultipleScattering,
            Ambient = c.AmbientContribution,
            SilverLining = c.SilverLining,
            WindOffset = new Vector2(MathF.Cos(windRad), MathF.Sin(windRad)) * windOffsetMag,
            DetailWindSpeed = c.DetailAnimationSpeed,
            WeatherEvolSpeed = c.WeatherEvolutionSpeed,
            SelfShadow = c.SelfShadowing ? 1 : 0,
            CastTerrainShadows = c.CloudShadowsEnabled ? 1 : 0,
            ShadowIntensity = c.ShadowIntensity,
            ShadowSoftness = c.ShadowSoftness,
            PrimarySteps = c.PrimaryRaySteps,
            LightSteps = c.LightRaySteps,
            TemporalEnabled = c.TemporalReprojection ? 1 : 0,
            EmptySpaceSkip = c.EmptySpaceSkipping ? 1 : 0,
            AdaptiveSample = c.AdaptiveSampling ? 1 : 0,
            DebugView = (int)settings.DebugView,
            FrameIndex = _frameCounter,
            HistoryValid = _historyValid ? 1.0f : 0.0f,
            SunHalo = settings.Sun.AtmosphericHalo,
            SunLimbDarkening = settings.Sun.LimbDarkening,
            SunOcclusion = settings.Sun.CloudOcclusion ? 1 : 0
        };
    }

    public void DispatchCloudShadowMapIfDue(ID3D12GraphicsCommandList cmd, ulong cloudCbAddr, VolumetricCloudSettings clouds)
    {
        int rate = Math.Clamp(clouds.ShadowUpdateRate, 1, 8);
        if (_shadowFrameCounter % rate != 0 && _shadowFrameCounter > 0)
        {
            _shadowFrameCounter++;
            return;
        }
        _shadowFrameCounter++;

        cmd.ResourceBarrierTransition(CloudShadowMap!, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource, ResourceStates.UnorderedAccess);
        cmd.SetComputeRootSignature(_cloudShadowRootSig);
        cmd.SetPipelineState(_psoCloudShadow);
        cmd.SetComputeRootConstantBufferView(0, cloudCbAddr);
        cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(35));
        cmd.SetComputeRootDescriptorTable(2, _getGpuHandle(37));
        cmd.Dispatch((uint)(_shadowRes + 7) / 8, (uint)(_shadowRes + 7) / 8, 1);
        cmd.ResourceBarrierUnorderedAccessView(CloudShadowMap!);
        cmd.ResourceBarrierTransition(CloudShadowMap!, ResourceStates.UnorderedAccess, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);
    }

    public void DispatchRaymarch(ID3D12GraphicsCommandList cmd, ulong atmoCbAddr, ulong cloudCbAddr)
    {
        cmd.ResourceBarrierTransition(_cloudRaw!, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource, ResourceStates.UnorderedAccess);
        cmd.ResourceBarrierTransition(_cloudDebug!, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource, ResourceStates.UnorderedAccess);

        cmd.SetComputeRootSignature(_raymarchRootSig);
        cmd.SetPipelineState(_psoRaymarch);
        cmd.SetComputeRootConstantBufferView(0, atmoCbAddr);
        cmd.SetComputeRootConstantBufferView(1, cloudCbAddr);
        cmd.SetComputeRootDescriptorTable(2, _getGpuHandle(40));
        cmd.SetComputeRootDescriptorTable(3, _getGpuHandle(50));
        cmd.Dispatch((uint)(_cloudWidth + 7) / 8, (uint)(_cloudHeight + 7) / 8, 1);

        cmd.ResourceBarrierUnorderedAccessView(_cloudRaw!);
        cmd.ResourceBarrierUnorderedAccessView(_cloudDebug!);
        cmd.ResourceBarrierTransition(_cloudRaw!, ResourceStates.UnorderedAccess, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
        cmd.ResourceBarrierTransition(_cloudDebug!, ResourceStates.UnorderedAccess, ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
    }

    public int DispatchTemporal(ID3D12GraphicsCommandList cmd, ulong cloudCbAddr, Matrix4x4 currentViewProj)
    {
        int prevSlot = _historyPingPong == 0 ? 55 : 56;
        ID3D12Resource currRes = _historyPingPong == 0 ? _cloudHistoryB! : _cloudHistoryA!;
        int currUavSlot = _historyPingPong == 0 ? 58 : 57;
        int currSrvSlot = _historyPingPong == 0 ? 56 : 55;

        cmd.ResourceBarrierTransition(currRes, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource, ResourceStates.UnorderedAccess);
        cmd.ResourceBarrierTransition(_historyRejection!, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource, ResourceStates.UnorderedAccess);

        cmd.SetComputeRootSignature(_temporalRootSig);
        cmd.SetPipelineState(_psoTemporal);
        cmd.SetComputeRootConstantBufferView(0, cloudCbAddr);
        cmd.SetComputeRootDescriptorTable(1, _getGpuHandle(54)); // CloudRaw
        cmd.SetComputeRootDescriptorTable(2, _getGpuHandle(prevSlot));
        cmd.SetComputeRootDescriptorTable(3, _getGpuHandle(currUavSlot));
        cmd.SetComputeRootDescriptorTable(4, _getGpuHandle(59));
        cmd.Dispatch((uint)(_cloudWidth + 7) / 8, (uint)(_cloudHeight + 7) / 8, 1);

        cmd.ResourceBarrierUnorderedAccessView(currRes);
        cmd.ResourceBarrierUnorderedAccessView(_historyRejection!);
        cmd.ResourceBarrierTransition(currRes, ResourceStates.UnorderedAccess, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);
        cmd.ResourceBarrierTransition(_historyRejection!, ResourceStates.UnorderedAccess, ResourceStates.PixelShaderResource | ResourceStates.NonPixelShaderResource);

        _historyPingPong = 1 - _historyPingPong;
        _prevViewProj = currentViewProj;
        _historyValid = true;
        return currSrvSlot;
    }

    public void DrawComposite(ID3D12GraphicsCommandList cmd, ulong atmoCbAddr, ulong cloudCbAddr, int activeHistorySrvSlot)
    {
        cmd.SetGraphicsRootSignature(_compositeRootSig);
        cmd.SetPipelineState(_psoComposite);
        cmd.SetGraphicsRootConstantBufferView(0, atmoCbAddr);
        cmd.SetGraphicsRootConstantBufferView(1, cloudCbAddr);
        cmd.SetGraphicsRootDescriptorTable(2, _getGpuHandle(60));
        cmd.SetGraphicsRootDescriptorTable(3, _getGpuHandle(activeHistorySrvSlot));
        cmd.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        cmd.DrawInstanced(3, 1, 0, 0);
    }

    private ID3D12Resource CreateTex2D(int width, int height, Format format, string name)
    {
        var tex = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture2D(format, (uint)width, (uint)height, 1, 1, 1, 0, ResourceFlags.AllowUnorderedAccess),
            ResourceStates.NonPixelShaderResource | ResourceStates.PixelShaderResource);
        tex.Name = name;
        return tex;
    }

    private ID3D12Resource CreateTex3D(int size, Format format, string name)
    {
        var tex = _device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Texture3D(format, (uint)size, (uint)size, (ushort)size, 1, ResourceFlags.AllowUnorderedAccess),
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

    private void CreateUav2D(ID3D12Resource res, Format format, int slot)
    {
        _device.CreateUnorderedAccessView(res, null, new UnorderedAccessViewDescription
        {
            Format = format,
            ViewDimension = UnorderedAccessViewDimension.Texture2D,
            Texture2D = new Texture2DUnorderedAccessView { MipSlice = 0 }
        }, _getCpuHandle(slot));
    }

    private void CreateUav3D(ID3D12Resource res, int size, Format format, int slot)
    {
        _device.CreateUnorderedAccessView(res, null, new UnorderedAccessViewDescription
        {
            Format = format,
            ViewDimension = UnorderedAccessViewDimension.Texture3D,
            Texture3D = new Texture3DUnorderedAccessView { MipSlice = 0, FirstWSlice = 0, WSize = (uint)size }
        }, _getCpuHandle(slot));
    }

    public void Dispose()
    {
        _baseShapeTex?.Dispose();
        _detailTex?.Dispose();
        _weatherTex?.Dispose();
        _curlTex?.Dispose();
        _blueNoiseTex?.Dispose();
        CloudShadowMap?.Dispose();
        _cloudRaw?.Dispose();
        _cloudDebug?.Dispose();
        _cloudHistoryA?.Dispose();
        _cloudHistoryB?.Dispose();
        _historyRejection?.Dispose();

        _psoBaseShape?.Dispose();
        _psoDetail?.Dispose();
        _psoWeather?.Dispose();
        _psoCurl?.Dispose();
        _psoBlueNoise?.Dispose();
        _noiseRootSig?.Dispose();

        _psoCloudShadow?.Dispose();
        _cloudShadowRootSig?.Dispose();

        _psoRaymarch?.Dispose();
        _raymarchRootSig?.Dispose();

        _psoTemporal?.Dispose();
        _temporalRootSig?.Dispose();

        _psoComposite?.Dispose();
        _compositeRootSig?.Dispose();
    }
}
