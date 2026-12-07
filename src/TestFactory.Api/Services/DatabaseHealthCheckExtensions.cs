namespace TestFactory.Api.Services;

public static class DatabaseHealthCheckExtensions
{
    public const string ConnectionStringName = "ExpenseDb";
    public const string HealthCheckName = "expense-db";

    public static IHealthChecksBuilder AddExpenseDbHealthCheck(this IHealthChecksBuilder builder, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string 'ConnectionStrings:{ConnectionStringName}' is not configured. " +
                $"Set it in appsettings.Development.json or user secrets locally, or via the " +
                $"'ConnectionStrings__{ConnectionStringName}' environment variable.");
        }

        return builder.AddNpgSql(connectionString, name: HealthCheckName, tags: ["db"]);
    }
}
