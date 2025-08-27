// File: CryAnalyzer.Client/Services/SpectrogramGenerator.cs
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;  // ★ これが必要
using SkiaSharp;

namespace CryAnalyzer.Client.Services
{
    public static class SpectrogramGenerator
    {
        /// <summary>
        /// WAV(16-bit PCM/float, mono/stereo) を読み、メルスペクトログラムPNGを保存。
        /// 既定: 16kHzへリサンプル, Hann窓 win=400, hop=160, fft=512, mel=64。
        /// </summary>
        public static string SaveMelSpectrogram(
            string wavPath,
            string outFolder,
            int targetSampleRate = 16000,
            int winSize = 400,
            int hopSize = 160,
            int fftSize = 512,
            int melBands = 64,
            double fmin = 50.0,
            double fmax = 8000.0)
        {
            if (!File.Exists(wavPath))
                throw new FileNotFoundException(wavPath);

            if (!Directory.Exists(outFolder))
                Directory.CreateDirectory(outFolder);

            string pngPath = Path.Combine(
                outFolder,
                Path.GetFileNameWithoutExtension(wavPath) + "_spec.png");

            // 1) WAV読み込み → float[-1..1], mono, targetFsへ
            float[] samples = ReadWavAsMonoFloat(wavPath, targetSampleRate);

            if (samples.Length < winSize)
            {
                using var bmp = new SKBitmap(32, melBands);
                using var img = SKImage.FromBitmap(bmp);
                using var pngBytes = img.Encode(SKEncodedImageFormat.Png, 100);
                using var outStream = File.Open(pngPath, FileMode.Create, FileAccess.Write);
                pngBytes.SaveTo(outStream);
                return pngPath;
            }

            // 2) メルフィルタバンク
            var melFilters = BuildMelFilterBank(melBands, fftSize, targetSampleRate, fmin, fmax);

            // 3) STFT → パワースペクトル → メル包絡 → 対数
            int frames = 1 + (samples.Length - winSize) / hopSize;
            double[][] melSpec = new double[frames][];
            var window = BuildHann(winSize);

            for (int i = 0; i < frames; i++)
            {
                int start = i * hopSize;

                // フレーム抽出 + 窓
                var frame = new float[fftSize];
                for (int n = 0; n < winSize; n++)
                    frame[n] = (float)(samples[start + n] * window[n]);

                // FFT → 片側パワースペクトル
                var power = ComputePowerSpectrum(frame); // 長さ: fftSize/2+1

                // メル適用＋対数
                var melE = new double[melBands];
                for (int m = 0; m < melBands; m++)
                {
                    double sum = 0;
                    var filt = melFilters[m];
                    int len = Math.Min(filt.Length, power.Length);
                    for (int k = 0; k < len; k++) sum += power[k] * filt[k];
                    melE[m] = Math.Log10(1e-10 + sum);
                }
                melSpec[i] = melE;
            }

            // 4) 0–255 正規化して PNG（横=時間, 縦=melBands。上が高周波）
            int width = frames;
            int height = melBands;

            double gmin = melSpec.Min(col => col.Min());
            double gmax = melSpec.Max(col => col.Max());
            double gdiff = Math.Max(1e-9, gmax - gmin);

            using var bitmap = new SKBitmap(width, height);
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    double v = (melSpec[x][height - 1 - y] - gmin) / gdiff; // 0..1
                    byte c = (byte)Math.Round(v * 255.0);
                    bitmap.SetPixel(x, y, new SKColor(c, c, c));
                }
            }

            using var image = SKImage.FromBitmap(bitmap);
            using var pngData = image.Encode(SKEncodedImageFormat.Png, 100);
            using var fsOut = File.Open(pngPath, FileMode.Create, FileAccess.Write);
            pngData.SaveTo(fsOut);

