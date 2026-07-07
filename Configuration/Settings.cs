namespace ProductionApi.Configuration;

public class JwtSettings
{
    public string Secret { get; set; } = string.Empty;
    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public int ExpiryMinutes { get; set; } = 60;
    public int RefreshTokenExpiryDays { get; set; } = 7;
}

public class AppSettings
{
    public string Name { get; set; } = "ProductionApi";
    public string Version { get; set; } = "1.0.0";
    public bool EnableDetailedErrors { get; set; } = false;
}
