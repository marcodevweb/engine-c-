namespace Engine.Terrain;

/// <summary>
/// Memory-bounded dirty-patch Undo/Redo command storing only modified terrain sub-rectangles.
/// </summary>
public sealed class TerrainUndoCommand
{
    public string Id { get; } = Guid.NewGuid().ToString("N")[..8];
    public string OperationName { get; }
    public DateTime TimestampUtc { get; } = DateTime.UtcNow;
    public int MinX { get; }
    public int MinZ { get; }
    public int PatchWidth { get; }
    public int PatchHeight { get; }
    public float[] BeforeHeights { get; }
    public float[] AfterHeights { get; }

    public long MemoryBytes => (BeforeHeights.Length + AfterHeights.Length) * (long)sizeof(float) + 128;

    public TerrainUndoCommand(
        string operationName,
        int minX,
        int minZ,
        int patchWidth,
        int patchHeight,
        float[] beforeHeights,
        float[] afterHeights)
    {
        OperationName = operationName;
        MinX = minX;
        MinZ = minZ;
        PatchWidth = patchWidth;
        PatchHeight = patchHeight;
        BeforeHeights = beforeHeights;
        AfterHeights = afterHeights;
    }

    public void ApplyUndo(TerrainData terrain)
    {
        ApplyPatch(terrain, BeforeHeights);
    }

    public void ApplyRedo(TerrainData terrain)
    {
        ApplyPatch(terrain, AfterHeights);
    }

    private void ApplyPatch(TerrainData terrain, float[] source)
    {
        var hm = terrain.Heightmap;
        int res = hm.Resolution;
        for (int pz = 0; pz < PatchHeight; pz++)
        {
            int gz = MinZ + pz;
            if (gz < 0 || gz >= res) continue;
            int dstRow = gz * res;
            int srcRow = pz * PatchWidth;
            for (int px = 0; px < PatchWidth; px++)
            {
                int gx = MinX + px;
                if (gx < 0 || gx >= res) continue;
                hm.Heights[dstRow + gx] = source[srcRow + px];
            }
        }
        terrain.MarkDirty(new TerrainDirtyRegion
        {
            MinX = MinX,
            MinZ = MinZ,
            MaxX = MinX + PatchWidth - 1,
            MaxZ = MinZ + PatchHeight - 1,
            IsDirty = true
        });
    }
}

public sealed record TerrainHistoryEntryDto(
    string Id,
    string OperationName,
    int PatchWidth,
    int PatchHeight,
    long MemoryBytes,
    bool IsCurrentOrApplied
);

public sealed class TerrainHistory
{
    private readonly List<TerrainUndoCommand> _undoStack = new();
    private readonly List<TerrainUndoCommand> _redoStack = new();
    private readonly Dictionary<int, float> _activeOriginalSamples = new();
    private TerrainDirtyRegion _activeStrokeRegion = TerrainDirtyRegion.Empty;
    private string _activeOperationName = "Escultura";
    private bool _strokeActive;

    public long MaxMemoryBytes { get; set; } = 128L * 1024L * 1024L;
    public int MaxOperations { get; set; } = 120;

    public bool IsStrokeActive => _strokeActive;
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public int UndoCount => _undoStack.Count;
    public int RedoCount => _redoStack.Count;
    public long TotalMemoryBytes => _undoStack.Sum(c => c.MemoryBytes) + _redoStack.Sum(c => c.MemoryBytes);

    public void BeginOperation(string operationName)
    {
        _activeOriginalSamples.Clear();
        _activeStrokeRegion = TerrainDirtyRegion.Empty;
        _activeOperationName = operationName;
        _strokeActive = true;
    }

    public void RecordSampleBeforeWrite(TerrainHeightmap hm, int gx, int gz)
    {
        if (!_strokeActive) return;
        int idx = gz * hm.Resolution + gx;
        if (!_activeOriginalSamples.ContainsKey(idx))
        {
            _activeOriginalSamples[idx] = hm.Heights[idx];
        }
        _activeStrokeRegion.Expand(gx, gz);
    }

    public void RecordRegionBeforeWrite(TerrainHeightmap hm, int minX, int minZ, int maxX, int maxZ)
    {
        if (!_strokeActive) return;
        minX = Math.Clamp(minX, 0, hm.Resolution - 1);
        maxX = Math.Clamp(maxX, 0, hm.Resolution - 1);
        minZ = Math.Clamp(minZ, 0, hm.Resolution - 1);
        maxZ = Math.Clamp(maxZ, 0, hm.Resolution - 1);
        for (int z = minZ; z <= maxZ; z++)
        {
            int row = z * hm.Resolution;
            for (int x = minX; x <= maxX; x++)
            {
                int idx = row + x;
                if (!_activeOriginalSamples.ContainsKey(idx))
                    _activeOriginalSamples[idx] = hm.Heights[idx];
            }
        }
        _activeStrokeRegion.ExpandRect(minX, minZ, maxX, maxZ);
    }

