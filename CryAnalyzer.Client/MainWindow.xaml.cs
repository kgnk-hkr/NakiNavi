using System.IO;
using System.Text.Json;
using System.Windows;
using CryAnalyzer.Client.Data;
using CryAnalyzer.Client.ViewModels;

namespace CryAnalyzer.Client;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // 設定読み込み
        var cfgPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        var dbPath = "cryanalyzer.db";
        if (File.Exists(cfgPath))
        {
            using var s = File.OpenRead(cfgPath);
            using var doc = JsonDocument.Parse(s);
            dbPath = doc.RootElement.GetProperty("DatabasePath").GetString() ?? dbPath;
        }

        AppDb.Init(dbPath);
        DataContext = new MainViewModel();
    }
}