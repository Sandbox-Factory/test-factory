using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Npgsql;

namespace TestFactory.Api.Errors;

/// <summary>Turns exceptions thrown by the API into ProblemDetails responses.</summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    // EF Core is not referenced by this project, so its exception is recognised by name.
    public const string DbUpdateConcurrencyExceptionTypeName = "Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problem = Map(exception);

        if (problem.Status == StatusCodes.Status500InternalServerError)
        {
            var traceId = GetTraceId(httpContext);
            logger.LogError(exception, "Unhandled exception for {Method} {Path}. TraceId: {TraceId}",
                httpContext.Request.Method, httpContext.Request.Path, traceId);

            if (environment.IsDevelopment())
            {
                problem.Extensions["exception"] = exception.GetType().FullName;
                problem.Extensions["stackTrace"] = exception.ToString();
            }
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        await WriteProblemAsync(problemDetailsService, httpContext, problem, exception);
        return true;
    }

    /// <summary>
    /// Writes <paramref name="problem"/> through the ProblemDetails service, or directly as
    /// <c>application/problem+json</c> when no registered writer accepts the request (for example
    /// <c>Accept: text/html</c>), so every error keeps its fields and <c>traceId</c>.
    /// </summary>
    public static async Task WriteProblemAsync(
        IProblemDetailsService problemDetailsService,
        HttpContext httpContext,
        ProblemDetails problem,
        Exception? exception = null)
    {
        if (await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problem,
                Exception = exception,
            }))
        {
            return;
        }

        problem.Status ??= httpContext.Response.StatusCode;
        problem.Title ??= ReasonPhrases.GetReasonPhrase(problem.Status.Value);
        problem.Extensions.TryAdd("traceId", GetTraceId(httpContext));

        var serializerOptions = httpContext.RequestServices?
                .GetService<IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>()?.Value.SerializerOptions
            ?? new JsonSerializerOptions(JsonSerializerDefaults.Web);

        await httpContext.Response.WriteAsJsonAsync(problem, problem.GetType(), serializerOptions,
            "application/problem+json", httpContext.RequestAborted);
    }

    /// <summary>Maps an exception to the ProblemDetails returned to the client.</summary>
    public static ProblemDetails Map(Exception exception)
    {
        if (IsConcurrencyConflict(exception))
        {
            return Problem(StatusCodes.Status409Conflict,
                "The resource was changed by someone else. Reload it and try again.");
        }

        switch (exception)
        {
            case NotFoundException:
                return Problem(StatusCodes.Status404NotFound, exception.Message);
            case ConflictException:
                return Problem(StatusCodes.Status409Conflict, exception.Message);
            case RequestValidationException validation:
                return new ValidationProblemDetails(new Dictionary<string, string[]>
                {
                    [validation.Field] = [validation.Message],
                })
                {
                    Status = StatusCodes.Status400BadRequest,
                };
            case BadHttpRequestException badRequest:
                return MapBadHttpRequest(badRequest);
        }

        // Constraint details (table, column, values) are not returned because they reveal the schema.
        return FindPostgresException(exception)?.SqlState switch
        {
            PostgresErrorCodes.UniqueViolation => Problem(StatusCodes.Status409Conflict,
                "A resource with the same unique value already exists."),
            PostgresErrorCodes.ForeignKeyViolation => Problem(StatusCodes.Status400BadRequest,
                "The request refers to a resource that does not exist or is still in use."),
            PostgresErrorCodes.CheckViolation => Problem(StatusCodes.Status400BadRequest,
                "The request contains a value that is not allowed."),
            _ => Problem(StatusCodes.Status500InternalServerError,
                "An unexpected error occurred. Quote the traceId when reporting the problem."),
        };
    }

    // The server's message can describe internals (limits, parser state), so only its status is kept.
    private static ProblemDetails MapBadHttpRequest(BadHttpRequestException exception)
    {
        var status = exception.StatusCode is >= 400 and < 500
            ? exception.StatusCode
            : StatusCodes.Status400BadRequest;

        return Problem(status, status switch
        {
            StatusCodes.Status413PayloadTooLarge => "The request body is too large.",
            StatusCodes.Status408RequestTimeout => "The request was not received in time.",
            _ => "The request could not be read.",
        });
    }

    private static ProblemDetails Problem(int status, string detail) =>
        new() { Status = status, Title = ReasonPhrases.GetReasonPhrase(status), Detail = detail };

    private static bool IsConcurrencyConflict(Exception exception)
    {
        for (var type = exception.GetType(); type is not null; type = type.BaseType)
        {
            if (type.FullName == DbUpdateConcurrencyExceptionTypeName)
            {
                return true;
            }
        }

        return false;
    }

    // EF Core wraps database errors (DbUpdateException), so the whole inner chain is searched.
    private static PostgresException? FindPostgresException(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres)
            {
                return postgres;
            }
        }

        return null;
    }

    internal static string GetTraceId(HttpContext httpContext) =>
        Activity.Current?.Id ?? httpContext.TraceIdentifier;
}
