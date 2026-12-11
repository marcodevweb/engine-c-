using Vortice.Direct3D12;

namespace Engine.Graphics.D3D12;

public sealed class D3D12TimestampProfiler : IDisposable
{
    private const int MaxPasses = 16;
    private const int QueriesPerFrame = MaxPasses * 2;

    private ID3D12QueryHeap? _queryHeap;
    private readonly ID3D12Resource?[] _readbackBuffers = new ID3D12Resource?[D3D12SwapChain.BufferCount];
    private ulong _frequency = 1;
    private readonly string[] _passNames = new string[MaxPasses];
    private readonly bool[] _passActive = new bool[MaxPasses];
    private int _passCount;

    public IReadOnlyList<RenderPassTiming> LastTimings { get; private set; } = Array.Empty<RenderPassTiming>();
    public double LastTotalGpuMs { get; private set; }

    public void Initialize(ID3D12Device device, ID3D12CommandQueue queue)
    {
        try
        {
            queue.GetTimestampFrequency(out _frequency);
            if (_frequency == 0) _frequency = 1UL;
            _queryHeap = device.CreateQueryHeap<ID3D12QueryHeap>(new QueryHeapDescription(QueryHeapType.Timestamp, QueriesPerFrame * D3D12SwapChain.BufferCount));
            ulong bufSize = (ulong)(QueriesPerFrame * sizeof(ulong));
            for (int i = 0; i < D3D12SwapChain.BufferCount; i++)
            {
                _readbackBuffers[i] = device.CreateCommittedResource(
                    new HeapProperties(HeapType.Readback),
                    HeapFlags.None,
                    ResourceDescription.Buffer(bufSize),
                    ResourceStates.CopyDest);
            }
        }
        catch
        {
            _queryHeap = null;
        }
    }

    public void BeginFrame(int frameIndex)
    {
        ReadCompletedFrame(frameIndex);
        _passCount = 0;
        Array.Clear(_passActive);
    }

    public int BeginPass(ID3D12GraphicsCommandList cmd, int frameIndex, string name)
    {
        if (_queryHeap is null || _passCount >= MaxPasses) return -1;
        int passId = _passCount++;
        _passNames[passId] = name;
        _passActive[passId] = true;
        uint qIdx = (uint)(frameIndex * QueriesPerFrame + passId * 2);
        cmd.EndQuery(_queryHeap, QueryType.Timestamp, qIdx);
        return passId;
    }

    public void EndPass(ID3D12GraphicsCommandList cmd, int frameIndex, int passId)
    {
        if (_queryHeap is null || passId < 0 || passId >= MaxPasses) return;
        uint qIdx = (uint)(frameIndex * QueriesPerFrame + passId * 2 + 1);
        cmd.EndQuery(_queryHeap, QueryType.Timestamp, qIdx);
    }

    public void ResolveFrame(ID3D12GraphicsCommandList cmd, int frameIndex)
    {
        if (_queryHeap is null || _readbackBuffers[frameIndex] is null || _passCount == 0) return;
        uint startQuery = (uint)(frameIndex * QueriesPerFrame);
        cmd.ResolveQueryData(_queryHeap, QueryType.Timestamp, startQuery, (uint)(_passCount * 2), _readbackBuffers[frameIndex]!, 0);
    }

    private unsafe void ReadCompletedFrame(int frameIndex)
    {
        var buf = _readbackBuffers[frameIndex];
        if (buf is null || _passCount == 0) return;

        void* pData = null;
        try
        {
            buf.Map(0, null, &pData);
            ulong* ticks = (ulong*)pData;
            var list = new List<RenderPassTiming>(_passCount);
            double sum = 0;

            for (int i = 0; i < _passCount; i++)
            {
                if (!_passActive[i] || string.IsNullOrEmpty(_passNames[i])) continue;
                ulong t0 = ticks[i * 2];
                ulong t1 = ticks[i * 2 + 1];
                double ms = t1 > t0 ? ((t1 - t0) * 1000.0) / _frequency : 0.0;
                sum += ms;
                list.Add(new RenderPassTiming(_passNames[i], Math.Round(ms, 3)));
            }

            if (list.Count > 0)
            {
                LastTimings = list;
                LastTotalGpuMs = Math.Round(sum, 3);
            }
        }
        catch { }
        finally
        {
            try { buf.Unmap(0); } catch { }
        }
    }

    public void Dispose()
    {
        for (int i = 0; i < D3D12SwapChain.BufferCount; i++)
        {
            _readbackBuffers[i]?.Dispose();
            _readbackBuffers[i] = null;
        }
        _queryHeap?.Dispose();
        _queryHeap = null;
    }
}
