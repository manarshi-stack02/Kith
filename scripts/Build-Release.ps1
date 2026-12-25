[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $repoRoot

$compiler = Get-Command "ISCC.exe" -ErrorAction SilentlyContinue
if ($compiler) {
    $compilerPath = $compiler.Source
}
else {
    # Prefer the newest installed compiler, while remaining compatible with v6.
    $commonPaths = @(
        "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
    )
    $compilerPath = $commonPaths | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $compilerPath) {
        throw "Inno Setup 7 or 6 was not found. Install Inno Setup, or add ISCC.exe to PATH."
    }
}

$artifacts = Join-Path $repoRoot "artifacts"
$publish = Join-Path $artifacts "publish"
New-Item -ItemType Directory -Force -Path $artifacts | Out-Null
if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }

Write-Host "Restoring Kith..." -ForegroundColor Cyan
dotnet restore ".\Kith.sln"
if ($LASTEXITCODE -ne 0) { throw "dotnet restore failed." }

Write-Host "Running tests..." -ForegroundColor Cyan
dotnet test ".\Kith.sln" -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw "Kith tests failed. Release packaging stopped." }

Write-Host "Publishing self-contained Windows x64 application..." -ForegroundColor Cyan
$publishArgs = @(
    "publish", ".\Kith.csproj", "-c", "Release", "-r", "win-x64",
    "--self-contained", "true",
    "-p:PublishSingleFile=true",
    "-p:IncludeNativeLibrariesForSelfExtract=true",
    "-p:EnableCompressionInSingleFile=true",
    "-p:Version=$Version",
    "-p:DebugType=none",
    "-p:DebugSymbols=false",
    "-o", $publish
)
dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

$exe = Join-Path $publish "Kith.exe"
if (-not (Test-Path $exe)) { throw "Publish output does not contain Kith.exe." }

Write-Host "Building Windows installer..." -ForegroundColor Cyan
& $compilerPath "/DAppVersion=$Version" (Join-Path $repoRoot "installer\Kith.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed." }

$installer = Join-Path $artifacts "Kith-v$Version-win-x64.exe"
if (-not (Test-Path $installer)) { throw "Installer was not generated: $installer" }

$hash = (Get-FileHash -Algorithm SHA256 $installer).Hash.ToLowerInvariant()
Set-Content -Path (Join-Path $artifacts "SHA256SUMS.txt") -Value "$hash  Kith-v$Version-win-x64.exe" -Encoding ascii

Write-Host ""
Write-Host "Release package created successfully:" -ForegroundColor Green
Write-Host "  Installer: $installer"
Write-Host "  Checksums: $(Join-Path $artifacts 'SHA256SUMS.txt')"
