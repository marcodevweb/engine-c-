using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Engine.Graphics;

namespace Engine.Assets;

/// <summary>
/// Native glTF 2.0 / binary GLB importer supporting POSITION, NORMAL, TEXCOORD_0, TANGENT
/// (with MikkTSpace-compatible tangent generation fallback), multi-primitive submeshes,
/// and independent per-material PBR textures (NormalGL convention respected).
/// </summary>
public static class GltfMeshImporter
{
    private const uint GlbMagic = 0x46546C67;       // "glTF"
    private const uint GlbChunkJson = 0x4E4F534A;   // "JSON"
    private const uint GlbChunkBin = 0x004E4942;    // "BIN\0"

    public static MeshData Import(string gltfOrGlbPath, string meshId, string? extractedTextureCacheDir = null, long revision = 1)
    {
        if (string.IsNullOrWhiteSpace(gltfOrGlbPath) || !File.Exists(gltfOrGlbPath))
            throw new FileNotFoundException($"Arquivo glTF/GLB não encontrado: '{gltfOrGlbPath}'.", gltfOrGlbPath);

        byte[] rawBytes = File.ReadAllBytes(gltfOrGlbPath);
        string baseDir = Path.GetDirectoryName(Path.GetFullPath(gltfOrGlbPath)) ?? ".";
        string texOutDir = extractedTextureCacheDir ?? Path.Combine(baseDir, Path.GetFileNameWithoutExtension(gltfOrGlbPath) + "_Textures");

        string jsonText;
        byte[]? glbBinChunk = null;

        if (rawBytes.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(rawBytes.AsSpan(0, 4)) == GlbMagic)
        {
            uint version = BinaryPrimitives.ReadUInt32LittleEndian(rawBytes.AsSpan(4, 4));
            if (version != 2)
                throw new InvalidDataException($"Versão GLB não suportada: {version}.");

            int offset = 12;
            string? foundJson = null;
            while (offset + 8 <= rawBytes.Length)
            {
                uint chunkLen = BinaryPrimitives.ReadUInt32LittleEndian(rawBytes.AsSpan(offset, 4));
                uint chunkType = BinaryPrimitives.ReadUInt32LittleEndian(rawBytes.AsSpan(offset + 4, 4));
                offset += 8;
                if (offset + chunkLen > rawBytes.Length) break;

                if (chunkType == GlbChunkJson && foundJson is null)
                    foundJson = Encoding.UTF8.GetString(rawBytes, offset, (int)chunkLen).TrimEnd('\0', ' ');
                else if (chunkType == GlbChunkBin && glbBinChunk is null)
                {
                    glbBinChunk = new byte[chunkLen];
                    Buffer.BlockCopy(rawBytes, offset, glbBinChunk, 0, (int)chunkLen);
                }
                offset += (int)chunkLen;
            }
            jsonText = foundJson ?? throw new InvalidDataException("Chunk JSON ausente no arquivo GLB.");
        }
        else
        {
            jsonText = Encoding.UTF8.GetString(rawBytes);
        }

        using var doc = JsonDocument.Parse(jsonText);
        var root = doc.RootElement;

        var buffers = LoadBuffers(root, baseDir, glbBinChunk);
        var bufferViews = ParseBufferViews(root);
        var accessors = ParseAccessors(root);
        var materials = LoadMaterials(root, baseDir, buffers, bufferViews, texOutDir, Path.GetFileNameWithoutExtension(gltfOrGlbPath));

        var allVertices = new List<VertexPositionNormalUv>();
        var allIndices = new List<uint>();
        var submeshes = new List<MeshSubmesh>();

        var meshesEl = root.TryGetProperty("meshes", out var mProp) && mProp.ValueKind == JsonValueKind.Array
            ? mProp.EnumerateArray().ToArray()
            : Array.Empty<JsonElement>();

        if (meshesEl.Length == 0)
            throw new InvalidDataException($"Nenhuma malha encontrada em '{gltfOrGlbPath}'.");

        var nodeDraws = CollectMeshInstances(root);
        if (nodeDraws.Count == 0)
        {
            for (int mi = 0; mi < meshesEl.Length; mi++)
                nodeDraws.Add((mi, Matrix4x4.Identity, $"Mesh_{mi}"));
        }

        foreach (var (meshIndex, worldXform, nodeName) in nodeDraws)
        {
            if (meshIndex < 0 || meshIndex >= meshesEl.Length) continue;
            var meshEl = meshesEl[meshIndex];
            if (!meshEl.TryGetProperty("primitives", out var prims) || prims.ValueKind != JsonValueKind.Array)
                continue;

            MeshTangentGenerator.ComputeNormalMatrixRows(worldXform, out var n0, out var n1, out var n2, out float scaleSign);
            bool flipWinding = scaleSign < 0f;

            int primIdx = 0;
            foreach (var prim in prims.EnumerateArray())
            {
                if (!prim.TryGetProperty("attributes", out var attrs) || attrs.ValueKind != JsonValueKind.Object)
                    continue;
                if (!attrs.TryGetProperty("POSITION", out var posAccEl))
                    continue;

                var positions = ReadAccessorVec3(posAccEl.GetInt32(), accessors, bufferViews, buffers);
                if (positions.Length == 0) continue;

                Vector3[]? normals = attrs.TryGetProperty("NORMAL", out var nrmAccEl)
                    ? ReadAccessorVec3(nrmAccEl.GetInt32(), accessors, bufferViews, buffers)
                    : null;
                Vector2[] uvs = attrs.TryGetProperty("TEXCOORD_0", out var uvAccEl)
                    ? ReadAccessorVec2(uvAccEl.GetInt32(), accessors, bufferViews, buffers)
                    : new Vector2[positions.Length];
                Vector4[]? tangents = attrs.TryGetProperty("TANGENT", out var tanAccEl)
                    ? ReadAccessorVec4(tanAccEl.GetInt32(), accessors, bufferViews, buffers)
                    : null;

                uint[] primIndices = prim.TryGetProperty("indices", out var idxAccEl)
                    ? ReadAccessorIndices(idxAccEl.GetInt32(), accessors, bufferViews, buffers)
                    : Enumerable.Range(0, positions.Length).Select(x => (uint)x).ToArray();

                if (flipWinding)
                {
                    for (int k = 0; k + 2 < primIndices.Length; k += 3)
                        (primIndices[k + 1], primIndices[k + 2]) = (primIndices[k + 2], primIndices[k + 1]);
                }

                if (normals is null || normals.Length != positions.Length)
                    normals = ComputeSmoothNormals(positions, primIndices);

                var primVerts = new VertexPositionNormalUv[positions.Length];
                for (int i = 0; i < positions.Length; i++)
                {
                    var p = Vector3.Transform(positions[i], worldXform);
                    var n = TransformNormal(normals[i], n0, n1, n2);
                    Vector4 tan = tangents is not null && i < tangents.Length
                        ? TransformTangent(tangents[i], worldXform, scaleSign)
                        : new Vector4(1f, 0f, 0f, 1f);
                    primVerts[i] = new VertexPositionNormalUv(p, n, uvs[i], uvs[i], tan);
                }

                if (tangents is null || tangents.Length != positions.Length)
                {
                    MeshTangentGenerator.ComputeTangents(primVerts, primIndices);
                }

                uint vertexOffset = (uint)allVertices.Count;
                int startIndex = allIndices.Count;
                allVertices.AddRange(primVerts);
                for (int k = 0; k < primIndices.Length; k++)
                    allIndices.Add(vertexOffset + primIndices[k]);

                int matIdx = prim.TryGetProperty("material", out var matIdEl) ? matIdEl.GetInt32() : -1;
                TerrainMaterialParams matParams = (matIdx >= 0 && matIdx < materials.Length)
                    ? materials[matIdx]
                    : new TerrainMaterialParams { IsCheckerboard = false, BaseColor = Vector3.One, Roughness = 0.65f, Metallic = 0f };

                string subName = $"{nodeName}_Sub{primIdx}";
                submeshes.Add(new MeshSubmesh(startIndex, primIndices.Length, Math.Max(0, matIdx), subName, matParams));
                primIdx++;
            }
        }

        if (allVertices.Count == 0 || allIndices.Count == 0)
            throw new InvalidDataException($"Nenhuma geometria válida encontrada em '{gltfOrGlbPath}'.");

        var bMin = allVertices[0].Position;
        var bMax = allVertices[0].Position;
        for (int i = 1; i < allVertices.Count; i++)
        {
            bMin = Vector3.Min(bMin, allVertices[i].Position);
            bMax = Vector3.Max(bMax, allVertices[i].Position);
        }

        return new MeshData
        {
            Id = meshId,
            Vertices = allVertices.ToArray(),
            Indices = allIndices.ToArray(),
            Submeshes = submeshes,
            BoundsMin = bMin,
            BoundsMax = bMax,
            Revision = revision
        };
    }

