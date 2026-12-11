param(
    [Parameter(Mandatory=$true)][string]$OutDir,
    [string]$Prefix = "seq",
    [int]$ProcessId = 0,
    [int]$FrameCount = 270,
    [int]$IntervalMs = 66
)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;

public static class SeqWinCapture {
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

    [DllImport("dwmapi.dll")]
    public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);
}
"@

$proc = if ($ProcessId -gt 0) {
    Get-Process -Id $ProcessId -ErrorAction Stop
} else {
    Get-Process -Name "Engine" -ErrorAction Stop | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
}

if (-not $proc -or $proc.MainWindowHandle -eq 0) {
    throw "No Engine window handle found."
}

$hwnd = $proc.MainWindowHandle
if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }

$rect = New-Object SeqWinCapture+RECT
$hr = [SeqWinCapture]::DwmGetWindowAttribute($hwnd, 9, [ref]$rect, [System.Runtime.InteropServices.Marshal]::SizeOf($rect))
if ($hr -ne 0) {
    [SeqWinCapture]::GetWindowRect($hwnd, [ref]$rect) | Out-Null
}

$w = [Math]::Max(100, $rect.Right - $rect.Left)
$h = [Math]::Max(100, $rect.Bottom - $rect.Top)

$bmp = New-Object System.Drawing.Bitmap($w, $h)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$sw = [System.Diagnostics.Stopwatch]::StartNew()

for ($i = 1; $i -le $FrameCount; $i++) {
    $targetMs = ($i - 1) * $IntervalMs
    $waitMs = [int]($targetMs - $sw.ElapsedMilliseconds)
    if ($waitMs -gt 2) {
        Start-Sleep -Milliseconds $waitMs
    }

    $hdc = $g.GetHdc()
    $ok = [SeqWinCapture]::PrintWindow($hwnd, $hdc, 2)
    $g.ReleaseHdc($hdc)
    if (-not $ok) {
        $g.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size($w, $h)))
    }

    $file = Join-Path $OutDir ("{0}_{1:D4}.png" -f $Prefix, $i)
    $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
}

$sw.Stop()
$g.Dispose()
$bmp.Dispose()
$elapsedSec = [Math]::Round($sw.Elapsed.TotalSeconds, 2)
Write-Host "Captured $FrameCount frames ($w x $h) in ${elapsedSec}s -> $OutDir"
