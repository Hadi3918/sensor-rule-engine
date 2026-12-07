using System.Net;
using System.Text.Json;
using SensorRules.Api.Tests.Support;

namespace SensorRules.Api.Tests;

[Collection(SuppliedDataCollection.Name)]
public sealed class SwaggerEndpointTests(SuppliedDataApi api)
{
    [Fact]
    public async Task OpenApi_document_exposes_all_v1_endpoints_and_excludes_health()
    {
        using var client = api.Factory.CreateClient();
        using var response = await client.GetAsync("/swagger/v1/swagger.json");

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");

        paths.TryGetProperty("/api/v1/aggregates", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/alerts", out _).Should().BeTrue();
        paths.TryGetProperty("/api/v1/readings", out _).Should().BeTrue();
        paths.TryGetProperty("/health", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Swagger_ui_is_served()
    {
        using var client = api.Factory.CreateClient();
        using var response = await client.GetAsync("/swagger/index.html");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var html = await response.Content.ReadAsStringAsync();
        html.Should().Contain("swagger-ui");
    }
}
