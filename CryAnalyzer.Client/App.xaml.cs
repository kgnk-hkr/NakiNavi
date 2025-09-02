// App.xaml.cs
using System.Windows;

namespace CryAnalyzer.Client
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // どこで例外が出ても必ず表示して止めない
            this.DispatcherUnhandledException += (s, ev) =>
            {
                MessageBox.Show(ev.Exception.ToString(), "Unhandled UI Exception");
                ev.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, ev) =>
            {
                MessageBox.Show(ev.ExceptionObject?.ToString() ?? "Unknown", "Unhandled Non-UI Exception");
            };
            base.OnStartup(e);
        }
    }
}