            return pngPath;
        }

        // ==== WAV読み込み（NAudio）====
        private static float[] ReadWavAsMonoFloat(string path, int targetSampleRate)
        {
            using var reader = new AudioFileReader(path); // 32-bit float
            ISampleProvider provider = reader;

            // チャンネル→モノラル
            if (reader.WaveFormat.Channels == 2)
            {
                var toMono = new StereoToMonoSampleProvider(provider)
                {
                    LeftVolume = 0.5f,
                    RightVolume = 0.5f
                };
                provider = toMono;
            }

            // リサンプル
            if (reader.WaveFormat.SampleRate != targetSampleRate)
            {
                provider = new WdlResamplingSampleProvider(provider, targetSampleRate);
            }

            // 安全な読みループ
            var all = new List<float>(reader.WaveFormat.SampleRate * 10); // 初期容量ざっくり
            float[] buf = new float[4096];
            int read;
            while ((read = provider.Read(buf, 0, buf.Length)) > 0)
            {
                for (int i = 0; i < read; i++) all.Add(buf[i]);
            }
            return all.ToArray();
        }

        // ==== 窓 ====
        private static double[] BuildHann(int n)
        {
            var w = new double[n];
            for (int i = 0; i < n; i++)
                w[i] = 0.5 * (1 - Math.Cos(2 * Math.PI * i / (n - 1)));
            return w;
        }

        // ==== FFT → パワースペクトル ====
        private static double[] ComputePowerSpectrum(float[] frame)
        {
            int n = frame.Length;
            var data = new Complex[n];
            for (int i = 0; i < n; i++) data[i] = new Complex(frame[i], 0);
            FFTInPlace(data);

            int half = n / 2;
            var power = new double[half + 1];
            for (int k = 0; k <= half; k++)
            {
                double mag = data[k].Magnitude;
                power[k] = mag * mag; // power
            }
            return power;
        }

        private static void FFTInPlace(Complex[] a)
        {
            int n = a.Length;
            if ((n & (n - 1)) != 0) throw new ArgumentException("FFT size must be power of two.");

            // bit-reversal
            int j = 0;
            for (int i = 1; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) (a[i], a[j]) = (a[j], a[i]);
            }

            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2 * Math.PI / len;
                var wlen = new Complex(Math.Cos(ang), Math.Sin(ang));
                for (int i = 0; i < n; i += len)
                {
                    var w = Complex.One;
                    int half = len >> 1;
                    for (int k = 0; k < half; k++)
                    {
                        var u = a[i + k];
                        var v = a[i + k + half] * w;
                        a[i + k] = u + v;
                        a[i + k + half] = u - v;
                        w *= wlen;
                    }
                }
            }
        }

        // ==== メルフィルタバンク ====
        private static double[][] BuildMelFilterBank(int melBands, int fftSize, int sampleRate, double fmin, double fmax)
        {
            int nfft = fftSize / 2 + 1;
            double melMin = HzToMel(fmin);
            double melMax = HzToMel(Math.Min(fmax, sampleRate / 2.0));

            double[] melPoints = new double[melBands + 2];
            for (int i = 0; i < melPoints.Length; i++)
                melPoints[i] = melMin + (melMax - melMin) * i / (melBands + 1);

            double[] hzPoints = melPoints.Select(MelToHz).ToArray();
            int[] bins = hzPoints.Select(hz => (int)Math.Floor((fftSize + 1) * hz / sampleRate)).ToArray();

            var filters = new double[melBands][];
            for (int m = 0; m < melBands; m++)
            {
                var f = new double[nfft];
                int left = bins[m];
                int center = bins[m + 1];
                int right = bins[m + 2];

                if (right <= left) { filters[m] = f; continue; }

                for (int k = left; k < center && k < nfft; k++)
                    if (k >= 0) f[k] = (k - left) / (double)(center - left);
                for (int k = center; k < right && k < nfft; k++)
                    if (k >= 0) f[k] = (right - k) / (double)(right - center);

                filters[m] = f;
            }
            return filters;
        }

        private static double HzToMel(double hz) => 2595.0 * Math.Log10(1.0 + hz / 700.0);
        private static double MelToHz(double mel) => 700.0 * (Math.Pow(10.0, mel / 2595.0) - 1.0);
    }
}