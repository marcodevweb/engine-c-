$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

Write-Host "1/3 Building React frontend (production)..."
& "$PSScriptRoot\build-frontend.ps1"

$publishTemp = Join-Path $repoRoot "Runtime\publish_stage"
if (Test-Path $publishTemp) { Remove-Item $publishTemp -Recurse -Force }

Write-Host "2/3 Publishing Engine.Editor (Release win-x64)..."
Push-Location $repoRoot
try {
    dotnet publish src\Engine.Editor\Engine.Editor.csproj `
        -c Release `
        -r win-x64 `
        -p:Platform=x64 `
        -m:1 `
        --self-contained false `
        -o "$publishTemp"
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

    Write-Host "3/3 Deploying Engine.exe, runtime dependencies, and EditorFrontend to root..."
    Get-ChildItem -Path $publishTemp -File | Copy-Item -Destination $repoRoot -Force
    foreach ($sub in Get-ChildItem -Path $publishTemp -Directory) {
        $destSub = Join-Path $repoRoot $sub.Name
        if (-not (Test-Path $destSub)) { New-Item -ItemType Directory -Path $destSub | Out-Null }
        Copy-Item -Path (Join-Path $sub.FullName "*") -Destination $destSub -Recurse -Force
    }

    $frontendDest = Join-Path $repoRoot "EditorFrontend"
    if (Test-Path $frontendDest) { Remove-Item $frontendDest -Recurse -Force }
    New-Item -ItemType Directory -Path $frontendDest | Out-Null
    Copy-Item -Path (Join-Path $repoRoot "src\EditorFrontend\dist\*") -Destination $frontendDest -Recurse -Force
}
finally {
    Pop-Location
    if (Test-Path $publishTemp) { Remove-Item $publishTemp -Recurse -Force }
}

Write-Host "Published successfully -> $(Join-Path $repoRoot 'Engine.exe')"
