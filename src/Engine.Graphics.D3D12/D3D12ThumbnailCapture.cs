using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Engine.Core;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace Engine.Graphics.D3D12;

public static class D3D12ThumbnailCapture
{
    public static unsafe bool SaveBackBufferToPng(
        ID3D12Device device,
        ID3D12CommandQueue queue,
        ID3D12CommandAllocator allocator,
        ID3D12GraphicsCommandList commandList,
        ID3D12Resource backBuffer,
        int width,
        int height,
        string outputPngPath,
        int targetWidth,
        int targetHeight,
        Action waitForGpu)
    {
        try
        {
            var desc = backBuffer.Description;
            PlacedSubresourceFootPrint footprint;
            uint numRows;
            ulong rowSizeInBytes;
            ulong totalBytes;

            device.GetCopyableFootprints(
                desc,
                0,
                1,
                0,
                &footprint,
                &numRows,
                &rowSizeInBytes,
                out totalBytes);

            using var readbackBuffer = device.CreateCommittedResource(
                new HeapProperties(HeapType.Readback),
                HeapFlags.None,
                ResourceDescription.Buffer(totalBytes),
                ResourceStates.CopyDest);

            waitForGpu();
            allocator.Reset();
            commandList.Reset(allocator, null);

            commandList.ResourceBarrierTransition(backBuffer, ResourceStates.Present, ResourceStates.CopySource);

            var dstLocation = new TextureCopyLocation(readbackBuffer, footprint);
            var srcLocation = new TextureCopyLocation(backBuffer, 0);
            commandList.CopyTextureRegion(dstLocation, 0, 0, 0, srcLocation, null);

            commandList.ResourceBarrierTransition(backBuffer, ResourceStates.CopySource, ResourceStates.Present);
            commandList.Close();

            queue.ExecuteCommandList(commandList);
            waitForGpu();

            void* mapped = null;
            readbackBuffer.Map(0, null, &mapped);
            try
            {
                using var fullBitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
                var bmpData = fullBitmap.LockBits(
                    new Rectangle(0, 0, width, height),
                    ImageLockMode.WriteOnly,
                    PixelFormat.Format32bppArgb);

                try
                {
                    int srcPitch = (int)footprint.Footprint.RowPitch;
                    int dstPitch = bmpData.Stride;
                    int copyRowBytes = width * 4;
                    byte* srcBase = (byte*)mapped + footprint.Offset;
                    byte* dstBase = (byte*)bmpData.Scan0;

                    for (int y = 0; y < height; y++)
                    {
                        byte* srcRow = srcBase + y * srcPitch;
                        byte* dstRow = dstBase + y * dstPitch;
                        Buffer.MemoryCopy(srcRow, dstRow, copyRowBytes, copyRowBytes);
                        // Force opaque alpha channel in BGRA32
                        for (int x = 3; x < copyRowBytes; x += 4)
                        {
                            dstRow[x] = 255;
                        }
                    }
                }
                finally
                {
                    fullBitmap.UnlockBits(bmpData);
                }

                var dir = Path.GetDirectoryName(outputPngPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                var tempPath = outputPngPath + ".tmp";
                if (File.Exists(tempPath)) File.Delete(tempPath);
                using (var resized = new Bitmap(targetWidth, targetHeight, PixelFormat.Format32bppArgb))
                using (var g = System.Drawing.Graphics.FromImage(resized))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(fullBitmap, new Rectangle(0, 0, targetWidth, targetHeight));
                    using var pngStream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    resized.Save(pngStream, ImageFormat.Png);
                }

                File.Move(tempPath, outputPngPath, overwrite: true);
                EngineLogger.Info("D3D12", $"Saved real viewport thumbnail ({targetWidth}x{targetHeight}) to {outputPngPath}");
                return true;
            }
            finally
            {
                readbackBuffer.Unmap(0);
            }
        }
        catch (Exception ex)
        {
            EngineLogger.Error("D3D12", "Thumbnail readback capture failed", ex);
            return false;
        }
    }
}
