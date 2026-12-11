namespace Engine.Terrain;

/// <summary>
/// Ordered stack of up to 5 independent terrain PBR layers (base + 4 secondary layers)
/// with deterministic weight normalization, zero-sum fallback, reordering, and legacy migration.
/// </summary>
public sealed class TerrainMaterialLayerStack
{
    public const int MaxLayers = 5;

    public List<TerrainMaterialLayer> Layers { get; set; } = new();
    public TerrainMaterialBlendSettings BlendSettings { get; set; } = new();

    public TerrainMaterialLayer? PrimaryLayer => Layers.Count > 0 ? Layers[0] : null;

    public bool AddLayer(TerrainMaterialLayer layer)
    {
        if (Layers.Count >= MaxLayers) return false;
        if (Layers.Any(l => string.Equals(l.Id, layer.Id, StringComparison.OrdinalIgnoreCase)))
            return false;

        if (layer.ManualPaintChannel < 0)
            layer.ManualPaintChannel = Math.Clamp(Layers.Count, 0, 3);
        Layers.Add(layer);
        return true;
    }

    public bool RemoveLayer(string layerId)
    {
        int idx = Layers.FindIndex(l => string.Equals(l.Id, layerId, StringComparison.OrdinalIgnoreCase));
        if (idx <= 0) return false; // Preserve primary fallback layer 0
        Layers.RemoveAt(idx);
        return true;
    }

    public bool MoveLayer(string layerId, int delta)
    {
        int idx = Layers.FindIndex(l => string.Equals(l.Id, layerId, StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return false;
        int target = Math.Clamp(idx + delta, 0, Layers.Count - 1);
        if (target == idx) return false;

        var item = Layers[idx];
        Layers.RemoveAt(idx);
        Layers.Insert(target, item);
        return true;
    }

    public void ResetRecommendedDefaults()
    {
        BlendSettings = new TerrainMaterialBlendSettings();
        foreach (var layer in Layers)
            layer.ApplyRecommendedDefaults(layer.CategoryKey);
    }

    /// <summary>
    /// Normalizes arbitrary non-negative layer weights and falls back to layer 0 when all weights are zero.
    /// </summary>
    public static void NormalizeWeights(Span<float> weights)
    {
        if (weights.IsEmpty) return;

        float sum = 0f;
        for (int i = 0; i < weights.Length; i++)
        {
            if (float.IsNaN(weights[i]) || float.IsInfinity(weights[i]) || weights[i] < 0f)
                weights[i] = 0f;
            sum += weights[i];
        }

        if (sum <= 1e-5f)
        {
            weights[0] = 1f;
            for (int i = 1; i < weights.Length; i++)
                weights[i] = 0f;
            return;
        }

        float inv = 1f / sum;
        for (int i = 0; i < weights.Length; i++)
            weights[i] *= inv;
    }

    /// <summary>
    /// Upgrades legacy single-layer V3.2/V3.3 terrain definitions into an initialized V3.4 stack
    /// while preserving original layer IDs, material paths, and recommended physical defaults.
    /// </summary>
    public static TerrainMaterialLayerStack MigrateLegacy(IReadOnlyList<TerrainMaterialLayer>? legacyLayers)
    {
        var stack = new TerrainMaterialLayerStack();
        if (legacyLayers is null || legacyLayers.Count == 0)
        {
            var baseLayer = new TerrainMaterialLayer
            {
                Id = "default",
                Name = "Base Padrão",
                AssetId = "builtin.checkerboard",
                CategoryKey = "soil",
                ManualPaintChannel = 0
            };
            baseLayer.ApplyRecommendedDefaults("soil");
            stack.AddLayer(baseLayer);
            return stack;
        }

        for (int i = 0; i < legacyLayers.Count && i < MaxLayers; i++)
        {
            var copy = legacyLayers[i].Clone();
            if (copy.PhysicalScaleMeters <= 0.01f) copy.PhysicalScaleMeters = 4.0f;
            if (copy.NormalStrength <= 0.01f) copy.NormalStrength = 1.0f;
            if (copy.RoughnessScale <= 0.01f) copy.RoughnessScale = 1.0f;
            if (copy.ManualPaintChannel < 0) copy.ManualPaintChannel = Math.Clamp(i, 0, 3);
            stack.AddLayer(copy);
        }
        return stack;
    }
}
