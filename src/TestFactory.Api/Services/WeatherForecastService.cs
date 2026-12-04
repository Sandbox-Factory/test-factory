using TestFactory.Api.Models;

namespace TestFactory.Api.Services;

public class WeatherForecastService(TimeProvider timeProvider) : IWeatherForecastService
{
    public const int MinTemperatureC = -20;
    public const int MaxTemperatureC = 55;

    public static readonly IReadOnlyList<string> Summaries =
    [
        "Freezing", "Bracing", "Chilly", "Cool", "Mild", "Warm", "Balmy", "Hot", "Sweltering", "Scorching"
    ];

    public IReadOnlyList<WeatherForecast> GetForecast(int days)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(days);

        var today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);

        return Enumerable.Range(1, days)
            .Select(index => new WeatherForecast
            {
                Date = today.AddDays(index),
                TemperatureC = Random.Shared.Next(MinTemperatureC, MaxTemperatureC),
                Summary = Summaries[Random.Shared.Next(Summaries.Count)]
            })
            .ToArray();
    }
}
