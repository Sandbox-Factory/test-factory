using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using TestFactory.Api.Data;
using TestFactory.Api.Services;

namespace TestFactory.Api.Tests.Data;

/// <summary>Builds the EF model offline; no connection to PostgreSQL is ever opened.</summary>
public class AppDbContextTests
{
    private const string NpgsqlProviderName = "Npgsql.EntityFrameworkCore.PostgreSQL";

    private static ModelContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(TestDatabase.UnreachableConnectionString())
            .UseSnakeCaseNamingConvention()
            .Options;
        return new ModelContext(options);
    }

    private static (IEntityType Entity, IProperty Property) GetProperty(ModelContext context, string name)
    {
        var entity = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(TestExpense))!;
        return (entity, entity.FindProperty(name)!);
    }

    [Fact]
    public void Model_DecimalProperty_HasPrecision12Scale2()
    {
        using var context = CreateContext();

        var (_, property) = GetProperty(context, nameof(TestExpense.Amount));

        Assert.Equal(12, property.GetPrecision());
        Assert.Equal(2, property.GetScale());
    }

    [Fact]
    public void Model_DecimalProperty_MapsToNumeric12And2()
    {
        using var context = CreateContext();

        var (_, property) = GetProperty(context, nameof(TestExpense.Amount));

        Assert.Equal("numeric(12,2)", property.GetColumnType());
    }

    [Fact]
    public void Model_StringProperty_HasDefaultMaxLength()
    {
        using var context = CreateContext();

        var (_, property) = GetProperty(context, nameof(TestExpense.Description));

        Assert.Equal(AppDbContext.DefaultStringMaxLength, property.GetMaxLength());
    }

    [Fact]
    public void Model_StringPropertyWithExplicitMaxLength_KeepsExplicitValue()
    {
        using var context = CreateContext();

        var (_, property) = GetProperty(context, nameof(TestExpense.Code));

        Assert.Equal(10, property.GetMaxLength());
    }

    [Fact]
    public void Model_DateOnlyProperty_MapsToDateColumn()
    {
        using var context = CreateContext();

        var (_, property) = GetProperty(context, nameof(TestExpense.SpentOn));

        Assert.Equal("date", property.FindAnnotation(RelationalAnnotationNames.ColumnType)?.Value);
    }

    [Theory]
    [InlineData(nameof(TestExpense.Id), "id")]
    [InlineData(nameof(TestExpense.Amount), "amount")]
    [InlineData(nameof(TestExpense.SpentOn), "spent_on")]
    [InlineData(nameof(TestExpense.CategoryName), "category_name")]
    public void Model_Property_UsesSnakeCaseColumnName(string propertyName, string expectedColumn)
    {
        using var context = CreateContext();

        var (entity, property) = GetProperty(context, propertyName);
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());

        Assert.Equal(expectedColumn, property.GetColumnName(table));
    }

    [Fact]
    public void Model_Entity_UsesSnakeCaseTableName()
    {
        using var context = CreateContext();

        var (entity, _) = GetProperty(context, nameof(TestExpense.Id));

        Assert.Equal("expense_items", entity.GetTableName());
    }

    [Fact]
    public void Database_Configured_UsesNpgsqlProvider()
    {
        using var context = CreateContext();

        Assert.Equal(NpgsqlProviderName, context.Database.ProviderName);
    }

    [Fact]
    public void AppDbContext_ResolvedFromHost_UsesNpgsqlProvider()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting(
                $"ConnectionStrings:{DatabaseHealthCheckExtensions.ConnectionStringName}",
                TestDatabase.UnreachableConnectionString()));
        using var scope = factory.Services.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(NpgsqlProviderName, context.Database.ProviderName);
    }

    [Fact]
    public void AppDbContext_ResolvedFromHost_UsesConfiguredConnectionString()
    {
        var connectionString = TestDatabase.UnreachableConnectionString();
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting(
                $"ConnectionStrings:{DatabaseHealthCheckExtensions.ConnectionStringName}",
                connectionString));
        using var scope = factory.Services.CreateScope();

        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        Assert.Equal(connectionString, context.Database.GetConnectionString());
    }

    [Fact]
    public void AppDbContext_ResolvedFromHost_UsesSnakeCaseNaming()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.UseSetting(
                $"ConnectionStrings:{DatabaseHealthCheckExtensions.ConnectionStringName}",
                TestDatabase.UnreachableConnectionString()));
        using var scope = factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var extensionNames = context.GetService<IDbContextOptions>().Extensions
            .Select(e => e.GetType().Name);

        Assert.Contains("NamingConventionsOptionsExtension", extensionNames);
    }

    /// <summary>Test-only context: adds an entity to the model while inheriting the production conventions.</summary>
    private sealed class ModelContext(DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        public DbSet<TestExpense> Expenses => Set<TestExpense>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Entity<TestExpense>(entity =>
            {
                entity.ToTable("expense_items");
                entity.Property(e => e.Code).HasMaxLength(10);
            });
        }
    }

    private sealed class TestExpense
    {
        public int Id { get; set; }
        public decimal Amount { get; set; }
        public string Description { get; set; } = "";
        public string Code { get; set; } = "";
        public DateOnly SpentOn { get; set; }
        public string CategoryName { get; set; } = "";
    }
}
