// File: CryAnalyzer.Client/Models/CryEvent.cs
using CommunityToolkit.Mvvm.ComponentModel;
using System;

namespace CryAnalyzer.Client.Models
{
    // CommunityToolkit の ObservableObject を使って通知を自動化
    public partial class CryEvent : ObservableObject
    {
        [ObservableProperty] private DateTime startUtc;
        [ObservableProperty] private DateTime endUtc;

        // 予測結果
        [ObservableProperty] private string? predictedCause;
        [ObservableProperty] private double? predictedScore;

        // ユーザーが付けたラベル
        [ObservableProperty] private string? labeledCause;

        // ファイルパス
        [ObservableProperty] private string? audioPath;
        [ObservableProperty] private string? specImagePath;

        // 表示用（お好み）
        public string TimeText => StartUtc.ToLocalTime().ToString("MM/dd HH:mm");
        partial void OnStartUtcChanged(DateTime oldValue, DateTime newValue) => OnPropertyChanged(nameof(TimeText));
    }
}
