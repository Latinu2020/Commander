using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Commander;

public sealed class Bookmark
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
}

/// <summary>Locațiile salvate (stocate în %APPDATA%\Commander\bookmarks.txt, o linie "nume|cale").</summary>
public static class Bookmarks
{
    public static List<Bookmark> Items { get; } = new();

    private static readonly string FilePath = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Commander", "bookmarks.txt");

    public static void Load()
    {
        Items.Clear();
        try
        {
            foreach (var line in File.ReadAllLines(FilePath))
            {
                int i = line.IndexOf('|');
                if (i > 0) Items.Add(new Bookmark { Name = line[..i], Path = line[(i + 1)..] });
            }
        }
        catch { /* încă nu există */ }
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, Items.Select(b => b.Name.Replace('|', '/') + "|" + b.Path));
        }
        catch { }
    }

    public static bool Contains(string path) =>
        Items.Any(b => string.Equals(b.Path.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
}

/// <summary>Fereastra de administrare a marcajelor: redenumire, ștergere, mutare sus/jos.</summary>
internal sealed class BookmarksWindow : Window
{
    private readonly ListBox _list = new();

    public BookmarksWindow(Window owner)
    {
        Theme.Attach(this);
        Title = Loc.T("bmManageTitle"); Owner = owner; Width = 600; Height = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = owner.FontFamily;

        Button B(string key, Action act)
        {
            var b = new Button { Content = Loc.T(key), Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 0, 6) };
            b.Click += (_, _) => act();
            return b;
        }
        var side = new StackPanel { Margin = new Thickness(10, 0, 0, 0) };
        side.Children.Add(B("bmRename", Rename)); side.Children.Add(B("bmRemove", Remove));
        side.Children.Add(B("bmUp", () => Move(-1))); side.Children.Add(B("bmDown", () => Move(1)));
        var close = new Button { Content = Loc.T("bmClose"), Padding = new Thickness(10, 4, 10, 4), IsCancel = true, IsDefault = true };
        close.Click += (_, _) => DialogResult = true;
        side.Children.Add(close);

        var grid = new Grid { Margin = new Thickness(12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(_list);
        Grid.SetColumn(side, 1); grid.Children.Add(side);
        Content = grid;
        Refresh(0);
    }

    private void Refresh(int select)
    {
        _list.ItemsSource = Bookmarks.Items.Select(b => $"{b.Name}   —   {b.Path}").ToList();
        if (Bookmarks.Items.Count > 0) _list.SelectedIndex = Math.Clamp(select, 0, Bookmarks.Items.Count - 1);
    }

    private void Rename()
    {
        int i = _list.SelectedIndex; if (i < 0) return;
        string? n = InputDialog.Show(this, Loc.T("renameTitle"), Loc.T("renamePrompt"), Bookmarks.Items[i].Name);
        if (string.IsNullOrWhiteSpace(n)) return;
        Bookmarks.Items[i].Name = n.Trim(); Bookmarks.Save(); Refresh(i);
    }

    private void Remove()
    {
        int i = _list.SelectedIndex; if (i < 0) return;
        Bookmarks.Items.RemoveAt(i); Bookmarks.Save(); Refresh(i);
    }

    private void Move(int d)
    {
        int i = _list.SelectedIndex, j = i + d;
        if (i < 0 || j < 0 || j >= Bookmarks.Items.Count) return;
        (Bookmarks.Items[i], Bookmarks.Items[j]) = (Bookmarks.Items[j], Bookmarks.Items[i]);
        Bookmarks.Save(); Refresh(j);
    }
}
