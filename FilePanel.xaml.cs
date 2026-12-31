using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Commander;

public sealed class FilesDroppedArgs : EventArgs
{
    public string[] Paths { get; }
    public string TargetDir { get; }
    public bool Move { get; }
    public FilesDroppedArgs(string[] paths, string targetDir, bool move) { Paths = paths; TargetDir = targetDir; Move = move; }
}

public partial class FilePanel : UserControl
{
    /// <summary>Starea unui tab: folderul și istoricul propriu (înapoi/înainte).</summary>
    private sealed class TabState
    {
        public string Path = "";
        public List<string> Back = new(), Fwd = new();
        public IRemoteFs? Remote;   // != null => tab conectat la un server FTP/SFTP
    }

    private readonly List<TabState> _tabs = new() { new TabState() };
    private int _cur;

    private List<FileItem> _items = new();   // tot conținutul folderului
    private List<FileItem> _shown = new();   // ce se vede (după filtru)
    private string _sortKey = "Name";
    private bool _asc = true;
    private GridView _grid = null!;

    private string _filter = "";
    private Regex? _filterRx;
    private bool _suppressFilter;

    private CancellationTokenSource _sizeCts = new();
    private string _lastLocal = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    public IRemoteFs? Remote => _tabs[_cur].Remote;
    public bool IsRemote => Remote != null;

    private Point? _dragStart;
    private FileItem? _dragItem;

    // marcare cu butonul drept: apăsat = marchează, tras = marchează pe parcurs, ținut pe loc = meniu
    private const int HoldMs = 600;
    private readonly DispatcherTimer _rightTimer = new() { Interval = TimeSpan.FromMilliseconds(30) };
    private int _rightLast = -1;
    private long _rightSince;
    private bool _rightMark, _rightMoved, _noMenu, _swallowUp;

    /// <summary>true = clic dreapta marchează (ca în Total Commander); false = clic dreapta deschide meniul.</summary>
    public bool RightClickMarks { get; set; } = true;

    public event EventHandler? CurrentChanged;
    public event EventHandler? PanelActivated;
    public event EventHandler<FilesDroppedArgs>? FilesDropped;

    public string ViewMode { get; private set; } = "details";
    public string CurrentPath { get; private set; } = "";

    public FilePanel()
    {
        InitializeComponent();
        _grid = (GridView)List.View;
        ApplyLanguage();
        Loc.Changed += ApplyLanguage;
        _rightTimer.Tick += (_, _) => RightTick();
        ReloadDrives();
    }

    private void ApplyLanguage()
    {
        UpdateHeaders();
        FilterLabel.Text = Loc.T("filterLabel");
        BuildTabs();
        if (CurrentPath != "") { UpdateStatus(); UpdateFree(); }
    }

    private static readonly string[] SortKeys = { "Name", "Ext", "Size", "Date" };

    private void UpdateHeaders()
    {
        for (int i = 0; i < SortKeys.Length; i++)
            _grid.Columns[i].Header = Loc.T("col" + SortKeys[i]) + (SortKeys[i] == _sortKey ? (_asc ? "  ▲" : "  ▼") : "");
    }

