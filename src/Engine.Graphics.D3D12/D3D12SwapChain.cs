using System.Runtime.InteropServices;
using Engine.Core;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Engine.Graphics.D3D12;

public sealed class D3D12SwapChain : IDisposable
{
    public const int BufferCount = 3;
    public const int MaxFrameLatency = 2;
    public const Format BackBufferFormat = Format.B8G8R8A8_UNorm;
    public const Format DepthFormat = Format.D32_Float;

    private readonly D3D12DeviceContext _context;
    private IDXGISwapChain3 _swapChain = null!;
    private IntPtr _frameLatencyWaitableObject;
    private ID3D12DescriptorHeap _rtvHeap = null!;
    private ID3D12DescriptorHeap _dsvHeap = null!;
    private readonly ID3D12Resource[] _backBuffers = new ID3D12Resource[BufferCount];
    private ID3D12Resource? _depthBuffer;
    private uint _rtvDescriptorSize;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObjectEx(IntPtr hHandle, uint dwMilliseconds, [MarshalAs(UnmanagedType.Bool)] bool bAlertable);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    public int Width { get; private set; }
    public int Height { get; private set; }
    public int CurrentBackBufferIndex => (int)_swapChain.CurrentBackBufferIndex;
    public IDXGISwapChain3 NativeSwapChain => _swapChain;

    public D3D12SwapChain(D3D12DeviceContext context)
    {
        _context = context;
    }

    public void InitializeForComposition(int width, int height)
    {
        Width = Math.Max(width, 64);
        Height = Math.Max(height, 64);

        var desc = new SwapChainDescription1
        {
            Width = (uint)Width,
            Height = (uint)Height,
            Format = BackBufferFormat,
            Stereo = false,
            SampleDescription = new SampleDescription(1, 0),
            BufferUsage = Usage.RenderTargetOutput,
            BufferCount = BufferCount,
            Scaling = Scaling.Stretch,
            SwapEffect = SwapEffect.FlipDiscard,
            AlphaMode = AlphaMode.Ignore,
            Flags = SwapChainFlags.FrameLatencyWaitableObject
        };

        using var swapChain1 = _context.Factory.CreateSwapChainForComposition(_context.GraphicsQueue, desc);
        _swapChain = swapChain1.QueryInterface<IDXGISwapChain3>();
        _swapChain.MaximumFrameLatency = MaxFrameLatency;
        _frameLatencyWaitableObject = _swapChain.FrameLatencyWaitableObject;

        _rtvHeap = _context.Device.CreateDescriptorHeap(new DescriptorHeapDescription(DescriptorHeapType.RenderTargetView, BufferCount));
        _dsvHeap = _context.Device.CreateDescriptorHeap(new DescriptorHeapDescription(DescriptorHeapType.DepthStencilView, 1));
        _rtvDescriptorSize = _context.Device.GetDescriptorHandleIncrementSize(DescriptorHeapType.RenderTargetView);

        CreateBufferViews();
        EngineLogger.Info("D3D12", $"Composition SwapChain created ({Width}x{Height}, triple-buffered {BackBufferFormat}, WaitableLatency={MaxFrameLatency}).");
    }

    public void WaitForNextFrameReady(uint timeoutMs = 100)
    {
        if (_frameLatencyWaitableObject != IntPtr.Zero)
        {
            WaitForSingleObjectEx(_frameLatencyWaitableObject, timeoutMs, true);
        }
    }

    public void Resize(int width, int height)
    {
        int w = Math.Max(width, 64);
        int h = Math.Max(height, 64);
        if (w == Width && h == Height) return;

        ReleaseBuffers();
        _swapChain.ResizeBuffers(BufferCount, (uint)w, (uint)h, BackBufferFormat, SwapChainFlags.FrameLatencyWaitableObject);
        Width = w;
        Height = h;
        CreateBufferViews();
    }

    public ID3D12Resource CurrentBackBuffer => _backBuffers[CurrentBackBufferIndex];

    public CpuDescriptorHandle CurrentRtvHandle
    {
        get
        {
            var handle = _rtvHeap.GetCPUDescriptorHandleForHeapStart();
            handle.Ptr += (nuint)(CurrentBackBufferIndex * _rtvDescriptorSize);
            return handle;
        }
    }

    public CpuDescriptorHandle DsvHandle => _dsvHeap.GetCPUDescriptorHandleForHeapStart();

    public void Present(bool vsync)
    {
        _swapChain.Present(vsync ? 1u : 0u, PresentFlags.None);
    }

    private void CreateBufferViews()
    {
        var rtvStart = _rtvHeap.GetCPUDescriptorHandleForHeapStart();
        for (int i = 0; i < BufferCount; i++)
        {
            _backBuffers[i] = _swapChain.GetBuffer<ID3D12Resource>((uint)i);
            var handle = rtvStart;
            handle.Ptr += (nuint)(i * _rtvDescriptorSize);
            _context.Device.CreateRenderTargetView(_backBuffers[i], null, handle);
        }

        var depthDesc = ResourceDescription.Texture2D(
            DepthFormat,
            (uint)Width,
            (uint)Height,
            arraySize: 1,
            mipLevels: 1,
            sampleCount: 1,
            sampleQuality: 0,
            flags: ResourceFlags.AllowDepthStencil);

        var clearValue = new ClearValue(DepthFormat, new DepthStencilValue(1.0f, 0));
        _depthBuffer = _context.Device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            depthDesc,
            ResourceStates.DepthWrite,
            clearValue);

        _context.Device.CreateDepthStencilView(_depthBuffer, new DepthStencilViewDescription
        {
            Format = DepthFormat,
            ViewDimension = DepthStencilViewDimension.Texture2D
        }, _dsvHeap.GetCPUDescriptorHandleForHeapStart());
    }

    private void ReleaseBuffers()
    {
        for (int i = 0; i < BufferCount; i++)
        {
            _backBuffers[i]?.Dispose();
            _backBuffers[i] = null!;
        }
        _depthBuffer?.Dispose();
        _depthBuffer = null;
    }

    public void Dispose()
    {
        ReleaseBuffers();
        if (_frameLatencyWaitableObject != IntPtr.Zero)
        {
            CloseHandle(_frameLatencyWaitableObject);
            _frameLatencyWaitableObject = IntPtr.Zero;
        }
        _rtvHeap?.Dispose();
        _dsvHeap?.Dispose();
        _swapChain?.Dispose();
    }
}
