using System.Buffers.Binary;
using System.Drawing;
using System.Drawing.Imaging;
using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Engine.Assets;
using Engine.Graphics;
using Engine.Scene;
using Xunit;

namespace Engine.Tests;

public sealed class MeshTangentAndGltfTests
{
    [Fact]
    public void VertexAndLitObjectLayout_MatchD3D12InputAndCbPacking()
    {
        Assert.Equal(56, VertexPositionNormalUv.StrideInBytes);
        Assert.Equal(40, Marshal.OffsetOf<VertexPositionNormalUv>(nameof(VertexPositionNormalUv.Tangent)).ToInt32());

        Assembly d3dAsm = Assembly.Load("Engine.Graphics.D3D12");
        Type objType = d3dAsm.GetType("Engine.Graphics.D3D12.LitObjectCbData", throwOnError: true)!;
        Assert.Equal(256, Marshal.SizeOf(objType));
        Assert.Equal(184, Marshal.OffsetOf(objType, "ObjectMaterialMode").ToInt32());
        Assert.Equal(188, Marshal.OffsetOf(objType, "WorldScaleSign").ToInt32());
        Assert.Equal(192, Marshal.OffsetOf(objType, "NormalMatrixRow0").ToInt32());
        Assert.Equal(208, Marshal.OffsetOf(objType, "NormalMatrixRow1").ToInt32());
        Assert.Equal(224, Marshal.OffsetOf(objType, "NormalMatrixRow2").ToInt32());
        Assert.Equal(244, Marshal.OffsetOf(objType, "ObjectNormalFlipY").ToInt32());
        Assert.Equal(252, Marshal.OffsetOf(objType, "ObjectUvScale").ToInt32());
    }

    [Theory]
    [InlineData(PrimitiveKind.Cube)]
    [InlineData(PrimitiveKind.Sphere)]
    [InlineData(PrimitiveKind.Cylinder)]
    [InlineData(PrimitiveKind.Plane)]
    public void Primitives_HaveOrthonormalTangentsAndValidHandedness(PrimitiveKind kind)
    {
        MeshData mesh = PrimitiveMeshGenerator.Generate($"test-{kind}", kind);
        Assert.NotEmpty(mesh.Vertices);
        Assert.NotEmpty(mesh.Indices);

        foreach (var v in mesh.Vertices)
        {
            Assert.InRange(v.Normal.Length(), 0.99f, 1.01f);
            var t = new Vector3(v.Tangent.X, v.Tangent.Y, v.Tangent.Z);
            Assert.InRange(t.Length(), 0.99f, 1.01f);
            Assert.True(MathF.Abs(Vector3.Dot(v.Normal, t)) < 1e-3f,
                $"Normal {v.Normal} and Tangent {t} must be orthogonal on {kind}.");
            Assert.True(v.Tangent.W is 1f or -1f, $"Handedness must be ±1 on {kind}, got {v.Tangent.W}.");
        }
    }

    [Fact]
    public void MirroredUvQuad_ProducesOppositeHandednessSignAndCorrectBitangent()
    {
        var verts = new[]
        {
            // Quad A: standard U (0 -> 1 along +X), V (0 -> 1 along -Y)
            new VertexPositionNormalUv(new Vector3(-1, -1, 0), Vector3.UnitZ, new Vector2(0, 1)),
            new VertexPositionNormalUv(new Vector3( 1, -1, 0), Vector3.UnitZ, new Vector2(1, 1)),
            new VertexPositionNormalUv(new Vector3( 1,  1, 0), Vector3.UnitZ, new Vector2(1, 0)),
            new VertexPositionNormalUv(new Vector3(-1,  1, 0), Vector3.UnitZ, new Vector2(0, 0)),

            // Quad B: mirrored U (1 -> 0 along +X), same V (0 -> 1 along -Y)
            new VertexPositionNormalUv(new Vector3( 2, -1, 0), Vector3.UnitZ, new Vector2(1, 1)),
            new VertexPositionNormalUv(new Vector3( 4, -1, 0), Vector3.UnitZ, new Vector2(0, 1)),
            new VertexPositionNormalUv(new Vector3( 4,  1, 0), Vector3.UnitZ, new Vector2(0, 0)),
            new VertexPositionNormalUv(new Vector3( 2,  1, 0), Vector3.UnitZ, new Vector2(1, 0)),
        };
        uint[] indices = [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7];

        MeshTangentGenerator.ComputeTangents(verts, indices);

        // Quad A tangent points +X, handedness -1 so cross(N, T)*w = -Y (+dV)
        Assert.True(verts[0].Tangent.X > 0.99f);
        Assert.Equal(-1f, verts[0].Tangent.W);

        // Quad B tangent points -X (+dU), handedness flips to +1 so cross(N, T)*w STILL equals -Y (+dV)!
        Assert.True(verts[4].Tangent.X < -0.99f);
        Assert.Equal(1f, verts[4].Tangent.W);

        Vector3 bA = Vector3.Cross(verts[0].Normal, new Vector3(verts[0].Tangent.X, verts[0].Tangent.Y, verts[0].Tangent.Z)) * verts[0].Tangent.W;
        Vector3 bB = Vector3.Cross(verts[4].Normal, new Vector3(verts[4].Tangent.X, verts[4].Tangent.Y, verts[4].Tangent.Z)) * verts[4].Tangent.W;
        Assert.True(Vector3.Dot(bA, bB) > 0.99f, "Bitangent must remain aligned with +dV across mirrored UV seam.");
    }