    /// <summary>Coloana de nume ocupă tot spațiul rămas.</summary>
    private void List_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double rest = _grid.Columns.Skip(1).Sum(c => c.ActualWidth > 0 ? c.ActualWidth : c.Width);
        _grid.Columns[0].Width = Math.Max(140, List.ActualWidth - rest - 24);
    }

    public void SetActive(bool active) => Frame.SetResourceReference(Border.BorderBrushProperty, active ? "Accent" : "Line");

    private void OnFocusWithin(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsKeyboardFocusWithin) PanelActivated?.Invoke(this, EventArgs.Empty);
    }

    public void SetContextMenu(ContextMenu menu)
    {
        // meniul se deschide cu butonul încă apăsat: eliberarea lui nu trebuie să aleagă o comandă
        menu.PreviewMouseRightButtonUp += (_, e) => { if (_swallowUp) { _swallowUp = false; e.Handled = true; } };
        List.ContextMenu = menu;
    }

    // ---------- navigare ----------

    private bool NavigateRemote(string path, string? select, bool record)
    {
        var fs = Remote!;
        string p = Posix.Normalize(path);
        try
        {
            Mouse.OverrideCursor = Cursors.Wait;
            var entries = fs.List(p);
            var list = new List<FileItem>();
            if (p != "/") list.Add(FileItem.Parent(Posix.Parent(p)));
            foreach (var e in entries) list.Add(FileItem.FromRemote(p, e));
            return Commit(list, p, select, record);
        }
        catch (Exception ex) { StatusText.Text = ex.Message; return false; }
        finally { Mouse.OverrideCursor = null; }
    }

    public bool Navigate(string path, string? select = null, bool record = true)
    {
        if (IsRemote) return NavigateRemote(path, select, record);
        try
        {
            var dir = new DirectoryInfo(path);
            if (!dir.Exists) { StatusText.Text = Loc.F("noFolder", path); return false; }

            var opt = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = 0 };
            var list = new List<FileItem>();
            if (dir.Parent != null) list.Add(FileItem.Parent(dir.Parent.FullName));
            foreach (var e in dir.EnumerateFileSystemInfos("*", opt)) list.Add(new FileItem(e));
            _lastLocal = dir.FullName;
            return Commit(list, dir.FullName, select, record);
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
            return false;
        }
    }

    private bool Commit(List<FileItem> list, string newPath, string? select, bool record)
    {
        {
            string old = CurrentPath;
            bool changed = !string.Equals(old, newPath, StringComparison.OrdinalIgnoreCase);
            if (!changed)   // reîmprospătare: marcajele rămân
            {
                var marked = _items.Where(i => i.Marked).Select(i => i.FileName).ToHashSet();
                foreach (var i in list) i.Marked = !i.IsParent && marked.Contains(i.FileName);
            }
            _items = list;
            CurrentPath = newPath;

            var tab = _tabs[_cur];
            if (changed)
            {
                if (record && old != "")
                {
                    tab.Back.Add(old);
                    if (tab.Back.Count > 100) tab.Back.RemoveAt(0);
                    tab.Fwd.Clear();
                }
                _sizeCts.Cancel();
                _sizeCts = new CancellationTokenSource();
                ResetFilter();
            }
            tab.Path = CurrentPath;

            PathBox.Text = CurrentPath;
            BuildCrumbs();
            SyncDrive();
            ApplySort(select);
            UpdateFree();
            BuildTabs();
            return true;
        }
    }

    /// <summary>Conectează acest tab la un server; întoarce false dacă nu merge.</summary>
    public bool ConnectRemote(IRemoteFs fs)
    {
        var tab = _tabs[_cur];
        var prevRemote = tab.Remote;
        var prevPath = CurrentPath;
        tab.Remote = fs;
        _items = new(); CurrentPath = "";
        string home;
        try { home = fs.HomeDir(); } catch { home = "/"; }
        tab.Back.Clear(); tab.Fwd.Clear();
        if (!Navigate(home, null, false))
        {
            tab.Remote = prevRemote;
            CurrentPath = prevPath;
            fs.Dispose();
            return false;
        }
        prevRemote?.Dispose();
        FocusList();
        return true;
    }

    /// <summary>Închide conexiunea tabului curent și se întoarce la ultimul folder local.</summary>
    public void Disconnect()
    {
        var tab = _tabs[_cur];
        if (tab.Remote == null) return;
        tab.Remote.Dispose(); tab.Remote = null;
        tab.Back.Clear(); tab.Fwd.Clear();
        CurrentPath = "";
        Navigate(Directory.Exists(_lastLocal) ? _lastLocal : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), null, false);
        FocusList();
    }

    private bool PathExists(string p) => IsRemote || Directory.Exists(p);

    public void Refresh()
    {
        var cur = List.SelectedItem as FileItem;
        Navigate(CurrentPath, cur?.FileName);
    }

    public void GoUp()
    {
        if (IsRemote)
        {
            if (CurrentPath != "/") Navigate(Posix.Parent(CurrentPath), Posix.Leaf(CurrentPath));
            return;
        }
        var parent = Directory.GetParent(CurrentPath);
        if (parent != null) Navigate(parent.FullName, Path.GetFileName(CurrentPath));
    }

    public void GoBack()
    {
        var t = _tabs[_cur];
        while (t.Back.Count > 0)
        {
            string p = t.Back[^1];
            t.Back.RemoveAt(t.Back.Count - 1);
            if (!PathExists(p)) continue;
            string from = CurrentPath;
            t.Fwd.Add(from);
            if (!Navigate(p, Path.GetFileName(from.TrimEnd('\\')), false)) t.Fwd.RemoveAt(t.Fwd.Count - 1);
            return;
        }
    }

    public void GoForward()
    {
        var t = _tabs[_cur];
        while (t.Fwd.Count > 0)
        {
            string p = t.Fwd[^1];
            t.Fwd.RemoveAt(t.Fwd.Count - 1);
            if (!PathExists(p)) continue;
            string from = CurrentPath;
            t.Back.Add(from);
            if (!Navigate(p, Path.GetFileName(from.TrimEnd('\\')), false)) t.Back.RemoveAt(t.Back.Count - 1);
            return;
        }
    }

    public void OpenCurrent()
    {
        if (List.SelectedItem is not FileItem it) return;
        if (it.IsParent) { GoUp(); return; }
        if (it.IsDir) { Navigate(it.FullName); return; }
        if (Remote is { } rfs) { RemoteOps.OpenFile(Window.GetWindow(this)!, rfs, it, false); return; }
        try { Process.Start(new ProcessStartInfo(it.FullName) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Commander", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    // ---------- taburi ----------

    private static string TabTitle(TabState t)
    {
        string n = Path.GetFileName(t.Path.TrimEnd('\\'));
        if (n.Length == 0) n = t.Path;
        return t.Remote != null ? "⇄ " + (t.Path == "/" ? t.Remote.Display : n) : n;
    }

    private void BuildTabs()
    {
        TabBar.Children.Clear();
        for (int i = 0; i < _tabs.Count; i++)
        {
            int idx = i;
            bool active = i == _cur;

            var title = new TextBlock { Text = TabTitle(_tabs[i]), MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            title.SetResourceReference(TextBlock.ForegroundProperty, active ? "Fg" : "FgDim");

            var close = new TextBlock { Text = "✕", FontSize = 9, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, Opacity = 0.55, ToolTip = Loc.T("tabClose") };
            close.SetResourceReference(TextBlock.ForegroundProperty, "Fg");
            close.MouseEnter += (_, _) => close.Opacity = 1;
            close.MouseLeave += (_, _) => close.Opacity = 0.55;
            close.MouseLeftButtonUp += (_, e) => { CloseTab(idx); e.Handled = true; };
            if (_tabs.Count == 1) close.Visibility = Visibility.Collapsed;

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(title); row.Children.Add(close);

            var tab = new Border
            {
                Child = row, Padding = new Thickness(10, 5, 8, 4), Margin = new Thickness(0, 0, 1, 0), Cursor = Cursors.Hand,
                BorderThickness = new Thickness(0, 0, 0, 2), CornerRadius = new CornerRadius(4, 4, 0, 0), ToolTip = _tabs[i].Remote != null ? _tabs[i].Remote!.Display + _tabs[i].Path : _tabs[i].Path,
            };
            tab.SetResourceReference(Border.BackgroundProperty, active ? "Bg" : "BgAlt");
            if (active) tab.SetResourceReference(Border.BorderBrushProperty, "Accent");
            else tab.BorderBrush = Brushes.Transparent;
            tab.MouseLeftButtonDown += (_, _) => { SwitchTab(idx); };
            tab.MouseUp += (_, e) => { if (e.ChangedButton == MouseButton.Middle) CloseTab(idx); };
            TabBar.Children.Add(tab);
        }

        var plus = new TextBlock { Text = "+", FontSize = 16, Padding = new Thickness(10, 1, 10, 2), Cursor = Cursors.Hand, ToolTip = Loc.T("tabNew"), VerticalAlignment = VerticalAlignment.Center };
        plus.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
        plus.MouseLeftButtonUp += (_, _) => NewTab();
        TabBar.Children.Add(plus);
    }

    public void NewTab()
    {
        _tabs.Insert(_cur + 1, new TabState { Path = IsRemote ? _lastLocal : CurrentPath });
        _cur++;
        BuildTabs();
        FocusList();
    }

    public void SwitchTab(int i)
    {
        if (i < 0 || i >= _tabs.Count || i == _cur) return;
        _cur = i;
        OpenTabPath();
    }

    private void OpenTabPath()
    {
        string p = _tabs[_cur].Path;
        if (_tabs[_cur].Remote != null) { if (!Navigate(p, null, false)) BuildTabs(); FocusList(); return; }
        while (!Directory.Exists(p))
        {
            var par = Directory.GetParent(p);
            if (par == null) break;
            p = par.FullName;
        }
        if (!Navigate(p, null, false)) BuildTabs();
        FocusList();
    }

    public void CloseTab(int i)
    {
        if (_tabs.Count <= 1 || i < 0 || i >= _tabs.Count) return;
        bool wasCurrent = i == _cur;
        _tabs[i].Remote?.Dispose();
        _tabs.RemoveAt(i);
        if (i < _cur) _cur--;
        else if (wasCurrent) _cur = Math.Min(_cur, _tabs.Count - 1);
        if (wasCurrent) OpenTabPath(); else BuildTabs();
    }

    public void CloseCurrentTab() => CloseTab(_cur);
    public void CycleTab(int d) => SwitchTab((_cur + d + _tabs.Count) % _tabs.Count);

    /// <summary>"indexActiv|cale1|cale2|..." pentru salvarea tab-urilor.</summary>
    public string GetTabsState()
    {
        var local = _tabs.Where(t => t.Remote == null).ToList();
        if (local.Count == 0) return "0|" + _lastLocal;
        int idx = Math.Max(0, local.IndexOf(_tabs[_cur]));
        return idx + "|" + string.Join("|", local.Select(t => t.Path));
    }

    public void RestoreTabs(string state)
    {
        var parts = state.Split('|');
        if (parts.Length < 2 || !int.TryParse(parts[0], out int idx)) return;
        var paths = parts.Skip(1).Where(Directory.Exists).ToList();
        if (paths.Count == 0) return;
        foreach (var t in _tabs) t.Remote?.Dispose();
        _tabs.Clear();
        foreach (var p in paths) _tabs.Add(new TabState { Path = p });
        _cur = Math.Clamp(idx, 0, paths.Count - 1);
        if (!Navigate(_tabs[_cur].Path, null, false)) BuildTabs();
    }

    // ---------- vizualizare și sortare ----------

    public void SetSort(string key)
    {
        if (key == _sortKey) _asc = !_asc; else { _sortKey = key; _asc = true; }
        ApplySort(Current is { IsParent: false } c ? c.FileName : null);
    }

    /// <summary>details = coloane; list = coloane de nume; icons = pictograme mari.</summary>
    public void SetViewMode(string mode)
    {
        if (mode != "list" && mode != "icons") mode = "details";
        if (mode == ViewMode) return;
        bool hadFocus = List.IsKeyboardFocusWithin;
        var cur = List.SelectedItem;
        ViewMode = mode;

        if (mode == "details")
        {
            List.ClearValue(Control.TemplateProperty);
            List.View = _grid;
            List.ClearValue(ItemsControl.ItemTemplateProperty);
            List.ClearValue(ItemsControl.ItemsPanelProperty);
            List.ItemContainerStyle = (Style)Resources["DetailsItemStyle"];
            ScrollViewer.SetHorizontalScrollBarVisibility(List, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(List, ScrollBarVisibility.Auto);
        }
        else
        {
            List.Template = (ControlTemplate)FindResource("TileListTemplate");
            List.View = null;
            List.ItemTemplate = (DataTemplate)Resources[mode == "list" ? "ListItemTemplate" : "IconItemTemplate"];
            List.ItemsPanel = (ItemsPanelTemplate)Resources[mode == "list" ? "ListPanel" : "IconPanel"];
            List.ItemContainerStyle = (Style)Resources["TileItemStyle"];
            ScrollViewer.SetHorizontalScrollBarVisibility(List, mode == "list" ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(List, mode == "list" ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto);
        }

        List.UpdateLayout();
        if (cur != null) { List.SelectedItem = cur; List.ScrollIntoView(cur); }
        if (hadFocus) FocusList();
    }

    public void SelectByName(string name) => ApplySort(name);

    private void Header_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not GridViewColumnHeader h || h.Column == null) return;
        int col = _grid.Columns.IndexOf(h.Column);
        if (col < 0) return;
        SetSort(SortKeys[col]);
    }

    private void ApplySort(string? select)
    {
        UpdateHeaders();
        int dir = _asc ? 1 : -1;
        Comparison<FileItem> cmp = _sortKey switch
        {
            "Ext" => (a, b) => NaturalComparer.Instance.Compare(a.Ext, b.Ext) is var r && r != 0 ? r * dir : NaturalComparer.Instance.Compare(a.Name, b.Name),
            "Size" => (a, b) => a.IsDir ? NaturalComparer.Instance.Compare(a.Name, b.Name) : a.Size.CompareTo(b.Size) * dir,
            "Date" => (a, b) => a.Modified.CompareTo(b.Modified) * dir,
            _ => (a, b) => NaturalComparer.Instance.Compare(a.Name, b.Name) * dir,
        };
        var dirs = _items.Where(i => i.IsDir && !i.IsParent && Matches(i)).ToList();
        var files = _items.Where(i => !i.IsDir && Matches(i)).ToList();
        dirs.Sort(cmp); files.Sort(cmp);
        var result = new List<FileItem>(dirs.Count + files.Count + 1);
        result.AddRange(_items.Where(i => i.IsParent));
        result.AddRange(dirs); result.AddRange(files);
        _shown = result;

        List.ItemsSource = result;
        var target = select != null
            ? result.FirstOrDefault(i => string.Equals(i.FileName, select, StringComparison.OrdinalIgnoreCase) && !i.IsParent)
            : null;
        target ??= result.FirstOrDefault();
        if (target != null)
        {
            List.SelectedItem = target;
            List.ScrollIntoView(target);
        }
        UpdateStatus();
    }

    // ---------- filtru rapid (Ctrl+F) ----------

    public void ShowFilter()
    {
        FilterRow.Visibility = Visibility.Visible;
        FilterBox.Focus();
        FilterBox.SelectAll();
    }

    public bool ShowHidden { get; private set; } = true;

    public void SetShowHidden(bool show)
    {
        if (show == ShowHidden) return;
        ShowHidden = show;
        ApplySort(Current is { IsParent: false } c ? c.FileName : null);
    }

    /// <summary>Selectează/deselectează fișierele care se potrivesc cu masca (ex. *.jpg;*.png).</summary>
    public void SelectMask(string masks, bool select)
    {
        var rx = masks.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(m => new Regex("^" + Regex.Escape(m).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)).ToList();
        if (rx.Count == 0) return;
        Mark(Items.Where(i => !i.IsDir && rx.Any(r => r.IsMatch(i.FileName))), select);
    }

    public void InvertSelection()
    {
        foreach (var i in Items) i.Marked = !i.Marked;
        UpdateStatus();
    }

    public void MarkAll(bool mark) => Mark(Items, mark);

    /// <summary>Marchează toate fișierele cu aceeași extensie ca elementul curent.</summary>
    public void MarkSameExt()
    {
        if (Current is { IsDir: false } c)
            Mark(Items.Where(i => !i.IsDir && i.Ext.Equals(c.Ext, StringComparison.OrdinalIgnoreCase)), true);
    }

    private void Mark(IEnumerable<FileItem> items, bool mark)
    {
        foreach (var i in items) if (!i.IsParent) i.Marked = mark;
        UpdateStatus();
    }

    private bool Matches(FileItem i)
    {
        if (!ShowHidden && i.IsHidden && !i.IsParent) return false;
        if (_filter.Length == 0 || i.IsParent) return true;
        return _filterRx != null ? _filterRx.IsMatch(i.FileName) : i.FileName.Contains(_filter, StringComparison.OrdinalIgnoreCase);
    }

    private void ResetFilter()
    {
        _suppressFilter = true;
        FilterBox.Text = "";
        _suppressFilter = false;
        _filter = ""; _filterRx = null;
        FilterRow.Visibility = Visibility.Collapsed;
    }

    private void FilterBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressFilter) return;
        _filter = FilterBox.Text.Trim();
        _filterRx = _filter.Contains('*') || _filter.Contains('?')
            ? new Regex("^" + Regex.Escape(_filter).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            : null;
        ApplySort(Current is { IsParent: false } c ? c.FileName : null);
    }

    private void FilterBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            var name = Current is { IsParent: false } c ? c.FileName : null;
            ResetFilter();
            ApplySort(name);
            FocusList();
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Down)
        {
            FocusList();
            e.Handled = true;
        }
    }

    // ---------- mărimea folderelor ----------

    /// <summary>Calculează mărimea unui folder sau, fără argument, a tuturor.</summary>
    public async void CalcFolderSizes(FileItem? only = null)
    {
        if (IsRemote) return;
        var targets = only != null ? new List<FileItem> { only } : Items.Where(i => i.IsDir).ToList();
        if (targets.Count == 0) return;
        var ct = _sizeCts.Token;
        foreach (var t in targets) t.SetFolderSize(null, true);
        foreach (var t in targets)
        {
            long size = await Task.Run(() => DirSize(t.FullName, ct));
            if (ct.IsCancellationRequested) return;
            t.SetFolderSize(size, false);
            UpdateStatus();
        }
    }

    private static long DirSize(string path, CancellationToken ct)
    {
        long total = 0;
        try
        {
            var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", opt))
            {
                ct.ThrowIfCancellationRequested();
                total += f.Length;
            }
        }
        catch { /* anulat sau inaccesibil: se întoarce ce s-a adunat */ }
        return total;
    }

    // ---------- selecție ----------

    /// <summary>Elementele marcate și vizibile sau, dacă nu e nimic marcat, cel de sub cursor.</summary>
    public List<FileItem> GetSelectedItems()
    {
        var marked = Items.Where(i => i.Marked).ToList();
        if (marked.Count == 0 && Current is { IsParent: false } c) marked.Add(c);
        return marked;
    }

    public FileItem? Current => List.SelectedItem as FileItem;

    public List<FileItem> Items => List.Items.Cast<FileItem>().Where(i => !i.IsParent).ToList();

    /// <summary>Marchează elementele care îndeplinesc condiția (folosit la compararea folderelor).</summary>
    public void MarkWhere(Func<FileItem, bool> pred)
    {
        foreach (var i in Items) i.Marked = pred(i);
        UpdateStatus();
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        UpdateStatus();
        CurrentChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateStatus()
    {
        var sel = Items.Where(i => i.Marked).ToList();
        long bytes = sel.Sum(i => i.IsDir ? i.FolderSize ?? 0 : i.Size);
        int files = _shown.Count(i => !i.IsDir), dirs = _shown.Count(i => i.IsDir && !i.IsParent);
        StatusText.Text = sel.Count > 0 ? Loc.F("status", sel.Count, FileItem.FormatSize(bytes), files, dirs) : Loc.F("statusNone", files, dirs);
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, sel.Count > 0 ? "Mark" : "FgDim");
    }

    private void UpdateFree()
    {
        if (Remote is { } rfs) { FreeText.Text = rfs.Display; return; }
        try
        {
            var d = new DriveInfo(Path.GetPathRoot(CurrentPath)!);
            FreeText.Text = Loc.F("free", FileItem.FormatSize(d.AvailableFreeSpace), FileItem.FormatSize(d.TotalSize));
        }
        catch { FreeText.Text = ""; }
    }

    // ---------- tastatură / mouse ----------

    private void List_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter: OpenCurrent(); e.Handled = true; break;
            case Key.Back: GoUp(); e.Handled = true; break;
            case Key.Insert when Keyboard.Modifiers == ModifierKeys.None: ToggleAndMove(1); e.Handled = true; break;
            case Key.Down when Keyboard.Modifiers == ModifierKeys.Shift: ToggleAndMove(1); e.Handled = true; break;
            case Key.Up when Keyboard.Modifiers == ModifierKeys.Shift: ToggleAndMove(-1); e.Handled = true; break;
            case Key.PageUp or Key.PageDown or Key.Home or Key.End when Keyboard.Modifiers == ModifierKeys.Shift:
                int from = List.SelectedIndex;   // WPF mută cursorul, apoi marcăm ce s-a parcurs
                Dispatcher.BeginInvoke(DispatcherPriority.Background, () => Mark(Range(from, List.SelectedIndex), true));
                break;
            case Key.Space:
                if (Current is { IsParent: false } c)
                {
                    Mark(new[] { c }, !c.Marked);
                    if (c.IsDir && c.Marked) CalcFolderSizes(c);
                }
                e.Handled = true; break;
        }
    }

    private void Item_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || Keyboard.Modifiers != ModifierKeys.None) return;
        OpenCurrent();
        e.Handled = true;
    }

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.XButton1) { GoBack(); e.Handled = true; }
        else if (e.ChangedButton == MouseButton.XButton2) { GoForward(); e.Handled = true; }
    }

    private static ListViewItem? ItemAt(DependencyObject? d)
    {
        while (d != null && d is not ListViewItem)
            d = d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
        return d as ListViewItem;
    }

    private void SetCursor(int index)
    {
        List.SelectedIndex = index;
        List.ScrollIntoView(List.SelectedItem);
        (List.ItemContainerGenerator.ContainerFromIndex(index) as ListViewItem)?.Focus();
    }

    private IEnumerable<FileItem> Range(int a, int b) =>
        a < 0 || b < 0 ? Enumerable.Empty<FileItem>() : _shown.Skip(Math.Min(a, b)).Take(Math.Abs(a - b) + 1);

    private void List_RDown(object sender, MouseButtonEventArgs e)
    {
        _noMenu = _swallowUp = false;
        if (ItemAt(e.OriginalSource as DependencyObject)?.Content is not FileItem it)
        {
            PanelActivated?.Invoke(this, EventArgs.Empty);   // meniul lucrează pe panoul activ
            FocusList();
            return;
        }
        e.Handled = true;
        int index = _shown.IndexOf(it);
        SetCursor(index);
        if (it.IsParent) return;
        if (!RightClickMarks)
        {
            if (!it.Marked) MarkAll(false);
            return;
        }
        _rightLast = index; _rightMark = !it.Marked; _rightMoved = false; _rightSince = Environment.TickCount64;
        Mark(new[] { it }, _rightMark);
        Frame.CaptureMouse();   // nu List: ListBox își eliberează singur captura fără butonul stâng
        _rightTimer.Start();
    }

    private void Frame_RUp(object sender, MouseButtonEventArgs e)
    {
        if (_rightLast < 0) return;
        RightDrag();
        EndRight();
        _noMenu = true;
        e.Handled = true;
    }

    private void Frame_LostCapture(object sender, MouseEventArgs e) { if (e.OriginalSource == Frame) EndRight(); }

    private void EndRight()
    {
        _rightLast = -1;
        _rightTimer.Stop();
        if (Frame.IsMouseCaptured) Frame.ReleaseMouseCapture();
    }

    private void List_MenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (_noMenu && e.CursorLeft >= 0) e.Handled = true;   // -1 = deschis de la tastatură
        _noMenu = false;
    }

    private void RightTick()
    {
        RightDrag();
        if (_rightMoved || Environment.TickCount64 - _rightSince < HoldMs) return;
        var it = _shown[_rightLast];
        EndRight();
        // meniul lucrează pe marcaje; dacă nu mai e altceva marcat, e destul cursorul
        Mark(new[] { it }, Items.Any(i => i.Marked && i != it));
        if (List.ContextMenu is not { } menu) return;
        _swallowUp = true;
        menu.PlacementTarget = List;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        menu.IsOpen = true;
    }

    /// <summary>Marchează tot ce s-a parcurs de la ultima poziție; în afara listei derulează.</summary>
    private void RightDrag()
    {
        var p = Mouse.GetPosition(List);
        int index = p.Y < 0 ? Math.Max(0, _rightLast - 1)
                  : p.Y > List.ActualHeight ? Math.Min(_shown.Count - 1, _rightLast + 1)
                  : ItemAt(List.InputHitTest(p) as DependencyObject)?.Content is FileItem it ? _shown.IndexOf(it) : _rightLast;
        if (index < 0 || index == _rightLast) return;
        Mark(ViewMode == "icons" ? new[] { _shown[index] } : Range(_rightLast, index), _rightMark);
        _rightLast = index; _rightMoved = true;
        SetCursor(index);
    }

    private void ToggleAndMove(int step)
    {
        if (Current is not { } c) return;
        Mark(new[] { c }, !c.Marked);
        SetCursor(Math.Clamp(List.SelectedIndex + step, 0, _shown.Count - 1));
    }

    public void FocusList()
    {
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (List.SelectedItem == null && List.Items.Count > 0) List.SelectedIndex = 0;
            if (List.SelectedItem != null)
                (List.ItemContainerGenerator.ContainerFromItem(List.SelectedItem) as ListViewItem)?.Focus();
            else List.Focus();
        });
    }

    // ---------- drag & drop ----------

    private void List_LDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = null;
        if (ItemAt(e.OriginalSource as DependencyObject)?.Content is not FileItem it) return;
        int index = _shown.IndexOf(it), from = List.SelectedIndex;
        if (Keyboard.Modifiers is ModifierKeys.Control or ModifierKeys.Shift)
        {
            if (Keyboard.Modifiers == ModifierKeys.Control) Mark(new[] { it }, !it.Marked);
            else Mark(Range(from, index), true);
            SetCursor(index);
            e.Handled = true;
            return;
        }
        if (it.IsParent) return;
        _dragStart = e.GetPosition(null);
        _dragItem = it;
    }

    private void List_LUp(object sender, MouseButtonEventArgs e) => _dragStart = null;

    private void List_Move(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragStart == null) return;
        var p = e.GetPosition(null);
        if (Math.Abs(p.X - _dragStart.Value.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(p.Y - _dragStart.Value.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        _dragStart = null;
        if (IsRemote || _dragItem == null) return;
        // un element marcat trage toate marcajele; unul nemarcat se trage singur
        var paths = _dragItem.Marked ? GetSelectedItems().Select(i => i.FullName).ToArray() : new[] { _dragItem.FullName };
        DragDrop.DoDragDrop(List, new DataObject(DataFormats.FileDrop, paths), DragDropEffects.Copy | DragDropEffects.Move);
    }

    private string DropTarget(DragEventArgs e)
    {
        var item = ItemAt(e.OriginalSource as DependencyObject);
        return item?.Content is FileItem { IsDir: true } fi ? fi.FullName : CurrentPath;
    }

    private static bool WantsMove(string[] paths, string target, DragDropKeyStates ks)
    {
        bool shift = (ks & DragDropKeyStates.ShiftKey) != 0, ctrl = (ks & DragDropKeyStates.ControlKey) != 0;
        bool sameRoot = string.Equals(Path.GetPathRoot(paths[0]), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase);
        return shift || (!ctrl && sameRoot);
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
        if (paths.Length == 0) return;
        string target = DropTarget(e);
        if (IsRemote) { e.Effects = DragDropEffects.Copy & e.AllowedEffects; return; }
        // nu are sens să lași fișierele în folderul din care vin
        if (paths.All(p => string.Equals(Path.GetDirectoryName(p.TrimEnd('\\')), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return;
        var eff = WantsMove(paths, target, e.KeyStates) ? DragDropEffects.Move : DragDropEffects.Copy;
        e.Effects = eff & e.AllowedEffects;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var paths = (string[])e.Data.GetData(DataFormats.FileDrop);
        if (paths.Length == 0) return;
        string target = DropTarget(e);
        bool move = !IsRemote && WantsMove(paths, target, e.KeyStates) && (e.AllowedEffects & DragDropEffects.Move) != 0;
        FilesDropped?.Invoke(this, new FilesDroppedArgs(paths, target, move));
    }

    // ---------- bara de cale și unități ----------

    private void PathBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            string typed = IsRemote ? PathBox.Text.Trim() : Environment.ExpandEnvironmentVariables(PathBox.Text.Trim());
            if (!Navigate(typed))
                PathBox.Text = CurrentPath;
            FocusList();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            PathBox.Text = CurrentPath;
            FocusList();
            e.Handled = true;
        }
    }

    /// <summary>Calea ca butoane: clic pe un folder = navigare, clic pe spațiul liber = editare.</summary>
    private void BuildCrumbs()
    {
        Crumbs.Children.Clear();
        var parts = new List<(string Text, string Path)>();
        if (IsRemote)
        {
            for (string p = CurrentPath; ; p = Posix.Parent(p))
            {
                parts.Insert(0, (p == "/" ? Remote!.Display : Posix.Leaf(p), p));
                if (p == "/") break;
            }
        }
        else
        {
            for (var d = new DirectoryInfo(CurrentPath); d != null; d = d.Parent)
                parts.Insert(0, (d.Name.Length > 1 ? d.Name.TrimEnd('\\') : d.Name, d.FullName));
        }
        for (int i = 0; i < parts.Count; i++)
        {
            if (i > 0)
            {
                var sep = new TextBlock { Text = "›", VerticalAlignment = VerticalAlignment.Center };
                sep.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
                Crumbs.Children.Add(sep);
            }
            string path = parts[i].Path;
            var b = new Button { Content = new TextBlock { Text = parts[i].Text }, Style = (Style)FindResource("FlatButton") };
            if (i == parts.Count - 1) b.FontWeight = FontWeights.SemiBold;
            b.Click += (_, _) => { if (path != CurrentPath) Navigate(path); FocusList(); };
            Crumbs.Children.Add(b);
        }
        CrumbScroll.UpdateLayout();
        CrumbScroll.ScrollToRightEnd();
    }

    private void CrumbBar_Down(object sender, MouseButtonEventArgs e) { EditPath(); e.Handled = true; }

    public void EditPath()
    {
        PathBox.Text = CurrentPath;
        PathBox.Visibility = Visibility.Visible;
        PathBox.Focus();
        PathBox.SelectAll();
    }

    private void PathBox_LostFocus(object sender, KeyboardFocusChangedEventArgs e) => PathBox.Visibility = Visibility.Collapsed;

    public void ReloadDrives()
    {
        DriveBar.Children.Clear();
        foreach (var name in DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.Name.TrimEnd('\\')))
        {
            var b = new Button { Content = name, Tag = name, Style = (Style)FindResource("FlatButton") };
            b.Click += (_, _) =>
            {
                if (IsRemote) Disconnect();   // alegerea unei unități local închide conexiunea
                Navigate(name + "\\");
                FocusList();
            };
            DriveBar.Children.Add(b);
        }
        SyncDrive();
    }

    private void SyncDrive()
    {
        var root = IsRemote || CurrentPath == "" ? null : Path.GetPathRoot(CurrentPath)?.TrimEnd('\\');
        foreach (Button b in DriveBar.Children)
        {
            bool on = string.Equals((string)b.Tag, root, StringComparison.OrdinalIgnoreCase);
            if (on) { b.SetResourceReference(BackgroundProperty, "SelInactive"); b.FontWeight = FontWeights.SemiBold; }
            else { b.ClearValue(BackgroundProperty); b.ClearValue(FontWeightProperty); }
        }
    }
}
