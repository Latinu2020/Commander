using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Commander;

/// <summary>Redenumiri în două faze (sigure la schimb de nume) + jurnal pentru Anulare.</summary>
internal static class RenameBatch
{
    /// <summary>Ultimul lot reușit: (nume curent, nume original).</summary>
    public static List<(string Cur, string Orig, bool Dir)> Last { get; private set; } = new();

    public static List<string> Run(IList<(string From, string To, bool Dir)> plan, out List<(string Cur, string Orig, bool Dir)> done)
    {
        var errors = new List<string>();
        done = new();
        var staged = new List<(string Temp, string From, string To, bool Dir)>();
        foreach (var (from, to, dir) in plan)
        {
            string temp = Path.Combine(Path.GetDirectoryName(from)!, ".cmdr-" + Guid.NewGuid().ToString("N") + ".tmp");
            try { Move(from, temp, dir); staged.Add((temp, from, to, dir)); }
            catch (Exception ex) { errors.Add(Path.GetFileName(from) + ": " + ex.Message); }
        }
        foreach (var (temp, from, to, dir) in staged)
        {
            try { Move(temp, to, dir); done.Add((to, from, dir)); }
            catch (Exception ex)
            {
                errors.Add(Path.GetFileName(from) + ": " + ex.Message);
                try { Move(temp, from, dir); } catch { /* rămâne sub numele temporar */ }
            }
        }
        return errors;
    }

    private static void Move(string a, string b, bool dir)
    {
        if (dir) Directory.Move(a, b); else File.Move(a, b);
    }

    public static void Remember(List<(string Cur, string Orig, bool Dir)> done) { if (done.Count > 0) Last = done; }

    /// <summary>Anulează ultimul lot. Întoarce numărul de elemente readuse.</summary>
    public static int UndoLast(out List<string> errors)
    {
        var plan = Last.Where(x => File.Exists(x.Cur) || Directory.Exists(x.Cur)).Select(x => (x.Cur, x.Orig, x.Dir)).ToList();
        errors = Run(plan, out var done);
        Last = new();
        return done.Count;
    }
}

/// <summary>Redenumire în masă: măști, contor, caută/înlocuiește (cu regex), majuscule, curățare, previzualizare live.</summary>
internal sealed class MultiRenameWindow : Window
{
    private static readonly Regex Token = new(@"\[(N|E|C|P|D|T|Y)(?:(\d+)(?:(-)(\d*))?)?\]", RegexOptions.Compiled);

    private readonly List<FileItem> _items;
    private readonly TextBox _nameMask = new() { Text = "[N]" };
    private readonly TextBox _extMask = new() { Text = "[E]" };
    private readonly TextBox _find = new();
    private readonly TextBox _repl = new();
    private readonly CheckBox _regex = new();
    private readonly CheckBox _matchCase = new();
    private readonly TextBox _start = new() { Text = "1" };
    private readonly TextBox _step = new() { Text = "1" };
    private readonly TextBox _digits = new() { Text = "2" };
    private readonly ComboBox _case = new();
    private readonly ComboBox _extCase = new();
    private readonly CheckBox _spaces = new();
    private readonly CheckBox _diacritics = new();
    private readonly CheckBox _trim = new();
    private readonly ListView _preview = new();
    private readonly TextBlock _info = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _ok = new() { Width = 110, IsDefault = true, Margin = new Thickness(0, 0, 6, 0) };
    private TextBox _lastMask;
    private string[] _newNames = Array.Empty<string>();

    private sealed record Row(string Old, string New, string Status);

