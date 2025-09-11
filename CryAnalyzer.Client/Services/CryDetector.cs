// File: CryAnalyzer.Client/Services/CryDetector.cs
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Diagnostics;
using NAudio.Wave;

namespace CryAnalyzer.Client.Services
{
    public sealed class CryDetector : IDisposable
    {
        private readonly WaveInEvent _waveIn;

        // 開始/終了のRMSしきい値（Int16スケール 0..32767）
        private readonly int _rmsStartThreshold;   // デフォルト 1400
        private readonly int _rmsStopThreshold;    // デフォルト 1000
        private readonly int _consecStartFrames;   // 開始に必要な連続フレーム数（既定 3）
        private readonly int _consecStopFrames;    // 終了に必要な連続フレーム数（既定 3）

        // 長さ制御
        private readonly double _minDurationSec;   // 最短長（既定 0.25）
        private readonly double _maxDurationSec;   // 最長長（既定 8.0）超えたら強制確定

        // サンプリング/FFT
        private readonly int _sampleRate;          // 16000
        private readonly int _fftSize;             // 1024
        private readonly double _bandStartHz;      // 300
        private readonly double _bandEndHz;        // 1500
        private readonly double _bandEnergyThreshold; // 2.5（緩め）

        // FFTチェックを一時無効化できる
        private readonly bool _enableSpectrumCheck; // デフォルト false（まずは確実に鳴らす）

        private bool _isCrying = false;
        private DateTime? _cryStartUtc;
        private readonly List<float> _segment = new();

        private int _aboveCnt = 0; // 連続Above
        private int _belowCnt = 0; // 連続Below

        public event Action<DateTime, DateTime, float[]>? CryDetected;

        // 泣き始め/泣き終わり（UI通知用）
        public event Action? CryStarted;
        public event Action? CryEnded;

        // 息継ぎとして許容する無音長（秒）と、その蓄積サンプル数
        private readonly double _silenceMergeSec;
        private int _silentSamples = 0;

