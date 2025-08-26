using Microsoft.Data.Sqlite;
using System.IO;

namespace CryAnalyzer.Client.Data;

public static class AppDb
{
    public static string DbPath { get; private set; } = "cryanalyzer.db";

    public static void Init(string dbPath = "cryanalyzer.db")
    {
        DbPath = dbPath;
        var first = !File.Exists(DbPath);
        using var conn = new SqliteConnection($"Data Source={DbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS CryEvent(
  Id INTEGER PRIMARY KEY AUTOINCREMENT,
  StartUtc TEXT, EndUtc TEXT,
  PredictedCause TEXT, PredictedScore REAL,
  LabeledCause TEXT,
  AudioPath TEXT, SpecImagePath TEXT
);";
        cmd.ExecuteNonQuery();
    }
}
