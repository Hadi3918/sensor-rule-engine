namespace SensorRules.Infrastructure.Persistence.Models;

internal sealed class AlertRow
{
    public required string AlertId { get; init; }

    public required string RuleId { get; set; }

    public required string DeviceId { get; set; }

    public required string Metric { get; set; }

    public long StartTicks { get; set; }

    public long EndTicks { get; set; }

    public bool IsOpen { get; set; }

    public double Peak { get; set; }

    public long PeakTicks { get; set; }

    public int EpisodeCount { get; set; }

    public long RaisedAtTicks { get; set; }
}