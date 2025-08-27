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
            deviceNumber: 0,               // 後述の手順で合わなければ変えます
            rmsStartThresholdInt16: 800,   // ←下げる（まず鳴らす）
            rmsStopThresholdInt16: 600,    // ←下げる
            consecutiveStartFrames: 2,     // ←短くする
            consecutiveStopFrames: 2,      // ←短くする
            minDurationSec: 0.20,          // ←短くする
            maxDurationSec: 8.0,
            enableSpectrumCheck: false,    // ←オフ（まず確実に検出）
            bufferMs: 60                   // ←やや短め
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
        string wavPath = AudioSaver.SaveWav(samples, 16000, audioFolder);
        string specFolder = Path.Combine(AppContext.BaseDirectory, "Data", "spec");
        string specPath = SpectrogramGenerator.SaveMelSpectrogram(wavPath, specFolder);

        if (!wavPath.StartsWith("ERROR"))
        {
            try
            {
                specPath = SpectrogramGenerator.SaveMelSpectrogram(wavPath, specFolder);
            }
            catch (Exception ex)
            {
                Status = "Spec failed: " + ex.Message;
            }
        }

        var ev = new CryEvent
        {
            StartUtc = start,
            EndUtc = end,
            PredictedCause = "Unknown",
            AudioPath = wavPath.StartsWith("ERROR") ? "" : wavPath,
            SpecImagePath = specPath
        };

        AppDb.InsertEvent(ev);
        App.Current.Dispatcher.Invoke(() => Events.Add(ev));

        Status = specPath != "" ? $"Saved Spec: {specPath}" : $"Saved Wav only: {wavPath}";
    }
}
