using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.IO;
using CryAnalyzer.Client.Models;
using CryAnalyzer.Client.Services;
using CryAnalyzer.Client.Data;
using System.Windows.Data; 

namespace CryAnalyzer.Client.ViewModels
{
    public partial class MainViewModel : ObservableObject, IDisposable
    {
        public ObservableCollection<CryEvent> Events { get; } = new();
        public ObservableCollection<string> Causes { get; } = new() { "ミルク", "眠い", "おむつ" };

        // 追加: 選択中イベント
        public CryEvent? SelectedEvent { get; set; }

        [ObservableProperty] private string status = "起動中…";
        [ObservableProperty] private string? selectedCause;

        private CryDetector? detector;

        public string StateText => "状態：" + Status;

        public string LatestPrediction =>
            (Events.Count == 0) ? "-" : (Events[^1].PredictedCause ?? "-");

        public MainViewModel()
        {
            StartMonitoring();
        }

        private void StartMonitoring()
        {
            try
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

                // ★ 追加: 泣き始め/泣き終わりイベントの購読
                detector.CryStarted += () =>
                {
                    App.Current.Dispatcher.Invoke(() =>
                    {
                        Status = "泣いてます";
                        OnPropertyChanged(nameof(StateText));
                    });
                };

                detector.CryEnded += () =>
                {
                    App.Current.Dispatcher.Invoke(() =>
                    {
                        Status = "監視中（マイク）";
                        OnPropertyChanged(nameof(StateText));
                    });
                };

                detector.Start();
                Status = "監視中（マイク）";
                OnPropertyChanged(nameof(StateText));
            }
            catch (Exception ex)
            {
                Status = "監視開始エラー: " + ex.Message;
                OnPropertyChanged(nameof(StateText));
            }
        }

        private void OnCryDetected(DateTime start, DateTime end, float[] samples)
        {
            try
            {
                string audioFolder = Path.Combine(System.AppContext.BaseDirectory, "Data", "audio");
                string specFolder = Path.Combine(System.AppContext.BaseDirectory, "Data", "spec");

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
                    SelectedEvent = ev;               // ★ 直近をデフォルト選択
                    OnPropertyChanged(nameof(SelectedEvent));
                    OnPropertyChanged(nameof(LatestPrediction));
                });

                Status = specPath != "" ? $"Spec保存: {specPath}" : $"Wav保存: {wavPath}";
            }
            catch (Exception ex)
            {
                Status = "OnCryDetected error: " + ex.Message;
            }
        }

        [RelayCommand]
        private void SaveLabel()
        {
            if (SelectedEvent is null || string.IsNullOrWhiteSpace(SelectedCause))
            {
                Status = "ラベル対象を選択してください";
                return;
            }

            SelectedEvent.LabeledCause = SelectedCause;

            try
            {
                AppDb.InsertEvent(SelectedEvent);
                Status = $"ラベル保存：{SelectedCause}";
                System.Windows.Data.CollectionViewSource.GetDefaultView(Events).Refresh();
            }
            catch (Exception ex)
            {
                Status = "ラベル保存エラー: " + ex.Message;
            }
        }

        public void Dispose()
        {
            detector?.Stop();
            detector?.Dispose();
        }
    }
}
