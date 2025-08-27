// File: CryAnalyzer.Client/ViewModels/MainViewModel.cs
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;
using CryAnalyzer.Client.Models;
using CryAnalyzer.Client.Services;
using CryAnalyzer.Client.Data;
using System;
using System.IO;

namespace CryAnalyzer.Client.ViewModels;

public partial class MainViewModel : ObservableObject
{
    public ObservableCollection<CryEvent> Events { get; } = new();

    [ObservableProperty] private string status = "Idle";
    private CryDetector? detector;

    [RelayCommand]
    private void Start()
    {
        detector = new CryDetector(
            rmsStartThresholdInt16: 1400,
            rmsStopThresholdInt16: 1000,
            enableSpectrumCheck: false // まずは必ず検出→保存できる状態に
        );
        detector.CryDetected += OnCryDetected;
        detector.Start();
        Status = "Recording…";
    }

    [RelayCommand]
    private void Stop()
    {
        detector?.Stop();
        detector?.Dispose();
        Status = "Stopped";
    }

    private void OnCryDetected(DateTime start, DateTime end, float[] samples)
    {
        string audioFolder = Path.Combine(AppContext.BaseDirectory, "Data", "audio");
        string result = AudioSaver.SaveWav(samples, 16000, audioFolder);

        // 失敗時もわかるようにステータスに出す
        Status = (result.StartsWith("ERROR:"))
            ? $"Save failed: {result}"
            : $"Saved: {result}";

        var ev = new CryEvent
        {
            StartUtc = start,
            EndUtc = end,
            PredictedCause = "Unknown",
            AudioPath = result.StartsWith("ERROR:") ? "" : result
        };

        AppDb.InsertEvent(ev);
        App.Current.Dispatcher.Invoke(() => Events.Add(ev));
    }
}
