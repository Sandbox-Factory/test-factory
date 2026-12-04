using TestFactory.Api.Services;

namespace TestFactory.Api.Tests.Services;

public class WeatherForecastServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    private readonly WeatherForecastService _service = new(new FixedTimeProvider(Now));

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    public void GetForecast_ReturnsRequestedNumberOfDays(int days)
    {
        var result = _service.GetForecast(days);

        Assert.Equal(days, result.Count);
    }

    [Fact]
    public void GetForecast_ReturnsConsecutiveDatesStartingTomorrow()
    {
        var result = _service.GetForecast(3);

        Assert.Equal(
            [new DateOnly(2026, 1, 16), new DateOnly(2026, 1, 17), new DateOnly(2026, 1, 18)],
            result.Select(f => f.Date));
    }

    [Fact]
    public void GetForecast_ProducesTemperaturesAndSummariesWithinKnownValues()
    {
        var result = _service.GetForecast(50);

        Assert.All(result, forecast =>
        {
            Assert.InRange(
                forecast.TemperatureC,
                WeatherForecastService.MinTemperatureC,
                WeatherForecastService.MaxTemperatureC - 1);
            Assert.Contains(forecast.Summary, WeatherForecastService.Summaries);
        });
    }

    [Fact]
    public void GetForecast_NegativeDays_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _service.GetForecast(-1));
    }
}
