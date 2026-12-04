using TestFactory.Api.Models;

namespace TestFactory.Api.Services;

public interface IWeatherForecastService
{
    IReadOnlyList<WeatherForecast> GetForecast(int days);
}
