using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductionApi.Models;
using ProductionApi.Services;

namespace ProductionApi.Controllers.V1;

/// <summary>
/// Weather forecast endpoints (v1).
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Produces("application/json")]
public class WeatherController : ControllerBase
{
    private readonly IWeatherService _weatherService;
    private readonly ILogger<WeatherController> _logger;

    public WeatherController(IWeatherService weatherService, ILogger<WeatherController> logger)
    {
        _weatherService = weatherService;
        _logger = logger;
    }

    /// <summary>
    /// Get weather forecasts.
    /// </summary>
    /// <param name="count">Number of days to forecast (1–14).</param>
    /// <returns>List of weather forecasts.</returns>
    [HttpGet]
    [Authorize]
    [ResponseCache(Duration = 60, Location = ResponseCacheLocation.Any, VaryByHeader = "Authorization")]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<WeatherForecast>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult GetForecasts([FromQuery] int count = 5)
    {
        if (count < 1 || count > 14)
            return BadRequest(ApiResponse<object>.Fail("Count must be between 1 and 14"));

        var correlationId = HttpContext.Items["CorrelationId"]?.ToString();
        _logger.LogInformation("Fetching {Count} weather forecasts | CorrelationId: {CorrelationId}", count, correlationId);

        var forecasts = _weatherService.GetForecasts(count);
        return Ok(ApiResponse<IEnumerable<WeatherForecast>>.Ok(forecasts, traceId: correlationId));
    }

    /// <summary>
    /// Get a single day's forecast (admin only).
    /// </summary>
    [HttpGet("{day:int}")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(typeof(ApiResponse<WeatherForecast>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public IActionResult GetForecastByDay(int day)
    {
        if (day < 1 || day > 14)
            return NotFound(ApiResponse<object>.Fail($"No forecast for day {day}"));

        var forecast = _weatherService.GetForecasts(day).Last();
        return Ok(ApiResponse<WeatherForecast>.Ok(forecast));
    }
}
