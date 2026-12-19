using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Commander;

/// <summary>Meniul complet din Explorer (cu 7-Zip, Git, „Trimite la" etc.) pentru fișierele selectate.</summary>
internal static class ShellMenu
{
    [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellFolder
    {
        void ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string name, out uint eaten, out IntPtr pidl, ref uint attrs);
        void EnumObjects(IntPtr hwnd, int flags, out IntPtr enumIdList);
        void BindToObject(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        void BindToStorage(IntPtr pidl, IntPtr pbc, ref Guid riid, out IntPtr ppv);
        [PreserveSig] int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);
        void CreateViewObject(IntPtr hwnd, ref Guid riid, out IntPtr ppv);
        void GetAttributesOf(uint cidl, IntPtr apidl, ref uint attrs);
        [PreserveSig] int GetUIObjectOf(IntPtr hwnd, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref Guid riid, IntPtr reserved, out IntPtr ppv);
    }

    [ComImport, Guid("000214E4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint idFirst, uint idLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint type, IntPtr reserved, IntPtr name, uint cch);
    }

    [ComImport, Guid("000214F4-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu2
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint idFirst, uint idLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint type, IntPtr reserved, IntPtr name, uint cch);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wParam, IntPtr lParam);
    }

    [ComImport, Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IContextMenu3
    {
        [PreserveSig] int QueryContextMenu(IntPtr hmenu, uint index, uint idFirst, uint idLast, uint flags);
        [PreserveSig] int InvokeCommand(ref CMINVOKECOMMANDINFOEX info);
        [PreserveSig] int GetCommandString(UIntPtr idCmd, uint type, IntPtr reserved, IntPtr name, uint cch);
        [PreserveSig] int HandleMenuMsg(uint msg, IntPtr wParam, IntPtr lParam);
        [PreserveSig] int HandleMenuMsg2(uint msg, IntPtr wParam, IntPtr lParam, out IntPtr result);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CMINVOKECOMMANDINFOEX
    {
        public int cbSize, fMask;
        public IntPtr hwnd, lpVerb, lpParameters, lpDirectory;
        public int nShow, dwHotKey;
        public IntPtr hIcon, lpTitle, lpVerbW, lpParametersW, lpDirectoryW, lpTitleW;
        public int ptX, ptY;
    }

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    private const uint CMF_NORMAL = 0, CMF_EXTENDEDVERBS = 0x100, TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 2;
    private const int CMIC_MASK_UNICODE = 0x4000, CMIC_MASK_PTINVOKE = 0x20000000, SW_SHOWNORMAL = 1;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(string name, IntPtr bc, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
    [DllImport("shell32.dll")]
    private static extern int SHBindToParent(IntPtr pidl, ref Guid riid, out IntPtr ppv, out IntPtr ppidlLast);
    [DllImport("shell32.dll")] private static extern void ILFree(IntPtr pidl);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr h);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hmenu, uint flags, int x, int y, IntPtr hwnd, IntPtr tpm);

    /// <summary>Afișează meniul Windows la poziția cursorului. Toate căile trebuie să fie în același folder.</summary>
    public static void Show(Window owner, IList<string> paths, bool extended)
    {
        if (paths.Count == 0) return;
        var hwnd = new WindowInteropHelper(owner).Handle;
        var full = new List<IntPtr>();       // pidl-uri absolute (de eliberat)
        var child = new List<IntPtr>();      // pidl-uri relative la folderul părinte (nu se eliberează separat)
        IShellFolder? folder = null;
        IntPtr hmenu = IntPtr.Zero;
        try
        {
            var iidFolder = typeof(IShellFolder).GUID;
            foreach (var p in paths)
            {
                if (SHParseDisplayName(p, IntPtr.Zero, out var pidl, 0, out _) != 0) continue;
                full.Add(pidl);
                if (SHBindToParent(pidl, ref iidFolder, out var pf, out var last) != 0) continue;
                var f = (IShellFolder)Marshal.GetObjectForIUnknown(pf);
                Marshal.Release(pf);
                folder ??= f;
                child.Add(last);
            }
            if (folder == null || child.Count == 0) return;

            var iidMenu = typeof(IContextMenu).GUID;
            if (folder.GetUIObjectOf(hwnd, (uint)child.Count, child.ToArray(), ref iidMenu, IntPtr.Zero, out var pcm) != 0) return;
            var cm = (IContextMenu)Marshal.GetObjectForIUnknown(pcm);
            Marshal.Release(pcm);
            var cm2 = cm as IContextMenu2;
            var cm3 = cm as IContextMenu3;

            hmenu = CreatePopupMenu();
            if (cm.QueryContextMenu(hmenu, 0, 1, 0x7FFF, extended ? CMF_EXTENDEDVERBS : CMF_NORMAL) < 0) return;

            // submeniurile („Trimite la", „Deschide cu") se desenează prin mesaje către fereastra care deține meniul
            var src = HwndSource.FromHwnd(hwnd);
            HwndSourceHook hook = (IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
            {
                if (msg is 0x117 or 0x2B or 0x2C or 0x120)
                {
                    if (cm3 != null)
                    {
                        if (cm3.HandleMenuMsg2((uint)msg, w, l, out var res) == 0) { handled = true; return res; }
                    }
                    else if (cm2 != null && msg != 0x120)
                    {
                        if (cm2.HandleMenuMsg((uint)msg, w, l) == 0) { handled = true; return msg == 0x117 ? IntPtr.Zero : (IntPtr)1; }
                    }
                }
                return IntPtr.Zero;
            };
            src?.AddHook(hook);

            GetCursorPos(out var pt);
            uint cmd;
            try { cmd = TrackPopupMenuEx(hmenu, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt.X, pt.Y, hwnd, IntPtr.Zero); }
            finally { src?.RemoveHook(hook); }
            if (cmd == 0) return;

            var info = new CMINVOKECOMMANDINFOEX
            {
                cbSize = Marshal.SizeOf<CMINVOKECOMMANDINFOEX>(),
                fMask = CMIC_MASK_UNICODE | CMIC_MASK_PTINVOKE,
                hwnd = hwnd,
                lpVerb = (IntPtr)(cmd - 1),
                lpVerbW = (IntPtr)(cmd - 1),
                nShow = SW_SHOWNORMAL,
                ptX = pt.X, ptY = pt.Y,
            };
            cm.InvokeCommand(ref info);
        }
        finally
        {
            if (hmenu != IntPtr.Zero) DestroyMenu(hmenu);
            foreach (var p in full) ILFree(p);
        }
    }
}
