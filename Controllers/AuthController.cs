using Microsoft.AspNetCore.Mvc;
using ProductionApi.Models;
using ProductionApi.Services;
using ProductionApi.Configuration;
using Microsoft.Extensions.Options;

namespace ProductionApi.Controllers.V1;

/// <summary>
/// Authentication endpoints.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/[controller]")]
[Produces("application/json")]
public class AuthController : ControllerBase
{
    private readonly ITokenService _tokenService;
    private readonly JwtSettings _jwtSettings;
    private readonly ILogger<AuthController> _logger;

    public AuthController(
        ITokenService tokenService,
        IOptions<JwtSettings> jwtOptions,
        ILogger<AuthController> logger)
    {
        _tokenService = tokenService;
        _jwtSettings = jwtOptions.Value;
        _logger = logger;
    }

    /// <summary>
    /// Login and receive a JWT token.
    /// </summary>
    /// <remarks>
    /// Demo credentials: admin@example.com / Admin@123 (role: Admin)
    ///                   user@example.com / User@123 (role: User)
    /// </remarks>
    [HttpPost("login")]
    [ProducesResponseType(typeof(ApiResponse<LoginResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public IActionResult Login([FromBody] LoginRequest request)
    {
        // Demo user store — replace with real DB lookup + password hashing in production
        var users = new Dictionary<string, (string Id, string Role)>
        {
            ["admin@example.com"] = ("admin-001", "Admin"),
            ["user@example.com"] = ("user-001", "User")
        };

        var passwords = new Dictionary<string, string>
        {
            ["admin@example.com"] = "Admin@123",
            ["user@example.com"] = "User@123"
        };

        if (!users.TryGetValue(request.Email, out var user) ||
            !passwords.TryGetValue(request.Email, out var pwd) ||
            pwd != request.Password)
        {
            _logger.LogWarning("Failed login attempt for {Email}", request.Email);
            return Unauthorized(ApiResponse<object>.Fail("Invalid credentials"));
        }

        var token = _tokenService.GenerateToken(user.Id, request.Email, user.Role);
        var response = new LoginResponse
        {
            Token = token,
            Email = request.Email,
            Role = user.Role,
            ExpiresAt = DateTime.UtcNow.AddMinutes(_jwtSettings.ExpiryMinutes)
        };

        _logger.LogInformation("Successful login for {Email} with role {Role}", request.Email, user.Role);
        return Ok(ApiResponse<LoginResponse>.Ok(response, "Login successful"));
    }
}
