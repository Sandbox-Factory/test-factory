using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TestFactory.Api.Data;
using TestFactory.Api.Errors;
using TestFactory.Api.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IWeatherForecastService, WeatherForecastService>();
builder.Services.AddControllers();
builder.Services.AddApiErrorHandling();
builder.Services.AddHealthChecks().AddExpenseDbHealthCheck(builder.Configuration);
builder.Services.AddDbContext<AppDbContext>(options => options
    .UseNpgsql(builder.Configuration.GetExpenseDbConnectionString())
    .UseSnakeCaseNamingConvention());
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages(context => GlobalExceptionHandler.WriteProblemAsync(
    context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>(),
    context.HttpContext,
    new ProblemDetails { Status = context.HttpContext.Response.StatusCode }));

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();

// Exposes the entry point to WebApplicationFactory in the integration tests.
public partial class Program;
