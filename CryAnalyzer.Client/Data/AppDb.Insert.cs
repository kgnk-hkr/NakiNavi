using Microsoft.Data.Sqlite;
using CryAnalyzer.Client.Models;
using System;

namespace CryAnalyzer.Client.Data;

public static partial class AppDb
{
    public static void InsertEvent(CryEvent ev)
    {
        using var conn = new SqliteConnection($"Data Source={DbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
INSERT INTO CryEvent(StartUtc, EndUtc, PredictedCause, PredictedScore, LabeledCause, AudioPath, SpecImagePath)
VALUES ($start, $end, $predCause, $predScore, $label, $audio, $spec)";
        cmd.Parameters.AddWithValue("$start", ev.StartUtc.ToString("o"));
        cmd.Parameters.AddWithValue("$end", ev.EndUtc.ToString("o"));
        cmd.Parameters.AddWithValue("$predCause", ev.PredictedCause ?? "");
        cmd.Parameters.AddWithValue("$predScore", ev.PredictedScore ?? 0);
        cmd.Parameters.AddWithValue("$label", ev.LabeledCause ?? "");
        cmd.Parameters.AddWithValue("$audio", ev.AudioPath ?? "");
        cmd.Parameters.AddWithValue("$spec", ev.SpecImagePath ?? "");
        cmd.ExecuteNonQuery();
    }
}
