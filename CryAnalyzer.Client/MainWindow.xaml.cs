using System.Windows;
using CryAnalyzer.Client.ViewModels;

namespace CryAnalyzer.Client
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            // 先に DataContext を入れると初回表示からバインディングが効きます
            DataContext = new MainViewModel();
            InitializeComponent();
        }
    }
}
