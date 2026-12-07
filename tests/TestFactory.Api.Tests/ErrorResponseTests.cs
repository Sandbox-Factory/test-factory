using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using TestFactory.Api.Errors;
using TestFactory.Api.Models;
using TestFactory.Api.Services;
using TestFactory.Api.Validation;

namespace TestFactory.Api.Tests;

/// <summary>Checks the shape of error responses through the API's real HTTP pipeline.</summary>
public class ErrorResponseTests
{
    private const string ProblemJson = "application/problem+json";

    private static WebApplicationFactory<Program> CreateFactory(
        string environment = "Production", CapturingLoggerProvider? loggerProvider = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment(environment);
            builder.UseSetting(
                $"ConnectionStrings:{DatabaseHealthCheckExtensions.ConnectionStringName}",
                TestDatabase.UnreachableConnectionString());
            builder.ConfigureTestServices(services =>
            {
                services.AddControllers().AddApplicationPart(typeof(ErrorTestController).Assembly);
                if (loggerProvider is not null)
                {
                    services.AddSingleton<ILoggerProvider>(loggerProvider);
                }
            });
        });

    [Fact]
    public async Task Post_InvalidBody_Returns400WithJsonFieldNames()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/test-errors/expenses",
            new { description = "", amount = 12.345m, currency = "euro", month = "2026-03" });

        var body = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        var errors = body.GetProperty("errors");
        Assert.Equal(["amount", "currency", "description"],
            errors.EnumerateObject().Select(p => p.Name).Order());
        Assert.Contains("decimal places", errors.GetProperty("amount")[0].GetString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1_000_001)]
    public async Task Post_AmountOutOfRange_Returns400ForAmount(decimal amount)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/test-errors/expenses",
            new { description = "Lunch", amount, currency = "EUR", month = "2026-03" });

        var body = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(["amount"], body.GetProperty("errors").EnumerateObject().Select(p => p.Name));
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("March")]
    public async Task Post_InvalidYearMonth_Returns400ForMonth(string month)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/test-errors/expenses",
            new { description = "Lunch", amount = 12.34m, currency = "EUR", month });

        var body = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(["month"], body.GetProperty("errors").EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task Post_ValidBody_Returns200WithParsedMonth()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/test-errors/expenses",
            new { description = "Lunch", amount = 12.34m, currency = "EUR", month = "2026-03" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("2026-03", body.GetProperty("month").GetString());
    }

    [Theory]
    [InlineData("/test-errors/items/abc?month=2026-03", "id")]
    [InlineData("/test-errors/items/0?month=2026-03", "id")]
    [InlineData("/test-errors/items/1?month=2026-3", "month")]
    [InlineData("/test-errors/items/1?month=2026-03&pageSize=0", "pageSize")]
    public async Task Get_InvalidRouteOrQuery_Returns400ForField(string url, string field)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(url);

        var body = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal([field], body.GetProperty("errors").EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task Get_ValidRouteAndQuery_Returns200()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/test-errors/items/1?month=2026-03&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Get_UnknownRoute_Returns404ProblemDetails()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/does-not-exist");

        await AssertProblemAsync(response, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_UnsupportedMethod_Returns405ProblemDetails()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.DeleteAsync("/test-errors/expenses");

        await AssertProblemAsync(response, HttpStatusCode.MethodNotAllowed);
    }

    [Theory]
    [InlineData("/test-errors/unauthorized")]
    [InlineData("/test-errors/raw-unauthorized")]
    public async Task Get_Unauthorized_Returns401ProblemDetails(string url)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync(url);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("not-found", HttpStatusCode.NotFound)]
    [InlineData("conflict", HttpStatusCode.Conflict)]
    [InlineData("concurrency", HttpStatusCode.Conflict)]
    [InlineData("unique", HttpStatusCode.Conflict)]
    [InlineData("foreign-key", HttpStatusCode.BadRequest)]
    [InlineData("check", HttpStatusCode.BadRequest)]
    [InlineData("unhandled", HttpStatusCode.InternalServerError)]
    public async Task Get_ThrownException_ReturnsMappedProblemDetails(string kind, HttpStatusCode expected)
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/test-errors/throw/{kind}");

        var body = await AssertProblemAsync(response, expected);
        Assert.Equal((int)expected, body.GetProperty("status").GetInt32());
    }

    [Fact]
    public async Task Get_RequestValidationException_Returns400WithFieldError()
    {
        await using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/test-errors/throw/request-validation");

        var body = await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("The category is archived.", body.GetProperty("errors").GetProperty("categoryId")[0].GetString());
    }

    [Fact]
    public async Task Get_UnhandledExceptionInProduction_Returns500WithoutStackTraceAndLogsTraceId()
    {
        var loggerProvider = new CapturingLoggerProvider();
        await using var factory = CreateFactory(loggerProvider: loggerProvider);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/test-errors/throw/unhandled");

        var body = await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        var raw = body.GetRawText();
        Assert.DoesNotContain("Password=placeholder", raw);
        Assert.DoesNotContain("ErrorTestController", raw);
        Assert.False(body.TryGetProperty("stackTrace", out _));

        var traceId = body.GetProperty("traceId").GetString()!;
        var entry = Assert.Single(loggerProvider.Entries, e => e.Category == typeof(GlobalExceptionHandler).FullName);
        Assert.Equal(LogLevel.Error, entry.Level);
        Assert.Contains(traceId, entry.Message);
    }

    [Fact]
    public async Task Get_UnhandledExceptionInDevelopment_Returns500WithStackTrace()
    {
        await using var factory = CreateFactory(Environments.Development);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/test-errors/throw/unhandled");

        var body = await AssertProblemAsync(response, HttpStatusCode.InternalServerError);
        Assert.Contains(nameof(ErrorTestController), body.GetProperty("stackTrace").GetString());
    }

    private static async Task<JsonElement> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(ProblemJson, response.Content.Headers.ContentType?.MediaType);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)expected, body.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrEmpty(body.GetProperty("title").GetString()));
        Assert.False(string.IsNullOrEmpty(body.GetProperty("traceId").GetString()));
        return body;
    }

    internal sealed class CapturingLoggerProvider : ILoggerProvider
    {
        private readonly List<(string Category, LogLevel Level, string Message)> _entries = [];

        public IReadOnlyList<(string Category, LogLevel Level, string Message)> Entries
        {
            get { lock (_entries) { return _entries.ToArray(); } }
        }

        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

        public void Dispose()
        {
        }

        private sealed class Logger(CapturingLoggerProvider provider, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                lock (provider._entries)
                {
                    provider._entries.Add((category, logLevel, formatter(state, exception)));
                }
            }
        }
    }
}

