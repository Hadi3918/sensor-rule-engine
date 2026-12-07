using System.Globalization;
using SensorRules.Domain.Alerting;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Evaluation;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Application.Tests.Evaluation;

/// <summary>
/// Alerts for the supplied data with the default 5-minute cooldown. Derived by hand from the oracle's
/// qualifying episodes: COMP-01 has episodes 7 min apart (two alerts) and 70 s apart (merged);
/// FAN-03 has three episodes 30 s and 10 s apart (one alert).
/// </summary>
public sealed class SuppliedDataAlertTests
{
    [Fact]
    public async Task Cooldown_turns_seven_episodes_into_four_alerts()
    {
        var (readings, rules) = await SuppliedData.LoadAsync();
        var episodes = new RuleEngine().EvaluateAll(readings, rules).SelectMany(r => r.Episodes);

        var alerts = new AlertCooldownPolicy(AlertCooldownPolicy.DefaultCooldown).BuildAlerts(episodes);

        alerts.Select(a => (a.RuleId.Value, a.Series.DeviceId, Start: Clock(a.StartTs), End: Clock(a.EndTs), a.EpisodeCount, a.Peak))
            .Should().Equal(
                ("R-PRESS-COMP01-SUST", "COMP-01", "08:07:10", "08:08:20", 1, 5.289),
                ("R-PRESS-COMP01-SUST", "COMP-01", "08:15:20", "08:21:50", 2, 6.037),
                ("R-PRESS-PUMP02-SUST", "PUMP-02", "08:18:30", "08:31:00", 1, 11.088),
                ("R-VIB-FAN03-SUST", "FAN-03", "08:25:20", "08:34:50", 3, 6.278));
        alerts.Should().OnlyContain(a => !a.IsOpen);
    }

    private static string Clock(DateTimeOffset value) => value.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}