        // ▼ 追加: JST 変換ユーティリティ
        private static readonly TimeZoneInfo JstTz = GetJstTimeZone();
        private static TimeZoneInfo GetJstTimeZone()
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById("Tokyo Standard Time"); } // Windows
            catch (TimeZoneNotFoundException)
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo"); }      // Linux/macOS
                catch (TimeZoneNotFoundException)
                {
                    return TimeZoneInfo.CreateCustomTimeZone("JST", TimeSpan.FromHours(9), "Tokyo", "Tokyo");
                }
            }
        }
        private static DateTime ToJst(DateTime utc)
            => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), JstTz);
        private static string ToJstString(DateTime utc)
            => ToJst(utc).ToString("yyyy-MM-dd HH:mm:ss.fff 'JST'");

        public CryDetector(
            int deviceNumber = 0,
            int rmsStartThresholdInt16 = 1400,
            int rmsStopThresholdInt16 = 1000,
            int consecutiveStartFrames = 3,
            int consecutiveStopFrames = 3,
            double minDurationSec = 0.25,
            double maxDurationSec = 8.0,
            int sampleRate = 16000,
            int fftSize = 1024,
            double bandStartHz = 300.0,
            double bandEndHz = 1500.0,
            double bandEnergyThreshold = 2.5,
            bool enableSpectrumCheck = false,
            int bufferMs = 100,
            double silenceMergeSec = 0.40   // ★ 追加：短い無音は連結（0.30〜0.60推奨）
        )
        {
            _rmsStartThreshold = Math.Clamp(rmsStartThresholdInt16, 0, 32767);
            _rmsStopThreshold = Math.Clamp(rmsStopThresholdInt16, 0, _rmsStartThreshold);
            _consecStartFrames = Math.Max(1, consecutiveStartFrames);
            _consecStopFrames = Math.Max(1, consecutiveStopFrames);
            _minDurationSec = Math.Max(0, minDurationSec);
            _maxDurationSec = Math.Max(_minDurationSec + 0.1, maxDurationSec);

            _sampleRate = sampleRate;
            _fftSize = fftSize;
            _bandStartHz = bandStartHz;
            _bandEndHz = Math.Max(_bandStartHz + 10, bandEndHz);
            _bandEnergyThreshold = bandEnergyThreshold;

            _enableSpectrumCheck = enableSpectrumCheck;
            _silenceMergeSec = Math.Max(0, silenceMergeSec);  // ★ 追加

            _waveIn = new WaveInEvent
            {
                DeviceNumber = deviceNumber,
                WaveFormat = new WaveFormat(_sampleRate, 1),
                BufferMilliseconds = bufferMs
            };
            _waveIn.DataAvailable += OnDataAvailable;
        }

        public void Start() => _waveIn.StartRecording();
        public void Stop() => _waveIn.StopRecording();

        private void OnDataAvailable(object? sender, WaveInEventArgs e)
        {
            // 16-bit PCM → float と RMS（Int16スケール）計算
            int samples = e.BytesRecorded / 2;
            if (samples <= 0) return;

            var frame = new float[samples];
            double sumSquares = 0;
            for (int i = 0; i < samples; i++)
            {
                short s = BitConverter.ToInt16(e.Buffer, i * 2);
                sumSquares += (double)s * s;
                frame[i] = s / 32768f;
            }
            double rms = Math.Sqrt(sumSquares / samples); // 0..32767

            bool above = rms > _rmsStartThreshold;
            bool below = rms < _rmsStopThreshold;

            if (!_isCrying)
            {
                _aboveCnt = above ? _aboveCnt + 1 : 0;

                if (_aboveCnt >= _consecStartFrames)
                {
                    // 開始
                    _isCrying = true;
                    _cryStartUtc = DateTime.UtcNow;
                    _segment.Clear();
                    _segment.AddRange(frame);
                    _aboveCnt = 0;
                    _belowCnt = 0;

                    try { CryStarted?.Invoke(); } catch { /* ignore */ }

                    Debug.WriteLine($"[CryDetector] START at {ToJstString(_cryStartUtc!.Value)}, rms={rms:F0}");
                }
            }
            else
            {
                _segment.AddRange(frame);
                // ▼ 追加：無音サンプル蓄積（below の間だけ加算、音が戻ればリセット）
                if (below)
                {
                    _belowCnt = _belowCnt + 1;
                    _silentSamples += samples;                         // ★ 追加
                }
                else
                {
                    _belowCnt = 0;
                    _silentSamples = 0;                                // ★ 追加
                }

                // 長さ判定
                double duration = (double)_segment.Count / _sampleRate;
                double silentSec = (double)_silentSamples / _sampleRate; // ★ 追加

                // ▼ 終了： (A) 無音が許容長を超え かつ stopFrames 条件を満たす とき
                //         (B) 最大長を超えたとき（安全弁）
                if ((silentSec >= _silenceMergeSec && _belowCnt >= _consecStopFrames) || duration >= _maxDurationSec)
                {
                    var endUtc = DateTime.UtcNow;
                    var startUtc = _cryStartUtc ?? endUtc;

                    bool longEnough = duration >= _minDurationSec;
                    bool spectrumOK = !_enableSpectrumCheck || HasBandEnergy(_segment);

                    var startJst = ToJst(startUtc);
                    var endJst = ToJst(endUtc);

                    if (longEnough && spectrumOK)
                    {
                        var seg = _segment.ToArray();
                        try { CryDetected?.Invoke(startJst, endJst, seg); } catch { /* ignore */ }
                    }

                    _isCrying = false;
                    _segment.Clear();
                    _belowCnt = 0;
                    _silentSamples = 0;                                 // ★ 追加：リセット
                    try { CryEnded?.Invoke(); } catch { /* ignore */ }
                }
            }
        }

        private bool HasBandEnergy(List<float> segment)
        {
            if (segment.Count < _fftSize) return false;

            // 末尾の _fftSize を3枚取り、平均（頑丈に）
            int take = _fftSize;
            int start2 = Math.Max(0, segment.Count - take);
            int start1 = Math.Max(0, start2 - take);
            int start0 = Math.Max(0, start1 - take);

            var mags = new List<double[]>();
            foreach (var st in new[] { start0, start1, start2 }.Distinct())
            {
                if (segment.Count - st >= take)
                {
                    var buf = new float[take];
                    segment.CopyTo(st, buf, 0, take);
                    ApplyHamming(buf);
                    mags.Add(ComputeFftMagnitude(buf));
                }
            }
            if (mags.Count == 0) return false;

            // 周波数ビン
            double binHz = (double)_sampleRate / _fftSize;
            int b0 = Math.Clamp((int)(_bandStartHz / binHz), 0, mags[0].Length - 1);
            int b1 = Math.Clamp((int)(_bandEndHz / binHz), b0 + 1, mags[0].Length);

            // 複数スペクトルの帯域平均を平均
            double avg = mags.Select(m => m.Skip(b0).Take(b1 - b0).Average()).Average();

            return avg > _bandEnergyThreshold;
        }

        private static void ApplyHamming(float[] x)
        {
            int n = x.Length;
            for (int i = 0; i < n; i++)
                x[i] *= (float)(0.54 - 0.46 * Math.Cos(2 * Math.PI * i / (n - 1)));
        }

        private static double[] ComputeFftMagnitude(float[] real)
        {
            int n = real.Length;
            var data = new Complex[n];
            for (int i = 0; i < n; i++) data[i] = new Complex(real[i], 0);
            FFTInPlace(data);

            int half = n / 2;
            var mag = new double[half + 1];
            for (int i = 0; i <= half; i++) mag[i] = data[i].Magnitude;
            return mag;
        }

        private static void FFTInPlace(Complex[] a)
        {
            int n = a.Length;
            if ((n & (n - 1)) != 0) throw new ArgumentException("FFT size must be power of two.");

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

        public void Dispose()
        {
            _waveIn.DataAvailable -= OnDataAvailable;
            _waveIn.Dispose();
        }
    }
}
