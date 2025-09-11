using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;
using CryAnalyzer.Client.Models;
using CryAnalyzer.Client.Services;
using CryAnalyzer.Client.Data;
using System.Linq;

namespace CryAnalyzer.Client.ViewModels
{
    public partial class MainViewModel : ObservableObject, IDisposable
    {
        // ====== コレクション / バインディング ======
        public ObservableCollection<CryEvent> Events { get; } = new();
        public ObservableCollection<string> Causes { get; } = new() { "ミルク", "眠い", "その他", "NotCry" };

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(LatestPrediction))]
        private string status = "起動中…";
        [ObservableProperty] private string? selectedCause;
        [ObservableProperty] private CryEvent? selectedEvent;
        [ObservableProperty] private bool isTraining;
        [ObservableProperty] private string currentPage = "Home";

        // ★ 泣き間フラグ（画像/予測の出し分けに使用）
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(LatestPrediction))]
        private bool isCrying;

        [RelayCommand] private void GoHome() => CurrentPage = "Home";
        [RelayCommand] private void GoLog() => CurrentPage = "Log";
        [RelayCommand] private void GoSettings() => CurrentPage = "Settings";

        public string StateText => "状態：" + Status;
        // 見守り中（= IsCrying == false）は空欄、泣き中のみ最新予測を表示
        public string LatestPrediction =>
            (!IsCrying || Events.Count == 0)
                ? ""
                : (Events[^1].PredictedCause ?? "");

        // ====== 検知器 / 予測器 ======
        private CryDetector? detector;
        private AzureSpecPredictor? predictor; // ★ Azure Custom Vision クライアント
        private AzureSpecTrainer? trainer;     // ★ 学習側

        public MainViewModel()
        {
            InitPredictor();   // 予測器の初期化（環境変数から読む）
            InitTrainer();     // 学習側の初期化
            StartMonitoring(); // 見守り（録音検知）を開始
        }

        // ---------------- 予測器の初期化 ----------------
        private void InitPredictor()
        {
            try
            {
                var predKey = Environment.GetEnvironmentVariable("CV_PRED_KEY") ?? "";
                var endpoint = Environment.GetEnvironmentVariable("CV_PRED_ENDPOINT") ?? "";
                var projId = Environment.GetEnvironmentVariable("CV_PROJECT_ID") ?? "";
                var pubName = Environment.GetEnvironmentVariable("CV_PUBLISHED_NAME") ?? "";

                // 画面に状況を出す（キーは頭4桁だけ）
                string keyHead = predKey.Length >= 4 ? predKey[..4] : "(none)";
                Status = $"予測器: 読み込み中 endpoint={endpoint} project={projId} model={pubName} key={keyHead}***";
                OnPropertyChanged(nameof(StateText));

                if (!string.IsNullOrWhiteSpace(predKey) &&
                    !string.IsNullOrWhiteSpace(endpoint) &&
                    !string.IsNullOrWhiteSpace(projId) &&
                    !string.IsNullOrWhiteSpace(pubName))
                {
                    predictor = new AzureSpecPredictor(predKey, endpoint, projId, pubName);
                    Status = "予測器: 準備OK";
                }
                else
                {
                    predictor = null;
                    Status = "予測器: 未設定（CV_* 環境変数を確認）";
                }
                OnPropertyChanged(nameof(StateText));
            }
            catch (Exception ex)
            {
                predictor = null;
                Status = "予測器初期化エラー: " + ex.Message;
                OnPropertyChanged(nameof(StateText));
            }
        }

        // ---------------- 見守り開始（自動） ----------------
        private void StartMonitoring()
        {
            try
            {
                detector = new CryDetector(
                    deviceNumber: 0,
                    rmsStartThresholdInt16: 1200,
                    rmsStopThresholdInt16: 900,
                    consecutiveStartFrames: 2,
                    consecutiveStopFrames: 2,
                    minDurationSec: 0.20,
                    maxDurationSec: 8.0,
                    enableSpectrumCheck: false,
                    bufferMs: 20,
                    silenceMergeSec: 0.40  // ★ 追加（0.30〜0.60で調整）
                );

                detector.CryDetected += OnCryDetected;

                // 泣き始め/泣き終わりで状態表示とフラグを更新（画像切替はこの IsCrying を参照）
                // 追加：UI最短点灯時間（ミリ秒単位）
                const int MinCryingUiMs = 4000;  // ← お好みで 1200～2000 に調整可能
                DateTime lastCryUiOnUtc = DateTime.MinValue;

                detector.CryStarted += () =>
                {
                    App.Current.Dispatcher.Invoke(() =>
                    {
                        lastCryUiOnUtc = DateTime.UtcNow;
                        IsCrying = true;
                        Status = "泣いてます";
                        OnPropertyChanged(nameof(StateText));
                    });
                };

                detector.CryEnded += () =>
                {
                    App.Current.Dispatcher.Invoke(async () =>
                    {
                        // CryStarted からの経過時間を測る
                        var elapsedMs = (int)(DateTime.UtcNow - lastCryUiOnUtc).TotalMilliseconds;
                        // 既存のグレース600msと、最低点灯時間を満たすまで待つ
                        var waitMs = Math.Max(600, MinCryingUiMs - elapsedMs);

                        if (waitMs > 0)
                            await Task.Delay(waitMs);

                        IsCrying = false;
                        Status = "見守り中";
                        OnPropertyChanged(nameof(StateText));
                    });
                };

                detector.Start();
                Status = "見守り中";
                OnPropertyChanged(nameof(StateText));
            }
            catch (Exception ex)
            {
                Status = "見守り開始エラー: " + ex.Message +
                         "\nWindows設定→プライバシー→マイク権限を確認してください。";
                OnPropertyChanged(nameof(StateText));
            }
        }

        // ---------------- 検出ハンドラ：保存→（あれば）予測 ----------------
        private void OnCryDetected(DateTime start, DateTime end, float[] samples)
        {
            try
            {
                string audioFolder = Path.Combine(AppContext.BaseDirectory, "Data", "audio");
                string specFolder = Path.Combine(AppContext.BaseDirectory, "Data", "spec");

                // 1) WAV 保存
                string wavPath = AudioSaver.SaveWav(samples, 16000, audioFolder);

                // 2) スペクトログラム作成
                string specPath = "";
                if (!wavPath.StartsWith("ERROR"))
                {
                    try { specPath = SpectrogramGenerator.SaveMelSpectrogram(wavPath, specFolder); }
                    catch (Exception ex) { Status = "Spec failed: " + ex.Message; }
                }

                // 3) イベント作成（予測は後で埋める可能性あり）
                var ev = new CryEvent
                {
                    StartUtc = start,
                    EndUtc = end,
                    PredictedCause = "Unknown",
                    PredictedScore = null,
                    AudioPath = wavPath.StartsWith("ERROR") ? "" : wavPath,
                    SpecImagePath = specPath
                };

                // 4) まずUIに出す
                App.Current.Dispatcher.Invoke(() =>
                {
                    Events.Add(ev);
                    SelectedEvent = ev; // 最新を選択
                    OnPropertyChanged(nameof(LatestPrediction));
                });

                // 5) 予測：predictor が有効 & スペクトログラムがある場合のみ実施
                if (!string.IsNullOrWhiteSpace(specPath) && predictor is not null)
                {
                    Task.Run(async () =>
                    {
                        try
                        {
                            App.Current.Dispatcher.Invoke(() =>
                            {
                                Status = "予測中…";
                                OnPropertyChanged(nameof(StateText));
                            });

                            var (label, score) = await predictor!.PredictAsync(specPath);
                            ev.PredictedCause = label;
                            ev.PredictedScore = score;

                            App.Current.Dispatcher.Invoke(() =>
                            {
                                Status = $"予測OK: {label} ({score:P0})";
                                OnPropertyChanged(nameof(LatestPrediction));
                            });

                            AppDb.InsertEvent(ev);
                        }
                        catch (Exception ex)
                        {
                            // 代表的エラーのヒントを付けて表示
                            var msg = ex.Message;
                            if (msg.Contains("401") || msg.Contains("403"))
                                msg += "（Key/Endpoint または Publish先Predictionの紐付けを確認）";
                            if (msg.Contains("404"))
                                msg += "（ProjectId / PublishedName が一致しているか確認）";

                            App.Current.Dispatcher.Invoke(() =>
                            {
                                Status = "予測エラー: " + msg;
                                OnPropertyChanged(nameof(StateText));
                            });
                            AppDb.InsertEvent(ev); // 予測失敗でもイベントは保存
                        }
                    });
                }
                else
                {
                    // 予測なしでもイベントは保存
                    AppDb.InsertEvent(ev);
                    Status = specPath != "" ? $"保存: {Path.GetFileName(specPath)}" : $"保存: {Path.GetFileName(wavPath)}";
                }
            }
            catch (Exception ex)
            {
                Status = "OnCryDetected error: " + ex.Message;
            }
        }

        // ---------------- ラベル保存（選択イベントに対して） ----------------
        [RelayCommand]
        private async Task SaveLabel()
        {
            if (SelectedEvent is null || string.IsNullOrWhiteSpace(SelectedCause))
            {
                Status = "ラベル対象を選んでください";
                return;
            }

            try
            {
                // 1) DBに上書き
                SelectedEvent.LabeledCause = SelectedCause;
                AppDb.InsertEvent(SelectedEvent);
                Status = $"ラベル保存：{SelectedCause}";

                // 2) 画像アップロード
                if (trainer is not null && !string.IsNullOrWhiteSpace(SelectedEvent.SpecImagePath))
                {
                    Status = "画像アップロード中（学習データ）…";
                    await trainer.UploadLabeledImageAsync(SelectedEvent.SpecImagePath!, SelectedCause!);

                    // 3) 枚数が閾値に達したら自動で Train → Publish
                    Status = "学習判定中…";
                    await trainer.TrainIfNeededAsync();   // await する
                    Status = "アップロード完了（必要なら学習/公開も完了）";
                }
                else
                {
                    if (trainer is null) Status = "アップロードSKIP（学習器未設定）";
                }
            }
            catch (Exception ex)
            {
                Status = "ラベル保存/学習エラー: " + ex.Message;
            }
        }

        // ----------------（任意）選択中の画像で再予測テスト ----------------
        [RelayCommand]
        private async Task TestPredict()
        {
            try
            {
                if (SelectedEvent is null || string.IsNullOrWhiteSpace(SelectedEvent.SpecImagePath))
                {
                    Status = "テスト対象（スペクトログラム画像）がありません";
                    return;
                }
                if (predictor is null)
                {
                    Status = "Predictor 未設定（CV_* を確認）";
                    return;
                }

                Status = "テスト予測中…";
                var (label, score) = await predictor.PredictAsync(SelectedEvent.SpecImagePath!);
                SelectedEvent.PredictedCause = label;
                SelectedEvent.PredictedScore = score;
                AppDb.InsertEvent(SelectedEvent);
                Status = $"テスト予測OK: {label} ({score:P0})";
            }
            catch (Exception ex)
            {
                Status = "テスト予測エラー: " + ex.Message;
            }
        }

        // ---------------- トレーナ初期化 ----------------
        private void InitTrainer()
        {
            try
            {
                var trainKey = Environment.GetEnvironmentVariable("CV_TRAIN_KEY") ?? "";
                var trainEp = Environment.GetEnvironmentVariable("CV_TRAIN_ENDPOINT") ?? "";
                var projId = Environment.GetEnvironmentVariable("CV_PROJECT_ID") ?? "";
                var pubName = Environment.GetEnvironmentVariable("CV_PUBLISHED_NAME") ?? "";
                var predResId = Environment.GetEnvironmentVariable("CV_PRED_RESOURCE_ID") ?? "";

                if (!string.IsNullOrWhiteSpace(trainKey) &&
                    !string.IsNullOrWhiteSpace(trainEp) &&
                    !string.IsNullOrWhiteSpace(projId) &&
                    !string.IsNullOrWhiteSpace(pubName) &&
                    !string.IsNullOrWhiteSpace(predResId))
                {
                    trainer = new AzureSpecTrainer(
                        trainKey, trainEp, projId, pubName, predResId,
                        retrainThreshold: 10);
                    Status = "学習器: 準備OK";
                }
                else
                {
                    trainer = null;
                    Status = "学習器: 未設定（CV_TRAIN_* / CV_PRED_RESOURCE_ID を確認）";
                }
                OnPropertyChanged(nameof(StateText));
            }
            catch (Exception ex)
            {
                trainer = null;
                Status = "学習器初期化エラー: " + ex.Message;
                OnPropertyChanged(nameof(StateText));
            }
        }

        [RelayCommand]
        private async Task ForceTrainPublish()
        {
            if (trainer is null) { Status = "学習器未設定"; return; }
            try
            {
                IsTraining = true;
                Status = "Train開始…";
                await trainer.ForceTrainAsync();
                Status = "Train/Publish 完了";
            }
            catch (Exception ex)
            {
                Status = "Train/Publish エラー: " + ex.Message;
            }
            finally
            {
                IsTraining = false;
            }
        }

        public void Dispose()
        {
            detector?.Stop();
            detector?.Dispose();
        }
    }
}
