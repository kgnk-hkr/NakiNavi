using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using CryAnalyzer.Client.Models;
using CryAnalyzer.Client.Services;
using System;

namespace CryAnalyzer.Client.ViewModels;

public partial class MainViewModel : ObservableObject
{
    public ObservableCollection<CryEvent> Events { get; } = new();

    [ObservableProperty] private string status = "Idle";
    private CryDetector? detector;

    [RelayCommand]
    private void Start()
    {
        detector = new CryDetector();
        detector.CryDetected += OnCryDetected;
        detector.Start();
        Status = "Recording";
    }

    [RelayCommand]
    private void Stop()
    {
        detector?.Stop();
        detector?.Dispose();
        Status = "Stopped";
    }

    private void OnCryDetected(DateTime start, DateTime end)
    {
        App.Current.Dispatcher.Invoke(() =>
        {
            Events.Add(new CryEvent
            {
                StartUtc = start,
                EndUtc = end,
                PredictedCause = "Unknown"
            });
        });
    }
}
