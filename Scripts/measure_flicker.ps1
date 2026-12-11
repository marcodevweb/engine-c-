param(
    [Parameter(Mandatory=$true)][string]$InputDir,
    [Parameter(Mandatory=$true)][string]$OutJson
)

Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class FlickerMetric {
    public static double[] ComparePair(string pathA, string pathB, int rx, int ry, int rw, int rh) {
        using (var bmpA = new Bitmap(pathA))
        using (var bmpB = new Bitmap(pathB)) {
            int w = Math.Min(bmpA.Width, bmpB.Width);
            int h = Math.Min(bmpA.Height, bmpB.Height);
            int x0 = Math.Max(0, Math.Min(rx, w - 1));
            int y0 = Math.Max(0, Math.Min(ry, h - 1));
            int x1 = Math.Min(w, x0 + rw);
            int y1 = Math.Min(h, y0 + rh);

            var rect = new Rectangle(0, 0, w, h);
            var dA = bmpA.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var dB = bmpB.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try {
                int stride = dA.Stride;
                byte[] bufA = new byte[stride * h];
                byte[] bufB = new byte[stride * h];
                Marshal.Copy(dA.Scan0, bufA, 0, bufA.Length);
                Marshal.Copy(dB.Scan0, bufB, 0, bufB.Length);

                double sumAbsLuma = 0;
                double sumSqLuma = 0;
                double maxDiffLuma = 0;
                long count = 0;
                long flickerPixels = 0;

                for (int y = y0; y < y1; y++) {
                    int row = y * stride;
                    for (int x = x0; x < x1; x++) {
                        int idx = row + x * 4;
                        double lA = 0.0722 * bufA[idx] + 0.7152 * bufA[idx + 1] + 0.2126 * bufA[idx + 2];
                        double lB = 0.0722 * bufB[idx] + 0.7152 * bufB[idx + 1] + 0.2126 * bufB[idx + 2];
                        double diff = Math.Abs(lA - lB);
                        sumAbsLuma += diff;
                        sumSqLuma += diff * diff;
                        if (diff > maxDiffLuma) maxDiffLuma = diff;
                        if (diff > 3.0) flickerPixels++;
                        count++;
                    }
                }
                double mae = count > 0 ? sumAbsLuma / count : 0;
                double rmse = count > 0 ? Math.Sqrt(sumSqLuma / count) : 0;
                double pctOver3 = count > 0 ? (100.0 * flickerPixels / count) : 0;
                return new double[] { mae, rmse, maxDiffLuma, pctOver3 };
            } finally {
                bmpA.UnlockBits(dA);
                bmpB.UnlockBits(dB);
            }
        }
    }
}
"@

$dirs = Get-ChildItem -Path $InputDir -Directory | Sort-Object Name
$results = @()

foreach ($d in $dirs) {
    $files = Get-ChildItem -Path $d.FullName -Filter "*.png" | Sort-Object Name
    if ($files.Count -lt 2) { continue }

    $maes = @()
    $rmses = @()
    $maxs = @()
    $pcts = @()

    # Pure 3D viewport region inside 1424x892 window (below top HUD pills/FPS badge, above bottom hint bar)
    for ($i = 0; $i -lt ($files.Count - 1); $i++) {
        $m = [FlickerMetric]::ComparePair($files[$i].FullName, $files[$i+1].FullName, 345, 225, 680, 330)
        $maes += $m[0]
        $rmses += $m[1]
        $maxs += $m[2]
        $pcts += $m[3]
    }

    $avgMae = ($maes | Measure-Object -Average).Average
    $avgRmse = ($rmses | Measure-Object -Average).Average
    $peakMax = ($maxs | Measure-Object -Maximum).Maximum
    $avgPct = ($pcts | Measure-Object -Average).Average

    $results += [PSCustomObject]@{
        test = $d.Name
        frames = $files.Count
        meanLumaMae = [Math]::Round($avgMae, 4)
        meanLumaRmse = [Math]::Round($avgRmse, 4)
        peakLumaDiff = [Math]::Round($peakMax, 2)
        pctPixelsDeltaGt3 = [Math]::Round($avgPct, 3)
    }
}

$json = $results | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($OutJson, $json, [System.Text.Encoding]::UTF8)
Write-Host $json
