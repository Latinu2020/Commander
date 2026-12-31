using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using FluentFTP;
using Renci.SshNet;

namespace Commander;

public sealed record RemoteEntry(string Name, bool IsDir, long Size, DateTime Modified);

public sealed class ConnInfo
{
    public string Name { get; set; } = "";
    public string Protocol { get; set; } = "sftp";   // ftp | ftps | sftp
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public string User { get; set; } = "";
    public string Password { get; set; } = "";       // nu se salvează niciodată pe disc
    public string KeyFile { get; set; } = "";
    public bool AcceptCert { get; set; }
}

/// <summary>Un sistem de fișiere la distanță (căi în stil POSIX: /dir/fisier).</summary>
public interface IRemoteFs : IDisposable
{
    string Display { get; }
    string HomeDir();
    List<RemoteEntry> List(string path);
    bool Exists(string path);
    void Download(string remote, string local);
    void Upload(string local, string remote);
    void MakeDir(string path);
    void DeleteFile(string path);
    void DeleteEmptyDir(string path);
    void Rename(string from, string to);
}

public static class Posix
{
    public static string Normalize(string p)
    {
        if (string.IsNullOrWhiteSpace(p)) return "/";
        p = p.Replace('\\', '/');
        var parts = new List<string>();
        foreach (var s in p.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (s == ".") continue;
            if (s == "..") { if (parts.Count > 0) parts.RemoveAt(parts.Count - 1); continue; }
            parts.Add(s);
        }
        return "/" + string.Join("/", parts);
    }

    public static string Combine(string dir, string name) => dir.TrimEnd('/') + "/" + name;

    public static string Parent(string path)
    {
        path = path.TrimEnd('/');
        int i = path.LastIndexOf('/');
        return i <= 0 ? "/" : path[..i];
    }

    public static string Leaf(string path) => path.TrimEnd('/')[(path.TrimEnd('/').LastIndexOf('/') + 1)..];
}

// ======================= FTP / FTPS =======================

internal sealed class FtpFs : IRemoteFs
{
    private readonly FtpClient _c;
    public string Display { get; }

    public FtpFs(ConnInfo ci)
    {
        Display = $"{(ci.Protocol == "ftps" ? "ftps" : "ftp")}://{ci.User}@{ci.Host}";
        _c = new FtpClient(ci.Host, ci.User, ci.Password, ci.Port);
        if (ci.Protocol == "ftps")
        {
            _c.Config.EncryptionMode = FtpEncryptionMode.Explicit;
            _c.Config.ValidateAnyCertificate = ci.AcceptCert;   // implicit: certificatul trebuie să fie valid
        }
        _c.Connect();
    }

    public string HomeDir() => Posix.Normalize(_c.GetWorkingDirectory());

    public List<RemoteEntry> List(string path) =>
        _c.GetListing(path)
          .Where(i => i.Type is FtpObjectType.File or FtpObjectType.Directory or FtpObjectType.Link)
          .Select(i => new RemoteEntry(i.Name, i.Type == FtpObjectType.Directory, Math.Max(0, i.Size), i.Modified))
          .ToList();

    public bool Exists(string path) => _c.FileExists(path) || _c.DirectoryExists(path);
    public void Download(string remote, string local) => Require(_c.DownloadFile(local, remote, FtpLocalExists.Overwrite), remote);
    public void Upload(string local, string remote) => Require(_c.UploadFile(local, remote, FtpRemoteExists.Overwrite, false), remote);

    // FluentFTP poate întoarce Failed fără excepție; fără verificare, o mutare ar șterge sursa necopiată
    private static void Require(FtpStatus status, string remote)
    {
        if (status != FtpStatus.Success) throw new IOException(Loc.F("xferFailed", remote));
    }

    public void MakeDir(string path) => _c.CreateDirectory(path);
    public void DeleteFile(string path) => _c.DeleteFile(path);
    public void DeleteEmptyDir(string path) => _c.DeleteDirectory(path);
    public void Rename(string from, string to) => _c.MoveFile(from, to, FtpRemoteExists.Skip);

    public void Dispose()
    {
        try { if (_c.IsConnected) _c.Disconnect(); } catch { }
        _c.Dispose();
    }
}

// ======================= SFTP =======================

internal sealed class SftpFs : IRemoteFs
{
    private readonly SftpClient _c;
    public string Display { get; }

