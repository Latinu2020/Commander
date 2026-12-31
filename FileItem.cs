using System.IO;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Commander;

/// <summary>Un rând din lista de fișiere (fișier, folder sau intrarea "..").</summary>
public sealed class FileItem : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    public long? FolderSize { get; private set; }
    public bool Calculating { get; private set; }

    /// <summary>Mărimea unui folder, calculată la cerere (Space).</summary>
    public void SetFolderSize(long? size, bool calculating)
    {
        FolderSize = size; Calculating = calculating;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SizeText)));
    }

    private bool _marked;
    /// <summary>Marcat pentru operații (F5, F6, F8...); independent de cursor.</summary>
    public bool Marked
    {
        get => _marked;
        set { if (_marked == value) return; _marked = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Marked))); }
    }

    public string Name { get; }          // nume afișat (fără extensie pentru fișiere)
    public string FileName { get; }      // nume complet cu extensie
    public string FullName { get; }
    public string Ext { get; }
    public bool IsDir { get; }
    public bool IsParent { get; }
    public bool IsHidden { get; }
    public long Size { get; }
    public DateTime Modified { get; }

    public string SizeText => IsParent ? "" : IsDir ? (Calculating ? "…" : FolderSize is long s ? FormatSize(s) : "<DIR>") : FormatSize(Size);
    public string DateText => IsParent ? "" : Modified.ToString("dd.MM.yyyy HH:mm");
    public ImageSource? Icon => IconCache.Get(this, false);   // citit doar pentru rândurile vizibile
    public ImageSource? LargeIcon => IconCache.Get(this, true);

    public FileItem(FileSystemInfo info)
    {
        FileName = info.Name;
        FullName = info.FullName;
        IsDir = info is DirectoryInfo;
        IsHidden = (info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0;
        Modified = info.LastWriteTime;
        if (info is FileInfo fi)
        {
            Size = fi.Length;
            var ext = Path.GetExtension(FileName);
            var name = Path.GetFileNameWithoutExtension(FileName);
            if (name.Length == 0) { name = FileName; ext = ""; }
            Name = name;
            Ext = ext.TrimStart('.');
        }
        else { Name = FileName; Ext = ""; }
    }

    private FileItem(string dir, RemoteEntry e)
    {
        FileName = e.Name;
        FullName = Posix.Combine(dir, e.Name);
        IsDir = e.IsDir;
        Modified = e.Modified;
        IsHidden = e.Name.StartsWith('.');
        if (!e.IsDir)
        {
            Size = e.Size;
            var ext = Path.GetExtension(e.Name);
            var name = Path.GetFileNameWithoutExtension(e.Name);
            if (name.Length == 0) { name = e.Name; ext = ""; }
            Name = name; Ext = ext.TrimStart('.');
        }
        else { Name = e.Name; Ext = ""; }
    }

    public static FileItem FromRemote(string dir, RemoteEntry e) => new(dir, e);

    private FileItem(string parentPath)
    {
        Name = FileName = "..";
        FullName = parentPath;
        Ext = "";
        IsDir = IsParent = true;
    }

    public static FileItem Parent(string parentPath) => new(parentPath);

    public static string FormatSize(long b)
    {
        if (b < 1024) return b + " B";
        double v = b; string[] u = { "KB", "MB", "GB", "TB" }; int i = -1;
        do { v /= 1024; i++; } while (v >= 1024 && i < u.Length - 1);
        return v.ToString(v < 10 ? "0.##" : v < 100 ? "0.#" : "0") + " " + u[i];
    }
}

/// <summary>Iconițele sistemului Windows, cache pe extensie (rapid, fără acces la disc).</summary>
internal static class IconCache
{
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? Get(FileItem item, bool large)
    {
        string key = (large ? "L" : "S") + (item.IsDir ? "<dir>" : "." + item.Ext);
        if (Cache.TryGetValue(key, out var img)) return img;
        img = Load(item.IsDir, "." + item.Ext, large);
        Cache[key] = img;
        return img;
    }

    private static ImageSource? Load(bool dir, string ext, bool large)
    {
        var info = new SHFILEINFO();
        const uint ICON = 0x100, SMALL = 0x1, USEATTR = 0x10;
        IntPtr r = SHGetFileInfo(dir ? "folder" : "file" + ext, dir ? 0x10u : 0x80u, ref info,
                                 (uint)Marshal.SizeOf<SHFILEINFO>(), ICON | (large ? 0u : SMALL) | USEATTR);
        if (r == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
        try
        {
            var bmp = Imaging.CreateBitmapSourceFromHIcon(info.hIcon, Int32Rect.Empty,
                                                          BitmapSizeOptions.FromEmptyOptions());
            bmp.Freeze();
            return bmp;
        }
        finally { DestroyIcon(info.hIcon); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon; public int iIcon; public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attrs, ref SHFILEINFO psfi, uint cb, uint flags);

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);
}

/// <summary>Sortare "naturală" ca în Explorer (file2 înainte de file10).</summary>
internal sealed class NaturalComparer : IComparer<string>
{
    public static readonly NaturalComparer Instance = new();
    public int Compare(string? a, string? b) => StrCmpLogicalW(a ?? "", b ?? "");
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int StrCmpLogicalW(string a, string b);
}