public sealed record TestExpenseRequest(
    [Required, StringLength(50, MinimumLength = 1)] string? Description,
    [Range(typeof(decimal), "0.01", "1000000"), MaxDecimalPlaces(2)] decimal Amount,
    [Required, RegularExpression("^[A-Z]{3}$")] string? Currency,
    YearMonth Month);

[ApiController]
[Route("test-errors")]
public sealed class ErrorTestController : ControllerBase
{
    [HttpPost("expenses")]
    public ActionResult<TestExpenseRequest> Create(TestExpenseRequest request) => Ok(request);

    [HttpGet("items/{id}")]
    public IActionResult GetItem(
        [Range(1, int.MaxValue)] int id,
        [FromQuery, Required] YearMonth? month,
        [FromQuery, Range(1, 100)] int pageSize = 20) => Ok(new { id, month, pageSize });

    [HttpGet("unauthorized")]
    public IActionResult GetUnauthorized() => Unauthorized();

    [HttpGet("raw-unauthorized")]
    public void GetRawUnauthorized() => Response.StatusCode = StatusCodes.Status401Unauthorized;

    [HttpGet("throw/{kind}")]
    public IActionResult Throw(string kind) => throw (kind switch
    {
        "not-found" => new NotFoundException("Category 7 was not found."),
        "conflict" => new ConflictException("A category named 'Food' already exists."),
        "request-validation" => new RequestValidationException("categoryId", "The category is archived."),
        "concurrency" => new Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException("Row changed."),
        "unique" => new Microsoft.EntityFrameworkCore.DbUpdateException("Save failed.", Postgres(PostgresErrorCodes.UniqueViolation)),
        "foreign-key" => Postgres(PostgresErrorCodes.ForeignKeyViolation),
        "check" => Postgres(PostgresErrorCodes.CheckViolation),
        _ => new InvalidOperationException("Connection failed: Password=placeholder"),
    });

    private static PostgresException Postgres(string sqlState) =>
        new("constraint violated", "ERROR", "ERROR", sqlState);
}
