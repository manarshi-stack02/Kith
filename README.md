# LocalExcelContacts

A Windows desktop contact manager built with C# WPF (.NET 8) and ClosedXML. Excel workbooks are the local data store.

## Development

Open this repository in GitHub Codespaces. The Codespace is a Linux development environment; WPF desktop UI execution requires Windows.

```bash
dotnet restore LocalExcelContacts.csproj
dotnet build LocalExcelContacts.csproj
```

The project enables Windows targeting so the Windows-specific WPF project can be restored and compiled from the Codespaces SDK environment. The actual Windows build runs through GitHub Actions on `windows-latest`.

## Windows build

Every push to `main`, pull request targeting `main`, or manual workflow dispatch runs **Actions → Windows Build**. Download the `LocalExcelContacts-win-x64` artifact from the successful run.

## Data location

On first Windows launch, the application creates:

`Documents/LocalExcelContacts/Contacts.xlsx`

The last opened workbook is remembered under:

`%LocalAppData%/LocalExcelContacts/last_db.txt`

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