    public TerrainUndoCommand? CommitOperation(TerrainData terrain)
    {
        if (!_strokeActive) return null;
        _strokeActive = false;

        if (!_activeStrokeRegion.IsDirty || _activeOriginalSamples.Count == 0)
        {
            _activeOriginalSamples.Clear();
            return null;
        }

        var hm = terrain.Heightmap;
        _activeStrokeRegion.Clamp(hm.Resolution);
        int minX = _activeStrokeRegion.MinX;
        int minZ = _activeStrokeRegion.MinZ;
        int w = _activeStrokeRegion.MaxX - minX + 1;
        int h = _activeStrokeRegion.MaxZ - minZ + 1;

        var before = new float[w * h];
        var after = new float[w * h];
        bool anyChange = false;

        for (int pz = 0; pz < h; pz++)
        {
            int gz = minZ + pz;
            int hmRow = gz * hm.Resolution;
            int pRow = pz * w;
            for (int px = 0; px < w; px++)
            {
                int gx = minX + px;
                int idx = hmRow + gx;
                float curr = hm.Heights[idx];
                float orig = _activeOriginalSamples.TryGetValue(idx, out var recorded) ? recorded : curr;
                before[pRow + px] = orig;
                after[pRow + px] = curr;
                if (MathF.Abs(orig - curr) > 1e-5f) anyChange = true;
            }
        }

        _activeOriginalSamples.Clear();
        _activeStrokeRegion = TerrainDirtyRegion.Empty;

        if (!anyChange) return null;

        var cmd = new TerrainUndoCommand(_activeOperationName, minX, minZ, w, h, before, after);
        _undoStack.Add(cmd);
        _redoStack.Clear();
        EnforceBudget();
        return cmd;
    }

    public void CancelOperation(TerrainData terrain)
    {
        if (!_strokeActive) return;
        _strokeActive = false;
        var hm = terrain.Heightmap;
        foreach (var kv in _activeOriginalSamples)
        {
            hm.Heights[kv.Key] = kv.Value;
        }
        if (_activeStrokeRegion.IsDirty)
        {
            terrain.MarkDirty(_activeStrokeRegion);
        }
        _activeOriginalSamples.Clear();
        _activeStrokeRegion = TerrainDirtyRegion.Empty;
    }

    public bool Undo(TerrainData terrain)
    {
        if (_undoStack.Count == 0) return false;
        var cmd = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        cmd.ApplyUndo(terrain);
        _redoStack.Add(cmd);
        return true;
    }

    public bool Redo(TerrainData terrain)
    {
        if (_redoStack.Count == 0) return false;
        var cmd = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        cmd.ApplyRedo(terrain);
        _undoStack.Add(cmd);
        return true;
    }

    public bool JumpToCommand(TerrainData terrain, string commandId)
    {
        int undoIdx = _undoStack.FindIndex(c => c.Id == commandId);
        if (undoIdx >= 0)
        {
            while (_undoStack.Count - 1 > undoIdx)
            {
                Undo(terrain);
            }
            return true;
        }

        int redoIdx = _redoStack.FindIndex(c => c.Id == commandId);
        if (redoIdx >= 0)
        {
            int steps = _redoStack.Count - redoIdx;
            for (int i = 0; i < steps; i++)
            {
                Redo(terrain);
            }
            return true;
        }
        return false;
    }

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
        _activeOriginalSamples.Clear();
        _activeStrokeRegion = TerrainDirtyRegion.Empty;
        _strokeActive = false;
    }

    public IReadOnlyList<TerrainHistoryEntryDto> GetEntriesSummary()
    {
        var list = new List<TerrainHistoryEntryDto>(_undoStack.Count + _redoStack.Count);
        foreach (var c in _undoStack)
            list.Add(new TerrainHistoryEntryDto(c.Id, c.OperationName, c.PatchWidth, c.PatchHeight, c.MemoryBytes, true));
        for (int i = _redoStack.Count - 1; i >= 0; i--)
        {
            var c = _redoStack[i];
            list.Add(new TerrainHistoryEntryDto(c.Id, c.OperationName, c.PatchWidth, c.PatchHeight, c.MemoryBytes, false));
        }
        return list;
    }

    private void EnforceBudget()
    {
        while (_undoStack.Count > MaxOperations || TotalMemoryBytes > MaxMemoryBytes)
        {
            if (_undoStack.Count <= 1) break;
            _undoStack.RemoveAt(0);
        }
    }
}
