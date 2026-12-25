[CmdletBinding()]
param(
    [string]$RepoRoot = "",
    [string]$Branch = "refactor/kith-architecture"
)

$ErrorActionPreference = "Stop"

function Invoke-Git {
    param([string[]]$GitArguments)
    & git @GitArguments
    if ($LASTEXITCODE -ne 0) {
        throw "Git command failed: git $($GitArguments -join ' ')"
    }
}

function Invoke-DotNet {
    param([string[]]$DotNetArguments)
    & dotnet @DotNetArguments
    if ($LASTEXITCODE -ne 0) {
        throw ".NET command failed: dotnet $($DotNetArguments -join ' ')"
    }
}

if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
}
else {
    $RepoRoot = (Resolve-Path $RepoRoot).Path
}

$gitRoot = (& git -C $RepoRoot rev-parse --show-toplevel 2>$null)
if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($gitRoot)) {
    throw "The selected folder is not a Git repository: $RepoRoot"
}
$gitRoot = (Resolve-Path $gitRoot.Trim()).Path
if (-not [string]::Equals($gitRoot, $RepoRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Run this script from the Kith repository root. Resolved root: $gitRoot"
}

$remote = (& git -C $RepoRoot remote get-url origin).Trim()
if ($LASTEXITCODE -ne 0 -or $remote -notmatch '(?i)github\.com[:/]manarshi-stack02/Kith(\.git)?$') {
    throw "The origin remote is not manarshi-stack02/Kith. No changes were made."
}

$running = Get-Process -Name "Kith" -ErrorAction SilentlyContinue
if ($running) {
    throw "Close KITH completely (including the system tray) before running this update."
}

$parent = Split-Path $RepoRoot -Parent
$backupRoot = Join-Path $parent "Kith-Backups"
New-Item -ItemType Directory -Force -Path $backupRoot | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$localBackup = Join-Path $backupRoot "Kith-Local-Full-Backup-$stamp"

$branchBefore = (& git -C $RepoRoot branch --show-current).Trim()
$headBefore = (& git -C $RepoRoot rev-parse HEAD).Trim()

Write-Host ""
Write-Host "Creating a full local backup before synchronisation..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $localBackup | Out-Null
& robocopy $RepoRoot $localBackup /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /NP
$copyCode = $LASTEXITCODE
if ($copyCode -ge 8) {
    throw "Full local backup failed (Robocopy exit code $copyCode). The Git working folder has not been reset."
}

@(
    "KITH full local pre-update backup",
    "Created: $(Get-Date -Format o)",
    "Original folder: $RepoRoot",
    "Original branch: $branchBefore",
    "Original HEAD: $headBefore",
    "Origin: $remote"
) | Set-Content -LiteralPath (Join-Path $localBackup "BACKUP-INFO.txt") -Encoding UTF8

Write-Host "Local backup created: $localBackup" -ForegroundColor Green
Write-Host ""
Write-Host "Fetching the latest GitHub branch..." -ForegroundColor Cyan

Invoke-Git -GitArguments @("-C", $RepoRoot, "fetch", "origin", "--prune")
Invoke-Git -GitArguments @("-C", $RepoRoot, "reset", "--hard")
Invoke-Git -GitArguments @("-C", $RepoRoot, "clean", "-fd")
Invoke-Git -GitArguments @("-C", $RepoRoot, "switch", "-C", $Branch, "origin/$Branch")
Invoke-Git -GitArguments @("-C", $RepoRoot, "reset", "--hard", "origin/$Branch")
Invoke-Git -GitArguments @("-C", $RepoRoot, "clean", "-fd")

$latestSha = (& git -C $RepoRoot rev-parse HEAD).Trim()
Write-Host "Synchronized to GitHub commit: $latestSha" -ForegroundColor Green

Push-Location $RepoRoot
try {
    Write-Host ""
    Write-Host "Cleaning, restoring, building and testing KITH..." -ForegroundColor Cyan
    Invoke-DotNet -DotNetArguments @("clean", "Kith.sln", "--configuration", "Release")
    Invoke-DotNet -DotNetArguments @("restore", "Kith.sln")
    Invoke-DotNet -DotNetArguments @("build", "Kith.sln", "--configuration", "Release", "--no-restore")
    Invoke-DotNet -DotNetArguments @("test", "Kith.sln", "--configuration", "Release", "--no-build")

    $publish = Join-Path $RepoRoot "artifacts\win-x64"
    if (Test-Path $publish) {
        Remove-Item -LiteralPath $publish -Recurse -Force
    }
    Invoke-DotNet -DotNetArguments @(
        "publish", "Kith.csproj",
        "--configuration", "Release",
        "--runtime", "win-x64",
        "--self-contained", "false",
        "-p:PublishSingleFile=true",
        "-p:IncludeNativeLibrariesForSelfExtract=true",
        "--output", $publish
    )

    if (-not (Test-Path (Join-Path $publish "Kith.exe"))) {
        throw "Publish completed without producing Kith.exe."
    }

    $shortSha = $latestSha.Substring(0, 12)
    $package = Join-Path $backupRoot "Kith-Complete-Backup-$shortSha"
    $sourcePackage = Join-Path $package "Source"
    $buildPackage = Join-Path $package "Windows-x64"
    if (Test-Path $package) {
        Remove-Item -LiteralPath $package -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $sourcePackage, $buildPackage | Out-Null

    # Keep a clean source snapshot separate from generated files and workbook data.
    & robocopy $RepoRoot $sourcePackage /E /COPY:DAT /DCOPY:DAT /R:1 /W:1 /XJ /NP /XD .git .vs bin obj artifacts /XF *.xlsx *.bak.xlsx *.user *.suo
    if ($LASTEXITCODE -ge 8) {
        throw "Source snapshot copy failed (Robocopy exit code $LASTEXITCODE)."
    }

    Copy-Item -Path (Join-Path $publish "*") -Destination $buildPackage -Recurse -Force

    $manifest = @(
        "Project: KITH - Local Excel Contacts",
        "Repository: https://github.com/manarshi-stack02/Kith",
        "Branch: $Branch",
        "Commit: $latestSha",
        "Created: $(Get-Date -Format o)",
        "Target framework: net11.0-windows",
        "Runtime identifier: win-x64",
        "Publish mode: single-file, framework-dependent",
        "Source: Source folder",
        "Windows publish output: Windows-x64 folder",
        "Personal contacts workbooks and local user settings are not included in this portable package.",
        "A full pre-update local folder backup is stored separately at: $localBackup"
    )
    $manifest | Set-Content -LiteralPath (Join-Path $package "BUILD-INFO.txt") -Encoding UTF8

    $hashLines = Get-ChildItem -LiteralPath $buildPackage -File -Recurse | ForEach-Object {
        $relative = $_.FullName.Substring($package.Length + 1).Replace('\', '/')
        "$((Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $relative"
    }
    $hashLines | Set-Content -LiteralPath (Join-Path $package "SHA256SUMS.txt") -Encoding UTF8

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zipPath = Join-Path $backupRoot "Kith-Complete-Backup-$shortSha-win-x64.zip"
    if (Test-Path $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $package,
        $zipPath,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false
    )

    Write-Host ""
    Write-Host "KITH update and build completed successfully." -ForegroundColor Green
    Write-Host "GitHub commit: $latestSha"
    Write-Host "Pre-update full backup: $localBackup"
    Write-Host "Updated source + Windows build: $package"
    Write-Host "Portable ZIP backup: $zipPath"
}
finally {
    Pop-Location
}
