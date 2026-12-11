$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot

# Find an unused drive letter (preferring W..M) to avoid '#' in path breaking Node/Vite ESM URL resolution
$usedDrives = (Get-PSDrive -PSProvider FileSystem).Name
$driveLetter = $null
foreach ($c in @('W','V','U','T','S','R','Q','P','O','N','M','Z','Y','X')) {
    if ($usedDrives -notcontains $c) {
        $driveLetter = "${c}:"
        break
    }
}
if (-not $driveLetter) {
    throw "No free drive letter available for temporary subst mapping."
}

Write-Host "Mapping $driveLetter -> $repoRoot"
subst $driveLetter "$repoRoot"
if ($LASTEXITCODE -ne 0) {
    throw "subst failed for $driveLetter"
}

try {
    Push-Location "$driveLetter\src\EditorFrontend"
    $env:NODE_PRESERVE_SYMLINKS = '1'
    try {
        npm run build
        if ($LASTEXITCODE -ne 0) {
            throw "Frontend build failed with exit code $LASTEXITCODE"
        }
    }
    finally {
        Pop-Location
    }
}
finally {
    subst $driveLetter /D | Out-Null
}
Write-Host "Frontend built successfully to src/EditorFrontend/dist"
