using Vortice.Direct3D12;

namespace Engine.Graphics.D3D12;

/// <summary>
/// Manages independent per-object/submesh PBR material descriptor tables in slots 160..511
/// with path-fingerprint deduplication, cache reuse accounting, and safe VRAM budget tracking,
/// so 3D objects use their own BaseColor/Normal/Roughness/Metallic/AO/Emissive maps
/// without colliding with Terrain Layer 0 (slots 140..150) or Multi-Layer Terrain (512..524).
/// </summary>
internal sealed class D3D12ObjectMaterialLibrary : IDisposable
{
    public const int StartDescriptorSlot = 160;
    public const int MaxObjectMaterials = 31; // 160 + 31 * 11 = 501 < 512

    private sealed class Entry
    {
        public required string Key;
        public required int BaseSlot;
        public required ObjectPbrTextureSet TextureSet;
        public required D3D12TerrainMaterialResources Resources;
        public string Fingerprint = string.Empty;
        public bool Dirty = true;
    }

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Entry> _fingerprintCache = new(StringComparer.Ordinal);
    private int _nextSlotIndex;

    public int LoadedCount => _entries.Count;
    public int CacheHitCount { get; private set; }
    public long TotalEstimatedVramBytes => _entries.Values.Sum(e => e.Resources.EstimatedVramBytes);

    public int ResolveOrQueue(ObjectPbrTextureSet texSet)
    {
        string key = texSet.MaterialId;
        string fp = string.Join('|',
            texSet.BaseColorPath ?? "",
            texSet.NormalPath ?? "",
            texSet.RoughnessPath ?? "",
            texSet.AoPath ?? "",
            texSet.HeightPath ?? "",
            texSet.MetallicPath ?? "",
            texSet.EmissivePath ?? "",
            texSet.ClearCoatPath ?? "",
            texSet.ClearCoatRoughnessPath ?? "",
            texSet.NormalIsOpenGL ? "GL" : "DX");

        if (_entries.TryGetValue(key, out var existing))
        {
            if (string.Equals(existing.Fingerprint, fp, StringComparison.Ordinal))
            {
                CacheHitCount++;
                return existing.BaseSlot;
            }

            existing.TextureSet = texSet;
            existing.Fingerprint = fp;
            existing.Dirty = true;
            _fingerprintCache[fp] = existing;
            return existing.BaseSlot;
        }

        // Reuse identical immutable texture set if another key already loaded the exact same maps
        if (_fingerprintCache.TryGetValue(fp, out var sharedEntry))
        {
            CacheHitCount++;
            return sharedEntry.BaseSlot;
        }

        if (_nextSlotIndex >= MaxObjectMaterials)
            return 140; // Capacity safety fallback

        int baseSlot = StartDescriptorSlot + (_nextSlotIndex++ * D3D12TerrainMaterialResources.SlotsPerMaterial);
        var entry = new Entry
        {
            Key = key,
            BaseSlot = baseSlot,
            TextureSet = texSet,
            Resources = new D3D12TerrainMaterialResources(baseSlot),
            Fingerprint = fp,
            Dirty = true
        };
        _entries[key] = entry;
        _fingerprintCache[fp] = entry;
        return baseSlot;
    }

    public void UploadDirty(
        ID3D12Device device,
        ID3D12GraphicsCommandList cmd,
        Func<int, CpuDescriptorHandle> getCpuHandle,
        List<ID3D12Resource> staging)
    {
        foreach (var e in _entries.Values)
        {
            if (!e.Dirty) continue;
            e.Resources.UploadPbrLayerTextures(
                device, cmd,
                e.TextureSet.BaseColorPath,
                e.TextureSet.NormalPath,
                e.TextureSet.RoughnessPath,
                e.TextureSet.AoPath,
                e.TextureSet.HeightPath,
                e.TextureSet.MetallicPath,
                e.TextureSet.EmissivePath,
                e.TextureSet.ClearCoatPath,
                e.TextureSet.ClearCoatRoughnessPath,
                null, null, null, null,
                getCpuHandle,
                staging);
            e.Dirty = false;
        }
    }

    public bool TryGetDiagnostics(string materialId, out int width, out int height)
    {
        if (_entries.TryGetValue(materialId, out var e))
        {
            width = e.Resources.LoadedWidth;
            height = e.Resources.LoadedHeight;
            return width > 0 && height > 0;
        }
        width = height = 0;
        return false;
    }

    public void Dispose()
    {
        foreach (var e in _entries.Values) e.Resources.Dispose();
        _entries.Clear();
        _fingerprintCache.Clear();
        _nextSlotIndex = 0;
    }
}
