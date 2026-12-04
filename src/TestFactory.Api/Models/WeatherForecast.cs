namespace TestFactory.Api.Models;

public class WeatherForecast
{
    public DateOnly Date { get; set; }

    public int TemperatureC { get; set; }

    public int TemperatureF => 32 + (int)Math.Round(TemperatureC * 9 / 5.0);

    public string? Summary { get; set; }
}
