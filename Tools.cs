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
