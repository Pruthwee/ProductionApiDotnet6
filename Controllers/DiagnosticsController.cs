using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ProductionApi.Models;

namespace ProductionApi.Controllers.V1;

/// <summary>
/// Diagnostics and system info endpoints.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Produces("application/json")]
public class DiagnosticsController : ControllerBase
{
    private readonly IConfiguration _config;
    private readonly IWebHostEnvironment _env;

    public DiagnosticsController(IConfiguration config, IWebHostEnvironment env)
    {
        _config = config;
        _env = env;
    }

    /// <summary>
    /// Returns public system information (useful for container debugging).
    /// </summary>
    [HttpGet("info")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetInfo()
    {
        var info = new
        {
            Application = "ProductionApi",
            Version = "1.0.0",
            Environment = _env.EnvironmentName,
            Runtime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            OS = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            MachineName = Environment.MachineName,   // Shows container hostname in Docker
            UtcTime = DateTime.UtcNow,
            ProcessId = Environment.ProcessId,
            ThreadCount = System.Diagnostics.Process.GetCurrentProcess().Threads.Count
        };

        return Ok(ApiResponse<object>.Ok(info));
    }

    /// <summary>
    /// Returns memory and GC stats (admin only).
    /// </summary>
    [HttpGet("metrics")]
    [Authorize(Policy = "AdminOnly")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public IActionResult GetMetrics()
    {
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        var metrics = new
        {
            AllocatedMemoryMB = GC.GetTotalMemory(false) / 1024 / 1024,
            WorkingSetMB = proc.WorkingSet64 / 1024 / 1024,
            GcGen0 = GC.CollectionCount(0),
            GcGen1 = GC.CollectionCount(1),
            GcGen2 = GC.CollectionCount(2),
            Uptime = DateTime.UtcNow - proc.StartTime.ToUniversalTime()
        };

        return Ok(ApiResponse<object>.Ok(metrics));
    }
}
