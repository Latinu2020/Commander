using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Commander;

public sealed record PaletteCmd(string Label, string Gesture, Action Run);

/// <summary>Paleta de comenzi (Ctrl+Shift+P): scrii câteva litere și rulezi orice comandă.</summary>
internal sealed class CommandPalette : Window
{
    private readonly List<PaletteCmd> _all;
    private readonly TextBox _box = new() { Padding = new Thickness(10, 8, 10, 8), FontSize = 15, BorderThickness = new Thickness(0, 0, 0, 1) };
    private readonly ListBox _list = new() { BorderThickness = new Thickness(0), MaxHeight = 380 };
    private bool _ran;

    public CommandPalette(Window owner, List<PaletteCmd> cmds)
    {
        _all = cmds;
        Theme.Attach(this);
        Owner = owner; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        Width = 540; SizeToContent = SizeToContent.Height; FontFamily = owner.FontFamily;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = owner.Left + (owner.ActualWidth - Width) / 2; Top = owner.Top + 90;
        BorderThickness = new Thickness(1); SetResourceReference(BorderBrushProperty, "Accent");

        _box.SetResourceReference(BackgroundProperty, "InputBg"); _box.SetResourceReference(ForegroundProperty, "Fg");
        _list.SetResourceReference(BackgroundProperty, "Bg");

        var row = new FrameworkElementFactory(typeof(Grid));
        var c1 = new FrameworkElementFactory(typeof(ColumnDefinition)); c1.SetValue(ColumnDefinition.WidthProperty, new GridLength(1, GridUnitType.Star));
        var c2 = new FrameworkElementFactory(typeof(ColumnDefinition)); c2.SetValue(ColumnDefinition.WidthProperty, GridLength.Auto);
        row.AppendChild(c1); row.AppendChild(c2);
        var label = new FrameworkElementFactory(typeof(TextBlock)); label.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Label"));
        var gest = new FrameworkElementFactory(typeof(TextBlock)); gest.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Gesture"));
        gest.SetValue(Grid.ColumnProperty, 1); gest.SetValue(OpacityProperty, 0.6); gest.SetValue(MarginProperty, new Thickness(16, 0, 0, 0));
        row.AppendChild(label); row.AppendChild(gest);
        _list.ItemTemplate = new DataTemplate { VisualTree = row };
        _list.ItemContainerStyle = (Style)Application.Current.FindResource("PaletteItem");

        var panel = new DockPanel();
        DockPanel.SetDock(_box, Dock.Top);
        panel.Children.Add(_box); panel.Children.Add(_list);
        Content = panel;

        _box.TextChanged += (_, _) => Filter();
        PreviewKeyDown += OnKey;
        _list.MouseDoubleClick += (_, _) => Run();
        Deactivated += (_, _) => { if (!_ran) Close(); };
        Loaded += (_, _) => { Filter(); _box.Focus(); };
    }

    private static string Norm(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    private void Filter()
    {
        var words = Norm(_box.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var res = _all.Where(c => { var n = Norm(c.Label); return words.All(n.Contains); }).ToList();
        _list.ItemsSource = res;
        if (res.Count > 0) _list.SelectedIndex = 0;
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape: Close(); e.Handled = true; break;
            case Key.Enter: Run(); e.Handled = true; break;
            case Key.Down: Move(1); e.Handled = true; break;
            case Key.Up: Move(-1); e.Handled = true; break;
        }
    }

    private void Move(int d)
    {
        if (_list.Items.Count == 0) return;
        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + d, 0, _list.Items.Count - 1);
        _list.ScrollIntoView(_list.SelectedItem);
    }

    private void Run()
    {
        if (_list.SelectedItem is not PaletteCmd c) return;
        _ran = true;
        var owner = Owner;
        Close();
        owner.Dispatcher.BeginInvoke(c.Run);
    }
}

