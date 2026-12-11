using System.Runtime.InteropServices;
using Engine.Core;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.Direct3D12.Debug;
using Vortice.DXGI;
using static Vortice.Direct3D12.D3D12;
using static Vortice.DXGI.DXGI;

namespace Engine.Graphics.D3D12;

public sealed class D3D12DeviceContext : IDisposable
{
    public IDXGIFactory4 Factory { get; private set; } = null!;
    public IDXGIAdapter1 Adapter { get; private set; } = null!;
    public ID3D12Device Device { get; private set; } = null!;
    public ID3D12CommandQueue GraphicsQueue { get; private set; } = null!;
    public string GpuName { get; private set; } = "Unknown GPU";
    public ulong DedicatedVramMb { get; private set; }
    public bool IsDisposed { get; private set; }
    public bool IsDebugLayerEnabled { get; private set; }
    private ID3D12InfoQueue? _infoQueue;

    public void Initialize(bool enableDebugLayer = false)
    {
        IsDebugLayerEnabled = enableDebugLayer;
        if (enableDebugLayer)
        {
            try
            {
                if (D3D12GetDebugInterface(out ID3D12Debug? debug).Success && debug is not null)
                {
                    debug.EnableDebugLayer();
                    debug.Dispose();
                    EngineLogger.Info("D3D12", "D3D12 Debug Layer enabled.");
                }
            }
            catch (Exception ex)
            {
                EngineLogger.Warn("D3D12", $"Could not enable D3D12 Debug Layer: {ex.Message}");
            }
        }

        Factory = CreateDXGIFactory2<IDXGIFactory4>(enableDebugLayer);

        IDXGIAdapter1? bestAdapter = null;
        AdapterDescription1 bestDesc = default;
        int bestScore = int.MinValue;

        if (Factory is IDXGIFactory6 factory6)
        {
            for (uint i = 0; factory6.EnumAdapterByGpuPreference(i, GpuPreference.HighPerformance, out IDXGIAdapter1? candidate).Success; i++)
            {
                if (candidate is null) continue;
                var desc = candidate.Description1;
                if ((desc.Flags & AdapterFlags.Software) != 0)
                {
                    candidate.Dispose();
                    continue;
                }

                if (!IsD3D12Supported(candidate))
                {
                    candidate.Dispose();
                    continue;
                }

                int score = ScoreAdapter(desc);
                EngineLogger.Info("DXGI", $"Adapter[{i}]: {desc.Description} | Vendor=0x{desc.VendorId:X4} | VRAM={desc.DedicatedVideoMemory / (1024 * 1024)} MB | Score={score}");
                if (score > bestScore)
                {
                    bestAdapter?.Dispose();
                    bestAdapter = candidate;
                    bestDesc = desc;
                    bestScore = score;
                }
                else
                {
                    candidate.Dispose();
                }
            }
        }

        if (bestAdapter is null)
        {
            for (uint i = 0; Factory.EnumAdapters1(i, out IDXGIAdapter1? candidate).Success; i++)
            {
                if (candidate is null) continue;
                var desc = candidate.Description1;
                if ((desc.Flags & AdapterFlags.Software) != 0 || !IsD3D12Supported(candidate))
                {
                    candidate.Dispose();
                    continue;
                }

                int score = ScoreAdapter(desc);
                if (score > bestScore)
                {
                    bestAdapter?.Dispose();
                    bestAdapter = candidate;
                    bestDesc = desc;
                    bestScore = score;
                }
                else
                {
                    candidate.Dispose();
                }
            }
        }

        if (bestAdapter is null)
        {
            throw new InvalidOperationException("No DirectX 12 compatible hardware GPU adapter was found.");
        }

        Adapter = bestAdapter;
        GpuName = bestDesc.Description.Trim();
        DedicatedVramMb = (ulong)(bestDesc.DedicatedVideoMemory / (1024UL * 1024UL));

        if (!D3D12CreateDevice(Adapter, FeatureLevel.Level_12_0, out ID3D12Device? device).Success || device is null)
        {
            device = D3D12CreateDevice<ID3D12Device>(Adapter, FeatureLevel.Level_11_0);
        }

        Device = device!;
        if (enableDebugLayer)
        {
            _infoQueue = Device.QueryInterfaceOrNull<ID3D12InfoQueue>();
            if (_infoQueue is not null)
            {
                EngineLogger.Info("D3D12", "D3D12 InfoQueue attached for explicit GPU message validation.");
            }
        }
        GraphicsQueue = Device.CreateCommandQueue(new CommandQueueDescription(CommandListType.Direct, CommandQueuePriority.Normal));
        GraphicsQueue.Name = "MainGraphicsQueue";

        EngineLogger.Info("D3D12", $"Selected GPU: {GpuName} ({DedicatedVramMb} MB VRAM)");
    }

