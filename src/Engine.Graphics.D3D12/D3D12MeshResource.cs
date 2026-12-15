using System.Numerics;
using System.Runtime.InteropServices;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Engine.Graphics.D3D12;

public sealed class D3D12MeshResource : IDisposable
{
    internal Vector3 Center, Extent;
    internal bool Outside(in Matrix4x4 m, float margin)
    {
        var p=Vector4.Transform(new Vector4(Center,1),m);
        var e=Extent+new Vector3(margin);
        float Radius(float a,float b,float c)=>MathF.Abs(a)*e.X+MathF.Abs(b)*e.Y+MathF.Abs(c)*e.Z;
        float w=p.W+Radius(m.M14,m.M24,m.M34);
        return MathF.Abs(p.X)>w+Radius(m.M11,m.M21,m.M31)
            || MathF.Abs(p.Y)>w+Radius(m.M12,m.M22,m.M32)
            || p.Z+Radius(m.M13,m.M23,m.M33)<0 || p.Z-Radius(m.M13,m.M23,m.M33)>w;
    }

    public string MeshId { get; }
    public long Revision { get; private set; }
    public int IndexCount { get; private set; }
    public int VertexCount { get; private set; }
    public IReadOnlyList<MeshSubmesh>? Submeshes { get; private set; }

    public ID3D12Resource? VertexBuffer { get; private set; }
    public ID3D12Resource? IndexBuffer { get; private set; }
    public VertexBufferView VertexBufferView { get; private set; }
    public IndexBufferView IndexBufferView { get; private set; }

    public D3D12MeshResource(string meshId)
    {
        MeshId = meshId;
    }

    public unsafe void Upload(
        ID3D12Device device,
        ID3D12GraphicsCommandList commandList,
        MeshData mesh,
        List<ID3D12Resource> stagingBuffersToRelease)
    {
        // Include skirts and every actual vertex, independent of terrain LOD.
        Vector3 lo=new(float.MaxValue), hi=new(float.MinValue);
        foreach(ref readonly var v in mesh.Vertices.AsSpan()){
            lo=Vector3.Min(lo,v.Position);hi=Vector3.Max(hi,v.Position);
        }
        Center=(lo+hi)*.5f;Extent=(hi-lo)*.5f;
        ulong vbSize = (ulong)(mesh.Vertices.Length * VertexPositionNormalUv.StrideInBytes);

        // Fast path: reuse existing Default GPU VertexBuffer & IndexBuffer when topology/counts match (sculpting same LOD)
        if (VertexBuffer is not null &&
            IndexBuffer is not null &&
            VertexCount == mesh.Vertices.Length &&
            IndexCount == mesh.Indices.Length &&
            VertexBuffer.Description.Width >= vbSize)
        {
            Revision = mesh.Revision;
            Submeshes = mesh.Submeshes;
            var uploadVb = device.CreateCommittedResource(
                new HeapProperties(HeapType.Upload),
                HeapFlags.None,
                ResourceDescription.Buffer(vbSize),
                ResourceStates.GenericRead);

            void* pMapped = null;
            uploadVb.Map(0, null, &pMapped);
            fixed (VertexPositionNormalUv* pSrc = mesh.Vertices)
            {
                Buffer.MemoryCopy(pSrc, pMapped, vbSize, vbSize);
            }
            uploadVb.Unmap(0);

            commandList.ResourceBarrierTransition(VertexBuffer, ResourceStates.VertexAndConstantBuffer, ResourceStates.CopyDest);
            commandList.CopyBufferRegion(VertexBuffer, 0, uploadVb, 0, vbSize);
            commandList.ResourceBarrierTransition(VertexBuffer, ResourceStates.CopyDest, ResourceStates.VertexAndConstantBuffer);
            stagingBuffersToRelease.Add(uploadVb);
            return;
        }

        // Defer old GPU buffers to frame-end staging disposal after WaitForFenceValue
        if (VertexBuffer is not null) stagingBuffersToRelease.Add(VertexBuffer);
        if (IndexBuffer is not null) stagingBuffersToRelease.Add(IndexBuffer);
        VertexBuffer = null;
        IndexBuffer = null;

        VertexCount = mesh.Vertices.Length;
        IndexCount = mesh.Indices.Length;
        Submeshes = mesh.Submeshes;
        Revision = mesh.Revision;

        ulong ibSize = (ulong)(IndexCount * sizeof(uint));

        VertexBuffer = CreateDefaultBuffer(device, commandList, mesh.Vertices, vbSize, ResourceStates.VertexAndConstantBuffer, stagingBuffersToRelease);
        IndexBuffer = CreateDefaultBuffer(device, commandList, mesh.Indices, ibSize, ResourceStates.IndexBuffer, stagingBuffersToRelease);

        VertexBufferView = new VertexBufferView(VertexBuffer.GPUVirtualAddress, (uint)vbSize, (uint)VertexPositionNormalUv.StrideInBytes);
        IndexBufferView = new IndexBufferView(IndexBuffer.GPUVirtualAddress, (uint)ibSize, Format.R32_UInt);
    }

    private static unsafe ID3D12Resource CreateDefaultBuffer<T>(
        ID3D12Device device,
        ID3D12GraphicsCommandList cmdList,
        T[] data,
        ulong byteSize,
        ResourceStates finalState,
        List<ID3D12Resource> stagingBuffers) where T : unmanaged
    {
        var defaultBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Default),
            HeapFlags.None,
            ResourceDescription.Buffer(byteSize),
            ResourceStates.Common);

        var uploadBuffer = device.CreateCommittedResource(
            new HeapProperties(HeapType.Upload),
            HeapFlags.None,
            ResourceDescription.Buffer(byteSize),
            ResourceStates.GenericRead);

        void* pMapped = null;
        uploadBuffer.Map(0, null, &pMapped);
        fixed (T* pSrc = data)
        {
            Buffer.MemoryCopy(pSrc, pMapped, byteSize, byteSize);
        }
        uploadBuffer.Unmap(0);

        cmdList.ResourceBarrierTransition(defaultBuffer, ResourceStates.Common, ResourceStates.CopyDest);
        cmdList.CopyBufferRegion(defaultBuffer, 0, uploadBuffer, 0, byteSize);
        cmdList.ResourceBarrierTransition(defaultBuffer, ResourceStates.CopyDest, finalState);

        stagingBuffers.Add(uploadBuffer);
        return defaultBuffer;
    }

    public void Dispose()
    {
        VertexBuffer?.Dispose();
        IndexBuffer?.Dispose();
        VertexBuffer = null;
        IndexBuffer = null;
    }
}
