using NAudio.Wave;
using System;

namespace CryAnalyzer.Client.Services;

public class CryDetector : IDisposable
{
    private readonly WaveInEvent waveIn;
    private readonly int threshold;
    private bool isCrying = false;

    public event Action<DateTime, DateTime>? CryDetected;

    private DateTime? cryStart;

    public CryDetector(int deviceNumber = 0, int thresholdRms = 2000)
    {
        threshold = thresholdRms;
        waveIn = new WaveInEvent
        {
            DeviceNumber = deviceNumber,
            WaveFormat = new WaveFormat(16000, 1)
        };
        waveIn.DataAvailable += OnDataAvailable;
    }

    public void Start() => waveIn.StartRecording();
    public void Stop() => waveIn.StopRecording();

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        // RMS（音量）計算
        double sumSquares = 0;
        int bytesPerSample = 2; // 16bit
        int samples = e.BytesRecorded / bytesPerSample;

        for (int i = 0; i < e.BytesRecorded; i += bytesPerSample)
        {
            short sample = BitConverter.ToInt16(e.Buffer, i);
            sumSquares += sample * sample;
        }
        double rms = Math.Sqrt(sumSquares / samples);

        if (rms > threshold)
        {
            if (!isCrying)
            {
                cryStart = DateTime.UtcNow;
                isCrying = true;
            }
        }
        else
        {
            if (isCrying)
            {
                var cryEnd = DateTime.UtcNow;
                CryDetected?.Invoke(cryStart ?? cryEnd, cryEnd);
                isCrying = false;
            }
        }
    }

    public void Dispose()
    {
        waveIn.Dispose();
    }
}