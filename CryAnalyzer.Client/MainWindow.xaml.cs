// MainWindow.xaml.cs
using System.Windows;
using CryAnalyzer.Client.ViewModels;

namespace CryAnalyzer.Client
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel vm;

        public MainWindow()
        {
            vm = new MainViewModel();
            DataContext = vm;
            InitializeComponent();

            this.Closed += (_, __) => vm.Dispose(); // ★ 終了時に停止
        }
    }
}
