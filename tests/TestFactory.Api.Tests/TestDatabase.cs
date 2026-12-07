using Npgsql;

namespace TestFactory.Api.Tests;

/// <summary>Database settings for tests. No real database or credentials are involved.</summary>
public static class TestDatabase
{
    /// <summary>
    /// A connection string for a PostgreSQL server that is never reachable: port 1 on loopback,
    /// with a short timeout so health checks fail fast.
    /// </summary>
    public static string UnreachableConnectionString() =>
        new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = 1,
            Database = "test",
            Timeout = 2,
        }.ConnectionString;
}
