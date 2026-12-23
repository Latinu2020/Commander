using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Commander;

/// <summary>Teme de culori. Stilurile din App.xaml folosesc DynamicResource, deci schimbarea e imediată.</summary>
public static class Theme
{
    private sealed record Palette(bool Dark, string Bg, string BgAlt, string Fg, string FgDim, string Line, string Accent,
                                  string SelBg, string SelFg, string SelInactive, string Hover, string BtnBg, string BtnHover, string InputBg);

    private static readonly Dictionary<string, Palette> Palettes = new()
    {
        ["light"] = new(false, "#FFFFFF", "#F3F3F3", "#1B1B1B", "#808080", "#D0D0D0", "#2B7CD3",
                        "#CCE4F7", "#000000", "#E4E4E4", "#E8F1FA", "#EDEDED", "#DCEBF8", "#FFFFFF"),
        ["dark"] = new(true, "#1E1E1E", "#2D2D30", "#D4D4D4", "#858585", "#3F3F46", "#3794FF",
                       "#094771", "#FFFFFF", "#37373D", "#2A2D2E", "#3A3A3D", "#4A4A50", "#252526"),
        ["nord"] = new(true, "#2E3440", "#3B4252", "#D8DEE9", "#8A93A6", "#4C566A", "#88C0D0",
                       "#4C566A", "#ECEFF4", "#434C5E", "#3B4252", "#434C5E", "#4C566A", "#3B4252"),
        ["nordnight"] = new(true, "#242933", "#2B313C", "#E5E9F0", "#7B88A1", "#3B4252", "#88C0D0",
                            "#394457", "#ECEFF4", "#2F3644", "#2E3440", "#2E3440", "#3B4252", "#1F232C"),
        ["tokyo"] = new(true, "#1A1B26", "#16161E", "#C0CAF5", "#565F89", "#292E42", "#7AA2F7",
                        "#33467C", "#FFFFFF", "#292E42", "#1F2335", "#24283B", "#2F344D", "#16161E"),
        ["maclight"] = new(false, "#FFFFFF", "#F2F2F4", "#1D1D1F", "#86868B", "#D2D2D7", "#007AFF",
                           "#0A64D6", "#FFFFFF", "#DCDCE0", "#EEF3FB", "#FFFFFF", "#EDEDF0", "#FFFFFF"),
        ["macdark"] = new(true, "#1E1E20", "#2C2C2E", "#E5E5E7", "#98989D", "#3A3A3C", "#0A84FF",
                          "#0A67D8", "#FFFFFF", "#404044", "#2A2A2D", "#3A3A3C", "#48484A", "#2A2A2C"),
        ["blue"] = new(true, "#0A1A7A", "#08135A", "#E6E6E6", "#8FA0E0", "#3A4CC0", "#FFD33D",
                       "#4FD1D9", "#000000", "#2B3FA8", "#1A2FA0", "#1A2FA0", "#2B40B8", "#08135A"),
    };

    public static readonly string[] Ids = { "light", "dark", "nord", "nordnight", "tokyo", "maclight", "macdark", "blue" };
    public static string Current { get; private set; } = "light";
    public static event Action? Changed;

    public static void Apply(string id)
    {
        if (!Palettes.TryGetValue(id, out var p)) { id = "light"; p = Palettes[id]; }
        Current = id;
        var r = Application.Current.Resources;
        void Set(string key, string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            r[key] = b;
        }
        Set("Bg", p.Bg); Set("BgAlt", p.BgAlt); Set("Fg", p.Fg); Set("FgDim", p.FgDim); Set("Line", p.Line);
        Set("Accent", p.Accent); Set("SelBg", p.SelBg); Set("SelFg", p.SelFg); Set("SelInactive", p.SelInactive);
        Set("Hover", p.Hover); Set("BtnBg", p.BtnBg); Set("BtnHover", p.BtnHover); Set("InputBg", p.InputBg);
        Changed?.Invoke();
    }

    /// <summary>Aplică culorile temei pe o fereastră (fundal, text, bara de titlu închisă).</summary>
    public static void Attach(Window w)
    {
        w.SetResourceReference(Window.BackgroundProperty, "Bg");
        w.SetResourceReference(Window.ForegroundProperty, "Fg");
        void Title() => SetTitleBar(w);
        w.SourceInitialized += (_, _) => Title();
        Changed += Title;
        w.Closed += (_, _) => Changed -= Title;
    }

    private static void SetTitleBar(Window w)
    {
        var h = new WindowInteropHelper(w).Handle;
        if (h == IntPtr.Zero) return;
        int dark = Palettes[Current].Dark ? 1 : 0;
        DwmSetWindowAttribute(h, 20, ref dark, sizeof(int));   // DWMWA_USE_IMMERSIVE_DARK_MODE
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
}
