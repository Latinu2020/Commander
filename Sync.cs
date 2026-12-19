using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Commander;

internal enum SyncAct { Right, Left, Skip }

/// <summary>Un fișier care diferă între cele două foldere.</summary>
internal sealed class SyncRow : INotifyPropertyChanged
{
    public string Rel { get; init; } = "";
    public FileInfo? L { get; init; }
    public FileInfo? R { get; init; }

    private SyncAct _act;
    public SyncAct Act
    {
        get => _act;
        set { _act = value; PropertyChanged?.Invoke(this, new(nameof(Act))); PropertyChanged?.Invoke(this, new(nameof(ActText))); }
    }

    public string ActText => Act switch { SyncAct.Right => "→", SyncAct.Left => "←", _ => "=" };
    public string LText => Describe(L);
    public string RText => Describe(R);

    private static string Describe(FileInfo? f) =>
        f == null ? "—" : FileItem.FormatSize(f.Length) + "   " + f.LastWriteTime.ToString("dd.MM.yy HH:mm");

    /// <summary>Următoarea acțiune posibilă (nu poți copia dintr-o parte unde fișierul nu există).</summary>
    public void Cycle()
    {
        for (int i = 0; i < 3; i++)
        {
            Act = (SyncAct)(((int)Act + 1) % 3);
            if (Act == SyncAct.Right && L == null) continue;
            if (Act == SyncAct.Left && R == null) continue;
            return;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Sincronizare de foldere: compară, arată diferențele, copiază în direcția aleasă (nu șterge niciodată).</summary>
internal sealed class SyncWindow : Window
{
    private readonly string _left, _right;
    private readonly CheckBox _sub = new() { IsChecked = true, Margin = new Thickness(0, 0, 0, 8) };
    private readonly ListView _list = new();
    private readonly TextBlock _status = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _run = new() { Width = 130, Margin = new Thickness(0, 0, 6, 0), IsEnabled = false };
    private List<SyncRow> _rows = new();

    public SyncWindow(Window owner, string left, string right)
    {
        _left = left; _right = right;
        Theme.Attach(this);
        Title = Loc.T("syncTitle"); Owner = owner; Width = 820; Height = 560; MinWidth = 600; MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; FontFamily = owner.FontFamily;

        var paths = new TextBlock { Text = left + "   ⇄   " + right, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 6) };
        paths.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
        _sub.Content = Loc.T("syncSubdirs"); _sub.SetResourceReference(ForegroundProperty, "Fg");
        _sub.Click += (_, _) => Compare();

        var grid = new GridView();
        grid.Columns.Add(new GridViewColumn { Header = Loc.T("syncColFile"), Width = 300, DisplayMemberBinding = new System.Windows.Data.Binding("Rel") });
        grid.Columns.Add(new GridViewColumn { Header = Loc.T("syncColLeft"), Width = 160, DisplayMemberBinding = new System.Windows.Data.Binding("LText") });
        var btn = new FrameworkElementFactory(typeof(Button));
        btn.SetBinding(ContentControl.ContentProperty, new System.Windows.Data.Binding("ActText"));
        btn.SetValue(WidthProperty, 44.0);
        btn.SetValue(FocusableProperty, false);
        btn.AddHandler(Button.ClickEvent, new RoutedEventHandler((s, _) => { if (((FrameworkElement)s).DataContext is SyncRow r) r.Cycle(); UpdateStatus(); }));
        grid.Columns.Add(new GridViewColumn { Header = Loc.T("syncColAction"), Width = 70, CellTemplate = new DataTemplate { VisualTree = btn } });
        grid.Columns.Add(new GridViewColumn { Header = Loc.T("syncColRight"), Width = 160, DisplayMemberBinding = new System.Windows.Data.Binding("RText") });
        _list.View = grid;
        _list.HorizontalContentAlignment = HorizontalAlignment.Stretch;

        _run.Content = Loc.T("syncRun");
        _run.Click += (_, _) => Apply();
        var compare = new Button { Content = Loc.T("syncCompare"), Width = 100, Margin = new Thickness(0, 0, 6, 0) };
        compare.Click += (_, _) => Compare();
        var close = new Button { Content = Loc.T("close"), Width = 90, IsCancel = true };

        var bar = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        buttons.Children.Add(compare); buttons.Children.Add(_run); buttons.Children.Add(close);
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons); bar.Children.Add(_status);

        var top = new StackPanel(); top.Children.Add(paths); top.Children.Add(_sub);
        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(top); root.Children.Add(bar); root.Children.Add(_list);
        Content = root;

        Loaded += (_, _) => Compare();
    }

    private static Dictionary<string, FileInfo> Scan(string root, bool sub)
    {
        var d = new Dictionary<string, FileInfo>(StringComparer.OrdinalIgnoreCase);
        var opt = new EnumerationOptions { RecurseSubdirectories = sub, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (var f in new DirectoryInfo(root).EnumerateFiles("*", opt))
            d[Path.GetRelativePath(root, f.FullName)] = f;
        return d;
    }

    private async void Compare()
    {
        _run.IsEnabled = false;
        _status.Text = "…";
        System.Windows.Input.Mouse.OverrideCursor = System.Windows.Input.Cursors.Wait;
        bool sub = _sub.IsChecked == true;
        int same = 0;
        try
        {
            var rows = await Task.Run(() =>
            {
                var l = Scan(_left, sub); var r = Scan(_right, sub);
                var list = new List<SyncRow>();
                foreach (var rel in l.Keys.Union(r.Keys, StringComparer.OrdinalIgnoreCase).OrderBy(k => k, NaturalComparer.Instance))
                {
                    l.TryGetValue(rel, out var lf); r.TryGetValue(rel, out var rf);
                    SyncAct act;
                    if (lf != null && rf == null) act = SyncAct.Right;
                    else if (lf == null && rf != null) act = SyncAct.Left;
                    else
                    {
                        double diff = (lf!.LastWriteTimeUtc - rf!.LastWriteTimeUtc).TotalSeconds;
                        if (lf.Length == rf.Length && Math.Abs(diff) <= 2) { same++; continue; }
                        act = diff > 0 ? SyncAct.Right : diff < 0 ? SyncAct.Left : SyncAct.Skip;   // același moment, dar altă mărime: decide utilizatorul
                    }
                    list.Add(new SyncRow { Rel = rel, L = lf, R = rf, Act = act });
                }
                return list;
            });
            _rows = rows;
            _list.ItemsSource = rows;
            UpdateStatus(same);
        }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { System.Windows.Input.Mouse.OverrideCursor = null; }
    }

    private int _same;
    private void UpdateStatus(int? same = null)
    {
        if (same != null) _same = same.Value;
        int n = _rows.Count(r => r.Act != SyncAct.Skip);
        _status.Text = _rows.Count == 0 ? Loc.T("syncNothing") : Loc.F("syncCount", n, _rows.Count, _same);
        _run.IsEnabled = n > 0;
    }

    private void Apply()
    {
        var todo = _rows.Where(r => r.Act != SyncAct.Skip).ToList();
        if (todo.Count == 0) return;
        if (MessageBox.Show(this, Loc.F("syncAsk", todo.Count), Loc.T("syncTitle"), MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        var err = TransferWindow.Run(this, Loc.T("syncTitle"), (report, ct) =>
        {
            foreach (var r in todo)
            {
                ct.ThrowIfCancellationRequested();
                report(r.Rel);
                bool toRight = r.Act == SyncAct.Right;
                string src = (toRight ? r.L : r.R)!.FullName;
                string dst = Path.Combine(toRight ? _right : _left, r.Rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(src, dst, true);   // păstrează data modificării
            }
        });
        if (err != null && err is not OperationCanceledException)
            MessageBox.Show(this, err.Message, "Commander", MessageBoxButton.OK, MessageBoxImage.Error);
        Compare();
    }
}
