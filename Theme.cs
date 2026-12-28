using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Commander;

/// <summary>Teme de culori. Stilurile din App.xaml folosesc DynamicResource, deci schimbarea e imediată.</summary>
public static class Theme
{
    private sealed record Palette(bool Dark, string Bg, string BgAlt, string Fg, string FgDim, string Line, string Accent,
                                  string SelBg, string SelFg, string SelInactive, string Hover, string BtnBg, string BtnHover, string InputBg, string Mark);

    private static readonly Dictionary<string, Palette> Palettes = new()
    {
        ["light"] = new(false, "#FFFFFF", "#F4F6F8", "#1B1F24", "#5C6570", "#D5DAE0", "#1F6FC4",
                        "#CCE4F7", "#000000", "#E4E4E4", "#E8F1FA", "#EDEDED", "#DCEBF8", "#FFFFFF", "#C4262E"),
        ["dark"] = new(true, "#1E1E1E", "#2D2D30", "#D4D4D4", "#9A9A9A", "#3F3F46", "#3794FF",
                       "#094771", "#FFFFFF", "#37373D", "#2A2D2E", "#3A3A3D", "#4A4A50", "#252526", "#FF8A80"),
        ["nord"] = new(true, "#2E3440", "#3B4252", "#D8DEE9", "#A3ACBE", "#4C566A", "#88C0D0",
                       "#4C566A", "#ECEFF4", "#434C5E", "#3B4252", "#434C5E", "#4C566A", "#3B4252", "#EBCB8B"),
        ["nordnight"] = new(true, "#242933", "#2B313C", "#E5E9F0", "#94A0B8", "#3B4252", "#88C0D0",
                            "#394457", "#ECEFF4", "#2F3644", "#2E3440", "#2E3440", "#3B4252", "#1F232C", "#EBCB8B"),
        ["tokyo"] = new(true, "#1A1B26", "#16161E", "#C0CAF5", "#828BB8", "#292E42", "#7AA2F7",
                        "#33467C", "#FFFFFF", "#292E42", "#1F2335", "#24283B", "#2F344D", "#16161E", "#FF9E64"),
        ["maclight"] = new(false, "#FFFFFF", "#F2F2F4", "#1D1D1F", "#68686D", "#D2D2D7", "#007AFF",
                           "#0A64D6", "#FFFFFF", "#DCDCE0", "#EEF3FB", "#FFFFFF", "#EDEDF0", "#FFFFFF", "#C9184A"),
        ["macdark"] = new(true, "#1E1E20", "#2C2C2E", "#E5E5E7", "#98989D", "#3A3A3C", "#0A84FF",
                          "#0A67D8", "#FFFFFF", "#404044", "#2A2A2D", "#3A3A3C", "#48484A", "#2A2A2C", "#FF9F43"),
        ["blue"] = new(true, "#0A1A7A", "#08135A", "#E6E6E6", "#8FA0E0", "#3A4CC0", "#FFD33D",
                       "#4FD1D9", "#000000", "#2B3FA8", "#1A2FA0", "#1A2FA0", "#2B40B8", "#08135A", "#FFFF55"),
    };

    public static readonly string[] Ids = { "light", "dark", "nord", "nordnight", "tokyo", "maclight", "macdark", "blue" };
    public static string Current { get; private set; } = "light";
    public static event Action? Changed;

    public static void Apply(string id)
    {
        if (!Palettes.TryGetValue(id, out var p)) { id = "light"; p = Palettes[id]; }
        Current = id;
        var r = Application.Current.Resources;
        void Set(string key, string hex, double opacity = 1)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };
            b.Freeze();
            r[key] = b;
        }
        Set("Bg", p.Bg); Set("BgAlt", p.BgAlt); Set("Fg", p.Fg); Set("FgDim", p.FgDim); Set("Line", p.Line);
        Set("Accent", p.Accent); Set("SelBg", p.SelBg); Set("SelFg", p.SelFg); Set("SelInactive", p.SelInactive);
        Set("Hover", p.Hover); Set("BtnBg", p.BtnBg); Set("BtnHover", p.BtnHover); Set("InputBg", p.InputBg);
        Set("Mark", p.Mark); Set("MarkBg", p.Mark, 0.13);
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
