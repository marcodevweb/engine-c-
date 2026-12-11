$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

Write-Host "1/2 Building React frontend..."
& "$PSScriptRoot\build-frontend.ps1"

Write-Host "2/2 Building Engine.sln (Release x64)..."
Push-Location $repoRoot
try {
    dotnet build Engine.sln -c Release -p:Platform=x64
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed" }
}
finally {
    Pop-Location
}
Write-Host "Build completed."