/// <summary>Lista de scurtături (F1), construită din aceleași comenzi ca paleta.</summary>
internal sealed class ShortcutsWindow : Window
{
    public ShortcutsWindow(Window owner, List<PaletteCmd> cmds)
    {
        Theme.Attach(this);
        Title = Loc.T("helpTitle"); Owner = owner; Width = 560; Height = 620; MinWidth = 420; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; FontFamily = owner.FontFamily;

        var rows = new StackPanel { Margin = new Thickness(20, 6, 20, 20) };
        void Head(string key) => rows.Children.Add(new TextBlock { Text = Loc.T(key), FontSize = 16, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) });
        void Row(string gesture, string label)
        {
            var g = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            var k = new TextBlock { Text = gesture, FontWeight = FontWeights.SemiBold };
            k.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            var t = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(t, 1);
            g.Children.Add(k); g.Children.Add(t);
            rows.Children.Add(g);
        }
        Head("helpMark");
        Row(Loc.T("hRight"), Loc.T("hRightT")); Row(Loc.T("hDrag"), Loc.T("hDragT")); Row(Loc.T("hHold"), Loc.T("hHoldT"));
        Row(Loc.T("hCtrl"), Loc.T("hRightT")); Row(Loc.T("hShift"), Loc.T("hShiftT"));
        Row(Loc.T("hIns"), Loc.T("hInsT")); Row(Loc.T("hSpace"), Loc.T("hSpaceT"));
        Head("helpCmds");
        foreach (var c in cmds.Where(c => c.Gesture != "")) Row(c.Gesture, c.Label.TrimEnd('…', '.'));

        Content = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        PreviewKeyDown += (_, e) => { if (e.Key is Key.Escape or Key.F1) { Close(); e.Handled = true; } };
    }
}

/// <summary>Sume de control (MD5 / SHA-1 / SHA-256 / SHA-512) pentru fișierele selectate.</summary>
internal sealed class ChecksumWindow : Window
{
    private readonly List<FileItem> _files;
    private readonly ComboBox _algo = new() { ItemsSource = new[] { "SHA-256", "SHA-1", "SHA-512", "MD5" }, SelectedIndex = 0, Width = 120 };
    private readonly TextBox _out = new() { IsReadOnly = true, FontFamily = new System.Windows.Media.FontFamily("Cascadia Mono, Consolas"), FontSize = 12, TextWrapping = TextWrapping.NoWrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AcceptsReturn = true, Padding = new Thickness(6) };
    private CancellationTokenSource _cts = new();

    public ChecksumWindow(Window owner, List<FileItem> files)
    {
        _files = files.Where(f => !f.IsDir).ToList();
        Theme.Attach(this);
        Title = Loc.T("csTitle"); Owner = owner; Width = 820; Height = 380; MinWidth = 500; MinHeight = 240;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; FontFamily = owner.FontFamily;

        var copy = new Button { Content = Loc.T("csCopy"), Width = 100, Margin = new Thickness(0, 0, 6, 0) };
        copy.Click += (_, _) => { try { Clipboard.SetText(_out.Text); } catch { } };
        var close = new Button { Content = Loc.T("close"), Width = 90, IsCancel = true };
        var bar = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        var right = new StackPanel { Orientation = Orientation.Horizontal };
        right.Children.Add(copy); right.Children.Add(close);
        DockPanel.SetDock(right, Dock.Right);
        var algoRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        algoRow.Children.Add(new TextBlock { Text = Loc.T("csAlgo") + "  ", VerticalAlignment = VerticalAlignment.Center });
        algoRow.Children.Add(_algo);
        bar.Children.Add(right);

        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(algoRow, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(algoRow); root.Children.Add(bar); root.Children.Add(_out);
        Content = root;

        _out.SetResourceReference(BackgroundProperty, "InputBg"); _out.SetResourceReference(ForegroundProperty, "Fg");
        _algo.SelectionChanged += (_, _) => Compute();
        Closed += (_, _) => _cts.Cancel();
        Loaded += (_, _) => Compute();
    }

    private async void Compute()
    {
        _cts.Cancel(); _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        string algo = (string)_algo.SelectedItem;
        _out.Text = "…";
        var sb = new StringBuilder();
        foreach (var f in _files)
        {
            string line;
            try
            {
                line = await Task.Run(() =>
                {
                    using HashAlgorithm h = algo switch { "MD5" => MD5.Create(), "SHA-1" => SHA1.Create(), "SHA-512" => SHA512.Create(), _ => SHA256.Create() };
                    using var fs = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
                    var buf = new byte[1 << 20]; int n;
                    while ((n = fs.Read(buf, 0, buf.Length)) > 0) { ct.ThrowIfCancellationRequested(); h.TransformBlock(buf, 0, n, null, 0); }
                    h.TransformFinalBlock(buf, 0, 0);
                    return Convert.ToHexString(h.Hash!).ToLowerInvariant();
                }, ct);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { line = "! " + ex.Message; }
            if (ct.IsCancellationRequested) return;
            sb.AppendLine(line + "  " + f.FileName);
            _out.Text = sb.ToString();
        }
        if (_files.Count == 0) _out.Text = Loc.T("csNone");
    }
}