    private static int ScoreAdapter(AdapterDescription1 desc)
    {
        int score = (int)Math.Min(int.MaxValue / 2, (long)(desc.DedicatedVideoMemory / (1024UL * 1024UL)));
        // Strongly prefer dedicated NVIDIA GPU (VendorId 0x10DE)
        if (desc.VendorId == 0x10DE || desc.Description.Contains("NVIDIA", StringComparison.OrdinalIgnoreCase))
        {
            score += 100_000;
        }
        else if (desc.VendorId == 0x1002) // AMD dedicated
        {
            score += 50_000;
        }
        else if (desc.VendorId == 0x8086) // Intel integrated
        {
            score += 1_000;
        }
        return score;
    }

    private static bool IsD3D12Supported(IDXGIAdapter1 adapter)
    {
        return D3D12CreateDevice(adapter, FeatureLevel.Level_11_0, out ID3D12Device? testDevice).Success && testDevice is not null &&
               DisposeAndTrue(testDevice);
    }

    private static bool DisposeAndTrue(IDisposable d)
    {
        d.Dispose();
        return true;
    }

    public bool CheckDeviceHealthy()
    {
        if (IsDisposed || Device is null) return false;
        var reason = Device.DeviceRemovedReason;
        if (reason.Failure)
        {
            EngineLogger.Error("D3D12", $"Device removed! HRESULT=0x{reason.Code:X8}");
            return false;
        }
        return true;
    }

    public (int Errors, int Warnings) FlushInfoQueueToLogger(string context = "Frame")
    {
        if (_infoQueue is null) return (0, 0);
        int errors = 0;
        int warnings = 0;
        try
        {
            ulong count = _infoQueue.NumStoredMessages;
            for (ulong i = 0; i < count; i++)
            {
                var msg = _infoQueue.GetMessage(i);
                string text = msg.Description ?? string.Empty;
                if (msg.Severity is MessageSeverity.Corruption or MessageSeverity.Error)
                {
                    errors++;
                    EngineLogger.Error("D3D12InfoQueue", $"[{context}] {msg.Category}/{msg.Id}: {text}");
                }
                else if (msg.Severity == MessageSeverity.Warning)
                {
                    warnings++;
                    EngineLogger.Warn("D3D12InfoQueue", $"[{context}] {msg.Category}/{msg.Id}: {text}");
                }
            }
            if (count > 0)
            {
                _infoQueue.ClearStoredMessages();
            }
        }
        catch (Exception ex)
        {
            EngineLogger.Warn("D3D12InfoQueue", $"[{context}] Could not read D3D12 InfoQueue: {ex.Message}");
        }
        return (errors, warnings);
    }

    public void Dispose()
    {
        if (IsDisposed) return;
        FlushInfoQueueToLogger("Dispose");
        IsDisposed = true;
        _infoQueue?.Dispose();
        GraphicsQueue?.Dispose();
        Device?.Dispose();
        Adapter?.Dispose();
        Factory?.Dispose();
    }
}
