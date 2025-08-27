// ViewModels/MainViewModel.cs（差分：自動開始＋IDisposable）
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.IO;
using CryAnalyzer.Client.Models;
using CryAnalyzer.Client.Services;
using CryAnalyzer.Client.Data;

namespace CryAnalyzer.Client.ViewModels
{
    public partial class MainViewModel : ObservableObject, IDisposable
    {
        public ObservableCollection<CryEvent> Events { get; } = new();
        public ObservableCollection<string> Causes { get; } = new() { "ミルク", "眠い", "おむつ" };

        [ObservableProperty] private string status = "起動中…";
        [ObservableProperty] private string? selectedCause;

        private CryDetector? detector;

        public string StateText =>
            (Status?.StartsWith("監視中") == true) ? "状態：監視中" :
            (Events.Count > 0 ? "状態：記録あり" : "状態：良し");

        public string LatestPrediction =>
            (Events.Count == 0) ? "-" : (Events[^1].PredictedCause ?? "-");

        public MainViewModel()
        {
            // ★ アプリ起動と同時に監視開始
            StartMonitoring();
        }

        private void StartMonitoring()
        {
            detector = new CryDetector(
                deviceNumber: 0,
                rmsStartThresholdInt16: 1200,
                rmsStopThresholdInt16: 900,
                consecutiveStartFrames: 3,
                consecutiveStopFrames: 2,
                minDurationSec: 0.20,
                maxDurationSec: 8.0,
                enableSpectrumCheck: false,
                bufferMs: 60
            );
            detector.CryDetected += OnCryDetected;
            detector.Start();
            Status = "監視中（マイク）";
            OnPropertyChanged(nameof(StateText));
        }

        private void StopMonitoring()
        {
            detector?.Stop();
            detector?.Dispose();
            detector = null;
            Status = "停止";
            OnPropertyChanged(nameof(StateText));
        }

        private void OnCryDetected(DateTime start, DateTime end, float[] samples)
        {
            try
            {
                string audioFolder = Path.Combine(System.AppContext.BaseDirectory, "Data", "audio");
                string specFolder  = Path.Combine(System.AppContext.BaseDirectory, "Data", "spec");

                string wavPath = AudioSaver.SaveWav(samples, 16000, audioFolder);
                string specPath = "";
                if (!wavPath.StartsWith("ERROR"))
                {
                    try { specPath = SpectrogramGenerator.SaveMelSpectrogram(wavPath, specFolder); }
                    catch (Exception ex) { Status = "Spec failed: " + ex.Message; }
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
                App.Current.Dispatcher.Invoke(() =>
                {
                    Events.Add(ev);
                    OnPropertyChanged(nameof(LatestPrediction));
                    OnPropertyChanged(nameof(StateText));
                });

                Status = specPath != "" ? $"Saved Spec: {specPath}" : $"Saved Wav: {wavPath}";
            }
            catch (Exception ex)
            {
                Status = "OnCryDetected error: " + ex.Message;
            }
        }

        [RelayCommand]
        private void SaveLabel()
        {
            if (Events.Count == 0 || string.IsNullOrWhiteSpace(SelectedCause))
            {
                Status = "ラベル対象がありません";
                return;
            }

            var ev = Events[^1];
            ev.LabeledCause = SelectedCause;

            try
            {
                AppDb.InsertEvent(ev);
                Status = $"ラベル保存：{SelectedCause}";
            }
            catch (Exception ex)
            {
                Status = "ラベル保存エラー: " + ex.Message;
            }
        }

        public void Dispose() => StopMonitoring();
    }
}
