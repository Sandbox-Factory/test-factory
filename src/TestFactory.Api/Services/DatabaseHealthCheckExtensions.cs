namespace TestFactory.Api.Services;

public static class DatabaseHealthCheckExtensions
{
    public const string ConnectionStringName = "ExpenseDb";
    public const string HealthCheckName = "expense-db";

    public static IHealthChecksBuilder AddExpenseDbHealthCheck(this IHealthChecksBuilder builder, IConfiguration configuration)
    {
        return builder.AddNpgSql(GetExpenseDbConnectionString(configuration), name: HealthCheckName);
    }

    public static string GetExpenseDbConnectionString(this IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string 'ConnectionStrings:{ConnectionStringName}' is not configured. " +
                $"Set it with user secrets locally (see README), or via the " +
                $"'ConnectionStrings__{ConnectionStringName}' environment variable.");
        }

        return connectionString;
    }
}
