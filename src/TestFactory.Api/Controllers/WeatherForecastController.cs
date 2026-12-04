using Microsoft.AspNetCore.Mvc;
using TestFactory.Api.Models;
using TestFactory.Api.Services;

namespace TestFactory.Api.Controllers;

[ApiController]
[Route("[controller]")]
public class WeatherForecastController(IWeatherForecastService forecastService) : ControllerBase
{
    public const int MaxDays = 14;

    [HttpGet(Name = "GetWeatherForecast")]
    [ProducesResponseType<IReadOnlyList<WeatherForecast>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public ActionResult<IReadOnlyList<WeatherForecast>> Get([FromQuery] int days = 5)
    {
        if (days is < 1 or > MaxDays)
        {
            return Problem(
                detail: $"'days' must be between 1 and {MaxDays}.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        return Ok(forecastService.GetForecast(days));
    }
}
