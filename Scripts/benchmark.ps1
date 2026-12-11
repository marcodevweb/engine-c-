$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$exePath = Join-Path $repoRoot "Engine.exe"

if (-not (Test-Path $exePath)) {
    throw "Engine.exe not found. Run Scripts\publish.ps1 first."
}

Write-Host "Running DirectX 12 GPU benchmark via Engine.exe --benchmark..."
$proc = Start-Process -FilePath $exePath -ArgumentList "--benchmark" -Wait -PassThru -WorkingDirectory $repoRoot
if ($proc.ExitCode -ne 0) {
    throw "Benchmark failed with exit code $($proc.ExitCode)"
}

$outFile = Join-Path $repoRoot "Benchmarks\VolumetricLighting\god_rays_refinement_benchmark.json"
Write-Host "Benchmark results saved to $outFile"
Get-Content $outFile
