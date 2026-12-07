using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using TestFactory.Api.Services;

namespace TestFactory.Api.Tests.Services;

public class DatabaseHealthCheckExtensionsTests
{
    private static IConfiguration BuildConfiguration(string? connectionString) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:ExpenseDb"] = connectionString,
            })
            .Build();

    private static ServiceProvider BuildProvider(string connectionString)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHealthChecks().AddExpenseDbHealthCheck(BuildConfiguration(connectionString));
        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddExpenseDbHealthCheck_ConnectionStringConfigured_RegistersDatabaseCheck()
    {
        using var provider = BuildProvider("Host=localhost;Database=expense_tracker");

        var options = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value;

        var registration = Assert.Single(options.Registrations);
        Assert.Equal(DatabaseHealthCheckExtensions.HealthCheckName, registration.Name);
        Assert.Contains("db", registration.Tags);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void AddExpenseDbHealthCheck_ConnectionStringMissing_Throws(string? connectionString)
    {
        var builder = new ServiceCollection().AddHealthChecks();

        var exception = Assert.Throws<InvalidOperationException>(
            () => builder.AddExpenseDbHealthCheck(BuildConfiguration(connectionString)));
        Assert.Contains("ConnectionStrings:ExpenseDb", exception.Message);
    }

    [Fact]
    public async Task CheckHealthAsync_DatabaseUnreachable_ReturnsUnhealthy()
    {
        using var provider = BuildProvider(
            "Host=127.0.0.1;Port=1;Database=expense_tracker;Username=placeholder;Password=placeholder;Timeout=2");

        var report = await provider.GetRequiredService<HealthCheckService>().CheckHealthAsync();

        Assert.Equal(HealthStatus.Unhealthy, report.Status);
    }
}
