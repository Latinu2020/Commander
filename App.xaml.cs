using System.Windows;

namespace Commander;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // limba și tema salvate (liniile 3 și 4 din fișierul de stare), aplicate înainte de a apărea fereastra
        try
        {
            var lines = System.IO.File.ReadAllLines(Commander.MainWindow.StateFile);
            if (lines.Length >= 3) Loc.SetLanguage(lines[2]);
            if (lines.Length >= 4) Theme.Apply(lines[3]); else Theme.Apply("light");
        }
        catch { Theme.Apply("light"); }
        base.OnStartup(e);
    }
}