    [Fact]
    public void NonUniformAndNegativeScale_ComputesInverseTransposeNormalMatrixAndSign()
    {
        var nonUniform = Matrix4x4.CreateScale(2f, 1f, 1f);
        MeshTangentGenerator.ComputeNormalMatrixRows(nonUniform, out var r0, out var r1, out var r2, out float sPos);
        Assert.Equal(1f, sPos);

        // Tangent along stretched diagonal (-1, 1, 0) becomes (-2, 1, 0).
        // Original normal (1, 1, 0)/sqrt(2) must become proportional to (0.5, 1, 0), orthogonal to (-2, 1, 0).
        var nLocal = Vector3.Normalize(new Vector3(1f, 1f, 0f));
        var nWorld = Vector3.Normalize(new Vector3(
            nLocal.X * r0.X + nLocal.Y * r1.X + nLocal.Z * r2.X,
            nLocal.X * r0.Y + nLocal.Y * r1.Y + nLocal.Z * r2.Y,
            nLocal.X * r0.Z + nLocal.Y * r1.Z + nLocal.Z * r2.Z));
        var tWorld = new Vector3(-2f, 1f, 0f);
        Assert.True(MathF.Abs(Vector3.Dot(nWorld, tWorld)) < 1e-5f);

        var negScale = Matrix4x4.CreateScale(-1f, 1f, 1f);
        MeshTangentGenerator.ComputeNormalMatrixRows(negScale, out var nr0, out var nr1, out var nr2, out float sNeg);
        Assert.Equal(-1f, sNeg);
        var flipped = new Vector3(
            nLocal.X * nr0.X + nLocal.Y * nr1.X + nLocal.Z * nr2.X,
            nLocal.X * nr0.Y + nLocal.Y * nr1.Y + nLocal.Z * nr2.Y,
            nLocal.X * nr0.Z + nLocal.Y * nr1.Z + nLocal.Z * nr2.Z);
        Assert.True(flipped.X < 0f && flipped.Y > 0f);
    }

