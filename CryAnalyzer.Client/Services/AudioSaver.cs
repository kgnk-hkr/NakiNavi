// File: CryAnalyzer.Client/Services/AudioSaver.cs
using NAudio.Wave;
using System;
using System.Globalization;
using System.IO;

namespace CryAnalyzer.Client.Services
{
    public static class AudioSaver
    {
        /// <summary>
        /// float(-1..1) のモノラル samples を 16kHz / 16-bit PCM で保存
        /// </summary>
        public static string SaveWav(float[] samples, int sampleRate, string folder)
        {
            try
            {
                if (samples == null || samples.Length == 0)
                    return "ERROR: no samples";

                if (!Directory.Exists(folder))
                    Directory.CreateDirectory(folder);

                // ▼ JST でファイル名を付ける
                var jst = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow,
                           TimeZoneInfo.FindSystemTimeZoneById("Tokyo Standard Time"));
                var name = "cry_" + jst.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".wav";
                var path = Path.Combine(folder, name);

                // 16-bit PCM を明示
                var format = new WaveFormat(sampleRate, 16, 1);
                using var writer = new WaveFileWriter(path, format);

                foreach (var s in samples)
                {
                    short v = (short)(s * short.MaxValue);
                    writer.WriteByte((byte)(v & 0xff));
                    writer.WriteByte((byte)((v >> 8) & 0xff));
                }

                return path;
            }
            catch (Exception ex)
            {
                return "ERROR: " + ex.Message;
            }
        }
    }
}
