using System.IO;
using System.Windows;
using CryAnalyzer.Client.Data;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var baseDir = System.AppContext.BaseDirectory;
        AppDb.Init(Path.Combine(baseDir, "cryanalyzer.db"));
    }
}