    [Fact]
    public void GltfImporter_LoadsMultiMaterialGlbWithTangentsAndIndependentTextures()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "engine_glb_test_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(tempDir);
        try
        {
            string glbPath = Path.Combine(tempDir, "multi_mat.glb");
            WriteTestMultiMaterialGlb(glbPath);

            MeshData mesh = GltfMeshImporter.Import(glbPath, "test-glb", Path.Combine(tempDir, "TexCache"));
            Assert.NotNull(mesh.Submeshes);
            Assert.Equal(2, mesh.Submeshes!.Count);

            var sub0 = mesh.Submeshes[0];
            var sub1 = mesh.Submeshes[1];
            Assert.Equal(0, sub0.MaterialSlotIndex);
            Assert.Equal(1, sub1.MaterialSlotIndex);
            Assert.NotNull(sub0.DefaultMaterial?.ObjectTextures);
            Assert.NotNull(sub1.DefaultMaterial?.ObjectTextures);
            Assert.NotEqual(sub0.DefaultMaterial!.ObjectTextures!.MaterialId, sub1.DefaultMaterial!.ObjectTextures!.MaterialId);
            Assert.True(sub0.DefaultMaterial.ObjectTextures.NormalIsOpenGL);
            Assert.True(sub1.DefaultMaterial.ObjectTextures.NormalIsOpenGL);
            Assert.True(File.Exists(sub0.DefaultMaterial.ObjectTextures.BaseColorPath));
            Assert.True(File.Exists(sub0.DefaultMaterial.ObjectTextures.MetallicPath));
            Assert.True(File.Exists(sub0.DefaultMaterial.ObjectTextures.RoughnessPath));

            // Submesh 1 had explicit TANGENT with handedness -1 preserved
            int sub1FirstVert = (int)mesh.Indices[sub1.StartIndex];
            Assert.Equal(-1f, mesh.Vertices[sub1FirstVert].Tangent.W);

            // Submesh 0 lacked TANGENT, so MeshTangentGenerator populated a valid orthogonal tangent
            int sub0FirstVert = (int)mesh.Indices[sub0.StartIndex];
            var v0 = mesh.Vertices[sub0FirstVert];
            var t0 = new Vector3(v0.Tangent.X, v0.Tangent.Y, v0.Tangent.Z);
            Assert.InRange(t0.Length(), 0.99f, 1.01f);
            Assert.True(MathF.Abs(Vector3.Dot(v0.Normal, t0)) < 1e-3f);
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static byte[] MakeSolidPng(byte r, byte g, byte b)
    {
        using var bmp = new Bitmap(4, 4, PixelFormat.Format32bppArgb);
        using (var gfx = System.Drawing.Graphics.FromImage(bmp))
            gfx.Clear(Color.FromArgb(255, r, g, b));
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    private static void WriteTestMultiMaterialGlb(string outputPath)
    {
        using var bin = new MemoryStream();
        using var bw = new BinaryWriter(bin);
        var views = new List<object>();

        int AddView(byte[] bytes)
        {
            while (bin.Position % 4 != 0) bw.Write((byte)0);
            int off = (int)bin.Position;
            bw.Write(bytes);
            int idx = views.Count;
            views.Add(new { buffer = 0, byteOffset = off, byteLength = bytes.Length });
            return idx;
        }

        byte[] ToBytes(Vector3[] arr) { var b = new byte[arr.Length * 12]; MemoryMarshal.AsBytes(arr.AsSpan()).CopyTo(b); return b; }
        byte[] ToBytesV2(Vector2[] arr) { var b = new byte[arr.Length * 8]; MemoryMarshal.AsBytes(arr.AsSpan()).CopyTo(b); return b; }
        byte[] ToBytesV4(Vector4[] arr) { var b = new byte[arr.Length * 16]; MemoryMarshal.AsBytes(arr.AsSpan()).CopyTo(b); return b; }
        byte[] ToBytesU16(ushort[] arr) { var b = new byte[arr.Length * 2]; MemoryMarshal.AsBytes(arr.AsSpan()).CopyTo(b); return b; }

        // Prim 0 (no TANGENT): Metal quad
        int p0PosBv = AddView(ToBytes([new(-1, 0, -1), new(0, 0, -1), new(0, 0, 1), new(-1, 0, 1)]));
        int p0NrmBv = AddView(ToBytes([Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY]));
        int p0UvBv = AddView(ToBytesV2([new(0, 0), new(1, 0), new(1, 1), new(0, 1)]));
        int p0IdxBv = AddView(ToBytesU16([0, 2, 1, 0, 3, 2]));

        // Prim 1 (explicit TANGENT with w=-1): Wood quad
        int p1PosBv = AddView(ToBytes([new(0, 0, -1), new(1, 0, -1), new(1, 0, 1), new(0, 0, 1)]));
        int p1NrmBv = AddView(ToBytes([Vector3.UnitY, Vector3.UnitY, Vector3.UnitY, Vector3.UnitY]));
        int p1UvBv = AddView(ToBytesV2([new(0, 0), new(1, 0), new(1, 1), new(0, 1)]));
        int p1TanBv = AddView(ToBytesV4([new(1, 0, 0, -1), new(1, 0, 0, -1), new(1, 0, 0, -1), new(1, 0, 0, -1)]));
        int p1IdxBv = AddView(ToBytesU16([0, 2, 1, 0, 3, 2]));

        int imgMetalBc = AddView(MakeSolidPng(200, 180, 140));
        int imgMetalNrm = AddView(MakeSolidPng(128, 128, 255));
        int imgMetalMr = AddView(MakeSolidPng(0, 60, 255)); // G=Roughness(60), B=Metallic(255)
        int imgWoodBc = AddView(MakeSolidPng(140, 90, 50));
        int imgWoodNrm = AddView(MakeSolidPng(128, 128, 255));
        int imgWoodMr = AddView(MakeSolidPng(0, 190, 0));   // G=Roughness(190), B=Metallic(0)

        var jsonObj = new
        {
            asset = new { version = "2.0" },
            buffers = new[] { new { byteLength = (int)bin.Length } },
            bufferViews = views,
            accessors = new object[]
            {
                new { bufferView = p0PosBv, componentType = 5126, count = 4, type = "VEC3" },
                new { bufferView = p0NrmBv, componentType = 5126, count = 4, type = "VEC3" },
                new { bufferView = p0UvBv,  componentType = 5126, count = 4, type = "VEC2" },
                new { bufferView = p0IdxBv, componentType = 5123, count = 6, type = "SCALAR" },
                new { bufferView = p1PosBv, componentType = 5126, count = 4, type = "VEC3" },
                new { bufferView = p1NrmBv, componentType = 5126, count = 4, type = "VEC3" },
                new { bufferView = p1UvBv,  componentType = 5126, count = 4, type = "VEC2" },
                new { bufferView = p1TanBv, componentType = 5126, count = 4, type = "VEC4" },
                new { bufferView = p1IdxBv, componentType = 5123, count = 6, type = "SCALAR" },
            },
            images = new[]
            {
                new { bufferView = imgMetalBc, mimeType = "image/png" },
                new { bufferView = imgMetalNrm, mimeType = "image/png" },
                new { bufferView = imgMetalMr, mimeType = "image/png" },
                new { bufferView = imgWoodBc, mimeType = "image/png" },
                new { bufferView = imgWoodNrm, mimeType = "image/png" },
                new { bufferView = imgWoodMr, mimeType = "image/png" },
            },
            textures = Enumerable.Range(0, 6).Select(i => new { source = i }).ToArray(),
            materials = new object[]
            {
                new
                {
                    name = "MetalPart",
                    pbrMetallicRoughness = new { baseColorTexture = new { index = 0 }, metallicRoughnessTexture = new { index = 2 }, metallicFactor = 1.0, roughnessFactor = 1.0 },
                    normalTexture = new { index = 1 }
                },
                new
                {
                    name = "WoodPart",
                    pbrMetallicRoughness = new { baseColorTexture = new { index = 3 }, metallicRoughnessTexture = new { index = 5 }, metallicFactor = 0.0, roughnessFactor = 1.0 },
                    normalTexture = new { index = 4 }
                }
            },
            meshes = new[]
            {
                new
                {
                    name = "MultiMatMesh",
                    primitives = new object[]
                    {
                        new { attributes = new { POSITION = 0, NORMAL = 1, TEXCOORD_0 = 2 }, indices = 3, material = 0 },
                        new { attributes = new { POSITION = 4, NORMAL = 5, TEXCOORD_0 = 6, TANGENT = 7 }, indices = 8, material = 1 },
                    }
                }
            },
            nodes = new[] { new { name = "Root", mesh = 0 } }
        };

        byte[] jsonBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(jsonObj));
        int jsonPad = (4 - (jsonBytes.Length % 4)) % 4;
        byte[] binBytes = bin.ToArray();
        int binPad = (4 - (binBytes.Length % 4)) % 4;
        int totalLen = 12 + 8 + jsonBytes.Length + jsonPad + 8 + binBytes.Length + binPad;

        using var fs = File.Create(outputPath);
        using var outBw = new BinaryWriter(fs);
        outBw.Write(0x46546C67u);
        outBw.Write(2u);
        outBw.Write((uint)totalLen);
        outBw.Write((uint)(jsonBytes.Length + jsonPad));
        outBw.Write(0x4E4F534Au);
        outBw.Write(jsonBytes);
        for (int i = 0; i < jsonPad; i++) outBw.Write((byte)0x20);
        outBw.Write((uint)(binBytes.Length + binPad));
        outBw.Write(0x004E4942u);
        outBw.Write(binBytes);
        for (int i = 0; i < binPad; i++) outBw.Write((byte)0);
    }
}
