# Kith

A Windows desktop contact manager built with C# WPF (.NET 11) and ClosedXML. Excel workbooks are the local data store.

## Development and local Windows build

Develop and verify Kith on Windows 11 using Visual Studio or VS Code. The WPF desktop application must be launched and visually tested on Windows.

Run these commands from the repository root in PowerShell:

```powershell
dotnet restore Kith.sln
dotnet build Kith.sln --configuration Release
dotnet test Kith.sln --configuration Release
dotnet run --project Kith.csproj
```

GitHub Actions remains an optional CI safety net for pushes and pull requests. It is not a substitute for the local Windows UI smoke test.

## Data location

On first Windows launch, the application creates:

`Documents/Kith/Contacts.xlsx`

The last opened workbook is remembered under:

`%LocalAppData%/Kith/last_db.txt`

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
git clone https://github.com/manarshi-stack02/Kith.git
cd Kith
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

Kith can import `.vcf` vCard files from common Android, Samsung, Google Contacts and iOS exports. It also exports one or all contacts as vCard 3.0 files. Imports use the same duplicate review and merge controls as CSV imports.

## QR contact sharing

Select a contact and use **QR Card** / **Show QR** to display a camera-scannable contact card. The QR contains a compact vCard payload. You can copy the QR image, save it as PNG, or export the contact as `.vcf`. QR modules remain dark on a white background in every Kith theme for reliable phone scanning.

## Cutting a release

Create and push a semantic version tag to publish a Windows single-file release:

    git tag v1.0.0
    git push origin v1.0.0

A tag matching `v*.*.*` runs the release workflow. To test packaging without publishing a release, run **Actions → Build Kith Release → Run workflow**; the ZIP, standalone EXE and SHA-256 checksums are uploaded as workflow artifacts.
