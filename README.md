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
