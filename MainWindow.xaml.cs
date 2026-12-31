using System.IO;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.IO.Compression;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.VisualBasic.FileIO;
using VBFS = Microsoft.VisualBasic.FileIO.FileSystem;

namespace Commander;

public partial class MainWindow : Window
{
    private FilePanel _active;
    private readonly DispatcherTimer _previewTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    internal static readonly string StateFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Commander", "state.txt");

    public MainWindow()
    {
        InitializeComponent();
        Theme.Attach(this);
        foreach (var id in Theme.Ids)
        {
            var mi = new MenuItem { Tag = id, IsCheckable = true };
            mi.Click += (_, _) => { Theme.Apply(id); ApplyLanguage(); };
            MenuTheme.Items.Add(mi);
        }
        _active = LeftPanel;
        Bookmarks.Load();
        LeftPanel.FilesDropped += OnFilesDropped;
        RightPanel.FilesDropped += OnFilesDropped;
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); Preview.Show(_active.IsRemote ? null : _active.Current); };
        LeftPanel.CurrentChanged += (s, _) => { if (s == _active) RequestPreview(); };
        RightPanel.CurrentChanged += (s, _) => { if (s == _active) RequestPreview(); };
        Loc.Changed += ApplyLanguage;
        LeftPanel.PanelActivated += (s, _) => SetActive((FilePanel)s!);
        RightPanel.PanelActivated += (s, _) => SetActive((FilePanel)s!);
    }

    private FilePanel Other => _active == LeftPanel ? RightPanel : LeftPanel;

    private void SetActive(FilePanel p)
    {
        _active = p;
        LeftPanel.SetActive(p == LeftPanel);
        RightPanel.SetActive(p == RightPanel);
        UpdateViewMenu();
        RequestPreview();
    }

    // ---------- pornire / oprire (se rețin ultimele foldere) ----------

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        string? l = null, r = null, lt = null, rt = null;
        try
        {
            var lines = File.ReadAllLines(StateFile);
            if (lines.Length >= 2) { l = lines[0]; r = lines[1]; }
            if (lines.Length >= 3) Loc.SetLanguage(lines[2]);
            if (lines.Length >= 5) LeftPanel.SetViewMode(lines[4]);
            if (lines.Length >= 6) RightPanel.SetViewMode(lines[5]);
            if (lines.Length >= 7 && lines[6] == "1") SetPreview(true);
            if (lines.Length >= 9) { lt = lines[7]; rt = lines[8]; }
            if (lines.Length >= 10 && lines[9] == "0") { MenuShowHidden.IsChecked = false; LeftPanel.SetShowHidden(false); RightPanel.SetShowHidden(false); }
            if (lines.Length >= 11 && lines[10] == "0") { MenuRightMarks.IsChecked = false; RightMarks_Click(this, e); }
        }
        catch { /* prima pornire */ }

        if (l == null || !LeftPanel.Navigate(l)) LeftPanel.Navigate(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (r == null || !RightPanel.Navigate(r)) RightPanel.Navigate(@"C:\");
        if (lt != null) LeftPanel.RestoreTabs(lt);
        if (rt != null) RightPanel.RestoreTabs(rt);
        ApplyLanguage();
        SetActive(LeftPanel);
        LeftPanel.FocusList();
    }

    private void ApplyLanguage()
    {
        MenuFile.Header = Loc.T("menuFile"); MenuRefresh.Header = Loc.T("menuRefresh"); MenuExit.Header = Loc.T("menuExit");
        MenuCommands.Header = Loc.T("menuCommands"); MenuSearch.Header = Loc.T("menuSearch");
        MenuMultiRename.Header = Loc.T("menuMultiRename"); MenuPack.Header = Loc.T("menuPack");
        MenuUnpack.Header = Loc.T("menuUnpack"); MenuCompare.Header = Loc.T("menuCompare"); MenuLang.Header = Loc.T("menuLang"); MenuTheme.Header = Loc.T("menuTheme");
        foreach (MenuItem mi in MenuTheme.Items) { mi.Header = Loc.T("theme_" + mi.Tag); mi.IsChecked = (string)mi.Tag == Theme.Current; }
        BtnRename.Content = KeyText("btnRename"); BtnView.Content = KeyText("btnView"); BtnEdit.Content = KeyText("btnEdit"); BtnCopy.Content = KeyText("btnCopy");
        BtnMove.Content = KeyText("btnMove"); BtnNewFolder.Content = KeyText("btnNewFolder"); BtnDelete.Content = KeyText("btnDelete"); BtnExit.Content = KeyText("btnExit");
        MenuSelection.Header = Loc.T("menuSelection"); MenuSelectAll.Header = Loc.T("cmdSelectAll"); MenuSelectNone.Header = Loc.T("cmdSelectNone");
        MenuSelectExt.Header = Loc.T("cmdSelectExt"); MenuRightMarks.Header = Loc.T("optRightMarks");
        MenuNewFile.Header = Loc.T("cmdNewFile"); MenuNewFolder.Header = Loc.T("ctxNewFolder");
        MenuClipCut.Header = Loc.T("clipCut"); MenuClipCopy.Header = Loc.T("clipCopy"); MenuClipPaste.Header = Loc.T("clipPaste");
        GoPath.Header = Loc.T("goPath"); MenuHelp.Header = Loc.T("menuHelp"); MenuShortcuts.Header = Loc.T("helpTitle");
        MenuSelectMask.Header = Loc.T("cmdSelectMask"); MenuDeselectMask.Header = Loc.T("cmdDeselectMask"); MenuInvert.Header = Loc.T("cmdInvert");
        MenuToggleHidden.Header = Loc.T("cmdToggleHidden"); MenuChecksum.Header = Loc.T("cmdChecksum"); MenuUndoRename.Header = Loc.T("cmdUndoRename");
        MenuSwap.Header = Loc.T("cmdSwap"); MenuEqual.Header = Loc.T("cmdEqual"); MenuPalette.Header = Loc.T("cmdPalette");
        MenuShowHidden.Header = Loc.T("cmdShowHidden");
        BuildToolbar();
        MenuView.Header = Loc.T("menuView");
        ViewDetails.Header = Loc.T("viewDetails"); ViewList.Header = Loc.T("viewList"); ViewIcons.Header = Loc.T("viewIcons");
        SortName.Header = Loc.T("sortName"); SortExt.Header = Loc.T("sortExt"); SortSize.Header = Loc.T("sortSize"); SortDate.Header = Loc.T("sortDate");
        MenuPreview.Header = Loc.T("menuPreview");
        MenuFolderSizes.Header = Loc.T("cmdFolderSizes"); MenuCopyPath.Header = Loc.T("cmdCopyPath");
        MenuSync.Header = Loc.T("menuSync");
        MenuConnect.Header = Loc.T("menuConnect"); MenuDisconnect.Header = Loc.T("menuDisconnect");
        MenuTerminal.Header = Loc.T("cmdTerminal"); MenuReveal.Header = Loc.T("cmdReveal");
        MenuGo.Header = Loc.T("menuGo"); GoBack.Header = Loc.T("goBack"); GoForward.Header = Loc.T("goForward");
        GoUp.Header = Loc.T("goUp"); GoFilter.Header = Loc.T("goFilter");
        MenuTabs.Header = Loc.T("menuTabs"); TabNew.Header = Loc.T("tabNew"); TabClose.Header = Loc.T("tabClose");
        TabNext.Header = Loc.T("tabNext"); TabPrev.Header = Loc.T("tabPrev");
        LeftPanel.SetContextMenu(MakeContextMenu()); RightPanel.SetContextMenu(MakeContextMenu());
        UpdateViewMenu();
        RebuildBookmarks();
        LangEn.IsChecked = Loc.Lang == "en"; LangRo.IsChecked = Loc.Lang == "ro";
    }

    private void LangEn_Click(object s, RoutedEventArgs e) { Loc.SetLanguage("en"); ApplyLanguage(); }
    private void LangRo_Click(object s, RoutedEventArgs e) { Loc.SetLanguage("ro"); ApplyLanguage(); }


    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
            File.WriteAllLines(StateFile, new[] { LeftPanel.CurrentPath, RightPanel.CurrentPath, Loc.Lang, Theme.Current, LeftPanel.ViewMode, RightPanel.ViewMode, MenuPreview.IsChecked ? "1" : "0", LeftPanel.GetTabsState(), RightPanel.GetTabsState(), MenuShowHidden.IsChecked ? "1" : "0", MenuRightMarks.IsChecked ? "1" : "0" });
        }
        catch { }
    }

    // ---------- taste ----------

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool inText = Keyboard.FocusedElement is TextBox;
        var mods = Keyboard.Modifiers;
        if (mods.HasFlag(ModifierKeys.Alt))
        {
            switch (key)
            {
                case Key.F4: return;                                   // Alt+F4 = închide fereastra
                case Key.Left: _active.GoBack(); e.Handled = true; return;
                case Key.Right: _active.GoForward(); e.Handled = true; return;
                case Key.Up: _active.GoUp(); e.Handled = true; return;
                case Key.F5: DoPack(); e.Handled = true; return;
                case Key.F7: DoSearch(); e.Handled = true; return;
                case Key.F9: DoUnpack(); e.Handled = true; return;
                case Key.Add: _active.MarkSameExt(); e.Handled = true; return;
                case Key.Enter when mods.HasFlag(ModifierKeys.Shift): _active.CalcFolderSizes(); e.Handled = true; return;
            }
        }
        if (mods == ModifierKeys.Control)
        {
            switch (key)
            {
                case Key.N: DoConnect(); e.Handled = true; return;
                case Key.T: _active.NewTab(); e.Handled = true; return;
                case Key.W: _active.CloseCurrentTab(); e.Handled = true; return;
                case Key.F: _active.ShowFilter(); e.Handled = true; return;
                case Key.Tab: _active.CycleTab(1); e.Handled = true; return;
                case Key.L: _active.EditPath(); e.Handled = true; return;
            }
            if (!inText)
                switch (key)
                {
                    case Key.A or Key.Add: _active.MarkAll(true); e.Handled = true; return;
                    case Key.Subtract: _active.MarkAll(false); e.Handled = true; return;
                    case Key.C: DoClip(cut: false); e.Handled = true; return;
                    case Key.X: DoClip(cut: true); e.Handled = true; return;
                    case Key.V: DoPaste(); e.Handled = true; return;
                }
        }
        if (mods == ModifierKeys.Shift && key == Key.F4) { DoNewFile(); e.Handled = true; return; }
        if (mods == ModifierKeys.Shift && key == Key.F10) { DoShellMenu(true); e.Handled = true; return; }
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (key == Key.Tab) { _active.CycleTab(-1); e.Handled = true; return; }
            if (key == Key.C && !inText) { DoCopyPath(); e.Handled = true; return; }
            if (key == Key.S) { Sync_Click(this, e); e.Handled = true; return; }
            if (key == Key.P) { DoPalette(); e.Handled = true; return; }
            if (key == Key.H) { DoToggleHidden(); e.Handled = true; return; }
            if (key == Key.K) { DoChecksum(); e.Handled = true; return; }
        }
        if (!inText && mods == ModifierKeys.None && key is Key.Add or Key.Subtract or Key.Multiply)
        {
            if (key == Key.Multiply) _active.InvertSelection(); else DoMask(key == Key.Add);
            e.Handled = true; return;
        }
        if (mods == ModifierKeys.Control && !inText && key == Key.Z) { DoUndoRename(); e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.U) { DoSwap(); e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.H) { MenuShowHidden.IsChecked = !MenuShowHidden.IsChecked; ShowHidden_Click(this, e); e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.M) { DoMultiRename(); e.Handled = true; return; }
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.D) { DoCompare(); e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.D) { DoAddBookmark(); e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key == Key.Q) { SetPreview(Preview.Visibility != Visibility.Visible); e.Handled = true; return; }
        if (mods == ModifierKeys.Control && key is Key.D1 or Key.D2 or Key.D3 or Key.NumPad1 or Key.NumPad2 or Key.NumPad3)
        {
            _active.SetViewMode(key is Key.D1 or Key.NumPad1 ? "details" : key is Key.D2 or Key.NumPad2 ? "list" : "icons");
            UpdateViewMenu(); e.Handled = true; return;
        }
        switch (key)
        {
            case Key.Tab:
                Other.FocusList();
                e.Handled = true; break;
            case Key.F1: DoHelp(); e.Handled = true; break;
            case Key.F2: DoRename(); e.Handled = true; break;
            case Key.F3: DoOpen(edit: false); e.Handled = true; break;
            case Key.F4: DoOpen(edit: true); e.Handled = true; break;
            case Key.F5: DoCopyMove(move: false); e.Handled = true; break;
            case Key.F6: DoCopyMove(move: true); e.Handled = true; break;
            case Key.F7: DoNewFolder(); e.Handled = true; break;
            case Key.F8: DoDelete(); e.Handled = true; break;
            case Key.Delete when !inText: DoDelete(); e.Handled = true; break;
            case Key.F10: Close(); e.Handled = true; break;
            case Key.R when Keyboard.Modifiers == ModifierKeys.Control:
                RefreshAll(); e.Handled = true; break;
        }
    }

    private void Rename_Click(object s, RoutedEventArgs e) => DoRename();
    private void View_Click(object s, RoutedEventArgs e) => DoOpen(false);
    private void Edit_Click(object s, RoutedEventArgs e) => DoOpen(true);
    private void Copy_Click(object s, RoutedEventArgs e) => DoCopyMove(false);
    private void Move_Click(object s, RoutedEventArgs e) => DoCopyMove(true);
    private void NewFolder_Click(object s, RoutedEventArgs e) => DoNewFolder();
    private void Delete_Click(object s, RoutedEventArgs e) => DoDelete();
    private void Exit_Click(object s, RoutedEventArgs e) => Close();
    private void Refresh_Click(object s, RoutedEventArgs e) => RefreshAll();
    private void RefreshAll()
    {
        LeftPanel.ReloadDrives(); RightPanel.ReloadDrives();
        LeftPanel.Refresh(); RightPanel.Refresh();
    }
    private void Search_Click(object s, RoutedEventArgs e) => DoSearch();
    private void MultiRename_Click(object s, RoutedEventArgs e) => DoMultiRename();
    private void Pack_Click(object s, RoutedEventArgs e) => DoPack();
    private void Unpack_Click(object s, RoutedEventArgs e) => DoUnpack();
    private void Compare_Click(object s, RoutedEventArgs e) => DoCompare();

    // ---------- căutare, redenumire în masă, zip, comparare ----------

    private void DoSearch()
    {
        if (LocalOnly(false)) return;
        var panel = _active;
        new SearchWindow(this, panel.CurrentPath, path =>
        {
            string dir = Directory.Exists(path) ? Path.GetDirectoryName(path.TrimEnd('\\')) ?? path : Path.GetDirectoryName(path)!;
            panel.Navigate(dir, Path.GetFileName(path));
            panel.FocusList();
        }).Show();
    }

    private void DoMultiRename()
    {
        if (LocalOnly(false)) return;
        var sel = _active.GetSelectedItems();
        if (sel.Count == 0) return;
        new MultiRenameWindow(this, sel).ShowDialog();
        LeftPanel.Refresh(); RightPanel.Refresh();
        _active.FocusList();
    }

    private void DoPack()
    {
        if (LocalOnly(true)) return;
        var sel = _active.GetSelectedItems();
        if (sel.Count == 0) return;
        string folder = Path.GetFileName(_active.CurrentPath.TrimEnd('\\'));
        string def = (sel.Count == 1 ? sel[0].Name : (folder.Length > 0 ? folder : Loc.T("zipDefault"))) + ".zip";
        string? name = InputDialog.Show(this, Loc.T("zipTitle"), Loc.T("zipPrompt"), def);
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) name += ".zip";
        string target = Path.Combine(Other.CurrentPath, name.Trim());
        if (File.Exists(target) && MessageBox.Show(this, Loc.T("zipExists"), "Zip",
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            using (var zip = ZipFile.Open(target, ZipArchiveMode.Create))
                foreach (var it in sel)
                {
                    if (it.IsDir) AddDir(zip, it.FullName, it.FileName, target);
                    else if (!string.Equals(it.FullName, target, StringComparison.OrdinalIgnoreCase))
                        zip.CreateEntryFromFile(it.FullName, it.FileName, CompressionLevel.Optimal);
                }
        }
        catch (Exception ex) { try { File.Delete(target); } catch { } Error(ex); }
        finally { Mouse.OverrideCursor = null; }
        Other.Refresh();
    }

    private static void AddDir(ZipArchive zip, string dir, string prefix, string skip)
    {
        zip.CreateEntry(prefix + "/");
        foreach (var f in Directory.EnumerateFileSystemEntries(dir))
        {
            if (string.Equals(f, skip, StringComparison.OrdinalIgnoreCase)) continue;
            string entry = prefix + "/" + Path.GetFileName(f);
            if (Directory.Exists(f)) AddDir(zip, f, entry, skip);
            else zip.CreateEntryFromFile(f, entry, CompressionLevel.Optimal);
        }
    }

    private void DoUnpack()
    {
        if (LocalOnly(true)) return;
        var zips = _active.GetSelectedItems()
            .Where(i => !i.IsDir && i.Ext.Equals("zip", StringComparison.OrdinalIgnoreCase)).ToList();
        if (zips.Count == 0) { MessageBox.Show(this, Loc.T("unzipNone"), "Commander"); return; }
        if (MessageBox.Show(this, Loc.F("unzipAsk", zips.Count, Other.CurrentPath),
                Loc.T("unzipTitle"), MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            foreach (var z in zips)
                ZipFile.ExtractToDirectory(z.FullName, Path.Combine(Other.CurrentPath, z.Name), overwriteFiles: true);
        }
        catch (Exception ex) { Error(ex); }
        finally { Mouse.OverrideCursor = null; }
        Other.Refresh();
    }

    /// <summary>Marchează în fiecare panou ce lipsește în celălalt sau e mai nou (ca "Compară foldere" din Total Commander).</summary>
    private void DoCompare()
    {
        var l = LeftPanel.Items.ToDictionary(i => i.FileName, StringComparer.OrdinalIgnoreCase);
        var r = RightPanel.Items.ToDictionary(i => i.FileName, StringComparer.OrdinalIgnoreCase);
        static bool Differs(FileItem i, Dictionary<string, FileItem> other) =>
            !other.TryGetValue(i.FileName, out var o) || (!i.IsDir && (i.Modified - o.Modified).TotalSeconds > 2);
        LeftPanel.MarkWhere(i => Differs(i, r));
        RightPanel.MarkWhere(i => Differs(i, l));
        _active.FocusList();
    }

    // ---------- operații ----------

    private void DoOpen(bool edit)
    {
        var it = _active.Current;
        if (it == null || it.IsDir) return;
        if (_active.Remote is { } rfs) { RemoteOps.OpenFile(this, rfs, it, edit); return; }
        try
        {
            if (edit) Process.Start(new ProcessStartInfo("notepad.exe", $"\"{it.FullName}\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo(it.FullName) { UseShellExecute = true });
        }
        catch (Exception ex) { Error(ex); }
    }

    private void DoCopyMove(bool move)
    {
        var src = _active; var dst = Other;
        var sel = src.GetSelectedItems();
        if (sel.Count == 0) return;
        if (src.IsRemote || dst.IsRemote) { RemoteCopyMove(src, dst, sel, move); return; }
        if (string.Equals(src.CurrentPath, dst.CurrentPath, StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this, Loc.T("sameFolder"), "Commander");
            return;
        }

        string what = sel.Count == 1 ? $"\"{sel[0].FileName}\"" : Loc.F("items", sel.Count);
        if (MessageBox.Show(this, Loc.F(move ? "moveAsk" : "copyAsk", what, dst.CurrentPath), Loc.T(move ? "moveTitle" : "copyTitle"),
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        if (Transfer(sel.Select(i => i.FullName).ToList(), dst.CurrentPath, move)) src.MarkAll(false);
        src.Refresh(); dst.Refresh();
    }

    /// <summary>Copiază sau mută căi într-un folder (folosit de F5/F6 și de drag &amp; drop). Întoarce false dacă s-a oprit.</summary>
    private bool Transfer(IList<string> paths, string dstDir, bool move)
    {
        try
        {
            foreach (var p in paths)
            {
                string name = Path.GetFileName(p.TrimEnd('\\'));
                if (name.Length == 0) continue;
                string target = Path.Combine(dstDir, name);
                if (string.Equals(p, target, StringComparison.OrdinalIgnoreCase)) continue;
                if (Directory.Exists(p))
                {
                    string prefix = p.TrimEnd('\\') + "\\";
                    if ((dstDir.TrimEnd('\\') + "\\").StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(this, Loc.F(move ? "selfMove" : "selfCopy", name), "Commander");
                        continue;
                    }
                    if (move) VBFS.MoveDirectory(p, target, UIOption.AllDialogs);
                    else VBFS.CopyDirectory(p, target, UIOption.AllDialogs);
                }
                else
                {
                    if (move) VBFS.MoveFile(p, target, UIOption.AllDialogs);
                    else VBFS.CopyFile(p, target, UIOption.AllDialogs);
                }
            }
            return true;
        }
        catch (OperationCanceledException) { /* anulat de utilizator */ }
        catch (Exception ex) { Error(ex); }
        return false;
    }

    private void OnFilesDropped(object? sender, FilesDroppedArgs a)
    {
        // după ce se termină bucla de drag, ca dialogurile de copiere să apară normal
        var panel = sender as FilePanel;
        Dispatcher.BeginInvoke(() =>
        {
            if (panel is { Remote: { } rfs }) RemoteOps.Upload(this, rfs, a.Paths, a.TargetDir);
            else Transfer(a.Paths, a.TargetDir, a.Move);
            LeftPanel.Refresh(); RightPanel.Refresh();
        });
    }

    private void DoDelete()
    {
        var sel = _active.GetSelectedItems();
        if (sel.Count == 0) return;
        string what = sel.Count == 1 ? $"\"{sel[0].FileName}\"" : Loc.F("items", sel.Count);
        if (_active.Remote is { } rfs)
        {
            if (MessageBox.Show(this, Loc.F("deleteAskRemote", what), Loc.T("deleteTitle"),
                    MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            RemoteOps.DeleteRemote(this, rfs, sel);
            _active.Refresh();
            return;
        }
        if (MessageBox.Show(this, Loc.F("deleteAsk", what), Loc.T("deleteTitle"),
                MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
        try
        {
            foreach (var it in sel)
            {
                if (it.IsDir) VBFS.DeleteDirectory(it.FullName, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                else VBFS.DeleteFile(it.FullName, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Error(ex); }
        LeftPanel.Refresh(); RightPanel.Refresh();
    }

    private void DoNewFolder()
    {
        string? name = InputDialog.Show(this, Loc.T("newFolderTitle"), Loc.T("newFolderPrompt"), "");
        if (string.IsNullOrWhiteSpace(name)) return;
        try
        {
            if (_active.Remote is { } rfs) rfs.MakeDir(Posix.Combine(_active.CurrentPath, name.Trim()));
            else Directory.CreateDirectory(Path.Combine(_active.CurrentPath, name.Trim()));
            _active.Navigate(_active.CurrentPath, name.Trim());
            Other.Refresh();
        }
        catch (Exception ex) { Error(ex); }
    }

    private void DoNewFile()
    {
        if (LocalOnly(false)) return;
        string? name = InputDialog.Show(this, Loc.T("cmdNewFile"), Loc.T("newFilePrompt"), Loc.T("newFileDefault"));
        if (string.IsNullOrWhiteSpace(name)) return;
        string path = Path.Combine(_active.CurrentPath, name.Trim());
        try
        {
            new FileStream(path, FileMode.CreateNew).Dispose();   // CreateNew: nu suprascrie niciodată
            _active.Navigate(_active.CurrentPath, name.Trim());
            Other.Refresh();
            _active.FocusList();
            DoOpen(edit: true);
        }
        catch (Exception ex) { Error(ex); }
    }

    // ---------- clipboard, compatibil cu Explorer ----------

    private void DoClip(bool cut)
    {
        if (LocalOnly(false)) return;
        var sel = _active.GetSelectedItems();
        if (sel.Count == 0) return;
        var data = new DataObject(DataFormats.FileDrop, sel.Select(i => i.FullName).ToArray());
        data.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes((int)(cut ? DragDropEffects.Move : DragDropEffects.Copy))));
        try { Clipboard.SetDataObject(data, true); } catch (Exception ex) { Error(ex); }
    }

    private void DoPaste()
    {
        try
        {
            if (Clipboard.GetDataObject() is not { } data || data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } paths) return;
            string dir = _active.CurrentPath;
            if (_active.Remote is { } rfs) RemoteOps.Upload(this, rfs, paths, dir);
            else
            {
                if (paths.Any(p => string.Equals(Path.GetDirectoryName(p.TrimEnd('\\')), dir, StringComparison.OrdinalIgnoreCase)))
                {
                    MessageBox.Show(this, Loc.T("sameFolder"), "Commander");
                    return;
                }
                bool move = data.GetData("Preferred DropEffect") is MemoryStream ms && (ms.ReadByte() & (int)DragDropEffects.Move) != 0;
                if (Transfer(paths, dir, move) && move) Clipboard.Clear();
            }
        }
        catch (Exception ex) { Error(ex); }
        LeftPanel.Refresh(); RightPanel.Refresh();
        _active.FocusList();
    }

    private void DoHelp() => new ShortcutsWindow(this, AllCommands()).ShowDialog();

    private void NewFile_Click(object s, RoutedEventArgs e) => DoNewFile();
    private void ClipCut_Click(object s, RoutedEventArgs e) => DoClip(cut: true);
    private void ClipCopy_Click(object s, RoutedEventArgs e) => DoClip(cut: false);
    private void ClipPaste_Click(object s, RoutedEventArgs e) => DoPaste();
    private void SelectAll_Click(object s, RoutedEventArgs e) => _active.MarkAll(true);
    private void SelectNone_Click(object s, RoutedEventArgs e) => _active.MarkAll(false);
    private void SelectExt_Click(object s, RoutedEventArgs e) => _active.MarkSameExt();
    private void RightMarks_Click(object s, RoutedEventArgs e) => LeftPanel.RightClickMarks = RightPanel.RightClickMarks = MenuRightMarks.IsChecked;
    private void GoPath_Click(object s, RoutedEventArgs e) => _active.EditPath();
    private void Help_Click(object s, RoutedEventArgs e) => DoHelp();

    private void DoRename()
    {
        var it = _active.Current;
        if (it == null || it.IsParent) return;
        string? name = InputDialog.Show(this, Loc.T("renameTitle"), Loc.T("renamePrompt"), it.FileName);
        if (string.IsNullOrWhiteSpace(name) || name == it.FileName) return;
        try
        {
            if (_active.Remote is { } rfs) rfs.Rename(it.FullName, Posix.Combine(Posix.Parent(it.FullName), name.Trim()));
            else if (it.IsDir) VBFS.RenameDirectory(it.FullName, name.Trim());
            else VBFS.RenameFile(it.FullName, name.Trim());
            _active.Navigate(_active.CurrentPath, name.Trim());
            Other.Refresh();
        }
        catch (Exception ex) { Error(ex); }
    }

    // ---------- vizualizare, previzualizare, favorite ----------

    private void ViewMode_Click(object s, RoutedEventArgs e)
    {
        _active.SetViewMode((string)((MenuItem)s).Tag);
        UpdateViewMenu();
        _active.FocusList();
    }

    private void Sort_Click(object s, RoutedEventArgs e)
    {
        _active.SetSort((string)((MenuItem)s).Tag);
        _active.FocusList();
    }

    private void UpdateViewMenu()
    {
        ViewDetails.IsChecked = _active.ViewMode == "details";
        ViewList.IsChecked = _active.ViewMode == "list";
        ViewIcons.IsChecked = _active.ViewMode == "icons";
    }

    private void Preview_Click(object s, RoutedEventArgs e) => SetPreview(MenuPreview.IsChecked);

    private void SetPreview(bool on)
    {
        MenuPreview.IsChecked = on;
        SplitCol.Width = on ? GridLength.Auto : new GridLength(0);
        PreviewCol.Width = on ? new GridLength(360) : new GridLength(0);
        PreviewSplit.Visibility = Preview.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (on) RequestPreview();
        _active.FocusList();
    }

    private void RequestPreview()
    {
        if (Preview.Visibility != Visibility.Visible) return;
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    private void RebuildBookmarks()
    {
        MenuBookmarks.Header = Loc.T("menuBookmarks");
        MenuBookmarks.Items.Clear();
        var add = new MenuItem { Header = Loc.T("bmAdd"), InputGestureText = "Ctrl+D" };
        add.Click += (_, _) => DoAddBookmark();
        var manage = new MenuItem { Header = Loc.T("bmManage") };
        manage.Click += (_, _) => DoManageBookmarks();
        MenuBookmarks.Items.Add(add); MenuBookmarks.Items.Add(manage); MenuBookmarks.Items.Add(new Separator());
        if (Bookmarks.Items.Count == 0)
            MenuBookmarks.Items.Add(new MenuItem { Header = Loc.T("bmNone"), IsEnabled = false });
        foreach (var bm in Bookmarks.Items)
        {
            var mi = new MenuItem { Header = bm.Name.Replace("_", "__"), ToolTip = bm.Path };
            string path = bm.Path;
            mi.Click += (_, _) => GoBookmark(path);
            MenuBookmarks.Items.Add(mi);
        }
    }

    private void GoBookmark(string path)
    {
        if (!Directory.Exists(path))
        {
            MessageBox.Show(this, Loc.F("bmMissing", path), "Commander", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        _active.Navigate(path);
        _active.FocusList();
    }

    private void DoAddBookmark()
    {
        string path = _active.CurrentPath;
        if (Bookmarks.Contains(path)) { MessageBox.Show(this, Loc.T("bmExists"), "Commander"); return; }
        string def = Path.GetFileName(path.TrimEnd('\\'));
        if (def.Length == 0) def = path;
        string? name = InputDialog.Show(this, Loc.T("bmAddTitle"), Loc.T("bmAddPrompt"), def);
        if (string.IsNullOrWhiteSpace(name)) return;
        Bookmarks.Items.Add(new Bookmark { Name = name.Trim(), Path = path });
        Bookmarks.Save();
        RebuildBookmarks();
        _active.FocusList();
    }

    private void DoManageBookmarks()
    {
        new BookmarksWindow(this).ShowDialog();
        RebuildBookmarks();
        _active.FocusList();
    }

    // ---------- bară de iconițe, paletă, selecții, ascunse, sumă de control ----------

    /// <summary>"F5 Copiere" cu tasta scoasă în evidență.</summary>
    private static object KeyText(string key)
    {
        var parts = Loc.T(key).Split(' ', 2);
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var k = new TextBlock { Text = parts[0], FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 6, 0) };
        k.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
        sp.Children.Add(k);
        sp.Children.Add(new TextBlock { Text = parts[1] });
        return sp;
    }

    private void BuildToolbar()
    {
        Toolbar.Children.Clear();
        void B(string glyph, string tip, Action act, string gesture = "")
        {
            var b = new Button { Content = glyph, Style = (Style)FindResource("IconButton"), ToolTip = gesture == "" ? tip : $"{tip}  ({gesture})" };
            b.Click += (_, _) => { act(); };
            Toolbar.Children.Add(b);
        }
        void S()
        {
            var sep = new Border { Width = 1, Margin = new Thickness(6, 5, 6, 5) };
            sep.SetResourceReference(Border.BackgroundProperty, "Line");
            Toolbar.Children.Add(sep);
        }
        B("\uE72B", Loc.T("goBack"), () => _active.GoBack(), "Alt+←");
        B("\uE72A", Loc.T("goForward"), () => _active.GoForward(), "Alt+→");
        B("\uE74A", Loc.T("goUp"), () => _active.GoUp(), "Alt+↑");
        B("\uE72C", Loc.T("menuRefresh"), RefreshAll, "Ctrl+R");
        B("\uE710", Loc.T("tabNew"), () => _active.NewTab(), "Ctrl+T");
        S();
        B("\uE8C8", Loc.T("ctxCopy"), () => DoCopyMove(false), "F5");
        B("\uE8DE", Loc.T("ctxMove"), () => DoCopyMove(true), "F6");
        B("\uE8F4", Loc.T("ctxNewFolder"), DoNewFolder, "F7");
        B("\uE74D", Loc.T("ctxDelete"), DoDelete, "F8");
        B("\uE8AC", Loc.T("ctxRename"), DoRename, "F2");
        B("\uE8D2", Loc.T("menuMultiRename"), DoMultiRename, "Ctrl+M");
        S();
        B("\uE721", Loc.T("menuSearch"), DoSearch, "Alt+F7");
        B("\uE71C", Loc.T("goFilter"), () => _active.ShowFilter(), "Ctrl+F");
        B("\uE895", Loc.T("menuSync"), () => Sync_Click(this, new RoutedEventArgs()), "Ctrl+Shift+S");
        B("\uE8AB", Loc.T("menuCompare"), DoCompare, "Ctrl+Shift+D");
        S();
        B("\uF012", Loc.T("menuPack"), DoPack, "Alt+F5");
        B("\uE7B8", Loc.T("menuUnpack"), DoUnpack, "Alt+F9");
        B("\uE8D7", Loc.T("cmdChecksum"), DoChecksum, "Ctrl+Shift+K");
        B("\uE7B3", Loc.T("tipHidden"), DoToggleHidden, "Ctrl+Shift+H");
        S();
        B("\uE774", Loc.T("menuConnect"), DoConnect, "Ctrl+N");
        B("\uE756", Loc.T("cmdTerminal"), DoTerminal);
        B("\uE734", Loc.T("menuBookmarks"), DoAddBookmark, "Ctrl+D");
        S();
        B("\uE8FD", Loc.T("menuView"), CycleView, "Ctrl+1/2/3");
        B("\uE89F", Loc.T("menuPreview"), () => SetPreview(Preview.Visibility != Visibility.Visible), "Ctrl+Q");
        B("\u21C6", Loc.T("cmdSwap"), DoSwap, "Ctrl+U");
        B("\uE765", Loc.T("cmdPalette"), DoPalette, "Ctrl+Shift+P");
        B("\uE897", Loc.T("helpTitle"), DoHelp, "F1");
    }

    private void CycleView()
    {
        _active.SetViewMode(_active.ViewMode == "details" ? "list" : _active.ViewMode == "list" ? "icons" : "details");
        UpdateViewMenu();
    }

    private List<PaletteCmd> AllCommands()
    {
        var l = new List<PaletteCmd>();
        void C(string key, string gesture, Action a) => l.Add(new PaletteCmd(Loc.T(key), gesture, a));
        C("ctxCopy", "F5", () => DoCopyMove(false)); C("ctxMove", "F6", () => DoCopyMove(true));
        C("ctxRename", "F2", DoRename); C("ctxDelete", "F8", DoDelete); C("ctxNewFolder", "F7", DoNewFolder);
        C("menuMultiRename", "Ctrl+M", DoMultiRename); C("cmdUndoRename", "Ctrl+Z", DoUndoRename);
        C("menuSearch", "Alt+F7", DoSearch); C("menuPack", "Alt+F5", DoPack); C("menuUnpack", "Alt+F9", DoUnpack);
        C("menuCompare", "Ctrl+Shift+D", DoCompare); C("menuSync", "Ctrl+Shift+S", () => Sync_Click(this, new RoutedEventArgs()));
        C("cmdSelectMask", "Num +", () => DoMask(true)); C("cmdDeselectMask", "Num -", () => DoMask(false)); C("cmdInvert", "Num *", () => _active.InvertSelection());
        C("cmdSelectAll", "Ctrl+A", () => _active.MarkAll(true)); C("cmdSelectNone", "Ctrl+Num -", () => _active.MarkAll(false)); C("cmdSelectExt", "Alt+Num +", () => _active.MarkSameExt());
        C("clipCopy", "Ctrl+C", () => DoClip(false)); C("clipCut", "Ctrl+X", () => DoClip(true)); C("clipPaste", "Ctrl+V", DoPaste);
        C("cmdNewFile", "Shift+F4", DoNewFile); C("goPath", "Ctrl+L", () => _active.EditPath()); C("helpTitle", "F1", DoHelp);
        C("cmdToggleHidden", "Ctrl+Shift+H", DoToggleHidden);
        C("cmdShowHidden", "Ctrl+H", () => { MenuShowHidden.IsChecked = !MenuShowHidden.IsChecked; ShowHidden_Click(this, new RoutedEventArgs()); });
        C("cmdChecksum", "Ctrl+Shift+K", DoChecksum); C("cmdSwap", "Ctrl+U", DoSwap); C("cmdEqual", "", DoEqual);
        C("cmdFolderSizes", "Alt+Shift+Enter", () => _active.CalcFolderSizes()); C("cmdCopyPath", "Ctrl+Shift+C", DoCopyPath);
        C("cmdReveal", "", DoReveal); C("cmdTerminal", "", DoTerminal); C("ctxProps", "", DoProperties); C("ctxShell", "Shift+F10", () => DoShellMenu(false));
        C("menuConnect", "Ctrl+N", DoConnect); C("menuDisconnect", "", () => _active.Disconnect());
        C("goBack", "Alt+←", () => _active.GoBack()); C("goForward", "Alt+→", () => _active.GoForward()); C("goUp", "Alt+↑", () => _active.GoUp());
        C("goFilter", "Ctrl+F", () => _active.ShowFilter());
        C("tabNew", "Ctrl+T", () => _active.NewTab()); C("tabClose", "Ctrl+W", () => _active.CloseCurrentTab());
        C("viewDetails", "Ctrl+1", () => { _active.SetViewMode("details"); UpdateViewMenu(); });
        C("viewList", "Ctrl+2", () => { _active.SetViewMode("list"); UpdateViewMenu(); });
        C("viewIcons", "Ctrl+3", () => { _active.SetViewMode("icons"); UpdateViewMenu(); });
        C("menuPreview", "Ctrl+Q", () => SetPreview(Preview.Visibility != Visibility.Visible));
        C("menuRefresh", "Ctrl+R", RefreshAll);
        foreach (var id in Theme.Ids)
        {
            string tid = id;
            l.Add(new PaletteCmd(Loc.T("menuTheme") + ": " + Loc.T("theme_" + tid), "", () => { Theme.Apply(tid); ApplyLanguage(); }));
        }
        l.Add(new PaletteCmd(Loc.T("menuLang") + ": English", "", () => LangEn_Click(this, new RoutedEventArgs())));
        l.Add(new PaletteCmd(Loc.T("menuLang") + ": Română", "", () => LangRo_Click(this, new RoutedEventArgs())));
        return l;
    }

    private void DoPalette() => new CommandPalette(this, AllCommands()).Show();

    private void DoMask(bool select)
    {
        string? m = InputDialog.Show(this, Loc.T("maskTitle"), Loc.T("maskPrompt"), "*.*");
        if (string.IsNullOrWhiteSpace(m)) return;
        _active.SelectMask(m == "*.*" ? "*" : m, select);
    }

    private void SelectMask_Click(object s, RoutedEventArgs e) => DoMask(true);
    private void DeselectMask_Click(object s, RoutedEventArgs e) => DoMask(false);
    private void Invert_Click(object s, RoutedEventArgs e) => _active.InvertSelection();
    private void ToggleHidden_Click(object s, RoutedEventArgs e) => DoToggleHidden();
    private void Checksum_Click(object s, RoutedEventArgs e) => DoChecksum();
    private void UndoRename_Click(object s, RoutedEventArgs e) => DoUndoRename();
    private void Swap_Click(object s, RoutedEventArgs e) => DoSwap();
    private void Equal_Click(object s, RoutedEventArgs e) => DoEqual();
    private void Palette_Click(object s, RoutedEventArgs e) => DoPalette();

    private void ShowHidden_Click(object s, RoutedEventArgs e)
    {
        LeftPanel.SetShowHidden(MenuShowHidden.IsChecked); RightPanel.SetShowHidden(MenuShowHidden.IsChecked);
        _active.FocusList();
    }

    /// <summary>Pune sau scoate atributul Hidden pe selecție (fișiere și foldere). Dacă toate sunt deja ascunse, le arată.</summary>
    private void DoToggleHidden()
    {
        if (LocalOnly(false)) return;
        var sel = _active.GetSelectedItems();
        if (sel.Count == 0 && _active.Current is { IsParent: false } c) sel = new List<FileItem> { c };
        if (sel.Count == 0) return;
        try
        {
            bool unhide = sel.All(i => (File.GetAttributes(i.FullName) & FileAttributes.Hidden) != 0);
            foreach (var it in sel)
            {
                var a = File.GetAttributes(it.FullName);
                File.SetAttributes(it.FullName, unhide ? a & ~FileAttributes.Hidden : a | FileAttributes.Hidden);
            }
        }
        catch (Exception ex) { Error(ex); }
        LeftPanel.Refresh(); RightPanel.Refresh();
        _active.FocusList();
    }

    private void DoChecksum()
    {
        if (LocalOnly(false)) return;
        var sel = _active.GetSelectedItems();
        if (sel.Count == 0 && _active.Current is { IsParent: false } c) sel = new List<FileItem> { c };
        new ChecksumWindow(this, sel).ShowDialog();
        _active.FocusList();
    }

    private void DoUndoRename()
    {
        if (RenameBatch.Last.Count == 0) { MessageBox.Show(this, Loc.T("mrUndoNone"), "Commander"); return; }
        if (MessageBox.Show(this, Loc.F("mrUndoAsk", RenameBatch.Last.Count), "Commander", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;
        RenameBatch.UndoLast(out var errors);
        if (errors.Count > 0) MessageBox.Show(this, string.Join("\n", errors.Take(6)), "Commander", MessageBoxButton.OK, MessageBoxImage.Warning);
        LeftPanel.Refresh(); RightPanel.Refresh();
        _active.FocusList();
    }

    private void DoSwap()
    {
        if (LeftPanel.IsRemote || RightPanel.IsRemote) { MessageBox.Show(this, Loc.T("remoteUnsupported"), "Commander"); return; }
        string l = LeftPanel.CurrentPath, r = RightPanel.CurrentPath;
        LeftPanel.Navigate(r); RightPanel.Navigate(l);
        _active.FocusList();
    }

    private void DoEqual()
    {
        if (LocalOnly(true)) return;
        Other.Navigate(_active.CurrentPath);
        _active.FocusList();
    }

    // ---------- conexiuni FTP / SFTP ----------

    private bool LocalOnly(bool needOtherLocal)
    {
        if (!_active.IsRemote && !(needOtherLocal && Other.IsRemote)) return false;
        MessageBox.Show(this, Loc.T("remoteUnsupported"), "Commander");
        return true;
    }

    private void Sync_Click(object s, RoutedEventArgs e)
    {
        if (LocalOnly(true)) return;
        new SyncWindow(this, LeftPanel.CurrentPath, RightPanel.CurrentPath).ShowDialog();
        LeftPanel.Refresh(); RightPanel.Refresh();
        _active.FocusList();
    }

    /// <summary>Meniul complet din Windows pentru selecție (sau pentru elementul curent).</summary>
    private void DoShellMenu(bool extended)
    {
        if (LocalOnly(false)) return;
        var sel = _active.GetSelectedItems();
        var paths = sel.Count > 0 ? sel.Select(i => i.FullName).ToList()
                  : _active.Current is { IsParent: false } c ? new List<string> { c.FullName } : new List<string> { _active.CurrentPath };
        try { ShellMenu.Show(this, paths, extended); }
        catch (Exception ex) { Error(ex); }
        LeftPanel.Refresh(); RightPanel.Refresh();
        _active.FocusList();
    }

    private void Connect_Click(object s, RoutedEventArgs e) => DoConnect();
    private void Disconnect_Click(object s, RoutedEventArgs e) => _active.Disconnect();

    private async void DoConnect()
    {
        var ci = ConnectWindow.Ask(this);
        if (ci == null) return;
        var panel = _active;
        IsEnabled = false;
        Mouse.OverrideCursor = Cursors.Wait;
        try
        {
            var fs = await Task.Run(() => RemoteFactory.Create(ci));
            ci.Password = "";
            Mouse.OverrideCursor = null;
            panel.ConnectRemote(fs);
        }
        catch (Exception ex) { Mouse.OverrideCursor = null; ci.Password = ""; Error(ex); }
        finally { IsEnabled = true; Mouse.OverrideCursor = null; panel.FocusList(); }
    }

    private void RemoteCopyMove(FilePanel src, FilePanel dst, List<FileItem> sel, bool move)
    {
        if (src.IsRemote && dst.IsRemote) { MessageBox.Show(this, Loc.T("remoteBoth"), "Commander"); return; }
        string what = sel.Count == 1 ? $"\"{sel[0].FileName}\"" : Loc.F("items", sel.Count);
        if (MessageBox.Show(this, Loc.F(move ? "moveAsk" : "copyAsk", what, dst.CurrentPath), Loc.T(move ? "moveTitle" : "copyTitle"),
                MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        if (dst.IsRemote)
        {
            // la mutare se șterg doar sursele copiate complet; cele sărite rămân
            var paths = RemoteOps.Upload(this, dst.Remote!, sel.Select(i => i.FullName).ToList(), dst.CurrentPath);
            var done = sel.Where(i => paths.Contains(i.FullName)).ToList();
            if (move)
            {
                try
                {
                    foreach (var it in done)
                    {
                        if (it.IsDir) VBFS.DeleteDirectory(it.FullName, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                        else VBFS.DeleteFile(it.FullName, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Error(ex); }
            }
            foreach (var it in done) it.Marked = false;
        }
        else
        {
            var done = RemoteOps.Download(this, src.Remote!, sel, dst.CurrentPath);
            if (move && done.Count > 0) RemoteOps.DeleteRemote(this, src.Remote!, done);
            foreach (var it in done) it.Marked = false;
        }
        src.Refresh(); dst.Refresh();
    }

    // ---------- taburi, navigare, utilitare, meniu contextual ----------

    private void GoBack_Click(object s, RoutedEventArgs e) { _active.GoBack(); _active.FocusList(); }
    private void GoForward_Click(object s, RoutedEventArgs e) { _active.GoForward(); _active.FocusList(); }
    private void GoUp_Click(object s, RoutedEventArgs e) { _active.GoUp(); _active.FocusList(); }
    private void GoFilter_Click(object s, RoutedEventArgs e) => _active.ShowFilter();
    private void TabNew_Click(object s, RoutedEventArgs e) => _active.NewTab();
    private void TabClose_Click(object s, RoutedEventArgs e) => _active.CloseCurrentTab();
    private void TabNext_Click(object s, RoutedEventArgs e) => _active.CycleTab(1);
    private void TabPrev_Click(object s, RoutedEventArgs e) => _active.CycleTab(-1);
    private void FolderSizes_Click(object s, RoutedEventArgs e) { _active.CalcFolderSizes(); _active.FocusList(); }
    private void CopyPath_Click(object s, RoutedEventArgs e) => DoCopyPath();
    private void Reveal_Click(object s, RoutedEventArgs e) => DoReveal();
    private void Terminal_Click(object s, RoutedEventArgs e) => DoTerminal();

    private void DoCopyPath()
    {
        var sel = _active.GetSelectedItems();
        string text = sel.Count == 0 ? _active.CurrentPath : string.Join("\n", sel.Select(i => i.FullName));
        try { Clipboard.SetText(text); } catch (Exception ex) { Error(ex); }
    }

    private void DoReveal()
    {
        if (LocalOnly(false)) return;
        var it = _active.Current;
        string path = it == null || it.IsParent ? _active.CurrentPath : it.FullName;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true }); }
        catch (Exception ex) { Error(ex); }
    }

    private void DoTerminal()
    {
        if (LocalOnly(false)) return;
        string dir = _active.CurrentPath;
        try { Process.Start(new ProcessStartInfo("wt.exe") { WorkingDirectory = dir, UseShellExecute = false }); }
        catch
        {
            try { Process.Start(new ProcessStartInfo("cmd.exe", "/k") { WorkingDirectory = dir, UseShellExecute = false }); }
            catch (Exception ex) { Error(ex); }
        }
    }

    private void DoProperties()
    {
        if (LocalOnly(false)) return;
        var it = _active.Current;
        string path = it == null || it.IsParent ? _active.CurrentPath : it.FullName;
        try { Process.Start(new ProcessStartInfo { FileName = path, Verb = "properties", UseShellExecute = true }); }
        catch (Exception ex) { Error(ex); }
    }

    private ContextMenu MakeContextMenu()
    {
        var m = new ContextMenu();
        MenuItem Mi(string key, Action act, string gesture = "")
        {
            var mi = new MenuItem { Header = Loc.T(key), InputGestureText = gesture };
            mi.Click += (_, _) => act();
            return mi;
        }
        m.Items.Add(Mi("ctxOpen", () => _active.OpenCurrent(), "Enter"));
        m.Items.Add(Mi("ctxEdit", () => DoOpen(true), "F4"));
        m.Items.Add(new Separator());
        m.Items.Add(Mi("clipCut", () => DoClip(true), "Ctrl+X"));
        m.Items.Add(Mi("clipCopy", () => DoClip(false), "Ctrl+C"));
        m.Items.Add(Mi("clipPaste", DoPaste, "Ctrl+V"));
        m.Items.Add(new Separator());
        m.Items.Add(Mi("ctxCopy", () => DoCopyMove(false), "F5"));
        m.Items.Add(Mi("ctxMove", () => DoCopyMove(true), "F6"));
        m.Items.Add(Mi("ctxRename", DoRename, "F2"));
        m.Items.Add(Mi("ctxDelete", DoDelete, "F8"));
        m.Items.Add(Mi("ctxNewFolder", DoNewFolder, "F7"));
        m.Items.Add(new Separator());
        m.Items.Add(Mi("menuPack", DoPack, "Alt+F5"));
        m.Items.Add(Mi("cmdCopyPath", DoCopyPath, "Ctrl+Shift+C"));
        m.Items.Add(Mi("cmdReveal", DoReveal));
        m.Items.Add(Mi("cmdTerminal", DoTerminal));
        m.Items.Add(new Separator());
        m.Items.Add(Mi("ctxHide", DoToggleHidden, "Ctrl+Shift+H"));
        m.Items.Add(Mi("ctxProps", DoProperties));
        m.Items.Add(Mi("ctxShell", () => DoShellMenu(false), "Shift+F10"));
        return m;
    }

    private void Error(Exception ex) =>
        MessageBox.Show(this, ex.Message, "Commander", MessageBoxButton.OK, MessageBoxImage.Error);
}

/// <summary>Dialog simplu de introdus text.</summary>
internal static class InputDialog
{
    public static string? Show(Window owner, string title, string prompt, string initial)
    {
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 12), Padding = new Thickness(3) };
        var ok = new Button { Content = Loc.T("ok"), Width = 80, IsDefault = true, Margin = new Thickness(0, 0, 6, 0) };
        var cancel = new Button { Content = Loc.T("cancel"), Width = 80, IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(14) };
        panel.Children.Add(new TextBlock { Text = prompt });
        panel.Children.Add(box); panel.Children.Add(buttons);

        var win = new Window
        {
            Title = title, Content = panel, Width = 380, SizeToContent = SizeToContent.Height,
            Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, FontFamily = owner.FontFamily,
        };
        Theme.Attach(win);
        ok.Click += (_, _) => win.DialogResult = true;
        win.Loaded += (_, _) =>
        {
            box.Focus();
            int dot = initial.LastIndexOf('.');
            if (dot > 0) box.Select(0, dot); else box.SelectAll();
        };
        return win.ShowDialog() == true ? box.Text : null;
    }
}
