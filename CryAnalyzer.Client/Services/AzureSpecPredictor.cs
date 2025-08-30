// File: CryAnalyzer.Client/Services/AzureSpecPredictor.cs
using Microsoft.Azure.CognitiveServices.Vision.CustomVision.Prediction;
using Microsoft.Azure.CognitiveServices.Vision.CustomVision.Prediction.Models;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace CryAnalyzer.Client.Services
{
    /// <summary>
    /// Azure Custom Vision（Classification, Multiclass）の推論クライアント。
    /// スペクトログラムPNGを入力にして (label, score) を返す。
    /// </summary>
    public sealed class AzureSpecPredictor
    {
        private readonly CustomVisionPredictionClient _client;
        private readonly Guid _projectId;        // Custom Vision の Project Id (GUID)
        private readonly string _publishedName;  // Publish 時のモデル名（例: "v1"）

        /// <param name="predictionKey">Prediction リソースの Key</param>
        /// <param name="endpoint">Prediction リソースの Endpoint（例: https://japaneast.api.cognitive.microsoft.com/）</param>
        /// <param name="projectId">Custom Vision の Project Id（GUID文字列）</param>
        /// <param name="publishedName">Publish したモデル名（例: v1）</param>
        public AzureSpecPredictor(string predictionKey, string endpoint, string projectId, string publishedName)
        {
            if (string.IsNullOrWhiteSpace(predictionKey)) throw new ArgumentException("predictionKey is empty");
            if (string.IsNullOrWhiteSpace(endpoint)) throw new ArgumentException("endpoint is empty");
            if (string.IsNullOrWhiteSpace(projectId)) throw new ArgumentException("projectId is empty");
            if (string.IsNullOrWhiteSpace(publishedName)) throw new ArgumentException("publishedName is empty");

            _client = new CustomVisionPredictionClient(new ApiKeyServiceClientCredentials(predictionKey))
            {
                Endpoint = endpoint.TrimEnd('/')
            };
            _projectId = Guid.Parse(projectId);
            _publishedName = publishedName;
        }

        /// <summary>
        /// 画像ファイル（PNG/JPG）を分類して最上位の (label, score) を返す。
        /// </summary>
        public async Task<(string label, double score)> PredictAsync(string imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath))
                return ("Unknown", 0.0);

            using var fs = File.OpenRead(imagePath);
            var result = await _client.ClassifyImageAsync(_projectId, _publishedName, fs);
            var best = result?.Predictions?.OrderByDescending(p => p.Probability).FirstOrDefault();
            if (best == null) return ("Unknown", 0.0);
            return (best.TagName, best.Probability);
        }
    }
}
