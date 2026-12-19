using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Commander;

/// <summary>Căutare de fișiere (Alt+F7): mască cu wildcard, opțional text din conținut. Rulează în fundal.</summary>
internal sealed class SearchWindow : Window
{
    private readonly TextBox _mask = new() { Text = "*.*", Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(3) };
    private readonly TextBox _text = new() { Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(3) };
    private readonly Button _go = new() { Content = Loc.T("btnSearch"), Width = 90, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly TextBlock _status = new() { Margin = new Thickness(0, 6, 0, 0) };
    private readonly ObservableCollection<string> _results = new();
    private readonly ListBox _list;
    private CancellationTokenSource? _cts;

    public SearchWindow(Window owner, string root, Action<string> open)
    {
        Theme.Attach(this); Title = Loc.F("searchTitle", root); Owner = owner; Width = 640; Height = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = owner.FontFamily;
        _list = new ListBox { ItemsSource = _results };
        var top = new StackPanel();
        top.Children.Add(new TextBlock { Text = Loc.T("lblMask") });
        top.Children.Add(_mask);
        top.Children.Add(new TextBlock { Text = Loc.T("lblText") });
        top.Children.Add(_text);
        top.Children.Add(_go);
        var grid = new Grid { Margin = new Thickness(10) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(top);
        Grid.SetRow(_list, 1); _list.Margin = new Thickness(0, 8, 0, 0); grid.Children.Add(_list);
        Grid.SetRow(_status, 2); grid.Children.Add(_status);
        Content = grid;

        _list.MouseDoubleClick += (_, _) => { if (_list.SelectedItem is string p) open(p); };
        _list.KeyDown += (_, e) => { if (e.Key == Key.Enter && _list.SelectedItem is string p) open(p); };
        _go.Click += (_, _) => Go(root);
        Closing += (_, _) => _cts?.Cancel();
        Loaded += (_, _) => _mask.Focus();
    }

    private async void Go(string root)
    {
        if (_cts != null) { _cts.Cancel(); return; }
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _results.Clear();
        _go.Content = Loc.T("btnStop");
        string[] masks = (string.IsNullOrWhiteSpace(_mask.Text) ? "*" : _mask.Text)
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string text = _text.Text;
        int found = 0;
        _status.Text = Loc.T("searching");
        try
        {
            await Task.Run(() =>
            {
                var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var m in masks)
                    foreach (var path in Directory.EnumerateFileSystemEntries(root, m, opt))
                    {
                        ct.ThrowIfCancellationRequested();
                        if (!seen.Add(path)) continue;
                        if (text.Length > 0 && (Directory.Exists(path) || !FileContains(path, text, ct))) continue;
                        found++;
                        Dispatcher.BeginInvoke(() => { _results.Add(path); _status.Text = Loc.F("foundProgress", _results.Count); });
                    }
            }, ct);
            _status.Text = Loc.F("searchDone", found);
        }
        catch (OperationCanceledException) { _status.Text = Loc.F("searchStopped", found); }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { _cts = null; _go.Content = Loc.T("btnSearch"); }
    }

    private static bool FileContains(string path, string text, CancellationToken ct)
    {
        try
        {
            if (new FileInfo(path).Length > 50_000_000) return false;
            foreach (var line in File.ReadLines(path))
            {
                ct.ThrowIfCancellationRequested();
                if (line.Contains(text, StringComparison.OrdinalIgnoreCase)) return true;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { /* fișier blocat sau ilizibil */ }
        return false;
    }
}

/// <summary>Redenumire în masă (Ctrl+M): [N]=nume, [E]=extensie, [C]=contor, plus caută/înlocuiește.</summary>
internal sealed class MultiRenameWindow : Window
{
    private readonly List<FileItem> _items;
    private readonly TextBox _nameMask = new() { Text = "[N]", Padding = new Thickness(3), Margin = new Thickness(0, 0, 8, 6) };
    private readonly TextBox _extMask = new() { Text = "[E]", Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBox _find = new() { Padding = new Thickness(3), Margin = new Thickness(0, 0, 8, 6) };
    private readonly TextBox _repl = new() { Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 6) };
    private readonly TextBox _start = new() { Text = "1", Padding = new Thickness(3), Margin = new Thickness(0, 0, 8, 6) };
    private readonly TextBox _digits = new() { Text = "1", Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 6) };
    private readonly ListBox _preview = new();
    private readonly Button _ok = new() { Content = Loc.T("mrApply"), Width = 100, IsDefault = true, Margin = new Thickness(0, 0, 6, 0) };
    private string[] _newNames = Array.Empty<string>();

    public MultiRenameWindow(Window owner, List<FileItem> items)
    {
        _items = items;
        Theme.Attach(this); Title = Loc.T("mrTitle"); Owner = owner; Width = 640; Height = 540;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = owner.FontFamily;

        var form = new UniformGrid { Columns = 2 };
        void Add(string label, TextBox box)
        {
            var sp = new StackPanel(); sp.Children.Add(new TextBlock { Text = label }); sp.Children.Add(box);
            form.Children.Add(sp);
        }
        Add(Loc.T("mrNameMask"), _nameMask); Add(Loc.T("mrExtMask"), _extMask);
        Add(Loc.T("mrFind"), _find); Add(Loc.T("mrRepl"), _repl);
        Add(Loc.T("mrStart"), _start); Add(Loc.T("mrDigits"), _digits);

        var cancel = new Button { Content = Loc.T("cancel"), Width = 90, IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(_ok); buttons.Children.Add(cancel);

        var grid = new Grid { Margin = new Thickness(10) };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(form);
        Grid.SetRow(_preview, 1); grid.Children.Add(_preview);
        Grid.SetRow(buttons, 2); grid.Children.Add(buttons);
        Content = grid;

        foreach (var t in new[] { _nameMask, _extMask, _find, _repl, _start, _digits }) t.TextChanged += (_, _) => Update();
        _ok.Click += (_, _) => Apply();
        Loaded += (_, _) => { Update(); _nameMask.Focus(); _nameMask.SelectAll(); };
    }

    private string Compute(FileItem it, int idx)
    {
        int start = int.TryParse(_start.Text, out var s) ? s : 1;
        int digits = int.TryParse(_digits.Text, out var d) ? Math.Clamp(d, 1, 9) : 1;
        string counter = (start + idx).ToString().PadLeft(digits, '0');
        string name = it.IsDir ? it.FileName : it.Name;
        string ext = it.IsDir ? "" : it.Ext;
        string n = _nameMask.Text.Replace("[N]", name).Replace("[C]", counter);
        string e = _extMask.Text.Replace("[E]", ext).Replace("[C]", counter);
        if (_find.Text.Length > 0) n = n.Replace(_find.Text, _repl.Text, StringComparison.OrdinalIgnoreCase);
        return e.Length == 0 ? n : n + "." + e;
    }

    private void Update()
    {
        _newNames = _items.Select(Compute).ToArray();
        var lines = new List<string>();
        bool ok = true;
        var dups = _newNames.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < _items.Count; i++)
        {
            string nn = _newNames[i];
            string? problem = null;
            if (string.IsNullOrWhiteSpace(nn) || nn.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) problem = Loc.T("mrInvalid");
            else if (dups.Contains(nn)) problem = Loc.T("mrDup");
            else if (!string.Equals(nn, _items[i].FileName, StringComparison.OrdinalIgnoreCase) &&
                     (File.Exists(Path.Combine(Path.GetDirectoryName(_items[i].FullName)!, nn)) ||
                      Directory.Exists(Path.Combine(Path.GetDirectoryName(_items[i].FullName)!, nn)))) problem = Loc.T("mrExists");
            if (problem != null) ok = false;
            lines.Add($"{_items[i].FileName}   →   {nn}" + (problem != null ? $"   ⚠ {problem}" : ""));
        }
        _preview.ItemsSource = lines;
        _ok.IsEnabled = ok;
    }

    private void Apply()
    {
        try
        {
            for (int i = 0; i < _items.Count; i++)
            {
                var it = _items[i];
                if (_newNames[i] == it.FileName) continue;
                string target = Path.Combine(Path.GetDirectoryName(it.FullName)!, _newNames[i]);
                if (it.IsDir) Directory.Move(it.FullName, target); else File.Move(it.FullName, target);
            }
            DialogResult = true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Commander", MessageBoxButton.OK, MessageBoxImage.Error);
            DialogResult = true; // unele fișiere pot fi deja redenumite; panoul se reîmprospătează
        }
    }
}