    public MultiRenameWindow(Window owner, List<FileItem> items)
    {
        _items = items;
        _lastMask = _nameMask;
        Theme.Attach(this);
        Title = Loc.T("mrTitle") + $" ({items.Count})"; Owner = owner; Width = 780; Height = 720; MinWidth = 640; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = owner.FontFamily; ShowInTaskbar = false;

        foreach (var b in new[] { _nameMask, _extMask, _find, _repl, _start, _step, _digits })
            b.Padding = new Thickness(4, 3, 4, 3);
        _case.ItemsSource = new[] { Loc.T("mrCaseNone"), Loc.T("mrCaseLower"), Loc.T("mrCaseUpper"), Loc.T("mrCaseTitle"), Loc.T("mrCaseSentence") };
        _extCase.ItemsSource = new[] { Loc.T("mrCaseNone"), Loc.T("mrCaseLower"), Loc.T("mrCaseUpper") };
        _case.SelectedIndex = 0; _extCase.SelectedIndex = 0;
        _regex.Content = Loc.T("mrRegex"); _matchCase.Content = Loc.T("mrMatchCase");
        _spaces.Content = Loc.T("mrSpaces"); _diacritics.Content = Loc.T("mrDiacritics"); _trim.Content = Loc.T("mrTrim");
        _ok.Content = Loc.T("mrApply");

        var form = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        for (int i = 0; i < 4; i++) form.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        int row = 0;

        UIElement Labeled(string key, UIElement ctl)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 8, 8) };
            var tb = new TextBlock { Text = Loc.T(key), Margin = new Thickness(0, 0, 0, 2) };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "FgDim");
            sp.Children.Add(tb); sp.Children.Add(ctl);
            return sp;
        }
        void Place(UIElement e, int r, int c, int span = 1)
        {
            Grid.SetRow(e, r); Grid.SetColumn(e, c); Grid.SetColumnSpan(e, span);
            while (form.RowDefinitions.Count <= r) form.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            form.Children.Add(e);
        }
        UIElement Header(string key)
        {
            var tb = new TextBlock { Text = Loc.T(key), FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 4, 0, 6) };
            tb.SetResourceReference(TextBlock.ForegroundProperty, "Accent");
            return tb;
        }

        // --- măști ---
        Place(Header("mrSecMasks"), row++, 0, 4);
        Place(Labeled("mrNameMask", _nameMask), row, 0, 3); Place(Labeled("mrExtMask", _extMask), row++, 3);
        var chips = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var t in new[] { "[N]", "[N1-3]", "[E]", "[C]", "[P]", "[D]", "[T]", "[Y]" })
        {
            var b = new Button { Content = t, Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(0, 0, 4, 0), Focusable = false, ToolTip = Loc.T("mrTok_" + t.Trim('[', ']', '1', '-', '3')) };
            b.Click += (_, _) => Insert(t);
            chips.Children.Add(b);
        }
        Place(chips, row++, 0, 4);
        _nameMask.GotFocus += (_, _) => _lastMask = _nameMask;
        _extMask.GotFocus += (_, _) => _lastMask = _extMask;

        // --- caută / înlocuiește ---
        Place(Header("mrSecFind"), row++, 0, 4);
        Place(Labeled("mrFind", _find), row, 0, 2); Place(Labeled("mrRepl", _repl), row++, 2, 2);
        var opts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        _regex.Margin = new Thickness(0, 0, 16, 0);
        opts.Children.Add(_regex); opts.Children.Add(_matchCase);
        Place(opts, row++, 0, 4);

        // --- contor ---
        Place(Header("mrSecCounter"), row++, 0, 4);
        Place(Labeled("mrStart", _start), row, 0); Place(Labeled("mrStep", _step), row, 1); Place(Labeled("mrDigits", _digits), row++, 2);

        // --- majuscule și curățare ---
        Place(Header("mrSecClean"), row++, 0, 4);
        Place(Labeled("mrCase", _case), row, 0, 2); Place(Labeled("mrExtCase", _extCase), row++, 2, 2);
        var clean = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        _spaces.Margin = new Thickness(0, 0, 16, 0); _diacritics.Margin = new Thickness(0, 0, 16, 0);
        clean.Children.Add(_spaces); clean.Children.Add(_diacritics); clean.Children.Add(_trim);
        Place(clean, row++, 0, 4);

        // --- previzualizare ---
        var grid = new GridView();
        grid.Columns.Add(new GridViewColumn { Header = Loc.T("mrColOld"), Width = 270, DisplayMemberBinding = new System.Windows.Data.Binding("Old") });
        grid.Columns.Add(new GridViewColumn { Header = Loc.T("mrColNew"), Width = 270, DisplayMemberBinding = new System.Windows.Data.Binding("New") });
        grid.Columns.Add(new GridViewColumn { Header = Loc.T("mrColStatus"), Width = 150, DisplayMemberBinding = new System.Windows.Data.Binding("Status") });
        _preview.View = grid;

        var cancel = new Button { Content = Loc.T("cancel"), Width = 90, IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_ok); buttons.Children.Add(cancel);
        var bar = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
        DockPanel.SetDock(buttons, Dock.Right);
        bar.Children.Add(buttons); bar.Children.Add(_info);

        var root = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(form, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom);
        root.Children.Add(form); root.Children.Add(bar); root.Children.Add(_preview);
        Content = root;

        foreach (var t in new[] { _nameMask, _extMask, _find, _repl, _start, _step, _digits }) t.TextChanged += (_, _) => Update();
        foreach (var c in new[] { _regex, _matchCase, _spaces, _diacritics, _trim }) c.Click += (_, _) => Update();
        _case.SelectionChanged += (_, _) => Update(); _extCase.SelectionChanged += (_, _) => Update();
        _ok.Click += (_, _) => Apply();
        Loaded += (_, _) => { Update(); _nameMask.Focus(); _nameMask.CaretIndex = _nameMask.Text.Length; };
    }

    private void Insert(string token)
    {
        _lastMask.Focus();
        int i = _lastMask.CaretIndex;
        _lastMask.Text = _lastMask.Text.Insert(i, token);
        _lastMask.CaretIndex = i + token.Length;
    }

    private string Expand(string mask, FileItem it, int idx, string counter)
    {
        string name = it.IsDir ? it.FileName : it.Name;
        string ext = it.IsDir ? "" : it.Ext;
        return Token.Replace(mask, m =>
        {
            string val = m.Groups[1].Value switch
            {
                "N" => name,
                "E" => ext,
                "C" => counter,
                "P" => Path.GetFileName(Path.GetDirectoryName(it.FullName)) ?? "",
                "D" => it.Modified.ToString("yyyy-MM-dd"),
                "T" => it.Modified.ToString("HHmmss"),
                "Y" => it.Modified.ToString("yyyy"),
                _ => "",
            };
            if (m.Groups[1].Value != "N" || !m.Groups[2].Success) return val;
            int from = Math.Max(1, int.Parse(m.Groups[2].Value));       // 1-based
            if (from > val.Length) return "";
            if (!m.Groups[3].Success) return val.Substring(from - 1, 1);   // [N3] = un singur caracter
            int to = m.Groups[4].Value.Length == 0 ? val.Length : Math.Min(val.Length, int.Parse(m.Groups[4].Value));
            return to < from ? "" : val.Substring(from - 1, to - from + 1);
        });
    }

    private bool _badRegex;

    private string Compute(FileItem it, int idx)
    {
        long start = long.TryParse(_start.Text, out var s) ? s : 1;
        long step = long.TryParse(_step.Text, out var st) ? st : 1;
        int digits = int.TryParse(_digits.Text, out var d) ? Math.Clamp(d, 1, 9) : 1;
        string counter = (start + step * idx).ToString().PadLeft(digits, '0');

        string name = Expand(_nameMask.Text, it, idx, counter);
        string ext = Expand(_extMask.Text, it, idx, counter);

        if (_find.Text.Length > 0)
        {
            var cmp = _matchCase.IsChecked == true ? RegexOptions.None : RegexOptions.IgnoreCase;
            try
            {
                name = _regex.IsChecked == true
                    ? Regex.Replace(name, _find.Text, _repl.Text, cmp | RegexOptions.CultureInvariant)
                    : name.Replace(_find.Text, _repl.Text, _matchCase.IsChecked == true ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException) { _badRegex = true; }
        }

        if (_diacritics.IsChecked == true) { name = StripDiacritics(name); ext = StripDiacritics(ext); }
        if (_spaces.IsChecked == true) name = name.Replace(' ', '_');
        if (_trim.IsChecked == true) name = Regex.Replace(name.Trim(), @"\s{2,}", " ");

        var ti = CultureInfo.CurrentCulture.TextInfo;
        name = _case.SelectedIndex switch
        {
            1 => name.ToLower(),
            2 => name.ToUpper(),
            3 => ti.ToTitleCase(name.ToLower()),
            4 => name.Length == 0 ? name : char.ToUpper(name[0]) + name[1..].ToLower(),
            _ => name,
        };
        ext = _extCase.SelectedIndex switch { 1 => ext.ToLower(), 2 => ext.ToUpper(), _ => ext };

        return ext.Length == 0 ? name : name + "." + ext;
    }

    private static string StripDiacritics(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private void Update()
    {
        _badRegex = false;
        _newNames = _items.Select(Compute).ToArray();
        var current = _items.Select(i => i.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var dups = _newNames.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = new List<Row>();
        bool ok = true; int changed = 0;
        for (int i = 0; i < _items.Count; i++)
        {
            string nn = _newNames[i], old = _items[i].FileName;
            string status = "";
            if (nn != old)
            {
                changed++;
                status = "✓";
                string dir = Path.GetDirectoryName(_items[i].FullName)!;
                if (string.IsNullOrWhiteSpace(nn) || nn.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || nn.EndsWith(' ') || nn.EndsWith('.')) status = "⚠ " + Loc.T("mrInvalid");
                else if (dups.Contains(nn)) status = "⚠ " + Loc.T("mrDup");
                else if (!current.Contains(nn) && (File.Exists(Path.Combine(dir, nn)) || Directory.Exists(Path.Combine(dir, nn)))) status = "⚠ " + Loc.T("mrExists");
                if (status.StartsWith('⚠')) ok = false;
            }
            else if (dups.Contains(nn)) { status = "⚠ " + Loc.T("mrDup"); ok = false; }
            rows.Add(new Row(old, nn, status));
        }
        _preview.ItemsSource = rows;
        _info.Text = _badRegex ? "⚠ " + Loc.T("mrBadRegex") : Loc.F("mrCount", changed, _items.Count);
        _ok.IsEnabled = ok && changed > 0 && !_badRegex;
    }

    private void Apply()
    {
        var plan = new List<(string From, string To, bool Dir)>();
        for (int i = 0; i < _items.Count; i++)
        {
            if (_newNames[i] == _items[i].FileName) continue;
            plan.Add((_items[i].FullName, Path.Combine(Path.GetDirectoryName(_items[i].FullName)!, _newNames[i]), _items[i].IsDir));
        }
        var errors = RenameBatch.Run(plan, out var done);
        RenameBatch.Remember(done);
        if (errors.Count > 0)
            MessageBox.Show(this, string.Join("\n", errors.Take(8)), "Commander", MessageBoxButton.OK, MessageBoxImage.Warning);
        DialogResult = true;   // panourile se reîmprospătează
    }
}