    private sealed record GltfBufferView(int BufferIndex, int ByteOffset, int ByteLength, int ByteStride);
    private sealed record GltfAccessor(int BufferViewIndex, int ByteOffset, int ComponentType, int Count, string Type, bool Normalized);

    private static List<byte[]> LoadBuffers(JsonElement root, string baseDir, byte[]? glbBin)
    {
        var list = new List<byte[]>();
        if (!root.TryGetProperty("buffers", out var prop) || prop.ValueKind != JsonValueKind.Array)
        {
            if (glbBin is not null) list.Add(glbBin);
            return list;
        }

        int idx = 0;
        foreach (var b in prop.EnumerateArray())
        {
            if (b.TryGetProperty("uri", out var uriEl) && uriEl.ValueKind == JsonValueKind.String)
            {
                string uri = uriEl.GetString() ?? "";
                if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    int comma = uri.IndexOf(',');
                    list.Add(comma >= 0 ? Convert.FromBase64String(uri[(comma + 1)..]) : Array.Empty<byte>());
                }
                else
                {
                    string filePath = Path.Combine(baseDir, Uri.UnescapeDataString(uri).Replace('/', Path.DirectorySeparatorChar));
                    list.Add(File.Exists(filePath) ? File.ReadAllBytes(filePath) : Array.Empty<byte>());
                }
            }
            else if (idx == 0 && glbBin is not null)
            {
                list.Add(glbBin);
            }
            else
            {
                list.Add(Array.Empty<byte>());
            }
            idx++;
        }
        return list;
    }

    private static GltfBufferView[] ParseBufferViews(JsonElement root)
    {
        if (!root.TryGetProperty("bufferViews", out var prop) || prop.ValueKind != JsonValueKind.Array)
            return Array.Empty<GltfBufferView>();

        var list = new List<GltfBufferView>();
        foreach (var bv in prop.EnumerateArray())
        {
            int buf = bv.TryGetProperty("buffer", out var b) ? b.GetInt32() : 0;
            int off = bv.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0;
            int len = bv.TryGetProperty("byteLength", out var l) ? l.GetInt32() : 0;
            int stride = bv.TryGetProperty("byteStride", out var s) ? s.GetInt32() : 0;
            list.Add(new GltfBufferView(buf, off, len, stride));
        }
        return list.ToArray();
    }

    private static GltfAccessor[] ParseAccessors(JsonElement root)
    {
        if (!root.TryGetProperty("accessors", out var prop) || prop.ValueKind != JsonValueKind.Array)
            return Array.Empty<GltfAccessor>();

        var list = new List<GltfAccessor>();
        foreach (var acc in prop.EnumerateArray())
        {
            int bv = acc.TryGetProperty("bufferView", out var b) ? b.GetInt32() : -1;
            int off = acc.TryGetProperty("byteOffset", out var o) ? o.GetInt32() : 0;
            int comp = acc.TryGetProperty("componentType", out var c) ? c.GetInt32() : 5126;
            int cnt = acc.TryGetProperty("count", out var n) ? n.GetInt32() : 0;
            string type = acc.TryGetProperty("type", out var t) ? (t.GetString() ?? "SCALAR") : "SCALAR";
            bool norm = acc.TryGetProperty("normalized", out var nm) && nm.GetBoolean();
            list.Add(new GltfAccessor(bv, off, comp, cnt, type, norm));
        }
        return list.ToArray();
    }

    private static int ComponentSize(int componentType) => componentType switch
    {
        5120 or 5121 => 1,
        5122 or 5123 => 2,
        5125 or 5126 => 4,
        _ => 4
    };

    private static int TypeComponents(string type) => type switch
    {
        "VEC2" => 2,
        "VEC3" => 3,
        "VEC4" => 4,
        "MAT4" => 16,
        _ => 1
    };

    private static float ReadComponentAsFloat(ReadOnlySpan<byte> data, int compType, bool normalized)
    {
        return compType switch
        {
            5126 => BitConverter.ToSingle(data),
            5120 => normalized ? Math.Max(((sbyte)data[0]) / 127f, -1f) : (sbyte)data[0],
            5121 => normalized ? data[0] / 255f : data[0],
            5122 => normalized ? Math.Max(BinaryPrimitives.ReadInt16LittleEndian(data) / 32767f, -1f) : BinaryPrimitives.ReadInt16LittleEndian(data),
            5123 => normalized ? BinaryPrimitives.ReadUInt16LittleEndian(data) / 65535f : BinaryPrimitives.ReadUInt16LittleEndian(data),
            5125 => BinaryPrimitives.ReadUInt32LittleEndian(data),
            _ => 0f
        };
    }

    private static Vector3[] ReadAccessorVec3(int idx, GltfAccessor[] accs, GltfBufferView[] bvs, List<byte[]> bufs)
    {
        var acc = accs[idx];
        var bv = bvs[acc.BufferViewIndex];
        var buf = bufs[bv.BufferIndex];
        int compSz = ComponentSize(acc.ComponentType);
        int stride = bv.ByteStride > 0 ? bv.ByteStride : compSz * TypeComponents(acc.Type);
        int baseOff = bv.ByteOffset + acc.ByteOffset;
        var res = new Vector3[acc.Count];
        for (int i = 0; i < acc.Count; i++)
        {
            int o = baseOff + i * stride;
            res[i] = new Vector3(
                ReadComponentAsFloat(buf.AsSpan(o, compSz), acc.ComponentType, acc.Normalized),
                ReadComponentAsFloat(buf.AsSpan(o + compSz, compSz), acc.ComponentType, acc.Normalized),
                ReadComponentAsFloat(buf.AsSpan(o + compSz * 2, compSz), acc.ComponentType, acc.Normalized));
        }
        return res;
    }

    private static Vector2[] ReadAccessorVec2(int idx, GltfAccessor[] accs, GltfBufferView[] bvs, List<byte[]> bufs)
    {
        var acc = accs[idx];
        var bv = bvs[acc.BufferViewIndex];
        var buf = bufs[bv.BufferIndex];
        int compSz = ComponentSize(acc.ComponentType);
        int stride = bv.ByteStride > 0 ? bv.ByteStride : compSz * TypeComponents(acc.Type);
        int baseOff = bv.ByteOffset + acc.ByteOffset;
        var res = new Vector2[acc.Count];
        for (int i = 0; i < acc.Count; i++)
        {
            int o = baseOff + i * stride;
            res[i] = new Vector2(
                ReadComponentAsFloat(buf.AsSpan(o, compSz), acc.ComponentType, acc.Normalized),
                ReadComponentAsFloat(buf.AsSpan(o + compSz, compSz), acc.ComponentType, acc.Normalized));
        }
        return res;
    }

    private static Vector4[] ReadAccessorVec4(int idx, GltfAccessor[] accs, GltfBufferView[] bvs, List<byte[]> bufs)
    {
        var acc = accs[idx];
        var bv = bvs[acc.BufferViewIndex];
        var buf = bufs[bv.BufferIndex];
        int compSz = ComponentSize(acc.ComponentType);
        int stride = bv.ByteStride > 0 ? bv.ByteStride : compSz * TypeComponents(acc.Type);
        int baseOff = bv.ByteOffset + acc.ByteOffset;
        var res = new Vector4[acc.Count];
        for (int i = 0; i < acc.Count; i++)
        {
            int o = baseOff + i * stride;
            res[i] = new Vector4(
                ReadComponentAsFloat(buf.AsSpan(o, compSz), acc.ComponentType, acc.Normalized),
                ReadComponentAsFloat(buf.AsSpan(o + compSz, compSz), acc.ComponentType, acc.Normalized),
                ReadComponentAsFloat(buf.AsSpan(o + compSz * 2, compSz), acc.ComponentType, acc.Normalized),
                ReadComponentAsFloat(buf.AsSpan(o + compSz * 3, compSz), acc.ComponentType, acc.Normalized));
        }
        return res;
    }

    private static uint[] ReadAccessorIndices(int idx, GltfAccessor[] accs, GltfBufferView[] bvs, List<byte[]> bufs)
    {
        var acc = accs[idx];
        var bv = bvs[acc.BufferViewIndex];
        var buf = bufs[bv.BufferIndex];
        int compSz = ComponentSize(acc.ComponentType);
        int stride = bv.ByteStride > 0 ? bv.ByteStride : compSz;
        int baseOff = bv.ByteOffset + acc.ByteOffset;
        var res = new uint[acc.Count];
        for (int i = 0; i < acc.Count; i++)
        {
            int o = baseOff + i * stride;
            res[i] = acc.ComponentType switch
            {
                5121 => buf[o],
                5123 => BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(o, 2)),
                5125 => BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(o, 4)),
                _ => BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(o, 4))
            };
        }
        return res;
    }

    private static List<(int MeshIndex, Matrix4x4 World, string Name)> CollectMeshInstances(JsonElement root)
    {
        var result = new List<(int, Matrix4x4, string)>();
        if (!root.TryGetProperty("nodes", out var nodesEl) || nodesEl.ValueKind != JsonValueKind.Array)
            return result;

        var nodes = nodesEl.EnumerateArray().ToArray();
        var hasParent = new bool[nodes.Length];
        foreach (var n in nodes)
        {
            if (n.TryGetProperty("children", out var ch) && ch.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in ch.EnumerateArray())
                {
                    int ci = c.GetInt32();
                    if (ci >= 0 && ci < nodes.Length) hasParent[ci] = true;
                }
            }
        }

        void Visit(int nodeIdx, Matrix4x4 parentWorld)
        {
            if (nodeIdx < 0 || nodeIdx >= nodes.Length) return;
            var node = nodes[nodeIdx];
            var local = ParseNodeTransform(node);
            var world = local * parentWorld;
            string name = node.TryGetProperty("name", out var nm) ? (nm.GetString() ?? $"Node_{nodeIdx}") : $"Node_{nodeIdx}";
            if (node.TryGetProperty("mesh", out var meshEl) && meshEl.ValueKind == JsonValueKind.Number)
            {
                result.Add((meshEl.GetInt32(), world, name));
            }
            if (node.TryGetProperty("children", out var ch) && ch.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in ch.EnumerateArray())
                    Visit(c.GetInt32(), world);
            }
        }

        for (int i = 0; i < nodes.Length; i++)
        {
            if (!hasParent[i]) Visit(i, Matrix4x4.Identity);
        }
        return result;
    }

    private static Matrix4x4 ParseNodeTransform(JsonElement node)
    {
        if (node.TryGetProperty("matrix", out var mEl) && mEl.ValueKind == JsonValueKind.Array)
        {
            var m = mEl.EnumerateArray().Select(x => x.GetSingle()).ToArray();
            if (m.Length == 16)
            {
                // glTF stores column-major matrices; convert to System.Numerics row-major
                return new Matrix4x4(
                    m[0], m[1], m[2], m[3],
                    m[4], m[5], m[6], m[7],
                    m[8], m[9], m[10], m[11],
                    m[12], m[13], m[14], m[15]);
            }
        }

        var t = Vector3.Zero;
        if (node.TryGetProperty("translation", out var tEl) && tEl.ValueKind == JsonValueKind.Array)
        {
            var a = tEl.EnumerateArray().Select(x => x.GetSingle()).ToArray();
            if (a.Length == 3) t = new Vector3(a[0], a[1], a[2]);
        }

        var r = Quaternion.Identity;
        if (node.TryGetProperty("rotation", out var rEl) && rEl.ValueKind == JsonValueKind.Array)
        {
            var a = rEl.EnumerateArray().Select(x => x.GetSingle()).ToArray();
            if (a.Length == 4) r = Quaternion.Normalize(new Quaternion(a[0], a[1], a[2], a[3]));
        }

        var s = Vector3.One;
        if (node.TryGetProperty("scale", out var sEl) && sEl.ValueKind == JsonValueKind.Array)
        {
            var a = sEl.EnumerateArray().Select(x => x.GetSingle()).ToArray();
            if (a.Length == 3) s = new Vector3(a[0], a[1], a[2]);
        }

        return Matrix4x4.CreateScale(s) * Matrix4x4.CreateFromQuaternion(r) * Matrix4x4.CreateTranslation(t);
    }

    private static TerrainMaterialParams[] LoadMaterials(
        JsonElement root,
        string baseDir,
        List<byte[]> buffers,
        GltfBufferView[] bufferViews,
        string texOutDir,
        string assetPrefix)
    {
        if (!root.TryGetProperty("materials", out var matsEl) || matsEl.ValueKind != JsonValueKind.Array)
            return Array.Empty<TerrainMaterialParams>();

        var texturesEl = root.TryGetProperty("textures", out var tx) && tx.ValueKind == JsonValueKind.Array
            ? tx.EnumerateArray().ToArray()
            : Array.Empty<JsonElement>();
        var imagesEl = root.TryGetProperty("images", out var im) && im.ValueKind == JsonValueKind.Array
            ? im.EnumerateArray().ToArray()
            : Array.Empty<JsonElement>();

        string? ExtractTexturePath(int texIdx, string suffix)
        {
            if (texIdx < 0 || texIdx >= texturesEl.Length) return null;
            int srcIdx = texturesEl[texIdx].TryGetProperty("source", out var sProp) ? sProp.GetInt32() : -1;
            if (srcIdx < 0 || srcIdx >= imagesEl.Length) return null;

            var imgEl = imagesEl[srcIdx];
            if (imgEl.TryGetProperty("uri", out var uProp) && uProp.ValueKind == JsonValueKind.String)
            {
                string uri = uProp.GetString() ?? "";
                if (uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                {
                    int comma = uri.IndexOf(',');
                    if (comma < 0) return null;
                    Directory.CreateDirectory(texOutDir);
                    string outPath = Path.Combine(texOutDir, $"{assetPrefix}_{suffix}.png");
                    File.WriteAllBytes(outPath, Convert.FromBase64String(uri[(comma + 1)..]));
                    return outPath;
                }
                string abs = Path.Combine(baseDir, Uri.UnescapeDataString(uri).Replace('/', Path.DirectorySeparatorChar));
                return File.Exists(abs) ? abs : null;
            }
            if (imgEl.TryGetProperty("bufferView", out var bvProp))
            {
                int bvIdx = bvProp.GetInt32();
                if (bvIdx < 0 || bvIdx >= bufferViews.Length) return null;
                var bv = bufferViews[bvIdx];
                var buf = buffers[bv.BufferIndex];
                if (bv.ByteOffset + bv.ByteLength > buf.Length) return null;
                Directory.CreateDirectory(texOutDir);
                string ext = imgEl.TryGetProperty("mimeType", out var mt) && (mt.GetString() ?? "").Contains("jpeg", StringComparison.OrdinalIgnoreCase)
                    ? ".jpg"
                    : ".png";
                string outPath = Path.Combine(texOutDir, $"{assetPrefix}_{suffix}{ext}");
                using var fs = File.Create(outPath);
                fs.Write(buf, bv.ByteOffset, bv.ByteLength);
                return outPath;
            }
            return null;
        }

        static int ReadTexIndex(JsonElement parent, string propName)
            => parent.TryGetProperty(propName, out var tp) && tp.TryGetProperty("index", out var ip) ? ip.GetInt32() : -1;

        var result = new List<TerrainMaterialParams>();
        int matIdx = 0;
        foreach (var matEl in matsEl.EnumerateArray())
        {
            string matName = matEl.TryGetProperty("name", out var mn) ? (mn.GetString() ?? $"Mat_{matIdx}") : $"Mat_{matIdx}";
            var baseColor = Vector3.One;
            float metallic = 1.0f;
            float roughness = 1.0f;
            string? bcPath = null;
            string? mrPath = null;

            if (matEl.TryGetProperty("pbrMetallicRoughness", out var pbr))
            {
                if (pbr.TryGetProperty("baseColorFactor", out var bcf) && bcf.ValueKind == JsonValueKind.Array)
                {
                    var arr = bcf.EnumerateArray().Select(x => x.GetSingle()).ToArray();
                    if (arr.Length >= 3) baseColor = new Vector3(arr[0], arr[1], arr[2]);
                }
                if (pbr.TryGetProperty("metallicFactor", out var mf)) metallic = mf.GetSingle();
                if (pbr.TryGetProperty("roughnessFactor", out var rf)) roughness = rf.GetSingle();

                int bcIdx = ReadTexIndex(pbr, "baseColorTexture");
                if (bcIdx >= 0) bcPath = ExtractTexturePath(bcIdx, $"mat{matIdx}_BaseColor");
                int mrIdx = ReadTexIndex(pbr, "metallicRoughnessTexture");
                if (mrIdx >= 0) mrPath = ExtractTexturePath(mrIdx, $"mat{matIdx}_MetallicRoughness");
            }

            int nrmIdx = ReadTexIndex(matEl, "normalTexture");
            string? nrmPath = nrmIdx >= 0 ? ExtractTexturePath(nrmIdx, $"mat{matIdx}_NormalGL") : null;
            int occIdx = ReadTexIndex(matEl, "occlusionTexture");
            string? aoPath = occIdx >= 0 ? ExtractTexturePath(occIdx, $"mat{matIdx}_AO") : null;
            int emIdx = ReadTexIndex(matEl, "emissiveTexture");
            string? emPath = emIdx >= 0 ? ExtractTexturePath(emIdx, $"mat{matIdx}_Emissive") : null;

            var emissiveCol = Vector3.Zero;
            if (matEl.TryGetProperty("emissiveFactor", out var ef) && ef.ValueKind == JsonValueKind.Array)
            {
                var arr = ef.EnumerateArray().Select(x => x.GetSingle()).ToArray();
                if (arr.Length >= 3) emissiveCol = new Vector3(arr[0], arr[1], arr[2]);
            }

            // glTF 2.0 packs Roughness in Green (ch 1) and Metallic in Blue (ch 2).
            // Unpack into independent monochrome PNGs for our PBR packer.
            string? roughPath = null;
            string? metalPath = null;
            if (!string.IsNullOrEmpty(mrPath) && File.Exists(mrPath))
            {
                Directory.CreateDirectory(texOutDir);
                roughPath = Path.Combine(texOutDir, $"{assetPrefix}_mat{matIdx}_Roughness.png");
                metalPath = Path.Combine(texOutDir, $"{assetPrefix}_mat{matIdx}_Metallic.png");
                SplitGltfMetallicRoughness(mrPath, roughPath, metalPath);
            }

            bool hasAnyTex = bcPath is not null || nrmPath is not null || roughPath is not null || metalPath is not null || aoPath is not null || emPath is not null;
            ObjectPbrTextureSet? texSet = hasAnyTex
                ? new ObjectPbrTextureSet(
                    MaterialId: $"gltf:{assetPrefix}:{matIdx}:{matName}",
                    BaseColorPath: bcPath,
                    NormalPath: nrmPath,
                    RoughnessPath: roughPath,
                    AoPath: aoPath,
                    MetallicPath: metalPath,
                    EmissivePath: emPath,
                    NormalIsOpenGL: true)
                : null;

            result.Add(new TerrainMaterialParams
            {
                IsCheckerboard = false,
                BaseColor = baseColor,
                Metallic = Math.Clamp(metallic, 0f, 1f),
                Roughness = Math.Clamp(roughness, 0.04f, 1f),
                AoFactor = 1.0f,
                EmissiveColor = emissiveCol,
                MaterialId = texSet?.MaterialId ?? matName,
                ObjectTextures = texSet,
                NormalIsOpenGL = true,
                HasMetallicMap = metalPath is not null
            });
            matIdx++;
        }
        return result.ToArray();
    }

    private static void SplitGltfMetallicRoughness(string srcPath, string roughOutPath, string metalOutPath)
    {
        using var bmp = new Bitmap(srcPath);
        int w = bmp.Width;
        int h = bmp.Height;
        using var roughBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using var metalBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var rect = new Rectangle(0, 0, w, h);

        var srcData = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var rData = roughBmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        var mData = metalBmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            var src = new byte[w * h * 4];
            var rOut = new byte[w * h * 4];
            var mOut = new byte[w * h * 4];
            Marshal.Copy(srcData.Scan0, src, 0, src.Length);
            for (int i = 0; i < w * h; i++)
            {
                // Format32bppArgb bytes in little-endian memory: B=0, G=1, R=2, A=3
                byte rough = src[i * 4 + 1]; // glTF Green = Roughness
                byte metal = src[i * 4 + 0]; // glTF Blue  = Metallic
                rOut[i * 4 + 0] = rOut[i * 4 + 1] = rOut[i * 4 + 2] = rough;
                rOut[i * 4 + 3] = 255;
                mOut[i * 4 + 0] = mOut[i * 4 + 1] = mOut[i * 4 + 2] = metal;
                mOut[i * 4 + 3] = 255;
            }
            Marshal.Copy(rOut, 0, rData.Scan0, rOut.Length);
            Marshal.Copy(mOut, 0, mData.Scan0, mOut.Length);
        }
        finally
        {
            bmp.UnlockBits(srcData);
            roughBmp.UnlockBits(rData);
            metalBmp.UnlockBits(mData);
        }
        roughBmp.Save(roughOutPath, ImageFormat.Png);
        metalBmp.Save(metalOutPath, ImageFormat.Png);
    }

    private static Vector3 TransformNormal(Vector3 n, Vector4 r0, Vector4 r1, Vector4 r2)
    {
        var wn = new Vector3(
            n.X * r0.X + n.Y * r1.X + n.Z * r2.X,
            n.X * r0.Y + n.Y * r1.Y + n.Z * r2.Y,
            n.X * r0.Z + n.Y * r1.Z + n.Z * r2.Z);
        return wn.LengthSquared() > 1e-10f ? Vector3.Normalize(wn) : Vector3.UnitY;
    }

    private static Vector4 TransformTangent(Vector4 t, in Matrix4x4 world, float scaleSign)
    {
        var wt = new Vector3(
            t.X * world.M11 + t.Y * world.M21 + t.Z * world.M31,
            t.X * world.M12 + t.Y * world.M22 + t.Z * world.M32,
            t.X * world.M13 + t.Y * world.M23 + t.Z * world.M33);
        wt = wt.LengthSquared() > 1e-10f ? Vector3.Normalize(wt) : Vector3.UnitX;
        float w = (t.W < 0f ? -1f : 1f) * (scaleSign < 0f ? -1f : 1f);
        return new Vector4(wt, w);
    }

    private static Vector3[] ComputeSmoothNormals(Vector3[] positions, uint[] indices)
    {
        var acc = new Vector3[positions.Length];
        for (int i = 0; i + 2 < indices.Length; i += 3)
        {
            uint i0 = indices[i], i1 = indices[i + 1], i2 = indices[i + 2];
            if (i0 >= positions.Length || i1 >= positions.Length || i2 >= positions.Length) continue;
            var fn = Vector3.Cross(positions[i1] - positions[i0], positions[i2] - positions[i0]);
            acc[i0] += fn;
            acc[i1] += fn;
            acc[i2] += fn;
        }
        for (int i = 0; i < acc.Length; i++)
            acc[i] = acc[i].LengthSquared() > 1e-10f ? Vector3.Normalize(acc[i]) : Vector3.UnitY;
        return acc;
    }
}
