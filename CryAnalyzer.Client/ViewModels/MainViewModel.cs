using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using CryAnalyzer.Client.Models;

namespace CryAnalyzer.Client.ViewModels;

public partial class MainViewModel : ObservableObject
{
    public ObservableCollection<CryEvent> Events { get; } = new();

    [ObservableProperty] private string status = "Idle";

    [RelayCommand]
    private void Start() => Status = "Recording (stub in P0)";

    [RelayCommand]
    private void Stop() => Status = "Stopped";
}
