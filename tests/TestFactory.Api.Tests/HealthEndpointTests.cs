using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using TestFactory.Api.Services;

namespace TestFactory.Api.Tests;

/// <summary>Exercises the real <c>/health</c> route through the API's HTTP pipeline.</summary>
public class HealthEndpointTests
{
    private static WebApplicationFactory<Program> CreateFactory(HealthCheckResult? stubResult = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting(
                $"ConnectionStrings:{DatabaseHealthCheckExtensions.ConnectionStringName}",
                TestDatabase.UnreachableConnectionString());

            if (stubResult is { } result)
            {
                // Replace the database check with one that returns a fixed result.
                builder.ConfigureTestServices(services =>
                    services.Configure<HealthCheckServiceOptions>(options =>
                    {
                        options.Registrations.Clear();
                        options.Registrations.Add(new HealthCheckRegistration(
                            DatabaseHealthCheckExtensions.HealthCheckName,
                            _ => new StubHealthCheck(result),
                            failureStatus: null,
                            tags: null));
                    }));
            }
        });

    [Fact]
    public async Task GetHealth_DatabaseHealthy_Returns200Healthy()
    {
        await using var factory = CreateFactory(HealthCheckResult.Healthy());
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetHealth_DatabaseUnhealthy_Returns503Unhealthy()
    {
        await using var factory = CreateFactory(HealthCheckResult.Unhealthy());
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task GetHealth_DatabaseUnreachable_Returns503Unhealthy()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync());
    }

    private sealed class StubHealthCheck(HealthCheckResult result) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context, CancellationToken cancellationToken = default) =>
            Task.FromResult(result);
    }
}
