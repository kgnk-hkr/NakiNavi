namespace CryAnalyzer.Client.Models;

public enum CryCause { Hunger, Diaper, Sleep, Discomfort, Other }

public class CryEvent
{
    public int Id { get; set; }
    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }
    public string? PredictedCause { get; set; }
    public double? PredictedScore { get; set; }
    public string? LabeledCause { get; set; }
    public string? AudioPath { get; set; }
    public string? SpecImagePath { get; set; }
}
