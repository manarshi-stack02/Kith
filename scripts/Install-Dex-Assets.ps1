[CmdletBinding()]
param(
    [string]$ArchivePath = (Join-Path (Split-Path -Parent $PSScriptRoot) "DEX-Icon-Pack.zip")
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$assetsDirectory = Join-Path $repoRoot "Assets"

if (-not (Test-Path -LiteralPath $ArchivePath -PathType Leaf)) {
    throw "DEX icon archive was not found: $ArchivePath. Copy DEX-Icon-Pack.zip to the repository root or pass -ArchivePath."
}

$stagingDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("DEX-Assets-" + [Guid]::NewGuid().ToString("N"))

try {
    New-Item -ItemType Directory -Force -Path $stagingDirectory | Out-Null
    Expand-Archive -LiteralPath $ArchivePath -DestinationPath $stagingDirectory -Force

    $requiredAssets = @(
        "dex.ico",
        "dex-icon.png",
        "dex-logo.png",
        "dex-logo-dark.png"
    )

    foreach ($asset in $requiredAssets) {
        $source = Join-Path $stagingDirectory $asset
        if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
            throw "The DEX archive is missing required asset '$asset'."
        }
    }

    New-Item -ItemType Directory -Force -Path $assetsDirectory | Out-Null
    foreach ($asset in $requiredAssets) {
        Copy-Item -LiteralPath (Join-Path $stagingDirectory $asset) -Destination (Join-Path $assetsDirectory $asset) -Force
    }

    $sizesDirectory = Join-Path $stagingDirectory "png-sizes"
    if (Test-Path -LiteralPath $sizesDirectory -PathType Container) {
        Copy-Item -LiteralPath $sizesDirectory -Destination (Join-Path $assetsDirectory "png-sizes") -Recurse -Force
    }

    Write-Host "DEX brand assets installed into Assets." -ForegroundColor Green
    $requiredAssets | ForEach-Object { Write-Host "  Assets\$_" }
}
finally {
    if (Test-Path -LiteralPath $stagingDirectory -PathType Container) {
        Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
    }
}
