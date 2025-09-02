// MainWindow.xaml.cs
using System.Windows;
using CryAnalyzer.Client.ViewModels;

namespace CryAnalyzer.Client
{
    public partial class MainWindow : Window
    {
        private MainViewModel? vm;

        public MainWindow()
        {
            InitializeComponent();          // 先にUI
            vm = new MainViewModel();       // 次にVMを生成
            DataContext = vm;

            this.Closed += (_, __) => vm?.Dispose();
        }

    }

}
