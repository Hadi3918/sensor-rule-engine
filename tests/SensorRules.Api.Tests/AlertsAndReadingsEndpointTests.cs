using System.Net;
using SensorRules.Api.Tests.Support;
using SensorRules.Application.Queries.GetAggregates;
using SensorRules.Application.Queries.GetAlerts;
using SensorRules.Application.Queries.GetReadings;

namespace SensorRules.Api.Tests;

[Collection(SuppliedDataCollection.Name)]
public sealed class AlertsAndReadingsEndpointTests(SuppliedDataApi api)
{
    [Fact]
    public async Task All_alerts_are_listed_in_start_order()
    {
        var response = await api.Factory.GetAsync<AlertsResponse>("/api/v1/alerts");

        response.Count.Should().Be(4);
        response.Alerts.Select(a => (a.RuleId, a.DeviceId, a.StartTs.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture), a.EpisodeCount))
            .Should().Equal(
                ("R-PRESS-COMP01-SUST", "COMP-01", "08:07:10", 1),
                ("R-PRESS-COMP01-SUST", "COMP-01", "08:15:20", 2),
                ("R-PRESS-PUMP02-SUST", "PUMP-02", "08:18:30", 1),
                ("R-VIB-FAN03-SUST", "FAN-03", "08:25:20", 3));
    }

    [Theory]
    [InlineData("deviceId=COMP-01", 2)]
    [InlineData("ruleId=R-VIB-FAN03-SUST", 1)]
    [InlineData("deviceId=PUMP-02&metric=pressure", 1)]
    [InlineData("deviceId=PUMP-02&metric=temperature", 0)]
    [InlineData("ruleId=R-OVERHEAT-PUMP01", 0)]
    public async Task Alerts_can_be_filtered(string query, int expected) =>
        (await api.Factory.GetAsync<AlertsResponse>($"/api/v1/alerts?{query}")).Count.Should().Be(expected);

    [Fact]
    public async Task Unacceptable_readings_carry_their_violations_and_reasons()
    {
        var response = await api.Factory.GetAsync<ReadingsResponse>("/api/v1/readings?status=unacceptable&limit=1000");

        response.Count.Should().Be(196);
        response.Readings.Should().OnlyContain(r => r.Violations.Count > 0 && r.Violations.All(v => v.Reason.Length > 0));
        response.Readings.SelectMany(r => r.Violations).Should().HaveCount(202, "the run reported 202 rule violations");
        response.Readings.Where(r => r.DeviceId == "PUMP-02" && r.Metric == "pressure")
            .SelectMany(r => r.Violations).Should().Contain(v => v.RuleId == "R-PRESS-PUMP02-SUST" && v.Reason.Contains("stayed above 9.5", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Acceptable_readings_have_no_violations()
    {
        var response = await api.Factory.GetAsync<ReadingsResponse>("/api/v1/readings?deviceId=PUMP-01&metric=temperature&status=Acceptable&limit=50");

        response.Count.Should().Be(50);
        response.Readings.Should().OnlyContain(r => r.Status == "acceptable" && r.Violations.Count == 0);
        response.Readings.Select(r => r.Ts).Should().BeInAscendingOrder();
    }

    [Theory]
    [InlineData("status=broken")]
    [InlineData("limit=0")]
    [InlineData("limit=1001")]
    [InlineData("from=2025-06-01T08:00:00")]
    public async Task Invalid_readings_queries_return_400(string query)
    {
        using var client = api.Factory.CreateClient();

        using var response = await client.GetAsync(new Uri($"/api/v1/readings?{query}", UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Health_endpoint_responds()
    {
        using var client = api.Factory.CreateClient();

        using var response = await client.GetAsync(new Uri("/health", UriKind.Relative));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}