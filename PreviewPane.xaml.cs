using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Commander;

/// <summary>Previzualizare: imagini, text (primii 64 KB), dump hex pentru fișiere binare, info pentru foldere.</summary>
public partial class PreviewPane : UserControl
{
    private static readonly HashSet<string> ImageExts = new(StringComparer.OrdinalIgnoreCase)
        { "png", "jpg", "jpeg", "jfif", "bmp", "gif", "ico", "tif", "tiff", "wdp" };

    private int _ver;   // doar cea mai recentă cerere are voie să afișeze rezultatul

    public PreviewPane() => InitializeComponent();

    private void Reset()
    {
        Pic.Source = null; Pic.Visibility = Visibility.Collapsed;
        TextView.Text = ""; TextView.Visibility = Visibility.Collapsed;
        IconView.Visibility = Visibility.Collapsed;
        NameText.Text = ""; InfoText.Text = "";
    }

    private void ShowIcon(FileItem it, string msg)
    {
        BigIcon.Source = it.LargeIcon;
        MsgText.Text = msg;
        IconView.Visibility = Visibility.Visible;
    }

    public async void Show(FileItem? it)
    {
        int v = ++_ver;
        Reset();
        if (it == null || it.IsParent) return;
        NameText.Text = it.FileName;
        string date = it.Modified.ToString("dd.MM.yyyy HH:mm");

        if (it.IsDir)
        {
            InfoText.Text = Loc.T("prevFolder") + " · " + date;
            ShowIcon(it, "");
            int n = await Task.Run(() => CountEntries(it.FullName));
            if (v == _ver && n >= 0) MsgText.Text = Loc.F("prevItems", n >= 10000 ? "10000+" : n.ToString());
            return;
        }

        InfoText.Text = FileItem.FormatSize(it.Size) + " · " + date;
        try
        {
            if (ImageExts.Contains(it.Ext))
            {
                var (img, w, h) = await Task.Run(() => LoadImage(it.FullName));
                if (v != _ver) return;
                Pic.Source = img; Pic.Visibility = Visibility.Visible;
                InfoText.Text += $" · {w} × {h} px";
                return;
            }
            var (empty, text, note) = await Task.Run(() => ReadPreview(it.FullName));
            if (v != _ver) return;
            if (empty) { ShowIcon(it, Loc.T("prevEmpty")); return; }
            TextView.Text = text; TextView.Visibility = Visibility.Visible;
            if (note != null) InfoText.Text += " · " + note;
        }
        catch (Exception ex)
        {
            if (v == _ver) ShowIcon(it, ex.Message);
        }
    }

    private static int CountEntries(string path)
    {
        try { return Directory.EnumerateFileSystemEntries(path).Take(10000).Count(); }
        catch { return -1; }
    }

    private static (BitmapSource img, int w, int h) LoadImage(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var frame = BitmapFrame.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        int w = frame.PixelWidth, h = frame.PixelHeight;
        fs.Position = 0;
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.StreamSource = fs;
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        if (w > 1200) bmp.DecodePixelWidth = 1200;     // imaginile mari se decodează la dimensiune de ecran
        bmp.EndInit();
        bmp.Freeze();
        return (bmp, w, h);
    }

    private static (bool empty, string text, string? note) ReadPreview(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (fs.Length == 0) return (true, "", null);
        var buf = new byte[Math.Min(64 * 1024, fs.Length)];
        int n = 0, r;
        while (n < buf.Length && (r = fs.Read(buf, n, buf.Length - n)) > 0) n += r;
        bool truncated = fs.Length > n;

        bool utf16 = n >= 2 && ((buf[0] == 0xFF && buf[1] == 0xFE) || (buf[0] == 0xFE && buf[1] == 0xFF));
        bool binary = false;
        if (!utf16)
            for (int i = 0, lim = Math.Min(n, 8192); i < lim; i++)
                if (buf[i] == 0) { binary = true; break; }

        if (binary) return (false, Hex(buf, Math.Min(n, 1024)), Loc.T("prevHex"));

        using var ms = new MemoryStream(buf, 0, n);
        using var sr = new StreamReader(ms, Encoding.UTF8, true);
        string text = sr.ReadToEnd();
        if (text.Contains('\uFFFD')) text = Encoding.Latin1.GetString(buf, 0, n);   // fișier text în codare veche
        return (false, text, truncated ? Loc.T("prevTruncated") : null);
    }

    private static string Hex(byte[] b, int len)
    {
        var sb = new StringBuilder();
        for (int off = 0; off < len; off += 16)
        {
            sb.Append(off.ToString("X8")).Append("  ");
            for (int i = 0; i < 16; i++)
                sb.Append(off + i < len ? b[off + i].ToString("X2") + " " : "   ");
            sb.Append(' ');
            for (int i = 0; i < 16 && off + i < len; i++)
                sb.Append(b[off + i] is >= 32 and < 127 ? (char)b[off + i] : '.');
            sb.AppendLine();
        }
        return sb.ToString();
    }
}
