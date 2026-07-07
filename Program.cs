using System.Text;
using System.Reflection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using FluentValidation;
using FluentValidation.AspNetCore;
using AspNetCoreRateLimit;
using ProductionApi.Configuration;
using ProductionApi.Extensions;
using ProductionApi.Middleware;
using ProductionApi.HealthChecks;
using ProductionApi.Services;
using ProductionApi.Filters;

// ============================================================
// BLOCKER 1: Bootstrap Serilog early so startup errors are logged
// ============================================================
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    Log.Information("Starting ProductionApi...");

    var builder = WebApplication.CreateBuilder(args);

    // ============================================================
    // BLOCKER 1 (continued): Structured logging with Serilog
    // ============================================================
    builder.Host.UseSerilog((ctx, lc) => lc
        .ReadFrom.Configuration(ctx.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithEnvironmentName()
        .Enrich.WithThreadId()
        .Enrich.WithProcessId()
        .Enrich.WithProperty("Application", "ProductionApi")
        .WriteTo.Console(outputTemplate:
            "[{Timestamp:HH:mm:ss} {Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}")
        .WriteTo.File(
            path: "logs/api-.log",
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 7,
            outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {CorrelationId} {Message:lj}{NewLine}{Exception}")
    );

    // ============================================================
    // BLOCKER 2: Environment-based configuration (no hardcoded secrets)
    // ============================================================
    builder.Configuration
        .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
        .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true)
        .AddEnvironmentVariables()   // Docker env vars override appsettings
        .AddCommandLine(args);

    var jwtSettings = builder.Configuration.GetSection("JwtSettings").Get<JwtSettings>()
        ?? throw new InvalidOperationException("JwtSettings missing from configuration.");

    builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("JwtSettings"));
    builder.Services.Configure<AppSettings>(builder.Configuration.GetSection("AppSettings"));

    // ============================================================
    // BLOCKER 3: JWT Authentication
    // ============================================================
    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidAudience = jwtSettings.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Secret)),
            ClockSkew = TimeSpan.Zero
        };
        options.Events = new JwtBearerEvents
        {
            OnAuthenticationFailed = ctx =>
            {
                if (ctx.Exception is SecurityTokenExpiredException)
                    ctx.Response.Headers.Add("Token-Expired", "true");
                return Task.CompletedTask;
            }
        };
    });

    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
        options.AddPolicy("UserOrAdmin", policy => policy.RequireRole("User", "Admin"));
    });

    // ============================================================
    // BLOCKER 4: API Versioning
    // ============================================================
    builder.Services.AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1, 0);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
    });
    builder.Services.AddVersionedApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";
        options.SubstituteApiVersionInUrl = true;
    });

    // ============================================================
    // BLOCKER 5: Swagger / OpenAPI with versioning + JWT support
    // ============================================================
    builder.Services.AddSwaggerGen(options =>
    {
        var provider = builder.Services.BuildServiceProvider()
            .GetRequiredService<IApiVersionDescriptionProvider>();

        foreach (var description in provider.ApiVersionDescriptions)
        {
            options.SwaggerDoc(description.GroupName, new OpenApiInfo
            {
                Title = "Production API",
                Version = description.ApiVersion.ToString(),
                Description = "Production-grade ASP.NET Core 6 Web API",
                Contact = new OpenApiContact { Name = "API Team", Email = "api@example.com" }
            });
        }

        var secDef = new OpenApiSecurityScheme
        {
            Name = "Authorization",
            Type = SecuritySchemeType.Http,
            Scheme = "Bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Enter: Bearer {token}"
        };
        options.AddSecurityDefinition("Bearer", secDef);
        options.AddSecurityRequirement(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                },
                Array.Empty<string>()
            }
        });

        var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
        var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
        if (File.Exists(xmlPath))
            options.IncludeXmlComments(xmlPath);
    });

    // ============================================================
    // BLOCKER 6: CORS — environment-aware, not wildcard in prod
    // ============================================================
    var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>() ?? Array.Empty<string>();
    builder.Services.AddCors(options =>
    {
        options.AddPolicy("ProductionCors", policy =>
        {
            if (builder.Environment.IsDevelopment())
                policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader();
            else
                policy.WithOrigins(allowedOrigins)
                      .AllowAnyMethod()
                      .AllowAnyHeader()
                      .AllowCredentials();
        });
    });

    // ============================================================
    // BLOCKER 7: Rate Limiting (per IP + per client ID)
    // ============================================================
    builder.Services.AddMemoryCache();
    builder.Services.Configure<IpRateLimitOptions>(builder.Configuration.GetSection("IpRateLimiting"));
    builder.Services.Configure<ClientRateLimitOptions>(builder.Configuration.GetSection("ClientRateLimiting"));
    builder.Services.AddSingleton<IIpPolicyStore, MemoryCacheIpPolicyStore>();
    builder.Services.AddSingleton<IClientPolicyStore, MemoryCacheClientPolicyStore>();
    builder.Services.AddSingleton<IRateLimitCounterStore, MemoryCacheRateLimitCounterStore>();
    builder.Services.AddSingleton<IRateLimitConfiguration, RateLimitConfiguration>();
    builder.Services.AddSingleton<IProcessingStrategy, AsyncKeyLockProcessingStrategy>();
    builder.Services.AddInMemoryRateLimiting();

    // ============================================================
    // BLOCKER 8: Response Compression (saves bandwidth in containers)
    // ============================================================
    builder.Services.AddResponseCompression(options =>
    {
        options.EnableForHttps = true;
        options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProvider>();
        options.Providers.Add<Microsoft.AspNetCore.ResponseCompression.BrotliCompressionProvider>();
    });
    builder.Services.Configure<Microsoft.AspNetCore.ResponseCompression.GzipCompressionProviderOptions>(options =>
        options.Level = System.IO.Compression.CompressionLevel.Fastest);

    // ============================================================
    // BLOCKER 9: Health Checks (liveness + readiness for K8s/Docker)
    // ============================================================
    builder.Services.AddHealthChecks()
        .AddCheck<LivenessHealthCheck>("liveness", tags: new[] { "live" })
        .AddCheck<ReadinessHealthCheck>("readiness", tags: new[] { "ready" })
        .AddCheck<MemoryHealthCheck>("memory", tags: new[] { "ready" });

    // ============================================================
    // BLOCKER 10: FluentValidation
    // ============================================================
    builder.Services.AddFluentValidationAutoValidation();
    builder.Services.AddFluentValidationClientsideAdapters();
    builder.Services.AddValidatorsFromAssemblyContaining<Program>();

    // ============================================================
    // BLOCKER 11: Response Caching
    // ============================================================
    builder.Services.AddResponseCaching();

    // ============================================================
    // Application services
    // ============================================================
    builder.Services.AddScoped<ITokenService, TokenService>();
    builder.Services.AddScoped<IWeatherService, WeatherService>();
    builder.Services.AddHttpContextAccessor();

    // ============================================================
    // BLOCKER 12: Global exception filter + problem details
    // ============================================================
    builder.Services.AddControllers(options =>
    {
        options.Filters.Add<GlobalExceptionFilter>();
        options.ReturnHttpNotAcceptable = true;
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        // Consistent validation error response
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value!.Errors.Select(e => e.ErrorMessage).ToArray());

            var result = new
            {
                Type = "https://tools.ietf.org/html/rfc7231#section-6.5.1",
                Title = "Validation Failed",
                Status = 400,
                Errors = errors,
                TraceId = context.HttpContext.TraceIdentifier
            };

            return new BadRequestObjectResult(result);
        };
    });

    builder.Services.AddEndpointsApiExplorer();

    // ============================================================
    // Build
    // ============================================================
    var app = builder.Build();

    // ============================================================
    // BLOCKER 13: Security Headers middleware
    // ============================================================
    app.Use(async (context, next) =>
    {
        context.Response.Headers.Add("X-Content-Type-Options", "nosniff");
        context.Response.Headers.Add("X-Frame-Options", "DENY");
        context.Response.Headers.Add("X-XSS-Protection", "1; mode=block");
        context.Response.Headers.Add("Referrer-Policy", "strict-origin-when-cross-origin");
        context.Response.Headers.Add("Permissions-Policy", "geolocation=(), microphone=(), camera=()");
        if (!app.Environment.IsDevelopment())
            context.Response.Headers.Add("Strict-Transport-Security", "max-age=31536000; includeSubDomains");
        await next();
    });

    // ============================================================
    // BLOCKER 14: Correlation ID middleware (request tracing)
    // ============================================================
    app.UseMiddleware<CorrelationIdMiddleware>();

    // ============================================================
    // BLOCKER 15: Request/Response logging middleware
    // ============================================================
    app.UseMiddleware<RequestLoggingMiddleware>();

    // ============================================================
    // BLOCKER 16: Global error handling middleware
    // ============================================================
    app.UseMiddleware<GlobalExceptionMiddleware>();

    // ============================================================
    // BLOCKER 17: Rate limiting
    // ============================================================
    app.UseIpRateLimiting();
    app.UseClientRateLimiting();

    app.UseResponseCompression();
    app.UseResponseCaching();

    // ============================================================
    // BLOCKER 18: Health check endpoints (Docker HEALTHCHECK, K8s probes)
    // ============================================================
    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("live"),
        ResponseWriter = HealthChecks.UI.Client.UIResponseWriter.WriteHealthCheckUIResponse
    }).AllowAnonymous();

    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResponseWriter = HealthChecks.UI.Client.UIResponseWriter.WriteHealthCheckUIResponse
    }).AllowAnonymous();

    app.MapHealthChecks("/health", new HealthCheckOptions
    {
        ResponseWriter = HealthChecks.UI.Client.UIResponseWriter.WriteHealthCheckUIResponse
    }).AllowAnonymous();

    // Swagger (all environments for demo; restrict in prod as needed)
    var apiVersionDescProvider = app.Services.GetRequiredService<IApiVersionDescriptionProvider>();
    app.UseSwagger();
    app.UseSwaggerUI(options =>
    {
        foreach (var desc in apiVersionDescProvider.ApiVersionDescriptions)
            options.SwaggerEndpoint($"/swagger/{desc.GroupName}/swagger.json", desc.GroupName.ToUpperInvariant());
        options.RoutePrefix = "swagger";
    });

    app.UseHttpsRedirection();
    app.UseCors("ProductionCors");

    // ============================================================
    // BLOCKER 19: Serilog request logging (structured HTTP logs)
    // ============================================================
    app.UseSerilogRequestLogging(options =>
    {
        options.EnrichDiagnosticContext = (diagnosticContext, httpContext) =>
        {
            diagnosticContext.Set("RequestHost", httpContext.Request.Host.Value);
            diagnosticContext.Set("RequestScheme", httpContext.Request.Scheme);
            diagnosticContext.Set("UserAgent", httpContext.Request.Headers["User-Agent"].ToString());
            diagnosticContext.Set("CorrelationId", httpContext.Items["CorrelationId"]?.ToString());
        };
    });

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    // ============================================================
    // BLOCKER 20: Graceful shutdown — drain in-flight requests
    // ============================================================
    var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
    lifetime.ApplicationStopping.Register(() =>
    {
        Log.Information("Application is shutting down — draining requests...");
        Thread.Sleep(5000); // Allow load balancer to stop routing new requests
    });

    app.Run();
    return 0;
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    return 1;
}
finally
{
    Log.CloseAndFlush();
}
