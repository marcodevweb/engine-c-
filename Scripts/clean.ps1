$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

Get-ChildItem -Path (Join-Path $repoRoot "src"), (Join-Path $repoRoot "Tests") -Include bin,obj -Recurse -Directory -ErrorAction SilentlyContinue |
    Remove-Item -Recurse -Force -ErrorAction SilentlyContinue

$stage = Join-Path $repoRoot "Runtime\publish_stage"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }

Write-Host "Temporary build folders cleaned."
