using System.Runtime.InteropServices;
using Engine.Core;
using SharpGen.Runtime;
using Vortice.DirectComposition;
using Vortice.Mathematics;

namespace Engine.Editor;

public sealed class DirectCompositionHost : IDisposable
{
    private IDCompositionDevice? _dcompDevice;
    private IDCompositionTarget? _dcompTarget;
    private IDCompositionVisual? _rootVisual;
    private IDCompositionVisual? _viewportVisual;
    private IDCompositionVisual? _webviewVisual;
    private ComObject? _swapChainComObject;
    private bool _disposed;

    public object? WebViewRootTargetComObject { get; private set; }

    public void Initialize(nint hwnd, nint dxgiSwapChainPtr)
    {
        _dcompDevice = DComp.DCompositionCreateDevice<IDCompositionDevice>(null!);
        _dcompDevice.CreateTargetForHwnd(hwnd, true, out _dcompTarget);
        _rootVisual = _dcompDevice.CreateVisual();
        _viewportVisual = _dcompDevice.CreateVisual();
        _webviewVisual = _dcompDevice.CreateVisual();

        _swapChainComObject = new ComObject(dxgiSwapChainPtr);
        _viewportVisual.SetContent(_swapChainComObject);

        _rootVisual.AddVisual(_viewportVisual, false, null);
        _rootVisual.AddVisual(_webviewVisual, true, _viewportVisual);
        _dcompTarget.SetRoot(_rootVisual);

        WebViewRootTargetComObject = Marshal.GetObjectForIUnknown(_webviewVisual.NativePointer);
        _dcompDevice.Commit();

        EngineLogger.Info("DComp", "DirectComposition visual tree initialized (DX12 viewport below WebView2 UI).");
    }

    public void UpdateViewportVisualBounds(int x, int y, int width, int height, bool visible)
    {
        if (_disposed || _dcompDevice is null || _viewportVisual is null) return;

        if (!visible || width <= 0 || height <= 0)
        {
            _viewportVisual.SetOffsetX(-10000f);
            _viewportVisual.SetOffsetY(-10000f);
            _viewportVisual.SetClip(new Vortice.RawRectF(0, 0, 1, 1));
        }
        else
        {
            _viewportVisual.SetOffsetX(x);
            _viewportVisual.SetOffsetY(y);
            _viewportVisual.SetClip(new Vortice.RawRectF(0, 0, width, height));
        }

        _dcompDevice.Commit();
    }

    public void Commit()
    {
        if (!_disposed)
        {
            _dcompDevice?.Commit();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (WebViewRootTargetComObject is not null)
        {
            Marshal.ReleaseComObject(WebViewRootTargetComObject);
            WebViewRootTargetComObject = null;
        }

        _webviewVisual?.Dispose();
        _viewportVisual?.Dispose();
        _rootVisual?.Dispose();
        _dcompTarget?.Dispose();
        _dcompDevice?.Dispose();
    }
}