    public SftpFs(ConnInfo ci)
    {
        Display = $"sftp://{ci.User}@{ci.Host}";
        AuthenticationMethod auth = !string.IsNullOrEmpty(ci.KeyFile)
            ? new PrivateKeyAuthenticationMethod(ci.User, string.IsNullOrEmpty(ci.Password) ? new PrivateKeyFile(ci.KeyFile) : new PrivateKeyFile(ci.KeyFile, ci.Password))
            : new PasswordAuthenticationMethod(ci.User, ci.Password);
        _c = new SftpClient(new ConnectionInfo(ci.Host, ci.Port, ci.User, auth));
        _c.HostKeyReceived += (_, e) => e.CanTrust = KnownHosts.Verify(ci.Host, ci.Port, e.HostKeyName, e.FingerPrintSHA256);
        _c.Connect();
    }

    public string HomeDir() => Posix.Normalize(_c.WorkingDirectory);

    public List<RemoteEntry> List(string path) =>
        _c.ListDirectory(path)
          .Where(f => f.Name != "." && f.Name != "..")
          .Select(f => new RemoteEntry(f.Name, f.IsDirectory, f.IsDirectory ? 0 : f.Length, f.LastWriteTime))
          .ToList();

    public bool Exists(string path) => _c.Exists(path);

    public void Download(string remote, string local)
    {
        using var fs = File.Create(local);
        _c.DownloadFile(remote, fs);
    }

    public void Upload(string local, string remote)
    {
        using var fs = File.OpenRead(local);
        _c.UploadFile(fs, remote, true);
    }

    public void MakeDir(string path) => _c.CreateDirectory(path);
    public void DeleteFile(string path) => _c.DeleteFile(path);
    public void DeleteEmptyDir(string path) => _c.DeleteDirectory(path);
    public void Rename(string from, string to) => _c.RenameFile(from, to);

    public void Dispose()
    {
        try { if (_c.IsConnected) _c.Disconnect(); } catch { }
        _c.Dispose();
    }
}

/// <summary>Verificarea cheii serverului SSH: prima dată întreabă, apoi refuză dacă se schimbă.</summary>
internal static class KnownHosts
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Commander", "known_hosts.txt");

    public static bool Verify(string host, int port, string keyType, string fingerprint)
    {
        string id = $"{host}:{port}";
        var lines = File.Exists(FilePath) ? File.ReadAllLines(FilePath) : Array.Empty<string>();
        foreach (var line in lines)
        {
            var parts = line.Split('|');
            if (parts.Length == 2 && parts[0] == id)
            {
                if (parts[1] == fingerprint) return true;
                Application.Current.Dispatcher.Invoke(() =>
                    MessageBox.Show(Loc.F("hostKeyChanged", id), "Commander", MessageBoxButton.OK, MessageBoxImage.Error));
                return false;
            }
        }
        bool ok = Application.Current.Dispatcher.Invoke(() =>
            MessageBox.Show(Loc.F("hostKeyNew", id, keyType, fingerprint), "Commander",
                            MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes);
        if (ok)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.AppendAllText(FilePath, id + "|" + fingerprint + Environment.NewLine);
        }
        return ok;
    }
}

internal static class RemoteFactory
{
    public static IRemoteFs Create(ConnInfo ci) => ci.Protocol == "sftp" ? new SftpFs(ci) : new FtpFs(ci);
}

/// <summary>Conexiunile salvate (fără parole): %APPDATA%\Commander\connections.txt.</summary>
internal static class Connections
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Commander", "connections.txt");

    public static List<ConnInfo> Load()
    {
        var list = new List<ConnInfo>();
        try
        {
            foreach (var line in File.ReadAllLines(FilePath))
            {
                var p = line.Split('|');
                if (p.Length < 7) continue;
                list.Add(new ConnInfo { Name = p[0], Protocol = p[1], Host = p[2], Port = int.TryParse(p[3], out var po) ? po : 22, User = p[4], KeyFile = p[5], AcceptCert = p[6] == "1" });
            }
        }
        catch { }
        return list;
    }

    public static void Save(List<ConnInfo> list)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllLines(FilePath, list.Select(c =>
                string.Join("|", c.Name.Replace('|', '/'), c.Protocol, c.Host, c.Port, c.User.Replace('|', '/'), c.KeyFile.Replace('|', '/'), c.AcceptCert ? "1" : "0")));
        }
        catch { }
    }
}

