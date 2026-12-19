# Commander

Two-pane file manager for Windows (C# / WPF, .NET 8), inspired by Total Commander.

- Tabs, history, quick filter, folder sizes, drag & drop
- FTP / FTPS / SFTP panels, folder synchronization, multi-rename, search, zip
- Preview pane, bookmarks, views (details/list/icons)
- 7 themes (Light, Dark, Nord, Tokyo Night, Mac Light/Dark, Blue), English and Romanian UI
- Full Windows context menu (Shift+F10)

## Build
```
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist/app
```
Installer: Inno Setup 6, `ISCC.exe installer\Commander.iss`.
