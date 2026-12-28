# DEX

![DEX — Desktop Excel Index](Assets/dex-logo.png)

A Windows desktop contact manager built with C# WPF (.NET 11) and ClosedXML. Excel workbooks are the local data store.

## Development and local Windows build

Develop and verify DEX on Windows 11 using Visual Studio or VS Code. The WPF desktop application must be launched and visually tested on Windows.

Before building the rebranded application, copy `DEX-Icon-Pack.zip` to the repository root and install its assets:

```powershell
.\scripts\Install-Dex-Assets.ps1 -ArchivePath .\DEX-Icon-Pack.zip
```

The script extracts the four DEX brand files into `Assets\`; the input ZIP is ignored by Git and is not included in the application.

Run these commands from the repository root in PowerShell:

```powershell
dotnet restore Dex.sln
dotnet build Dex.sln --configuration Release
dotnet test Dex.sln --configuration Release
dotnet run --project Dex.csproj
```

GitHub Actions remains an optional CI safety net for pushes and pull requests. It is not a substitute for the local Windows UI smoke test.

## Data location

On first Windows launch, the application creates:

`Documents/DEX/Contacts.xlsx`

The last opened workbook is remembered under:

`%LocalAppData%/DEX/last_db.txt`

**Important:** Save operations rewrite the selected workbook with a dedicated `Contacts` worksheet. Use a dedicated contacts workbook, not a multi-sheet workbook that must be preserved.


## Office and home development workflow

Use the same GitHub repository as the single source of truth. Do not work on the same branch from both machines at the same time.

### At the office (GitHub Codespaces)

1. Open the repository and start its Codespace.
2. In the Codespaces terminal, synchronize before editing:

```bash
git pull --rebase origin main
```

3. Make your code changes, then commit and push:

```bash
git add .
git commit -m "Describe the change"
git push origin main
```

Codespaces is a Linux development environment. It is suitable for source editing and Git operations; the native WPF window cannot be launched there. Use the Windows Actions workflow to verify the Windows build.

### At home (Windows 11 PC)

Clone the repository once:

```powershell
git clone https://github.com/manarshi-stack02/Dex.git
cd DEX
code .
```

Before starting each work session:

```powershell
git pull --rebase origin main
dotnet restore
dotnet build -c Release
```

To launch and test the WPF application on Windows:

```powershell
dotnet run
```

After making changes, commit and push:

```powershell
git add .
git commit -m "Describe the change"
git push origin main
```

When returning to the office, run `git pull --rebase origin main` in Codespaces before editing. When returning home, do the same in the Windows clone.

### Important data and synchronization notes

- Git synchronizes source code, project configuration and documentation—not the live contacts workbook.
- Excel workbooks (`*.xlsx`) and backup workbooks (`*.bak.xlsx`) are ignored by Git to avoid accidentally publishing personal contact data.
- Keep the live contacts workbook backed up separately and securely. Do not put personal contact data into the repository.
- Do not make simultaneous uncommitted edits to the same files on both machines. Commit and push from one environment before switching to the other.
- If a push is rejected because the remote has newer commits, run `git pull --rebase origin main`, resolve any conflicts, then push again.

## Phone contact import/export

DEX can import `.vcf` vCard files from common Android, Samsung, Google Contacts and iOS exports. It also exports one or all contacts as vCard 3.0 files. Imports use the same duplicate review and merge controls as CSV imports.

## QR contact sharing

Select a contact and use **QR Card** / **Show QR** to display a camera-scannable contact card. The QR contains a compact vCard payload. You can copy the QR image, save it as PNG, or export the contact as `.vcf`. QR modules remain dark on a white background in every DEX theme for reliable phone scanning.

## Windows installer and releases

DEX is distributed as a per-user Windows x64 installer built with Inno Setup 6. No installer-related NuGet packages are added to the application.

### Install Inno Setup

Install Inno Setup 7 (recommended) or Inno Setup 6 on the Windows build PC. The local build script detects either version in the standard Program Files installation directory, or uses `ISCC.exe` from PATH.

### Build a release locally

From PowerShell at the repository root, run:

```powershell
.\scripts\Build-Release.ps1 -Version 1.0.0
```

The script restores the solution, runs all tests, publishes the self-contained single-file app, compiles the installer and generates its SHA-256 checksum. It stops if restore, tests, publish or installer compilation fails.

Release files are generated in `artifacts\`:

- `DEX-v1.0.0-win-x64.exe` — the actual Windows setup installer (not a portable app executable).
- `SHA256SUMS.txt` — checksum for the installer.

### Publish a release manually

1. Open the repository's GitHub Releases page.
2. Create a release with tag `v1.0.0`.
3. Upload `DEX-v1.0.0-win-x64.exe` and `SHA256SUMS.txt` from `artifacts\`.
4. Publish the release.

Do not upload the raw `artifacts\publish\Dex.exe` as the release EXE. The in-app updater expects the release EXE to be the Inno Setup installer and launches it after SHA-256 verification.

### Installation and upgrade behaviour

- Installs machine-wide under `C:\Program Files\DEX`; Windows administrator approval (UAC) is required.
- Creates a Start Menu shortcut and offers an optional Desktop shortcut.
- Registers DEX in Windows Apps / Installed Apps for normal uninstall support.
- Reinstalling a newer version uses the same stable installer AppId and installation directory.
- The installer writes application files under `C:\Program Files\DEX`. Contacts workbooks in Documents or elsewhere and settings under `%LOCALAPPDATA%\DEX\` are separate and are not removed by upgrades or uninstall.

### First release compatibility

The previous `DEX-v1.0.0-win-x64.exe` was a portable application executable, not a setup installer. Publish the next version with the installer package so users receive the proper setup experience. Existing portable users can install the new setup version; their workbook and settings locations remain separate from the application folder.
