using SensorRules.Domain.Alerting;
using SensorRules.Domain.Entities;
using SensorRules.Domain.Rules;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Tests.Alerting;

public sealed class AlertIdTests
{
    private static readonly RuleId Rule = new("R-1");
    private static readonly SeriesKey Series = new("PUMP-01", "temperature");
    private static readonly DateTimeOffset Start = new(2025, 6, 1, 8, 12, 10, TimeSpan.Zero);

    [Fact]
    public void Same_inputs_give_the_same_id()
    {
        AlertId.From(Rule, Series, Start).Should().Be(AlertId.From(new RuleId("R-1"), new SeriesKey("PUMP-01", "temperature"), Start));
    }

    [Fact]
    public void Id_is_a_32_character_lowercase_hex_string()
    {
        AlertId.From(Rule, Series, Start).Value.Should().MatchRegex("^[0-9a-f]{32}$");
    }

    [Fact]
    public void Id_does_not_depend_on_how_the_instant_is_written()
    {
        AlertId.From(Rule, Series, Start.ToOffset(TimeSpan.FromHours(3.5))).Should().Be(AlertId.From(Rule, Series, Start));
    }

    [Fact]
    public void Every_component_changes_the_id()
    {
        var baseline = AlertId.From(Rule, Series, Start);

        new[]
        {
            AlertId.From(new RuleId("R-2"), Series, Start),
            AlertId.From(Rule, Series with { DeviceId = "PUMP-02" }, Start),
            AlertId.From(Rule, Series with { Metric = "pressure" }, Start),
            AlertId.From(Rule, Series, Start.AddTicks(1)),
        }.Should().NotContain(baseline).And.OnlyHaveUniqueItems();
    }
}