// ======================= dialogul de conectare =======================

internal sealed class ConnectWindow : Window
{
    private readonly ComboBox _saved = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly ComboBox _proto = new() { Margin = new Thickness(0, 0, 8, 8), ItemsSource = new[] { "SFTP", "FTP", "FTPS" }, SelectedIndex = 0 };
    private readonly TextBox _host = new() { Padding = new Thickness(3), Margin = new Thickness(0, 0, 8, 8) };
    private readonly TextBox _port = new() { Text = "22", Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBox _user = new() { Padding = new Thickness(3), Margin = new Thickness(0, 0, 8, 8) };
    private readonly PasswordBox _pass = new() { Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBox _key = new() { Padding = new Thickness(3), Margin = new Thickness(0, 0, 0, 8) };
    private readonly CheckBox _cert = new() { Margin = new Thickness(0, 0, 0, 10) };
    private readonly List<ConnInfo> _list = Connections.Load();
    private ConnInfo? _result;

    private ConnectWindow(Window owner)
    {
        Theme.Attach(this);
        Title = Loc.T("connTitle"); Owner = owner; Width = 460; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; FontFamily = owner.FontFamily;

        var panel = new StackPanel { Margin = new Thickness(14) };
        TextBlock L(string key) => new() { Text = Loc.T(key), Margin = new Thickness(0, 0, 0, 2) };
        UIElement Pair(string k1, UIElement a, string k2, UIElement b)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var l = new StackPanel(); l.Children.Add(L(k1)); l.Children.Add(a);
            var r = new StackPanel(); r.Children.Add(L(k2)); r.Children.Add(b);
            Grid.SetColumn(r, 1); g.Children.Add(l); g.Children.Add(r);
            return g;
        }

        _saved.ItemsSource = _list.Select(c => c.Name).ToList();
        panel.Children.Add(L("connSaved")); panel.Children.Add(_saved);
        panel.Children.Add(Pair("connProtocol", _proto, "connPort", _port));
        panel.Children.Add(L("connHost")); panel.Children.Add(_host);
        panel.Children.Add(Pair("connUser", _user, "connPassword", _pass));
        panel.Children.Add(L("connKey")); panel.Children.Add(_key);
        _cert.Content = Loc.T("connAcceptCert");
        panel.Children.Add(_cert);

        var save = new Button { Content = Loc.T("connSave"), Width = 90, Margin = new Thickness(0, 0, 6, 0) };
        var connect = new Button { Content = Loc.T("connConnect"), Width = 100, IsDefault = true, Margin = new Thickness(0, 0, 6, 0) };
        var cancel = new Button { Content = Loc.T("cancel"), Width = 90, IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(save); buttons.Children.Add(connect); buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        Content = panel;

        _proto.SelectionChanged += (_, _) =>
        {
            if (_port.Text is "21" or "22" or "") _port.Text = _proto.SelectedIndex == 0 ? "22" : "21";
        };
        _saved.SelectionChanged += (_, _) =>
        {
            if (_saved.SelectedIndex < 0) return;
            var c = _list[_saved.SelectedIndex];
            _proto.SelectedIndex = c.Protocol == "sftp" ? 0 : c.Protocol == "ftp" ? 1 : 2;
            _host.Text = c.Host; _port.Text = c.Port.ToString(); _user.Text = c.User; _key.Text = c.KeyFile; _cert.IsChecked = c.AcceptCert;
            _pass.Focus();
        };
        save.Click += (_, _) =>
        {
            var c = Build();
            if (c == null) return;
            c.Name = $"{c.User}@{c.Host}";
            _list.RemoveAll(x => x.Name == c.Name);
            _list.Add(c);
            Connections.Save(_list);
            _saved.ItemsSource = _list.Select(x => x.Name).ToList();
        };
        connect.Click += (_, _) => { _result = Build(); if (_result != null) DialogResult = true; };
        Loaded += (_, _) => _host.Focus();
    }

    private ConnInfo? Build()
    {
        if (string.IsNullOrWhiteSpace(_host.Text) || string.IsNullOrWhiteSpace(_user.Text)) return null;
        if (!int.TryParse(_port.Text, out int port) || port is < 1 or > 65535) return null;
        return new ConnInfo
        {
            Protocol = _proto.SelectedIndex == 0 ? "sftp" : _proto.SelectedIndex == 1 ? "ftp" : "ftps",
            Host = _host.Text.Trim(), Port = port, User = _user.Text.Trim(), Password = _pass.Password,
            KeyFile = _key.Text.Trim(), AcceptCert = _cert.IsChecked == true,
        };
    }

    public static ConnInfo? Ask(Window owner)
    {
        var w = new ConnectWindow(owner);
        return w.ShowDialog() == true ? w._result : null;
    }
}

// ======================= fereastra de transfer (cu Anulare) =======================

internal sealed class TransferWindow : Window
{
    private readonly TextBlock _text = new() { TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 0, 10) };
    private readonly CancellationTokenSource _cts = new();
    private bool _done;
    private Exception? _error;

    private TransferWindow(Window owner, string title, Action<Action<string>, CancellationToken> work)
    {
        Theme.Attach(this);
        Title = title; Owner = owner; Width = 460; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; FontFamily = owner.FontFamily;

        var bar = new ProgressBar { IsIndeterminate = true, Height = 8, Margin = new Thickness(0, 0, 0, 12) };
        var cancel = new Button { Content = Loc.T("cancel"), Width = 90, HorizontalAlignment = HorizontalAlignment.Right };
        cancel.Click += (_, _) => { _cts.Cancel(); cancel.IsEnabled = false; };
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(_text); panel.Children.Add(bar); panel.Children.Add(cancel);
        Content = panel;

        Closing += (_, e) => { if (!_done) { _cts.Cancel(); e.Cancel = true; } };
        Loaded += async (_, _) =>
        {
            try { await Task.Run(() => work(msg => Dispatcher.BeginInvoke(() => _text.Text = msg), _cts.Token)); }
            catch (Exception ex) { _error = ex; }
            _done = true;
            DialogResult = true;
        };
    }

    /// <summary>Rulează lucrarea pe un fir separat, cu fereastră modală. Întoarce eroarea (sau OperationCanceledException).</summary>
    public static Exception? Run(Window owner, string title, Action<Action<string>, CancellationToken> work)
    {
        var w = new TransferWindow(owner, title, work);
        w.ShowDialog();
        return w._error;
    }
}

// ======================= operații peste conexiune =======================

internal static class RemoteOps
{
    private static void ShowError(Window owner, Exception? ex)
    {
        if (ex == null || ex is OperationCanceledException) return;
        MessageBox.Show(owner, ex.Message, "Commander", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    private static bool Conflicts(Window owner, int count, out bool overwrite)
    {
        overwrite = true;
        if (count == 0) return true;
        var r = MessageBox.Show(owner, Loc.F("xferConflict", count), "Commander", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (r == MessageBoxResult.Cancel) return false;
        overwrite = r == MessageBoxResult.Yes;
        return true;
    }

    /// <summary>Calea locală pentru un nume venit de la server; refuză orice nu e un nume simplu de fișier.</summary>
    internal static string LocalPath(string dir, string name)
    {
        // \ / : explicit, ca regula să nu depindă de platformă; \\.\ = nume rezervat Windows (NUL, CON…), unde datele s-ar pierde
        if (name.Trim(' ', '.').Length == 0 || name.IndexOfAny(['\\', '/', ':']) >= 0
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || Path.GetFullPath(name).StartsWith(@"\\.\", StringComparison.Ordinal))
            throw new IOException(Loc.F("xferBadName", name));
        return Path.Combine(dir, name);
    }

    /// <summary>Întoarce căile urcate complet (fără nimic sărit); la eroare sau anulare, lista e goală.</summary>
    public static List<string> Upload(Window owner, IRemoteFs fs, IList<string> paths, string remoteDir)
    {
        HashSet<string> existing;
        try { existing = fs.List(remoteDir).Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase); }
        catch (Exception ex) { ShowError(owner, ex); return []; }
        int conflicts = paths.Count(p => existing.Contains(Path.GetFileName(p.TrimEnd('\\'))));
        if (!Conflicts(owner, conflicts, out bool overwrite)) return [];

        var done = new List<string>();
        var err = TransferWindow.Run(owner, Loc.T("xferUpload"), (report, ct) =>
        {
            foreach (var p in paths)
                if (UploadPath(fs, p, Posix.Combine(remoteDir, Path.GetFileName(p.TrimEnd('\\'))), overwrite, report, ct)) done.Add(p);
        });
        ShowError(owner, err);
        return err == null ? done : [];
    }

    /// <summary>Întoarce false dacă a sărit cel puțin un fișier (și din subfoldere).</summary>
    internal static bool UploadPath(IRemoteFs fs, string local, string remote, bool overwrite, Action<string> report, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (Directory.Exists(local))
        {
            bool complete = true;
            if (!fs.Exists(remote)) fs.MakeDir(remote);
            foreach (var e in Directory.EnumerateFileSystemEntries(local))
                complete &= UploadPath(fs, e, Posix.Combine(remote, Path.GetFileName(e)), overwrite, report, ct);
            return complete;
        }
        else
        {
            if (!overwrite && fs.Exists(remote)) return false;
            report(Path.GetFileName(local));
            fs.Upload(local, remote);
            return true;
        }
    }

    /// <summary>Întoarce elementele descărcate complet (fără nimic sărit); la eroare sau anulare, lista e goală.</summary>
    public static List<FileItem> Download(Window owner, IRemoteFs fs, IList<FileItem> items, string localDir)
    {
        int conflicts;
        try { conflicts = items.Select(i => LocalPath(localDir, i.FileName)).Count(p => File.Exists(p) || Directory.Exists(p)); }
        catch (Exception ex) { ShowError(owner, ex); return []; }
        if (!Conflicts(owner, conflicts, out bool overwrite)) return [];

        var done = new List<FileItem>();
        var err = TransferWindow.Run(owner, Loc.T("xferDownload"), (report, ct) =>
        {
            foreach (var it in items)
                if (DownloadPath(fs, it.FullName, it.IsDir, LocalPath(localDir, it.FileName), overwrite, report, ct)) done.Add(it);
        });
        ShowError(owner, err);
        return err == null ? done : [];
    }

    /// <summary>Întoarce false dacă a sărit cel puțin un fișier (și din subfoldere).</summary>
    internal static bool DownloadPath(IRemoteFs fs, string remote, bool isDir, string local, bool overwrite, Action<string> report, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (isDir)
        {
            bool complete = true;
            Directory.CreateDirectory(local);
            foreach (var e in fs.List(remote))
                complete &= DownloadPath(fs, Posix.Combine(remote, e.Name), e.IsDir, LocalPath(local, e.Name), overwrite, report, ct);
            return complete;
        }
        else
        {
            if (!overwrite && File.Exists(local)) return false;
            report(Posix.Leaf(remote));
            fs.Download(remote, local);
            return true;
        }
    }

    public static bool DeleteRemote(Window owner, IRemoteFs fs, IList<FileItem> items)
    {
        var err = TransferWindow.Run(owner, Loc.T("xferDelete"), (report, ct) =>
        {
            foreach (var it in items) DeleteRecursive(fs, it.FullName, it.IsDir, report, ct);
        });
        ShowError(owner, err);
        return err == null;
    }

    private static void DeleteRecursive(IRemoteFs fs, string path, bool isDir, Action<string> report, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (isDir)
        {
            foreach (var e in fs.List(path)) DeleteRecursive(fs, Posix.Combine(path, e.Name), e.IsDir, report, ct);
            report(Posix.Leaf(path));
            fs.DeleteEmptyDir(path);
        }
        else
        {
            report(Posix.Leaf(path));
            fs.DeleteFile(path);
        }
    }

    /// <summary>Descarcă fișierul într-un folder temporar și îl deschide (modificările NU se urcă înapoi).</summary>
    public static void OpenFile(Window owner, IRemoteFs fs, FileItem item, bool edit)
    {
        if (item.IsDir || item.IsParent) return;
        string dir = Path.Combine(Path.GetTempPath(), "Commander", "remote", Guid.NewGuid().ToString("N"));
        string local;
        try { local = LocalPath(dir, item.FileName); Directory.CreateDirectory(dir); }
        catch (Exception ex) { ShowError(owner, ex); return; }
        var err = TransferWindow.Run(owner, Loc.T("xferOpen"), (report, ct) =>
        {
            report(item.FileName);
            fs.Download(item.FullName, local);
        });
        if (err != null) { ShowError(owner, err); return; }
        try
        {
            if (edit) Process.Start(new ProcessStartInfo("notepad.exe", $"\"{local}\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo(local) { UseShellExecute = true });
        }
        catch (Exception ex) { ShowError(owner, ex); }
    }
}
