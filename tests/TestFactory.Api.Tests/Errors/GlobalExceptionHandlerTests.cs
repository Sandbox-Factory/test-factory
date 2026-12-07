using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using TestFactory.Api.Errors;

namespace TestFactory.Api.Tests.Errors;

public class GlobalExceptionHandlerTests
{
    public static TheoryData<Exception, int> ExceptionMappings => new()
    {
        { new NotFoundException("Category 7 was not found."), StatusCodes.Status404NotFound },
        { new ConflictException("A category named 'Food' already exists."), StatusCodes.Status409Conflict },
        { new ConflictException("The category is still in use."), StatusCodes.Status409Conflict },
        { new RequestValidationException("categoryId", "The category is archived."), StatusCodes.Status400BadRequest },
        { new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException("Row changed."), StatusCodes.Status409Conflict },
        { Postgres(PostgresErrorCodes.UniqueViolation), StatusCodes.Status409Conflict },
        { new Microsoft.EntityFrameworkCore.DbUpdateException("Save failed.", Postgres(PostgresErrorCodes.UniqueViolation)), StatusCodes.Status409Conflict },
        { Postgres(PostgresErrorCodes.ForeignKeyViolation), StatusCodes.Status400BadRequest },
        { Postgres(PostgresErrorCodes.CheckViolation), StatusCodes.Status400BadRequest },
        { new Microsoft.EntityFrameworkCore.DbUpdateException("Save failed.", Postgres(PostgresErrorCodes.CheckViolation)), StatusCodes.Status400BadRequest },
        { Postgres(PostgresErrorCodes.SyntaxError), StatusCodes.Status500InternalServerError },
        { new InvalidOperationException("Connection string: Password=secret"), StatusCodes.Status500InternalServerError },
        { new NullReferenceException(), StatusCodes.Status500InternalServerError },
    };

    [Theory]
    [MemberData(nameof(ExceptionMappings))]
    public void Map_Exception_ReturnsExpectedStatus(Exception exception, int expectedStatus)
    {
        var problem = GlobalExceptionHandler.Map(exception);

        Assert.Equal(expectedStatus, problem.Status);
        Assert.False(string.IsNullOrEmpty(problem.Title));
    }

    [Fact]
    public void Map_RequestValidationException_ReturnsFieldError()
    {
        var problem = GlobalExceptionHandler.Map(new RequestValidationException("categoryId", "The category is archived."));

        var validation = Assert.IsType<ValidationProblemDetails>(problem);
        var error = Assert.Single(validation.Errors);
        Assert.Equal("categoryId", error.Key);
        Assert.Equal(["The category is archived."], error.Value);
    }

    [Fact]
    public void Map_DbUpdateConcurrencyException_ReturnsChangedBySomeoneElse()
    {
        var problem = GlobalExceptionHandler.Map(new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException("Row changed."));

        Assert.Contains("changed by someone else", problem.Detail);
    }

    [Theory]
    [InlineData(PostgresErrorCodes.UniqueViolation)]
    [InlineData(PostgresErrorCodes.ForeignKeyViolation)]
    [InlineData(PostgresErrorCodes.CheckViolation)]
    public void Map_PostgresException_DoesNotLeakDatabaseMessage(string sqlState)
    {
        var problem = GlobalExceptionHandler.Map(Postgres(sqlState));

        Assert.DoesNotContain("expenses_name_key", problem.Detail);
    }

    [Fact]
    public void Map_UnhandledException_ReturnsGenericMessage()
    {
        var problem = GlobalExceptionHandler.Map(new InvalidOperationException("Password=secret"));

        Assert.DoesNotContain("secret", problem.Detail);
    }

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    public async Task TryHandleAsync_UnhandledOutsideDevelopment_WritesNoStackTrace(string environmentName)
    {
        var (handled, context, body, _) = await HandleAsync(new InvalidOperationException("boom"), environmentName);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);
        Assert.False(body.TryGetProperty("stackTrace", out _));
        Assert.False(body.TryGetProperty("exception", out _));
        Assert.DoesNotContain("boom", body.GetRawText());
    }

    [Fact]
    public async Task TryHandleAsync_UnhandledInDevelopment_WritesStackTrace()
    {
        var (_, _, body, _) = await HandleAsync(new InvalidOperationException("boom"), Environments.Development);

        Assert.Contains("boom", body.GetProperty("stackTrace").GetString());
    }

    [Fact]
    public async Task TryHandleAsync_Unhandled_LogsErrorWithTraceId()
    {
        var (_, context, body, logger) = await HandleAsync(new InvalidOperationException("boom"), Environments.Production);

        var entry = Assert.Single(logger.Entries);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.IsType<InvalidOperationException>(entry.Exception);
        Assert.Contains(context.TraceIdentifier, entry.Message);
        Assert.Equal(context.TraceIdentifier, body.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task TryHandleAsync_NotFound_WritesProblemDetailsWithoutLogging()
    {
        var (handled, context, body, logger) = await HandleAsync(new NotFoundException("Category 7 was not found."), Environments.Production);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.Equal(404, body.GetProperty("status").GetInt32());
        Assert.Equal("Category 7 was not found.", body.GetProperty("detail").GetString());
        Assert.Empty(logger.Entries);
    }

    private static PostgresException Postgres(string sqlState) =>
        new("duplicate key value violates unique constraint \"expenses_name_key\"", "ERROR", "ERROR", sqlState);

    private static async Task<(bool Handled, HttpContext Context, JsonElement Body, CapturingLogger Logger)> HandleAsync(
        Exception exception, string environmentName)
    {
        // Without an ambient activity the trace id falls back to HttpContext.TraceIdentifier.
        Activity.Current = null;

        var services = new ServiceCollection().AddLogging().AddApiErrorHandling().BuildServiceProvider();
        var logger = new CapturingLogger();
        var handler = new GlobalExceptionHandler(
            services.GetRequiredService<IProblemDetailsService>(),
            new StubHostEnvironment(environmentName),
            logger);

        var context = new DefaultHttpContext { RequestServices = services, TraceIdentifier = "trace-123" };
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(context, exception, CancellationToken.None);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);
        return (handled, context, document.RootElement.Clone(), logger);
    }

    private sealed class StubHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "TestFactory.Api";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

    internal sealed class CapturingLogger : ILogger<GlobalExceptionHandler>
    {
        public List<(LogLevel Level, Exception? Exception, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, exception, formatter(state, exception)));
    }
}
