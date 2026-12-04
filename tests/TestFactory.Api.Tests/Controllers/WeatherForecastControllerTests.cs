using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using TestFactory.Api.Controllers;
using TestFactory.Api.Models;
using TestFactory.Api.Services;

namespace TestFactory.Api.Tests.Controllers;

public class WeatherForecastControllerTests
{
    private readonly StubWeatherForecastService _service = new();
    private readonly WeatherForecastController _controller;

    public WeatherForecastControllerTests()
    {
        _controller = new WeatherForecastController(_service)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
    }

    [Fact]
    public void Get_WithoutDays_DefaultsToFive()
    {
        var result = _controller.Get();

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(_service.Forecast, ok.Value);
        Assert.Equal(5, _service.RequestedDays);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(WeatherForecastController.MaxDays)]
    public void Get_WithValidDays_ReturnsForecastFromService(int days)
    {
        var result = _controller.Get(days);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(_service.Forecast, ok.Value);
        Assert.Equal(days, _service.RequestedDays);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(WeatherForecastController.MaxDays + 1)]
    public void Get_WithOutOfRangeDays_ReturnsBadRequestWithoutCallingService(int days)
    {
        var result = _controller.Get(days);

        var problem = Assert.IsType<ObjectResult>(result.Result);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.StatusCode);
        Assert.IsType<ProblemDetails>(problem.Value);
        Assert.Null(_service.RequestedDays);
    }

    private sealed class StubWeatherForecastService : IWeatherForecastService
    {
        public IReadOnlyList<WeatherForecast> Forecast { get; } =
            [new WeatherForecast { Date = new DateOnly(2026, 1, 1), TemperatureC = 20, Summary = "Mild" }];

        public int? RequestedDays { get; private set; }

        public IReadOnlyList<WeatherForecast> GetForecast(int days)
        {
            RequestedDays = days;
            return Forecast;
        }
    }
}
