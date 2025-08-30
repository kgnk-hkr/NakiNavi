// File: CryAnalyzer.Client/Services/AzureSpecTrainer.cs
using Microsoft.Azure.CognitiveServices.Vision.CustomVision.Training;
using Microsoft.Azure.CognitiveServices.Vision.CustomVision.Training.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Rest;

namespace CryAnalyzer.Client.Services
{
    /// <summary>
    /// Custom Vision の学習側クライアント。
    /// スペクトログラムPNGをアップロード（タグ付き）→再学習→Publish を担当。
    /// </summary>
    public sealed class AzureSpecTrainer
    {
        private readonly CustomVisionTrainingClient _train;
        private readonly Guid _projectId;
        private readonly string _publishedName;
        private readonly string _predictionResourceId; // ★ 追加

        // 何枚溜まったら再学習するか
        private int _pendingCount = 0;
        private readonly int _retrainThreshold;

        public AzureSpecTrainer(
            string trainingKey,
            string endpoint,
            string projectId,
            string publishedName,
            string predictionResourceId,     // ★ 追加
            int retrainThreshold = 5)
        {
            if (string.IsNullOrWhiteSpace(trainingKey)) throw new ArgumentException("trainingKey empty");
            if (string.IsNullOrWhiteSpace(endpoint)) throw new ArgumentException("endpoint empty");
            if (string.IsNullOrWhiteSpace(projectId)) throw new ArgumentException("projectId empty");
            if (string.IsNullOrWhiteSpace(publishedName)) throw new ArgumentException("publishedName empty");

            _train = new CustomVisionTrainingClient(new ApiKeyServiceClientCredentials(trainingKey))
            {
                Endpoint = endpoint.TrimEnd('/')
            };
            _projectId = Guid.Parse(projectId);
            _publishedName = publishedName;
            _predictionResourceId = predictionResourceId;   // ★ 追加
            _retrainThreshold = retrainThreshold;
        }

        /// <summary>
        /// ラベル名に対応する Tag を取得。無ければ作成。
        /// </summary>
        private async Task<Tag> EnsureTagAsync(string tagName)
        {
            var tags = await _train.GetTagsAsync(_projectId);
            var found = tags.FirstOrDefault(t => string.Equals(t.Name, tagName, StringComparison.OrdinalIgnoreCase));
            if (found != null) return found;

            return await _train.CreateTagAsync(_projectId, tagName);
        }

        /// <summary>
        /// 単一PNGを指定ラベルでアップロード
        /// </summary>
        public async Task UploadLabeledImageAsync(string imagePath, string label)
        {
            if (string.IsNullOrWhiteSpace(imagePath) || !File.Exists(imagePath)) return;
            if (string.IsNullOrWhiteSpace(label)) return;

            var tag = await EnsureTagAsync(label);
            using var fs = File.OpenRead(imagePath);

            var result = await _train.CreateImagesFromDataAsync(
                _projectId,
                fs,
                new List<Guid> { tag.Id });

            if (result.IsBatchSuccessful == true)
            {
                _pendingCount++;
            }
            else
            {
                // 失敗時は詳細ログを出すとよい
            }
        }

        /// <summary>
        /// キューが閾値を超えたら再学習→Publish
        /// </summary>
        public async Task TrainIfNeededAsync()
        {
            if (_pendingCount < _retrainThreshold) return;
            await ForceTrainAsync();
            _pendingCount = 0;
        }

        /// <summary>
        /// 即時に学習→Publish
        /// </summary>
        public async Task ForceTrainAsync()
        {
            try
            {
                // ---- Train ----
                var iteration = await _train.TrainProjectAsync(_projectId);
                while (iteration.Status == "Training")
                {
                    await Task.Delay(2000);
                    iteration = await _train.GetIterationAsync(_projectId, iteration.Id);
                }

                // 学習完了か確認（Failed / Cancelled はここで弾く）
                if (!string.Equals(iteration.Status, "Completed", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"Training not completed. Status={iteration.Status}");

                // ---- Publish（上書き可）----
                await _train.PublishIterationAsync(
                    _projectId,
                    iteration.Id,
                    _publishedName,
                    _predictionResourceId,
                    overwrite: true);
            }
            catch (HttpOperationException ex)
            {
                // Azure 側からの詳細をそのまま表示（BadRequest の理由が分かる）
                var body = ex.Response?.Content ?? ex.Message;
                throw new InvalidOperationException("Publish/Train HTTP error: " + body, ex);
            }
            catch (Exception)
            {
                throw; // 上位で Status に出す
            }
        }
    }
}
