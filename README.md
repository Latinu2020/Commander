# Commander

Two-pane file manager for Windows (C# / WPF, .NET 8), inspired by Total Commander.

- Total Commander style marking: right-click marks, right-drag marks a range, hold for the menu; Insert / Space / Shift+arrows, Ctrl+click, Shift+click
- Clickable path, drive buttons, Explorer-compatible cut/copy/paste, new file (Shift+F4), shortcut list (F1)
- Tabs, history, quick filter, folder sizes, drag & drop
- FTP / FTPS / SFTP panels, folder synchronization, multi-rename, search, zip
- Preview pane, bookmarks, views (details/list/icons)
- 8 themes (Light, Dark, Nord, Nord Night, Tokyo Night, Mac Light/Dark, Blue), English and Romanian UI
- Full Windows context menu (Shift+F10)
- Icon toolbar, command palette (Ctrl+Shift+P), advanced multi-rename (masks, regex, counter, case, diacritics, undo)
- Hide/unhide (Hidden attribute), show/hide hidden files, select by mask, checksums, swap panels

## Build
```
dotnet build -c Release
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o dist/app
```
Transfer self-check (exit code 0 = OK): `dotnet run --project tests/RemoteOpsCheck`.

Installer: Inno Setup 6, `ISCC.exe installer\Commander.iss`.
